using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// La autorización del cliente: total, parcial o rechazo (SPEC-TAL-002 §6.1 punto 4, §6.2 y §6.5; IT-519, OC-11). Una sola transacción, en el orden de bloqueo del modelo común E: la orden
/// (<c>FOR UPDATE</c> y versión), la versión y las líneas por número, INV (reservas por concepto y almacén), VEN (total con la copia firme) y al final renglones, bitácora y eventos.
/// La reserva ocurre al autorizar y no hay salida (regla dura 10; BR-TAL-006 y BR-TAL-007). Rige el precio de la versión autorizada (BR-CAT-002): nada se recalcula con el catálogo vivo.
/// La corrección (<c>corrigeId</c>) es de OC-13 (IT-526); la sustitución al autorizar (paso 3: <see cref="SustituirLinea.AplicarAlAutorizarAsync"/>), de OC-14 (IT-528).
/// </summary>
public sealed class AutorizarPresupuesto(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, ConsultarPresupuestos presupuestos, RegistroDeTaller registro, IReloj reloj,
    ICalculoPorOrigen calculo, IParametros parametros, IPermisos permisos, IConceptos conceptos, IArchivosVinculados archivos, IIntegracionOpcional<IReservas> reservas,
    EsperaDeRefacciones espera, IGeneradorIdentificador identificadores, SustituirLinea sustitucion)
{
    public const string ParametroMedios = "tal.autorizacion_medios";
    public const string ParametroExigirFirma = "tal.autorizacion_exigir_firma";
    public const string ParametroCobrarDiagnostico = "tal.diagnostico_cobrar_al_rechazar";
    public const string ParametroConceptoDiagnostico = "tal.concepto_diagnostico";
    public const string MotivoCargoSinEfecto = "Cargo por diagnóstico sin efecto: la orden se presupuesta de nuevo";

    private const string ColumnasDeAutorizacion =
        "a.id, a.presupuesto_id, p.version_numero, a.presupuesto_huella, a.resultado, a.autorizo_nombre, a.medio, a.evidencia_archivo_id, a.observaciones, a.total_autorizado, a.corrige_id, "
        + "a.motivo_correccion, a.registro_id, a.autorizada_en";

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Registrar ----------

    public async Task<Resultado<AutorizacionRespuesta>> RegistrarAsync(Guid ordenId, RegistrarAutorizacionPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var autorizadasPedidas = p.LineasAutorizadas ?? [];
        var rechazadasPedidas = p.LineasRechazadas ?? [];
        var errores = new List<DetalleError>();
        if (p.AutorizacionId is null || p.AutorizacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("autorizacionId", "Es obligatorio: el identificador de este registro, generado por la terminal."));
        }

        if (p.PresupuestoVersion is null)
        {
            errores.Add(new DetalleError("presupuestoVersion", "Es obligatoria: la versión que el cliente vio."));
        }

        if (string.IsNullOrWhiteSpace(p.PresupuestoHuella))
        {
            errores.Add(new DetalleError("presupuestoHuella", "Es obligatoria: la huella de la versión que el cliente vio."));
        }

        if (p.Resultado is null || !AutorizacionesDelCliente.Resultados.Contains(p.Resultado, StringComparer.Ordinal))
        {
            errores.Add(new DetalleError("resultado", "Debe ser total, parcial o rechazo."));
        }

        if (p.Observaciones is { Length: > AutorizacionesDelCliente.ObservacionesMaximo })
        {
            errores.Add(new DetalleError("observaciones", $"Admite hasta {AutorizacionesDelCliente.ObservacionesMaximo} caracteres."));
        }

        var corrige = p.CorrigeId is not null || p.MotivoCorreccion is not null;
        if (corrige && (p.CorrigeId is null || p.CorrigeId == Guid.Empty))
        {
            errores.Add(new DetalleError("corrigeId", "Es obligatorio al corregir: la autorización vigente de esa versión."));
        }

        if (corrige && (string.IsNullOrWhiteSpace(p.MotivoCorreccion) || p.MotivoCorreccion.Trim().Length > CorreccionesDeAutorizacion.MotivoMaximo))
        {
            errores.Add(new DetalleError("motivoCorreccion", $"Es obligatorio al corregir, de 1 a {CorreccionesDeAutorizacion.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        // Con otra clave y el mismo identificador: 409 con la existente (SPEC-TAL-002 §6.1 punto 6). Antes de la versión, porque la primera ya la subió.
        var autorizacionId = p.AutorizacionId!.Value;
        if (await CargarAsync(actor, ordenId, autorizacionId, ct) is { } existente)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.AutorizacionRepetida(Visible(existente, importes)));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (corrige)
        {
            return await CorregirAsync(actor, orden, p, importes, ct);
        }

        // La versión: enviada (la vigente: solo hay una abierta por orden) y con la huella que vio el cliente; si no, la firma no sirve.
        var version = await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, p.PresupuestoVersion!.Value, bloquear: true, ct);
        if (version is null || version.Estado != Presupuestos.Enviado || !string.Equals(version.Huella, p.PresupuestoHuella, StringComparison.Ordinal))
        {
            var vigente = await sql.ListarAsync(
                "SELECT version_numero FROM tal_presupuesto WHERE orden_id = @o AND estado = 'enviado' AND empresa_id = @e AND sucursal_id = @s", l => l.GetInt32(0), ct,
                ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.VersionNoVigente(vigente.Count == 1 ? vigente[0] : null));
        }

        var complementarioValido = orden.Estado is EstadosDeOrden.Autorizada or EstadosDeOrden.EnProceso or EstadosDeOrden.EnEsperaRefaccion;
        if (version.EsComplementario && !complementarioValido)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.PresupuestoEnEstadoNoValido(orden.Estado));
        }

        var hoy = await presupuestos.HoyAsync(ct);
        if (Presupuestos.Vencido(version.Estado, version.VigenteHasta, hoy))
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.Vencido());
        }

        // Las líneas, bloqueadas por número, y las copias de la versión: cada una en una lista y solo en una.
        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var copias = await CopiasAsync(actor, version.Id, ct);
        var cobertura = AutorizacionesDelCliente.Cobertura([.. copias.Select(c => c.OrdenLineaId)], autorizadasPedidas, rechazadasPedidas, p.Resultado!);
        if (cobertura.Count > 0)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.Autorizacion(cobertura));
        }

        var porId = lineas.ToDictionary(l => l.Id);
        if (copias.Any(c => porId.GetValueOrDefault(c.OrdenLineaId)?.Estado != LineasDeOrden.Propuesta))
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.VersionNoVigente(null));
        }

        if (await EvidenciaAsync(actor, ordenId, p, ct) is { } errorDeEvidencia)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(errorDeEvidencia);
        }

        // 1. Total de lo autorizado: lo calcula VEN con la copia firme (BR-CAT-002), sin consultar el catálogo.
        var autorizadasIds = autorizadasPedidas.ToHashSet();
        var copiasAutorizadas = copias.Where(c => autorizadasIds.Contains(c.OrdenLineaId)).ToList();
        decimal totalAutorizado = 0.00m; // en un rechazo, 0.00: nulo solo significa «sin permiso para ver importes»
        if (copiasAutorizadas.Count > 0)
        {
            var firme = await CalcularFirmeAsync(actor, orden.ClienteId, version, copiasAutorizadas, ct);
            if (!firme.EsCorrecto)
            {
                return Resultado.Fallo<AutorizacionRespuesta>(firme.Error!);
            }

            totalAutorizado = firme.Valor.Totales.Total;
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var autorizo = p.Autorizo!.Trim();
        var observaciones = Utiles.Limpio(p.Observaciones);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_autorizacion (id, empresa_id, sucursal_id, orden_id, presupuesto_id, presupuesto_huella, resultado, autorizo_nombre, medio, evidencia_archivo_id, registro_id, "
                + $"autorizada_en, total_autorizado, observaciones, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @p, @h, @r, @a, @m, @ev, @u, @ahora, @t, @obs, {Utiles.ValoresDeCreacion})",
                ct, Utiles.Origen(actor, ahora).Con(
                    ("@id", autorizacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@p", version.Id), ("@h", version.Huella), ("@r", p.Resultado), ("@a", autorizo),
                    ("@m", p.Medio), ("@ev", p.EvidenciaArchivoId), ("@t", totalAutorizado), ("@obs", observaciones)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición registró esta autorización.", ex);
        }

        // 2. Líneas de la autorización (solo inserción) y líneas de la orden: autorizada con la cantidad de la versión y su copia, o rechazada. La versión, autorizada o rechazada.
        foreach (var c in copias)
        {
            var autoriza = autorizadasIds.Contains(c.OrdenLineaId);
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_autorizacion_linea (id, empresa_id, sucursal_id, autorizacion_id, orden_linea_id, presupuesto_linea_id, decision, cantidad_autorizada, creado_en) "
                + "VALUES (@id, @e, @s, @a, @l, @c, @d, @can, @ahora)", ct,
                ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@a", autorizacionId), ("@l", c.OrdenLineaId), ("@c", c.Id),
                ("@d", autoriza ? AutorizacionesDelCliente.Autorizada : AutorizacionesDelCliente.Rechazada), ("@can", autoriza ? c.Cantidad : 0m), ("@ahora", ahora));
            _ = await sql.EjecutarAsync(
                autoriza
                    ? $"UPDATE tal_orden_linea SET estado = 'autorizada', cantidad_autorizada = @can, cantidad_no_requerida = 0, presupuesto_linea_id = @c, {Utiles.AsignacionDeCambio} "
                      + "WHERE id = @l AND estado = 'propuesta' AND empresa_id = @e AND sucursal_id = @s"
                    : $"UPDATE tal_orden_linea SET estado = 'rechazada', {Utiles.AsignacionDeCambio} WHERE id = @l AND estado = 'propuesta' AND empresa_id = @e AND sucursal_id = @s",
                ct, Utiles.Origen(actor, ahora).Con(("@can", c.Cantidad), ("@c", c.Id), ("@l", c.OrdenLineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }

        var autorizo1 = copiasAutorizadas.Count > 0;
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET estado = @estado, {Utiles.AsignacionDeCambio} WHERE id = @p AND estado = 'enviado' AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@estado", autorizo1 ? AutorizacionesDelCliente.PresupuestoAutorizado : AutorizacionesDelCliente.PresupuestoRechazado), ("@p", version.Id), ("@e", actor.EmpresaId),
                ("@s", actor.SucursalId)));

        // 3. Sustitución: cada sustituta autorizada aplica Sustitucion.Aplicar sobre su original; si la original ya no tiene esa cantidad pendiente, 422 y nada se guarda.
        var aplicadas = await sustitucion.AplicarAlAutorizarAsync(actor, ordenId, autorizadasIds, autorizacionId, ahora, ct);
        if (!aplicadas.EsCorrecto)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(aplicadas.Error!);
        }

        var originales = aplicadas.Valor.Select(a => a.Original).ToHashSet();

        // 4. Reserva con INV habilitado, en orden de concepto y almacén; el objetivo es el total (modelo común B). Con sustituciones, en la misma pasada: las originales bajan o liberan y las
        // autorizadas suben. No hay salida (BR-TAL-007).
        var reservaError = originales.Count == 0
            ? await ReservarAsync(ordenId, copiasAutorizadas.Select(c => porId[c.OrdenLineaId] with { Estado = AutorizacionesDelCliente.Autorizada, Autorizada = c.Cantidad, NoRequerida = 0m }), ct)
            : await sustitucion.MoverReservasAsync(actor, ordenId, [.. autorizadasIds, .. originales], Sustituciones.MotivoSustituida, ct);
        if (reservaError is not null)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(reservaError);
        }

        // 5. Cada línea rechazada deja su recomendación: su hallazgo pasa a «recomendación» o nace uno con origen «rechazo». Una sola lista por unidad. Rechazar una sustituta no la deja: la
        // original sigue autorizada y pendiente.
        var rechazadas = copias.Where(c => !autorizadasIds.Contains(c.OrdenLineaId)).Select(c => porId[c.OrdenLineaId]).ToList();
        var recomendaciones = await RecomendacionesAsync(actor, ordenId, [.. rechazadas.Where(l => l.SustituyeAId is null)], ahora, ct);

        // 6. Estado: el principal pasa a autorizada (fila 5) o rechazada (fila 6); el complementario no lo cambia y apaga su indicador. Al final, RevisarEspera.
        var dominio = await EscrituraDePresupuesto.DominioAsync(sql, orden, ct);
        var detalle = JsonSerializer.Serialize(new
        {
            autorizacionId,
            presupuestoId = version.Id,
            version = version.VersionNumero,
            resultado = p.Resultado,
            medio = p.Medio,
            autorizadas = copiasAutorizadas.Select(c => new { lineaId = c.OrdenLineaId, cantidad = c.Cantidad }),
            rechazadas = rechazadas.Select(l => l.Id),
            sustituidas = aplicadas.Valor.Select(a => new { lineaOriginalId = a.Original, lineaNuevaId = a.Nueva, cantidad = a.Cantidad }),
        });
        var contextoDeCambio = new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, detalle);
        if (version.EsComplementario)
        {
            dominio.Registrar("autorizacion_registrada", contextoDeCambio);
            _ = await sql.EjecutarAsync(
                "UPDATE tal_orden SET complementario_pendiente = 0 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct, ("@i", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        }
        else
        {
            var cambio = dominio.CambiarEstado(autorizo1 ? EstadosDeOrden.Autorizada : EstadosDeOrden.Rechazada, "autorizacion_registrada", contextoDeCambio);
            if (!cambio.EsCorrecto)
            {
                return Resultado.Fallo<AutorizacionRespuesta>(cambio.Error!);
            }
        }

        // §6.5: rechazo total con el cobro encendido agrega el cargo por diagnóstico, ya autorizado; sin concepto o sin precio, el rechazo sigue y queda la advertencia.
        var advertencias = new List<AdvertenciaDto>();
        Guid? cargoId = null;
        if (dominio.Estado == EstadosDeOrden.Rechazada && (await parametros.ObtenerAsync(ParametroCobrarDiagnostico, ct)) is { EsCorrecto: true } cobrar && cobrar.Valor.EsVerdadero)
        {
            cargoId = await CargoPorDiagnosticoAsync(actor, orden, version, dominio, ahora, ct);
            if (cargoId is null)
            {
                advertencias.Add(new AdvertenciaDto(
                    ErroresTaller.CargoDiagnosticoNoConfigurado, "El cobro del diagnóstico está encendido, pero tal.concepto_diagnostico no es un concepto activo con precio: no se agregó el cargo."));
            }
        }

        var surtido = await espera.RevisarAsync(actor, ordenId, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);

        // 7. Respuesta, bitácora y eventos.
        var guardada = (await CargarAsync(actor, ordenId, autorizacionId, ct))!;
        var finales = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct);
        var tocadas = copias.Select(c => c.OrdenLineaId).Concat(cargoId is { } cid ? [cid] : []).Concat(originales).ToHashSet();
        var lineasRespuesta = finales.Where(l => tocadas.Contains(l.Id)).Select(l =>
        {
            var s = surtido.GetValueOrDefault(l.Id);
            return new LineaAutorizadaDto(l.Id, l.Estado, l.Autorizada, l.NoRequerida, s?.Reservada ?? 0m, s?.PorSurtir ?? 0m);
        }).ToList();
        var ordenEstado = EstadosDeOrden.ACamelCase(dominio.Estado!);
        await registro.BitacoraAsync(
            "tal_autorizacion", autorizacionId, "registrar", null,
            new Dictionary<string, object?>
            {
                ["ordenId"] = ordenId,
                ["presupuestoId"] = version.Id,
                ["version"] = version.VersionNumero,
                ["resultado"] = p.Resultado,
                ["medio"] = p.Medio,
                ["autorizo"] = autorizo,
                ["evidenciaArchivoId"] = p.EvidenciaArchivoId,
                ["totalAutorizado"] = totalAutorizado,
                ["registroId"] = actor.UsuarioId,
                ["dispositivoId"] = actor.DispositivoId,
                ["ordenEstado"] = dominio.Estado,
                ["cargoDiagnosticoLineaId"] = cargoId,
            }, ct);
        var cuerpo = new Dictionary<string, object?>
        {
            ["ordenId"] = ordenId,
            ["folio"] = orden.Folio,
            ["ordenEstado"] = ordenEstado,
            ["esComplementario"] = version.EsComplementario,
            ["autorizacion"] = new
            {
                id = autorizacionId,
                presupuestoId = version.Id,
                resultado = p.Resultado,
                medio = p.Medio,
                autorizoNombre = autorizo,
                evidenciaArchivoId = p.EvidenciaArchivoId,
                totalAutorizado,
                corrigeId = (Guid?)null,
                registroId = actor.UsuarioId,
                creadoEn = guardada.AutorizadaEn,
            },
            ["lineas"] = copias.Select(c => new
            {
                lineaId = c.OrdenLineaId,
                decision = autorizadasIds.Contains(c.OrdenLineaId) ? AutorizacionesDelCliente.Autorizada : AutorizacionesDelCliente.Rechazada,
                cantidadAutorizada = autorizadasIds.Contains(c.OrdenLineaId) ? c.Cantidad : 0m,
            }).ToList(),
            ["lineasSustituidas"] = aplicadas.Valor.Select(a => new { lineaOriginalId = a.Original, lineaNuevaId = a.Nueva, cantidad = a.Cantidad }).ToList(),
            ["version"] = orden.Version + 1,
        };
        if (autorizo1)
        {
            await registro.EventoAsync(actor, EventosDeTaller.OrdenAutorizada, cuerpo, ct);
        }
        else
        {
            cuerpo["cargoDiagnosticoLineaId"] = cargoId;
            await registro.EventoAsync(actor, EventosDeTaller.OrdenRechazada, cuerpo, ct);
        }

        foreach (var h in recomendaciones)
        {
            await registro.EventoAsync(actor, EventosDeTaller.HallazgoGuardado, h, ct);
            await registro.EventoAsync(actor, EventosDeTaller.RecomendacionRegistrada, new
            {
                hallazgoId = h.Id,
                ordenId,
                folio = orden.Folio,
                clienteId = orden.ClienteId,
                unidadId = orden.UnidadId,
                descripcion = h.Descripcion,
                gravedad = h.Gravedad,
                origen = h.Origen,
            }, ct);
        }

        return Resultado.Correcto(new AutorizacionRespuesta(Visible(guardada, importes), ordenEstado, importes ? totalAutorizado : null, lineasRespuesta, advertencias, orden.Version + 1));
    }

    /// <summary>Evidencia según el medio (N5) y el archivo: vinculado a la autorización de esta orden y sin respaldar otra. Nulo si cumple.</summary>
    private async Task<ErrorRegla?> EvidenciaAsync(Actor actor, Guid ordenId, RegistrarAutorizacionPeticion p, CancellationToken ct)
    {
        var medios = AutorizacionesDelCliente.Medios(await TextoAsync(ParametroMedios, ct));
        var exigirFirma = (await parametros.ObtenerAsync(ParametroExigirFirma, ct)) is not { EsCorrecto: true } firma || firma.Valor.EsVerdadero;
        var evidencia = AutorizacionesDelCliente.Evidencia(p.Autorizo, p.Medio, medios, exigirFirma, p.EvidenciaArchivoId, p.Observaciones);
        if (evidencia.Count > 0)
        {
            return ErroresTaller.Autorizacion(evidencia);
        }

        return p.EvidenciaArchivoId is { } archivoId
            && ((await archivos.ObtenerAsync(ArchivosDeAutorizacion.NombreDeEntidad, ordenId, [archivoId], ct)).Count != 1
                || await sql.ContarAsync("SELECT COUNT(*) FROM tal_autorizacion WHERE evidencia_archivo_id = @a AND empresa_id = @e", ct, ("@a", archivoId), ("@e", actor.EmpresaId)) > 0)
            ? ErroresTaller.EvidenciaInvalida()
            : null;
    }

    /// <summary>Reserva cada refacción autorizada que se surte, en orden de concepto y almacén, con el objetivo total (lo consumido de su reserva + lo pendiente) y admitiendo parcial.</summary>
    private async Task<ErrorRegla?> ReservarAsync(Guid ordenId, IEnumerable<FilaLinea> autorizadas, CancellationToken ct)
    {
        var surtibles = autorizadas.Where(EsperaDeRefacciones.SeSurte).OrderBy(l => l.ConceptoId).ThenBy(l => l.AlmacenId).ThenBy(l => l.Numero).ToList();
        if (surtibles.Count == 0 || await reservas.ObtenerAsync(ct) is not { } inv)
        {
            return null;
        }

        var surtido = await espera.SurtidoAsync(ordenId, surtibles, ct);
        foreach (var l in surtibles)
        {
            var s = surtido[l.Id];
            var r = await inv.ReservarAsync(
                new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id), l.ConceptoId, l.AlmacenId!.Value, SurtidoDeOrden.ObjetivoDeReserva(s.ConsumidoDeLaReserva, s.Pendiente),
                vigenteHasta: null, admiteParcial: true, ct);
            if (!r.EsCorrecto)
            {
                return r.Error;
            }
        }

        return null;
    }

    /// <summary>
    /// Las recomendaciones de las líneas rechazadas: el hallazgo citado pasa a «recomendación» (una vez aunque lo citen varias; si ya lo era, no se repite); sin hallazgo, nace uno con origen
    /// «rechazo» y la línea lo cita desde entonces.
    /// </summary>
    private async Task<List<HallazgoDto>> RecomendacionesAsync(Actor actor, Guid ordenId, IReadOnlyList<FilaLinea> rechazadas, DateTimeOffset ahora, CancellationToken ct)
    {
        var ids = new List<Guid>();
        foreach (var hallazgoId in rechazadas.Where(l => l.HallazgoId is not null).Select(l => l.HallazgoId!.Value).Distinct())
        {
            var cambiados = await sql.EjecutarAsync(
                $"UPDATE tal_hallazgo SET clase = 'recomendacion', {Utiles.AsignacionDeCambio} WHERE id = @h AND orden_id = @o AND estado = 'abierto' AND clase <> 'recomendacion' "
                + "AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@h", hallazgoId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            if (cambiados > 0)
            {
                ids.Add(hallazgoId);
            }
        }

        foreach (var l in rechazadas.Where(l => l.HallazgoId is null))
        {
            var id = identificadores.Nuevo();
            var numero = (int)await sql.ContarAsync("SELECT COALESCE(MAX(numero), 0) + 1 FROM tal_hallazgo WHERE orden_id = @o", ct, ("@o", ordenId));
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, @d, NULL, 'recomendacion', 'rechazo', 'abierto', @u, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@d", l.Descripcion)));

            // La línea queda citando su recomendación: si se vuelve a presupuestar y a rechazar (C2), no nace otra (una sola lista por unidad).
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_orden_linea SET hallazgo_id = @h, {Utiles.AsignacionDeCambio} WHERE id = @l AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@h", id), ("@l", l.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            ids.Add(id);
        }

        if (ids.Count == 0)
        {
            return [];
        }

        var todos = await sql.ListarAsync(
            $"SELECT {RegistrarHallazgos.Columnas} FROM tal_hallazgo WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero", RegistrarHallazgos.Leer, ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        return [.. todos.Where(h => ids.Contains(h.Id))];
    }

    /// <summary>
    /// El cargo por diagnóstico (§6.5): una línea <c>concepto</c> de <c>tal.concepto_diagnostico</c>, cantidad 1, precio de lista de VEN, ya autorizada, en la versión rechazada, con renglón
    /// «Cargo por política». Nulo si el concepto no está configurado, no es un concepto activo o VEN no le da precio: el rechazo se registra igual.
    /// </summary>
    private async Task<Guid?> CargoPorDiagnosticoAsync(Actor actor, FilaDeOrden orden, FilaPresupuesto version, Orden dominio, DateTimeOffset ahora, CancellationToken ct)
    {
        if (!Guid.TryParse(await TextoAsync(ParametroConceptoDiagnostico, ct), out var conceptoId)
            || await conceptos.ObtenerAsync(actor.EmpresaId, conceptoId, ct) is not { } concepto
            || concepto.Tipo != LineasDeOrden.Concepto || concepto.Estado != "activo")
        {
            return null;
        }

        var lineaId = identificadores.Nuevo();
        var r = await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, [new LineaPorCalcularDeOrigen(lineaId, conceptoId, 1m, null, null, null, null)], false), ct);
        if (!r.EsCorrecto || r.Valor.Lineas.Count != 1)
        {
            return null;
        }

        var c = r.Valor.Lineas[0];
        var numero = (int)await sql.ContarAsync("SELECT COALESCE(MAX(numero), 0) + 1 FROM tal_orden_linea WHERE orden_id = @o", ct, ("@o", orden.Id));
        var descripcion = concepto.Nombre.Length > LineasDeOrden.DescripcionMaxima ? concepto.Nombre[..LineasDeOrden.DescripcionMaxima] : concepto.Nombre;
        _ = await sql.EjecutarAsync(
            "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, unidad_nombre, "
            + "maneja_existencias, lista_precio_id, precio_lista, descuento_tipo, descuento_porcentaje, descuento_monto, precio_aplicado, base, impuestos, importe, cantidad_presupuestada, "
            + $"cantidad_autorizada, estado, {Utiles.ColumnasDeCreacion}) VALUES (@l, @e, @s, @o, @n, @p, 'concepto', @c, 0, @cod, @des, @uc, @un, @me, @lp, @pl, @dt, @dp, @dmo, @pa, @b, @imp, "
            + $"@i, 1, 1, 'autorizada', {Utiles.ValoresDeCreacion})", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", orden.Id), ("@n", numero), ("@p", version.Id), ("@c", conceptoId), ("@cod", c.Codigo), ("@des", descripcion),
                ("@uc", c.Unidad.Clave), ("@un", c.Unidad.Nombre), ("@me", concepto.ManejaExistencias), ("@lp", c.ListaPrecioId == Guid.Empty ? null : c.ListaPrecioId), ("@pl", c.PrecioLista),
                ("@dt", c.Descuento.Tipo), ("@dp", c.Descuento.Porcentaje), ("@dmo", c.Descuento.Monto), ("@pa", c.PrecioAplicado), ("@b", c.Base), ("@imp", c.Impuestos.Sum(x => x.Monto)),
                ("@i", c.Importe)));
        dominio.Registrar(
            "cargo_diagnostico", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, "Cargo por política", JsonSerializer.Serialize(new { lineaId, conceptoId, cantidad = 1m })));
        return lineaId;
    }

    // ---------- Corregir ----------

    /// <summary>
    /// Corrige la autorización vigente de una versión ya respondida (SPEC-TAL-002 §6.1 punto 4, «Corregir»; MC §C; IT-526, OC-13): no edita nada, registra otra autorización con
    /// <c>corrige_id</c>. Solo con la orden autorizada, en proceso o en espera, sin exigir vigencia. Lleva otra vez todas las líneas de la versión y solo cambian las que traen otra decisión:
    /// a rechazada (consumo neto cero) bajan lo autorizado y lo no requerido a cero y liberan su reserva; a autorizada toman la cantidad de la versión, lo no requerido en cero y se
    /// reservan con el objetivo total. Las que no cambian conservan todo. Al final, <c>RevisarEspera</c>.
    /// </summary>
    private async Task<Resultado<AutorizacionRespuesta>> CorregirAsync(Actor actor, FilaDeOrden orden, RegistrarAutorizacionPeticion p, bool importes, CancellationToken ct)
    {
        var ordenId = orden.Id;
        if (!Presupuestos.AdmiteComplementario(orden.Estado))
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.PresupuestoEnEstadoNoValido(orden.Estado));
        }

        // La versión ya respondida, con la huella que el cliente vio.
        var version = await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, p.PresupuestoVersion!.Value, bloquear: true, ct);
        if (version is null || version.Estado is not (AutorizacionesDelCliente.PresupuestoAutorizado or AutorizacionesDelCliente.PresupuestoRechazado)
            || !string.Equals(version.Huella, p.PresupuestoHuella, StringComparison.Ordinal))
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.VersionNoVigente(null));
        }

        // La que se corrige: de esta orden y de esa versión, y la vigente (ninguna otra la corrige). Una autorización se corrige una vez.
        var corrigeId = p.CorrigeId!.Value;
        var vigente = await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_autorizacion a WHERE a.id = @a AND a.orden_id = @o AND a.presupuesto_id = @p AND a.empresa_id = @e AND a.sucursal_id = @s "
            + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion c WHERE c.corrige_id = a.id)", ct,
            ("@a", corrigeId), ("@o", ordenId), ("@p", version.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (vigente == 0)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.DatoInvalido("corrigeId", "Debe ser la autorización vigente (la última) de esa versión."));
        }

        var autorizadasPedidas = p.LineasAutorizadas ?? [];
        var rechazadasPedidas = p.LineasRechazadas ?? [];
        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var copias = await CopiasAsync(actor, version.Id, ct);
        var cobertura = AutorizacionesDelCliente.Cobertura([.. copias.Select(c => c.OrdenLineaId)], autorizadasPedidas, rechazadasPedidas, p.Resultado!);
        if (cobertura.Count > 0)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.Autorizacion(cobertura));
        }

        // La decisión que tenía cada línea, si tiene sustituta viva que heredó su autorización, y cuáles no admiten el cambio.
        var anteriores = (await sql.ListarAsync(
            "SELECT orden_linea_id, decision FROM tal_autorizacion_linea WHERE autorizacion_id = @a AND empresa_id = @e AND sucursal_id = @s", r => (Linea: r.GetGuid(0), Decision: r.GetString(1)), ct,
            ("@a", corrigeId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToDictionary(x => x.Linea, x => x.Decision);
        var conSustituta = (await sql.ListarAsync(
            "SELECT sustituye_a_id FROM tal_orden_linea WHERE orden_id = @o AND sustituye_a_id IS NOT NULL AND estado = 'autorizada' AND empresa_id = @e AND sucursal_id = @s", r => r.GetGuid(0), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToHashSet();
        // A rechazada, además, «sin actividad iniciada» (SPEC-TAL-002 §6.1 «Corregir»; IT-530, OC-15): una actividad de la línea que ya corrió y no se canceló.
        var conActividad = (await sql.ListarAsync(
            "SELECT DISTINCT orden_linea_id FROM tal_actividad WHERE orden_id = @o AND orden_linea_id IS NOT NULL AND inicio IS NOT NULL AND estado <> 'cancelada' AND empresa_id = @e AND sucursal_id = @s",
            r => r.GetGuid(0), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToHashSet();
        var porId = lineas.ToDictionary(l => l.Id);
        var autorizadasIds = autorizadasPedidas.ToHashSet();
        var porCorregir = copias.Select(c =>
        {
            var l = porId[c.OrdenLineaId];
            return new LineaPorCorregir(
                l.Id, l.Estado, anteriores.GetValueOrDefault(l.Id, AutorizacionesDelCliente.Rechazada),
                autorizadasIds.Contains(l.Id) ? AutorizacionesDelCliente.Autorizada : AutorizacionesDelCliente.Rechazada, l.Consumida, conSustituta.Contains(l.Id),
                conActividad.Contains(l.Id));
        }).ToList();
        var conTrabajo = CorreccionesDeAutorizacion.ConTrabajo(porCorregir);
        if (conTrabajo.Count > 0)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.LineasConTrabajo(conTrabajo));
        }

        var aRechazada = porCorregir.Where(l => l.Cambia && l.DecisionNueva == AutorizacionesDelCliente.Rechazada).Select(l => l.Id).ToHashSet();
        var aAutorizada = porCorregir.Where(l => l.Cambia && l.DecisionNueva == AutorizacionesDelCliente.Autorizada).Select(l => l.Id).ToHashSet();
        if (!CorreccionesDeAutorizacion.QuedaAlgunaAutorizada(lineas.Select(l => (l.Id, l.Estado)), aRechazada, aAutorizada))
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.SinLineasAutorizadas());
        }

        if (await EvidenciaAsync(actor, ordenId, p, ct) is { } errorDeEvidencia)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(errorDeEvidencia);
        }

        // Total de lo autorizado en la versión tras la corrección: VEN con la copia firme (BR-CAT-002).
        var copiasAutorizadas = copias.Where(c => autorizadasIds.Contains(c.OrdenLineaId)).ToList();
        decimal totalAutorizado = 0.00m;
        if (copiasAutorizadas.Count > 0)
        {
            var firme = await CalcularFirmeAsync(actor, orden.ClienteId, version, copiasAutorizadas, ct);
            if (!firme.EsCorrecto)
            {
                return Resultado.Fallo<AutorizacionRespuesta>(firme.Error!);
            }

            totalAutorizado = firme.Valor.Totales.Total;
        }

        var autorizacionId = p.AutorizacionId!.Value;
        var ahora = Utiles.Truncar(reloj.Ahora);
        var autorizo = p.Autorizo!.Trim();
        var motivo = p.MotivoCorreccion!.Trim();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_autorizacion (id, empresa_id, sucursal_id, orden_id, presupuesto_id, presupuesto_huella, resultado, autorizo_nombre, medio, evidencia_archivo_id, registro_id, "
                + $"autorizada_en, total_autorizado, observaciones, corrige_id, motivo_correccion, {Utiles.ColumnasDeCreacion}) "
                + $"VALUES (@id, @e, @s, @o, @p, @h, @r, @a, @m, @ev, @u, @ahora, @t, @obs, @cor, @mot, {Utiles.ValoresDeCreacion})",
                ct, Utiles.Origen(actor, ahora).Con(
                    ("@id", autorizacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@p", version.Id), ("@h", version.Huella), ("@r", p.Resultado), ("@a", autorizo),
                    ("@m", p.Medio), ("@ev", p.EvidenciaArchivoId), ("@t", totalAutorizado), ("@obs", Utiles.Limpio(p.Observaciones)), ("@cor", corrigeId), ("@mot", motivo)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición corrigió esta autorización.", ex);
        }

        foreach (var c in copias)
        {
            var autoriza = autorizadasIds.Contains(c.OrdenLineaId);
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_autorizacion_linea (id, empresa_id, sucursal_id, autorizacion_id, orden_linea_id, presupuesto_linea_id, decision, cantidad_autorizada, creado_en) "
                + "VALUES (@id, @e, @s, @a, @l, @c, @d, @can, @ahora)", ct,
                ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@a", autorizacionId), ("@l", c.OrdenLineaId), ("@c", c.Id),
                ("@d", autoriza ? AutorizacionesDelCliente.Autorizada : AutorizacionesDelCliente.Rechazada), ("@can", autoriza ? c.Cantidad : 0m), ("@ahora", ahora));
        }

        // Solo las líneas que cambian. Las condiciones del UPDATE repiten la regla: si otra operación las movió, nada se guarda.
        foreach (var c in copias.Where(c => aRechazada.Contains(c.OrdenLineaId) || aAutorizada.Contains(c.OrdenLineaId)))
        {
            var cambiadas = aAutorizada.Contains(c.OrdenLineaId)
                ? await sql.EjecutarAsync(
                    $"UPDATE tal_orden_linea SET estado = 'autorizada', cantidad_autorizada = @can, cantidad_no_requerida = 0, no_requerida_motivo = NULL, presupuesto_linea_id = @c, {Utiles.AsignacionDeCambio} "
                    + "WHERE id = @l AND estado = 'rechazada' AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@can", c.Cantidad), ("@c", c.Id), ("@l", c.OrdenLineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))
                : await sql.EjecutarAsync(
                    $"UPDATE tal_orden_linea SET estado = 'rechazada', cantidad_autorizada = 0, cantidad_no_requerida = 0, no_requerida_motivo = NULL, {Utiles.AsignacionDeCambio} "
                    + "WHERE id = @l AND estado = 'autorizada' AND cantidad_consumida = 0 AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@l", c.OrdenLineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            if (cambiadas != 1)
            {
                return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.LineasConTrabajo([c.OrdenLineaId]));
            }
        }

        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET estado = @estado, {Utiles.AsignacionDeCambio} WHERE id = @p AND estado IN ('autorizado', 'rechazado') AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@estado", copiasAutorizadas.Count > 0 ? AutorizacionesDelCliente.PresupuestoAutorizado : AutorizacionesDelCliente.PresupuestoRechazado), ("@p", version.Id),
                ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        // Una sustituta que vuelve a autorizada aplica la sustitución si nunca se había aplicado (SPEC-TAL-002 §6.1 «Corregir»).
        var aplicadas = await sustitucion.AplicarAlAutorizarAsync(actor, ordenId, aAutorizada, autorizacionId, ahora, ct);
        if (!aplicadas.EsCorrecto)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(aplicadas.Error!);
        }

        var originales = aplicadas.Valor.Select(a => a.Original).ToHashSet();

        // Reservas de las que cambian, en orden de concepto y almacén: las rechazadas liberan la suya; las autorizadas reservan con el objetivo total (pudieron entregarse y devolverse).
        // Después, las originales sustituidas bajan o liberan la suya.
        var reservaError = await MoverReservasAsync(ordenId, porId, copias, aRechazada, aAutorizada, motivo, ct)
            ?? (originales.Count == 0 ? null : await sustitucion.MoverReservasAsync(actor, ordenId, originales, Sustituciones.MotivoSustituida, ct));
        if (reservaError is not null)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(reservaError);
        }

        // Recomendaciones: la que pasa a rechazada deja la suya; la que vuelve a autorizada regresa la suya a «necesario».
        var recomendaciones = await RecomendacionesAsync(actor, ordenId, [.. aRechazada.Select(id => porId[id]).Where(l => l.SustituyeAId is null)], ahora, ct);
        var necesarios = await NecesariosAsync(actor, ordenId, [.. aAutorizada.Select(id => porId[id])], ahora, ct);

        var dominio = await EscrituraDePresupuesto.DominioAsync(sql, orden, ct);
        dominio.Registrar("autorizacion_corregida", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo, JsonSerializer.Serialize(new
        {
            autorizacionId,
            corrigeId,
            presupuestoId = version.Id,
            version = version.VersionNumero,
            resultado = p.Resultado,
            medio = p.Medio,
            aAutorizada,
            aRechazada,
        })));
        var surtido = await espera.RevisarAsync(actor, ordenId, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);

        var guardada = (await CargarAsync(actor, ordenId, autorizacionId, ct))!;
        var finales = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct);
        var tocadas = copias.Select(c => c.OrdenLineaId).Concat(originales).ToHashSet();
        var lineasRespuesta = finales.Where(l => tocadas.Contains(l.Id)).Select(l =>
        {
            var s = surtido.GetValueOrDefault(l.Id);
            return new LineaAutorizadaDto(l.Id, l.Estado, l.Autorizada, l.NoRequerida, s?.Reservada ?? 0m, s?.PorSurtir ?? 0m);
        }).ToList();
        var ordenEstado = EstadosDeOrden.ACamelCase(dominio.Estado!);
        await registro.BitacoraAsync(
            "tal_autorizacion", autorizacionId, "corregir",
            new Dictionary<string, object?> { ["autorizacionId"] = corrigeId, ["decisiones"] = anteriores.ToDictionary(x => x.Key.ToString(), x => (object?)x.Value) },
            new Dictionary<string, object?>
            {
                ["ordenId"] = ordenId,
                ["presupuestoId"] = version.Id,
                ["version"] = version.VersionNumero,
                ["resultado"] = p.Resultado,
                ["medio"] = p.Medio,
                ["autorizo"] = autorizo,
                ["evidenciaArchivoId"] = p.EvidenciaArchivoId,
                ["totalAutorizado"] = totalAutorizado,
                ["motivoCorreccion"] = motivo,
                ["aAutorizada"] = aAutorizada,
                ["aRechazada"] = aRechazada,
                ["registroId"] = actor.UsuarioId,
                ["dispositivoId"] = actor.DispositivoId,
                ["ordenEstado"] = dominio.Estado,
            }, ct);
        var cuerpo = new Dictionary<string, object?>
        {
            ["ordenId"] = ordenId,
            ["folio"] = orden.Folio,
            ["ordenEstado"] = ordenEstado,
            ["esComplementario"] = version.EsComplementario,
            ["autorizacion"] = new
            {
                id = autorizacionId,
                presupuestoId = version.Id,
                resultado = p.Resultado,
                medio = p.Medio,
                autorizoNombre = autorizo,
                evidenciaArchivoId = p.EvidenciaArchivoId,
                totalAutorizado,
                corrigeId = (Guid?)corrigeId,
                registroId = actor.UsuarioId,
                creadoEn = guardada.AutorizadaEn,
            },
            ["lineas"] = copias.Select(c => new
            {
                lineaId = c.OrdenLineaId,
                decision = autorizadasIds.Contains(c.OrdenLineaId) ? AutorizacionesDelCliente.Autorizada : AutorizacionesDelCliente.Rechazada,
                cantidadAutorizada = autorizadasIds.Contains(c.OrdenLineaId) ? c.Cantidad : 0m,
            }).ToList(),
            ["lineasSustituidas"] = aplicadas.Valor.Select(a => new { lineaOriginalId = a.Original, lineaNuevaId = a.Nueva, cantidad = a.Cantidad }).ToList(),
            ["version"] = orden.Version + 1,
        };
        await registro.EventoAsync(actor, copiasAutorizadas.Count > 0 ? EventosDeTaller.OrdenAutorizada : EventosDeTaller.OrdenRechazada, cuerpo, ct);
        foreach (var h in necesarios)
        {
            await registro.EventoAsync(actor, EventosDeTaller.HallazgoGuardado, h, ct);
        }

        foreach (var h in recomendaciones)
        {
            await registro.EventoAsync(actor, EventosDeTaller.HallazgoGuardado, h, ct);
            await registro.EventoAsync(actor, EventosDeTaller.RecomendacionRegistrada, new
            {
                hallazgoId = h.Id,
                ordenId,
                folio = orden.Folio,
                clienteId = orden.ClienteId,
                unidadId = orden.UnidadId,
                descripcion = h.Descripcion,
                gravedad = h.Gravedad,
                origen = h.Origen,
            }, ct);
        }

        return Resultado.Correcto(new AutorizacionRespuesta(Visible(guardada, importes), ordenEstado, importes ? totalAutorizado : null, lineasRespuesta, [], orden.Version + 1));
    }

    /// <summary>
    /// Las reservas de las líneas que cambian al corregir, en orden de concepto, almacén y número: la que pasa a rechazada libera la suya (y solo la suya); la que pasa a autorizada reserva
    /// con el objetivo total, lo consumido de su reserva más lo pendiente (MC §B), porque INV no descuenta las devoluciones.
    /// </summary>
    private async Task<ErrorRegla?> MoverReservasAsync(
        Guid ordenId, Dictionary<Guid, FilaLinea> porId, IReadOnlyList<FilaCopia> copias, HashSet<Guid> aRechazada, HashSet<Guid> aAutorizada, string motivo, CancellationToken ct)
    {
        var cantidades = copias.ToDictionary(c => c.OrdenLineaId, c => c.Cantidad);
        var cambian = aRechazada.Concat(aAutorizada)
            .Select(id => aAutorizada.Contains(id)
                ? porId[id] with { Estado = AutorizacionesDelCliente.Autorizada, Autorizada = cantidades[id], NoRequerida = 0m }
                : porId[id])
            .Where(EsperaDeRefacciones.SeSurte).OrderBy(l => l.ConceptoId).ThenBy(l => l.AlmacenId).ThenBy(l => l.Numero).ToList();
        if (cambian.Count == 0 || await reservas.ObtenerAsync(ct) is not { } inv)
        {
            return null;
        }

        var surtido = await espera.SurtidoAsync(ordenId, [.. cambian.Where(l => aAutorizada.Contains(l.Id))], ct);
        foreach (var l in cambian)
        {
            if (aRechazada.Contains(l.Id))
            {
                var liberada = await inv.LiberarReservaAsync(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id, motivo, ct);
                if (!liberada.EsCorrecto)
                {
                    return liberada.Error;
                }

                continue;
            }

            var s = surtido[l.Id];
            var r = await inv.ReservarAsync(
                new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id), l.ConceptoId, l.AlmacenId!.Value, SurtidoDeOrden.ObjetivoDeReserva(s.ConsumidoDeLaReserva, s.Pendiente),
                vigenteHasta: null, admiteParcial: true, ct);
            if (!r.EsCorrecto)
            {
                return r.Error;
            }
        }

        return null;
    }

    /// <summary>
    /// Al volver a autorizar una línea, su recomendación vuelve a «necesario» (§6.1 punto 4, «Corregir»), salvo que otra línea todavía rechazada de la orden la siga citando (una sola lista).
    /// </summary>
    private async Task<List<HallazgoDto>> NecesariosAsync(Actor actor, Guid ordenId, IReadOnlyList<FilaLinea> autorizadas, DateTimeOffset ahora, CancellationToken ct)
    {
        var ids = new List<Guid>();
        foreach (var hallazgoId in autorizadas.Where(l => l.HallazgoId is not null).Select(l => l.HallazgoId!.Value).Distinct())
        {
            var cambiados = await sql.EjecutarAsync(
                $"UPDATE tal_hallazgo SET clase = 'necesario', {Utiles.AsignacionDeCambio} WHERE id = @h AND orden_id = @o AND estado = 'abierto' AND clase = 'recomendacion' "
                + "AND NOT EXISTS (SELECT 1 FROM tal_orden_linea l WHERE l.hallazgo_id = @h AND l.orden_id = @o AND l.estado = 'rechazada') AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@h", hallazgoId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            if (cambiados > 0)
            {
                ids.Add(hallazgoId);
            }
        }

        if (ids.Count == 0)
        {
            return [];
        }

        var todos = await sql.ListarAsync(
            $"SELECT {RegistrarHallazgos.Columnas} FROM tal_hallazgo WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero", RegistrarHallazgos.Leer, ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        return [.. todos.Where(h => ids.Contains(h.Id))];
    }

    // ---------- Consultar ----------

    /// <summary>Las autorizaciones de la orden, de la más reciente a la más antigua; nulo si la orden no existe para quien pregunta. Sin <c>tal.importe.consultar</c>, sin total.</summary>
    public async Task<IReadOnlyList<AutorizacionClienteDto>?> ListarAsync(Guid ordenId, CancellationToken ct)
    {
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return null;
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var todas = await LeerAsync(actor, ordenId, null, ct);
        return [.. todas.Select(a => Visible(a, importes))];
    }

    private async Task<AutorizacionClienteDto?> CargarAsync(Actor actor, Guid ordenId, Guid autorizacionId, CancellationToken ct) =>
        (await LeerAsync(actor, ordenId, autorizacionId, ct)) is [var a, ..] ? a : null;

    private async Task<IReadOnlyList<AutorizacionClienteDto>> LeerAsync(Actor actor, Guid ordenId, Guid? autorizacionId, CancellationToken ct)
    {
        var filtro = autorizacionId is null ? string.Empty : " AND a.id = @a";
        var lineas = (await sql.ListarAsync(
            "SELECT l.autorizacion_id, l.orden_linea_id, l.presupuesto_linea_id, l.decision, l.cantidad_autorizada FROM tal_autorizacion_linea l "
            + "INNER JOIN tal_autorizacion a ON a.id = l.autorizacion_id INNER JOIN tal_orden_linea o ON o.id = l.orden_linea_id "
            + $"WHERE a.orden_id = @o AND l.empresa_id = @e AND l.sucursal_id = @s{filtro} ORDER BY o.numero",
            r => (Autorizacion: r.GetGuid(0), Dto: new AutorizacionLineaDto(r.GetGuid(1), r.GetGuid(2), r.GetString(3), r.GetDecimal(4))), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@a", autorizacionId))).ToLookup(x => x.Autorizacion, x => x.Dto);
        return await sql.ListarAsync(
            $"SELECT {ColumnasDeAutorizacion} FROM tal_autorizacion a INNER JOIN tal_presupuesto p ON p.id = a.presupuesto_id "
            + $"WHERE a.orden_id = @o AND a.empresa_id = @e AND a.sucursal_id = @s{filtro} ORDER BY a.autorizada_en DESC, a.id DESC",
            r => new AutorizacionClienteDto(
                r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), Utiles.GuidONulo(r, 7), Utiles.TextoONulo(r, 8), Utiles.DecimalONulo(r, 9),
                Utiles.GuidONulo(r, 10), Utiles.TextoONulo(r, 11), r.GetGuid(12), ComandosSql.Fecha(r, 13), [.. lineas[r.GetGuid(0)]]),
            ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@a", autorizacionId));
    }

    private static AutorizacionClienteDto Visible(AutorizacionClienteDto a, bool importes) => importes ? a : a with { TotalAutorizado = null };

    // ---------- Calcular lo elegido ----------

    /// <summary>
    /// El total de las líneas elegidas de una versión enviada, con la copia firme (§6.1 punto 7): sin efecto ni idempotencia. Una línea que no es de la versión: 422. Sin líneas, total cero.
    /// </summary>
    public async Task<Resultado<CalculoDeVersionDto>> CalcularAsync(Guid ordenId, int versionNumero, CalcularVersionPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        var actor = Actor.De(contexto.SesionRequerida);
        var orden = await consulta.CargarAsync(ordenId, bloquear: false, ct);
        if (orden is null)
        {
            return Resultado.Fallo<CalculoDeVersionDto>(ErroresTaller.NoExiste("La orden"));
        }

        var version = await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, versionNumero, bloquear: false, ct);
        if (version is null)
        {
            return Resultado.Fallo<CalculoDeVersionDto>(ErroresTaller.NoExiste("La versión del presupuesto"));
        }

        if (version.Estado == Presupuestos.Borrador || version.Huella is null)
        {
            return Resultado.Fallo<CalculoDeVersionDto>(ErroresTaller.VersionNoEnviable(version.Estado));
        }

        var elegidas = (p.Lineas ?? []).Distinct().ToList();
        var copias = await CopiasAsync(actor, version.Id, ct);
        var deLaVersion = copias.Select(c => c.OrdenLineaId).ToHashSet();
        var ajenas = elegidas.Where(id => !deLaVersion.Contains(id)).ToList();
        if (ajenas.Count > 0)
        {
            return Resultado.Fallo<CalculoDeVersionDto>(ErroresTaller.DatoInvalido("lineas", $"No son líneas de esta versión: {string.Join(", ", ajenas)}."));
        }

        var r = await CalcularFirmeAsync(actor, orden.ClienteId, version, [.. copias.Where(c => elegidas.Contains(c.OrdenLineaId))], ct);
        if (!r.EsCorrecto)
        {
            return Resultado.Fallo<CalculoDeVersionDto>(r.Error!);
        }

        var t = r.Valor.Totales;
        return Resultado.Correcto(new CalculoDeVersionDto(
            version.VersionNumero, [.. copias.Where(c => elegidas.Contains(c.OrdenLineaId)).Select(c => c.OrdenLineaId)], version.Moneda, version.ConImpuesto, t.Subtotal, t.DescuentoTotal, t.Impuestos, t.Total));
    }

    // ---------- Comunes ----------

    private async Task<string?> TextoAsync(string codigo, CancellationToken ct) => (await parametros.ObtenerAsync(codigo, ct)) is { EsCorrecto: true } r ? r.Valor.Valor : null;

    private Task<IReadOnlyList<FilaCopia>> CopiasAsync(Actor actor, Guid presupuestoId, CancellationToken ct) => sql.ListarAsync(
        $"SELECT {PresupuestoSql.ColumnasDeCopia} FROM tal_presupuesto_linea WHERE presupuesto_id = @p AND empresa_id = @e AND sucursal_id = @s ORDER BY numero", PresupuestoSql.LeerCopia, ct,
        ("@p", presupuestoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>VEN calcula las copias en su forma firme: lista, convenido, descuento e impuestos de la versión, aunque el catálogo haya cambiado (BR-CAT-002).</summary>
    private async Task<Resultado<CalculoDePrecios>> CalcularFirmeAsync(Actor actor, Guid clienteId, FilaPresupuesto version, IReadOnlyList<FilaCopia> copias, CancellationToken ct)
    {
        var impuestos = (await sql.ListarAsync(
            "SELECT i.presupuesto_linea_id, i.clave, i.nombre, i.tasa FROM tal_presupuesto_linea_impuesto i INNER JOIN tal_presupuesto_linea c ON c.id = i.presupuesto_linea_id "
            + "WHERE c.presupuesto_id = @p AND i.empresa_id = @e AND i.sucursal_id = @s ORDER BY i.clave",
            l => (Copia: l.GetGuid(0), Impuesto: new ImpuestoFirme(l.GetString(1), l.GetString(2), l.GetDecimal(3))), ct,
            ("@p", version.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToLookup(x => x.Copia, x => x.Impuesto);
        var lineas = copias.Select(c => new LineaPorCalcularDeOrigen(
            c.OrdenLineaId, c.ConceptoId, c.Cantidad, c.AlmacenId, null, null,
            new CopiaFirme(c.ListaPrecioId ?? Guid.Empty, c.PrecioLista, c.PrecioConvenido, c.DescuentoTipo, c.DescuentoPorcentaje, version.ConImpuesto, [.. impuestos[c.Id]]))).ToList();
        return await calculo.CalcularAsync(new CalcularPorOrigenPeticion(clienteId, lineas, false), ct);
    }
}
