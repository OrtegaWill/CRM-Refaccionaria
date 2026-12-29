using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Pasar a crédito y entregar la unidad, con sus garantías (SPEC-TAL-004 §6.1 puntos 7, 8 y 10; BR-TAL-013, BR-TAL-015; SPEC-TAL-001 OC-19; IT-553, OC-19a). Ninguna mueve inventario
/// (BR-TAL-010). TAL no guarda una marca «pagada»: pregunta a VEN el saldo al entregar.
/// <para><b>Orden de bloqueo.</b> VEN, al cancelar, bloquea el documento y la restricción de TAL toma la orden <c>FOR SHARE</c> (IT-539). Por eso:</para>
/// <list type="bullet">
/// <item><b>Entregar</b>: orden <c>FOR UPDATE</c> y después el documento releído <b>sin bloquearlo</b> (<see cref="ISaldoDeDocumentos.ConsultarVariosAsync"/>). Con la orden tomada, una
/// cancelación que ya pasó la restricción está confirmada (la entrega esperó la orden y lee <c>cancelado</c>); la que llega después espera la orden y la ve <c>entregada</c>. Bloquear el documento
/// aquí invertiría el orden frente a la cancelación (interbloqueo). Un cobro sin confirmar no se ve: se pide autorización por un saldo que se estaba pagando y se reintenta (§6.1 punto 11).</item>
/// <item><b>Pasar a crédito</b>: VEN bloquea el documento al pasarlo, así que se bloquea <b>antes</b> que la orden (<see cref="ISaldoDeDocumentos.BloquearAsync"/>), en el mismo orden que la
/// cancelación; si entre la lectura y el bloqueo de la orden cambió el cierre vigente, se repite la operación.</item>
/// </list>
/// </summary>
public sealed class EntregaDeUnidad(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, IPermisos permisos,
    IAutorizaciones autorizaciones, ISaldoDeDocumentos saldos, IUnidades unidades, IParametros parametros, IArchivosVinculados archivos, IZonaDeLaSucursal zona,
    IGeneradorIdentificador identificadores, IUsuarios usuarios)
{
    public const string ParametroManoObraDias = "tal.garantia_mano_obra_dias";
    public const string ParametroManoObraUso = "tal.garantia_mano_obra_uso";
    public const string ParametroRefaccionDias = "tal.garantia_refaccion_dias";
    public const string ParametroRefaccionUso = "tal.garantia_refaccion_uso";

    private sealed record CierreVigente(Guid Id, string Clase, Guid? DocumentoId);

    private sealed record EntregaGuardada(Guid Id, Guid OrdenId, Guid SucursalId, string Condicion, decimal Saldo);

    // ---------- GET …/entrega ----------

    /// <summary>
    /// El estado y el saldo de los documentos vigentes (VEN, sin bloquear), la condición de pago que se registraría ahora, la lectura de ingreso, lo propuesto por <c>tal.garantia_*</c> y las
    /// líneas que admiten garantía; y la <see cref="EntregaGuardadaDto"/> si la orden ya se entregó (IT-573). No guarda nada. Nulo si la orden no existe para la sesión (alcance del mecánico incluido).
    /// </summary>
    public async Task<EntregaPreviaRespuesta?> PrevioAsync(Guid ordenId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var orden = await consulta.CargarAsync(ordenId, bloquear: false, ct);
        if (orden is null)
        {
            return null;
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var conDocumento = (await VigentesAsync(actor, ordenId, ct)).Where(c => c.DocumentoId is not null).ToList();
        var leidos = conDocumento.Count == 0 ? [] : await saldos.ConsultarVariosAsync([.. conDocumento.Select(c => c.DocumentoId!.Value)], ct);
        var clases = conDocumento.ToDictionary(c => c.DocumentoId!.Value, c => c.Clase);
        var documentos = leidos.Select(s => new DocumentoAlEntregar(s.DocumentoId, clases[s.DocumentoId], s.Estado, s.ACredito, s.SaldoPorPagar)).ToList();
        var (condicion, saldo) = Entrega.CondicionDePago(documentos);
        var propuestas = await PropuestasAsync(ct);
        var lineas = await LineasParaGarantiaAsync(actor, ordenId, ct);
        return new EntregaPreviaRespuesta(
            EstadosDeOrden.ACamelCase(orden.Estado),
            Entrega.PrincipalCancelado(documentos) ? "documentoCancelado" : EstadosDeOrden.ACamelCase(condicion),
            importes ? saldo : null,
            [.. leidos.Select(s => new DocumentoParaEntregaDto(s.DocumentoId, clases[s.DocumentoId], s.Folio, s.Estado, s.ACredito, importes ? s.Total : null, importes ? s.SaldoPorPagar : null))],
            (await consulta.ObtenerRecepcionAsync(orden, ct))?.LecturaUso,
            new GarantiaPropuestaDto(propuestas[LineasDeOrden.ManoObra].Dias, propuestas[LineasDeOrden.ManoObra].Uso),
            new GarantiaPropuestaDto(propuestas[LineasDeOrden.Refaccion].Dias, propuestas[LineasDeOrden.Refaccion].Uso),
            [.. lineas.Where(Entrega.AdmiteGarantia).Select(l => l.Id)],
            orden.Version,
            await GuardadaAsync(actor, ordenId, importes, ct));
    }

    /// <summary>
    /// La entrega guardada de la orden, o nulo. El saldo solo con <c>tal.importe.consultar</c>; el archivo de la firma, solo con su permiso de lectura, <c>tal.orden.consultar_todas</c>.
    /// </summary>
    private async Task<EntregaGuardadaDto?> GuardadaAsync(Actor actor, Guid ordenId, bool importes, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id, momento, entrego_id, recibio_nombre, lectura_uso_salida, condicion_pago, saldo_al_entregar, aceptacion_archivo_id, sin_aceptacion_motivo "
            + "FROM tal_entrega WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s",
            l => (Id: l.GetGuid(0), Momento: ComandosSql.Fecha(l, 1), EntregoId: l.GetGuid(2), Recibio: l.GetString(3), Lectura: l.IsDBNull(4) ? (decimal?)null : l.GetDecimal(4),
                Condicion: l.GetString(5), Saldo: l.GetDecimal(6), ArchivoId: Utiles.GuidONulo(l, 7), Motivo: Utiles.TextoONulo(l, 8)),
            ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (filas.Count == 0)
        {
            return null;
        }

        var e = filas[0];
        var nombres = await usuarios.ObtenerAsync([e.EntregoId], ct);
        var verFirma = await permisos.TieneAsync(PermisosDeTaller.OrdenConsultarTodas, ct);
        return new EntregaGuardadaDto(
            e.Id, e.Momento, new QuienEntregoDto(e.EntregoId, nombres.TryGetValue(e.EntregoId, out var u) ? u.Nombre : string.Empty), e.Recibio, e.Lectura,
            EstadosDeOrden.ACamelCase(e.Condicion), importes ? e.Saldo : null, verFirma ? e.ArchivoId : null, e.Motivo, await GarantiasDeOrdenAsync(actor, ordenId, ct));
    }

    /// <summary>Lo propuesto por los cuatro parámetros <c>tal.garantia_*</c>, por tipo de línea.</summary>
    private async Task<Dictionary<string, GarantiaPropuesta>> PropuestasAsync(CancellationToken ct) => new()
    {
        [LineasDeOrden.ManoObra] = new(Entrega.DiasPropuestos(await TextoAsync(ParametroManoObraDias, ct)), Entrega.UsoPropuesto(await TextoAsync(ParametroManoObraUso, ct))),
        [LineasDeOrden.Refaccion] = new(Entrega.DiasPropuestos(await TextoAsync(ParametroRefaccionDias, ct)), Entrega.UsoPropuesto(await TextoAsync(ParametroRefaccionUso, ct))),
    };

    // ---------- POST …/pasar-a-credito ----------

    public async Task<Resultado<PasarACreditoRespuesta>> PasarACreditoAsync(Guid ordenId, PasarACreditoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var clase = p.Clase ?? Cierre.Principal;
        var errores = new List<DetalleError>();
        if (clase is not (Cierre.Principal or Cierre.Complementario))
        {
            errores.Add(new DetalleError("clase", "Debe ser principal o complementario."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        // 1. Sin bloquear: la orden (alcance) y el documento del cierre vigente de esa clase. 2. El documento FOR UPDATE (antes que la orden, como la cancelación). 3. La orden FOR UPDATE.
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var leido = (await VigentesAsync(actor, ordenId, ct)).FirstOrDefault(c => c.Clase == clase)?.DocumentoId;
        if (leido is { } documentoLeido)
        {
            _ = await saldos.BloquearAsync(documentoLeido, ct);
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Entrega.AdmiteEntregar(orden.Estado))
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var documentoId = (await VigentesAsync(actor, ordenId, ct)).FirstOrDefault(c => c.Clase == clase)?.DocumentoId;
        if (documentoId != leido)
        {
            // Un nuevo cierre o un complementario cambió el documento entre la lectura y el bloqueo: se repite todo con el documento nuevo.
            throw new OperacionGanadaPorOtraException("El documento vigente de la orden cambió mientras se pasaba a crédito.");
        }

        if (documentoId is not { } documento)
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(ErroresTaller.CreditoSinDocumentoDeVenta());
        }

        // VEN valida con FIN y crea el documento por cobrar por todo el saldo; el 428 fin.credito.autorizar_excedente sube como excepción y revierte todo.
        var pasado = await saldos.PasarSaldoACreditoAsync(documento, p.AutorizacionId, ct);
        if (!pasado.EsCorrecto)
        {
            return Resultado.Fallo<PasarACreditoRespuesta>(pasado.Error!);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(
            "pasar_a_credito",
            new ContextoDeCambio(
                actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(new { documentoId = documento, clase }), p.AutorizacionId));
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        var version = orden.Version + 1;
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "pasar_a_credito", null,
            new Dictionary<string, object?> { ["documentoId"] = documento, ["clase"] = clase, ["vence"] = pasado.Valor.Vence, ["autorizacionId"] = p.AutorizacionId, ["version"] = version }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, new { ordenId, folio = orden.Folio, accion = "pasar_a_credito", documentoId = documento, clase, version }, ct);
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        return Resultado.Correcto(new PasarACreditoRespuesta(documento, importes ? pasado.Valor.ImporteACredito : null, pasado.Valor.Vence, 0m, version));
    }

    // ---------- POST …/entregar ----------

    public async Task<Resultado<EntregaRespuesta>> EntregarAsync(Guid ordenId, EntregarPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var pedidas = p.Garantias ?? [];
        var errores = Validar(p, pedidas);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        if (SinAceptacion(p))
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.AceptacionDeEntregaRequerida("aceptacionArchivoId", "Sube la firma de entrega o indica el motivo de su falta."));
        }

        // 1. La orden bloqueada. Una entrega ya registrada (este entregaId o la orden ya entregada): 409 con la primera; el entregaId de otra orden, 409 sin datos.
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var entregaId = p.EntregaId!.Value;
        var porId = await EntregaPorIdAsync(actor, entregaId, ct);
        if (porId is not null && (porId.OrdenId != ordenId || porId.SucursalId != actor.SucursalId))
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.EntregaDeOtraOrden(entregaId));
        }

        if (porId is not null || orden.Estado == EstadosDeOrden.Entregada)
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.EntregaRepetidaDeUnidad(await PrimeraEntregaAsync(actor, orden, importes, ct)));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Entrega.AdmiteEntregar(orden.Estado))
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        // 2. El estado de cobro de los documentos vigentes, releído con la orden ya bloqueada y sin bloquearlos (ver el resumen de la clase).
        var vigentes = await VigentesAsync(actor, ordenId, ct);
        var conDocumento = vigentes.Where(c => c.DocumentoId is not null).ToList();
        var leidos = conDocumento.Count == 0 ? [] : await saldos.ConsultarVariosAsync([.. conDocumento.Select(c => c.DocumentoId!.Value)], ct);
        var documentos = leidos.Select(s => new DocumentoAlEntregar(s.DocumentoId, conDocumento.First(c => c.DocumentoId == s.DocumentoId).Clase, s.Estado, s.ACredito, s.SaldoPorPagar)).ToList();
        if (Entrega.PrincipalCancelado(documentos))
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.EntregaConDocumentoCancelado());
        }

        // 3. Lectura de salida: obligatoria si la recepción guardó una, y no menor que ella.
        var lecturaIngreso = (await consulta.ObtenerRecepcionAsync(orden, ct))?.LecturaUso;
        if (lecturaIngreso is { } ingreso)
        {
            if (p.LecturaUsoSalida is null)
            {
                return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.DatoInvalido("lecturaUsoSalida", "Es obligatoria: la recepción registró una lectura."));
            }

            if (p.LecturaUsoSalida < ingreso)
            {
                return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.LecturaDeSalidaMenor(ingreso));
            }
        }

        // 4. Aceptación: el archivo de firma de entrega de esta orden, o el motivo de su falta.
        if (p.AceptacionArchivoId is { } archivoId && (await archivos.ObtenerAsync(ArchivosDeFirmaDeEntrega.NombreDeEntidad, ordenId, [archivoId], ct)).Count != 1)
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.AceptacionDeEntregaRequerida("aceptacionArchivoId", "No es una firma de entrega de esta orden."));
        }

        // 5. Garantías: solo de líneas que la admiten (BR-TAL-015); cambiar lo propuesto exige tal.garantia.registrar.
        var lineas = (await LineasParaGarantiaAsync(actor, ordenId, ct)).ToDictionary(l => l.Id);
        var ajenas = new List<DetalleError>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            if (!lineas.TryGetValue(pedidas[i].LineaId!.Value, out var linea) || !Entrega.AdmiteGarantia(linea))
            {
                ajenas.Add(new DetalleError($"garantias[{i}].lineaId", "La línea no admite garantía: debe estar realizada y cobrada o clasificada (BR-TAL-015)."));
            }

            if (pedidas[i].Uso is not null && p.LecturaUsoSalida is null)
            {
                ajenas.Add(new DetalleError($"garantias[{i}].uso", "La garantía por uso exige la lectura de salida."));
            }
        }

        if (ajenas.Count > 0)
        {
            return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.DatosInvalidos(ajenas));
        }

        if (pedidas.Count > 0)
        {
            var propuestas = await PropuestasAsync(ct);
            if (pedidas.Any(g => Entrega.DifiereDeLoPropuesto(g.Dias, g.Uso, propuestas[lineas[g.LineaId!.Value].Tipo]))
                && !await permisos.TieneAsync(PermisosDeTaller.GarantiaRegistrar, ct))
            {
                return Resultado.Fallo<EntregaRespuesta>(ErroresTaller.GarantiaSinPermiso());
            }
        }

        // 6. Condición de pago (BR-TAL-013); con saldo, 428 tal.entrega.sin_pago.autorizar por el saldo (N3, DEC-265). Entregar con saldo no es crédito.
        var (condicion, saldo) = Entrega.CondicionDePago(documentos);
        Guid? autorizacionId = null;
        if (condicion == Entrega.ConSaldo)
        {
            var autorizada = await autorizaciones.ExigirAsync(
                new PeticionDeAutorizacion(
                    PermisosDeTaller.EntregaSinPagoAutorizar, Cancelacion.DocumentoDeAutorizacion, ordenId, saldo, UnidadDeValor.Importe, 0m, MotivoRequerido: true,
                    AutorizacionId: p.AutorizacionId, Descripcion: "Entregar la unidad con saldo por pagar", Detalles: [new DetalleDeAutorizacion("Folio", orden.Folio)],
                    ReservadoParaQuienAutoriza: !importes), ct);
            if (!autorizada.EsCorrecto)
            {
                return Resultado.Fallo<EntregaRespuesta>(autorizada.Error!);
            }

            autorizacionId = autorizada.Valor;
        }

        // 7. La lectura en la unidad (TER, en esta transacción).
        if (p.LecturaUsoSalida is { } lectura)
        {
            var registrada = await unidades.RegistrarLecturaAsync(actor.EmpresaId, orden.UnidadId, lectura, permitirMenor: false, ct);
            if (!registrada.EsCorrecto)
            {
                return Resultado.Fallo<EntregaRespuesta>(registrada.Error!);
            }
        }

        // 8. Entrega y garantías (la llave única de tal_entrega es la última barrera contra dos entregas).
        var ahora = Utiles.Truncar(reloj.Ahora);
        var fecha = await zona.FechaLocalAsync(ahora, ct);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_entrega (id, empresa_id, sucursal_id, orden_id, lectura_uso_salida, recibio_nombre, aceptacion_archivo_id, sin_aceptacion_motivo, condicion_pago, saldo_al_entregar, "
                + $"autorizacion_saldo_id, entrego_id, momento, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @lec, @rec, @arch, @mot, @cond, @saldo, @aut, @u, @ahora, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", entregaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@lec", p.LecturaUsoSalida), ("@rec", p.RecibioNombre!.Trim()),
                    ("@arch", p.AceptacionArchivoId), ("@mot", p.AceptacionArchivoId is null ? p.SinAceptacionMotivo!.Trim() : null), ("@cond", condicion), ("@saldo", saldo), ("@aut", autorizacionId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición entregó la unidad.", ex);
        }

        var garantias = new List<GarantiaDto>();
        foreach (var g in pedidas)
        {
            var linea = lineas[g.LineaId!.Value];
            var vigencia = Entrega.Vigencia(fecha, g.Dias, g.Uso, p.LecturaUsoSalida);
            var garantia = new GarantiaDto(
                identificadores.Nuevo(), linea.Id, ArmadoDePresupuesto.TipoApi(linea.Tipo), vigencia.Desde, vigencia.HastaFecha, vigencia.HastaUso, string.IsNullOrWhiteSpace(g.Condiciones) ? null : g.Condiciones.Trim());
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_garantia (id, empresa_id, sucursal_id, orden_id, orden_linea_id, unidad_id, tipo, desde, vigente_hasta_fecha, uso_inicial, vigente_hasta_uso, condiciones, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @l, @un, @t, @desde, @hf, @ui, @hu, @c, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", garantia.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@l", linea.Id), ("@un", orden.UnidadId), ("@t", linea.Tipo),
                    ("@desde", vigencia.Desde.ToDateTime(TimeOnly.MinValue)), ("@hf", vigencia.HastaFecha?.ToDateTime(TimeOnly.MinValue)), ("@ui", vigencia.UsoInicial), ("@hu", vigencia.HastaUso),
                    ("@c", garantia.Condiciones)));
            garantias.Add(garantia);
        }

        // 9. Transición 18, entregada_en, pagada_en si estaba cubierta, renglón, bitácora y eventos.
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        var cambio = dominio.CambiarEstado(
            EstadosDeOrden.Entregada, "entregar",
            new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(new { entregaId, condicionPago = condicion }), autorizacionId));
        if (!cambio.EsCorrecto)
        {
            return Resultado.Fallo<EntregaRespuesta>(cambio.Error!);
        }

        _ = await sql.EjecutarAsync(
            "UPDATE tal_orden SET estado = @st, estado_desde = @ahora, entregada_en = @ahora, pagada_en = CASE WHEN @cubierta THEN @ahora ELSE pagada_en END, "
            + $"{Utiles.AsignacionDeCambio} WHERE id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@st", dominio.Estado), ("@cubierta", Entrega.Cubierta(condicion)), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.RenglonesAsync(actor, ordenId, dominio, ct);

        var version = orden.Version + 1;
        var condicionApi = EstadosDeOrden.ACamelCase(condicion);
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "entregar", new Dictionary<string, object?> { ["estado"] = orden.Estado },
            new Dictionary<string, object?>
            {
                ["estado"] = EstadosDeOrden.Entregada,
                ["entregaId"] = entregaId,
                ["condicionPago"] = condicion,
                ["saldoAlEntregar"] = saldo,
                ["autorizacionId"] = autorizacionId,
                ["garantias"] = garantias.Select(g => g.Id).ToList(),
            }, ct);
        await registro.EventoAsync(
            actor, EventosDeTaller.OrdenEntregada,
            new
            {
                ordenId,
                folio = orden.Folio,
                clienteId = orden.ClienteId,
                unidadId = orden.UnidadId,
                estado = EstadosDeOrden.ACamelCase(EstadosDeOrden.Entregada),
                entrega = new
                {
                    id = entregaId,
                    lecturaUsoSalida = p.LecturaUsoSalida,
                    recibioNombre = p.RecibioNombre!.Trim(),
                    aceptacionArchivoId = p.AceptacionArchivoId,
                    sinAceptacion = p.AceptacionArchivoId is null,
                    condicionPago = condicionApi,
                    saldoAlEntregar = saldo,
                    autorizacionId,
                    documentos = documentos.Select(d => new { id = d.Id, clase = d.Clase, estado = d.Estado, aCredito = d.ACredito, saldoPorPagar = d.SaldoPorPagar }).ToList(),
                },
                garantias = garantias.Count,
                version,
                entregadaEn = ahora,
            }, ct);
        foreach (var g in garantias)
        {
            await registro.EventoAsync(
                actor, EventosDeTaller.GarantiaOtorgada,
                new
                {
                    id = g.Id,
                    ordenId,
                    folio = orden.Folio,
                    lineaId = g.LineaId,
                    unidadId = orden.UnidadId,
                    clienteId = orden.ClienteId,
                    tipo = g.Tipo,
                    desde = g.Desde,
                    vigenteHastaFecha = g.VigenteHastaFecha,
                    usoInicial = g.VigenteHastaUso is null ? null : p.LecturaUsoSalida,
                    vigenteHastaUso = g.VigenteHastaUso,
                    condiciones = g.Condiciones,
                }, ct);
        }

        return Resultado.Correcto(new EntregaRespuesta(entregaId, EstadosDeOrden.ACamelCase(EstadosDeOrden.Entregada), condicionApi, importes ? saldo : null, garantias, version));
    }

    // ---------- Apoyos ----------

    private static List<DetalleError> Validar(EntregarPeticion p, IReadOnlyList<GarantiaPeticion> pedidas)
    {
        var errores = new List<DetalleError>();
        if (p.EntregaId is null || p.EntregaId == Guid.Empty)
        {
            errores.Add(new DetalleError("entregaId", "Es obligatorio: lo genera la terminal."));
        }

        if (string.IsNullOrWhiteSpace(p.RecibioNombre) || p.RecibioNombre.Trim().Length > Entrega.NombreMaximo)
        {
            errores.Add(new DetalleError("recibioNombre", $"Es obligatorio, de hasta {Entrega.NombreMaximo} caracteres."));
        }

        if (p.LecturaUsoSalida is < 0m)
        {
            errores.Add(new DetalleError("lecturaUsoSalida", "No puede ser negativa."));
        }

        var conMotivo = !string.IsNullOrWhiteSpace(p.SinAceptacionMotivo);
        if (p.AceptacionArchivoId is not null && conMotivo)
        {
            errores.Add(new DetalleError("sinAceptacionMotivo", "Con el archivo de aceptación no va el motivo de su falta: uno de los dos."));
        }

        if (conMotivo && p.SinAceptacionMotivo!.Trim().Length > Entrega.MotivoMaximo)
        {
            errores.Add(new DetalleError("sinAceptacionMotivo", $"De hasta {Entrega.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        var vistas = new HashSet<Guid>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            var g = pedidas[i];
            if (g?.LineaId is not { } l || l == Guid.Empty)
            {
                errores.Add(new DetalleError($"garantias[{i}].lineaId", "Es obligatorio."));
            }
            else if (!vistas.Add(l))
            {
                errores.Add(new DetalleError($"garantias[{i}].lineaId", "Una garantía por línea."));
            }

            if (g is null)
            {
                continue;
            }

            if (g.Dias is null && g.Uso is null)
            {
                errores.Add(new DetalleError($"garantias[{i}]", "Indica días, uso o los dos."));
            }

            if (g.Dias is < 1 or > 3650)
            {
                errores.Add(new DetalleError($"garantias[{i}].dias", "De 1 a 3650."));
            }

            if (g.Uso is <= 0m)
            {
                errores.Add(new DetalleError($"garantias[{i}].uso", "Debe ser mayor que cero."));
            }

            if (g.Condiciones is { Length: > Entrega.CondicionesMaximo })
            {
                errores.Add(new DetalleError($"garantias[{i}].condiciones", $"De hasta {Entrega.CondicionesMaximo} caracteres."));
            }
        }

        return errores;
    }

    /// <summary>Sin archivo ni motivo: 422 <c>tal.entrega.aceptacion_requerida</c> (código propio, aparte de <see cref="Validar"/>).</summary>
    private static bool SinAceptacion(EntregarPeticion p) => p is { AceptacionArchivoId: null } && string.IsNullOrWhiteSpace(p.SinAceptacionMotivo);

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Pasar a crédito y entregar se ejecutan dentro de la transacción de la operación.");
        }
    }

    private async Task<IReadOnlyList<CierreVigente>> VigentesAsync(Actor actor, Guid ordenId, CancellationToken ct) => await sql.ListarAsync(
        "SELECT id, clase, documento_id FROM tal_cierre WHERE orden_id = @o AND estado = 'vigente' AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
        l => new CierreVigente(l.GetGuid(0), l.GetString(1), Utiles.GuidONulo(l, 2)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>Las líneas con lo cobrado (suma de cierres vigentes, <c>cantidad_cobrada</c>) y lo clasificado como no cobrado.</summary>
    private async Task<IReadOnlyList<LineaParaGarantia>> LineasParaGarantiaAsync(Actor actor, Guid ordenId, CancellationToken ct) => await sql.ListarAsync(
        "SELECT l.id, l.tipo, l.estado, l.cantidad_cobrada, COALESCE((SELECT SUM(n.cantidad) FROM tal_consumo_no_cobrado n WHERE n.orden_linea_id = l.id AND n.empresa_id = @e AND n.sucursal_id = @s), 0) "
        + "FROM tal_orden_linea l WHERE l.orden_id = @o AND l.empresa_id = @e AND l.sucursal_id = @s ORDER BY l.numero",
        l => new LineaParaGarantia(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    private async Task<EntregaGuardada?> EntregaPorIdAsync(Actor actor, Guid entregaId, CancellationToken ct) => await sql.ListarAsync(
        "SELECT id, orden_id, sucursal_id, condicion_pago, saldo_al_entregar FROM tal_entrega WHERE id = @i AND empresa_id = @e",
        l => new EntregaGuardada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4)), ct, ("@i", entregaId), ("@e", actor.EmpresaId)) is { Count: > 0 } f ? f[0] : null;

    /// <summary>La primera entrega de la orden con sus garantías, para el 409 (sin el saldo si no se ven importes).</summary>
    private async Task<EntregaRespuesta?> PrimeraEntregaAsync(Actor actor, FilaDeOrden orden, bool importes, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id, orden_id, sucursal_id, condicion_pago, saldo_al_entregar FROM tal_entrega WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s",
            l => new EntregaGuardada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4)), ct, ("@o", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (filas.Count == 0)
        {
            return null;
        }

        var e = filas[0];
        var garantias = await GarantiasDeOrdenAsync(actor, orden.Id, ct);
        return new EntregaRespuesta(e.Id, EstadosDeOrden.ACamelCase(orden.Estado), EstadosDeOrden.ACamelCase(e.Condicion), importes ? e.Saldo : null, garantias, orden.Version);
    }

    private async Task<IReadOnlyList<GarantiaDto>> GarantiasDeOrdenAsync(Actor actor, Guid ordenId, CancellationToken ct) => await sql.ListarAsync(
        "SELECT id, orden_linea_id, tipo, desde, vigente_hasta_fecha, vigente_hasta_uso, condiciones FROM tal_garantia WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY desde, id",
        l => new GarantiaDto(
            l.GetGuid(0), l.GetGuid(1), ArmadoDePresupuesto.TipoApi(l.GetString(2)), DateOnly.FromDateTime(l.GetDateTime(3)), l.IsDBNull(4) ? null : DateOnly.FromDateTime(l.GetDateTime(4)),
            l.IsDBNull(5) ? null : l.GetDecimal(5), Utiles.TextoONulo(l, 6)),
        ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    private async Task<string?> TextoAsync(string codigo, CancellationToken ct) =>
        (await parametros.ObtenerAsync(codigo, ct)) is { EsCorrecto: true } r ? r.Valor.Valor : null;
}
