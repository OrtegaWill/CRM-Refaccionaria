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
/// La corrección (<c>corrigeId</c>) es de OC-13 y la sustitución al autorizar, de OC-14.
/// </summary>
public sealed class AutorizarPresupuesto(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, ConsultarPresupuestos presupuestos, RegistroDeTaller registro, IReloj reloj,
    ICalculoPorOrigen calculo, IParametros parametros, IPermisos permisos, IConceptos conceptos, IArchivosVinculados archivos, IIntegracionOpcional<IReservas> reservas,
    EsperaDeRefacciones espera, IGeneradorIdentificador identificadores)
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

        if (p.CorrigeId is not null || p.MotivoCorreccion is not null)
        {
            errores.Add(new DetalleError("corrigeId", "La corrección de una autorización todavía no está disponible: solo se registra la primera decisión de cada versión."));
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

        // Evidencia según el medio (N5) y el archivo: vinculado a la autorización de esta orden y sin respaldar otra.
        var medios = AutorizacionesDelCliente.Medios(await TextoAsync(ParametroMedios, ct));
        var exigirFirma = (await parametros.ObtenerAsync(ParametroExigirFirma, ct)) is not { EsCorrecto: true } firma || firma.Valor.EsVerdadero;
        var evidencia = AutorizacionesDelCliente.Evidencia(p.Autorizo, p.Medio, medios, exigirFirma, p.EvidenciaArchivoId, p.Observaciones);
        if (evidencia.Count > 0)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.Autorizacion(evidencia));
        }

        if (p.EvidenciaArchivoId is { } archivoId
            && ((await archivos.ObtenerAsync(ArchivosDeAutorizacion.NombreDeEntidad, ordenId, [archivoId], ct)).Count != 1
                || await sql.ContarAsync("SELECT COUNT(*) FROM tal_autorizacion WHERE evidencia_archivo_id = @a AND empresa_id = @e", ct, ("@a", archivoId), ("@e", actor.EmpresaId)) > 0))
        {
            return Resultado.Fallo<AutorizacionRespuesta>(ErroresTaller.EvidenciaInvalida());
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

        // 4. Reserva con INV habilitado, en orden de concepto y almacén; el objetivo es el total (modelo común B). No hay salida (BR-TAL-007).
        var reservaError = await ReservarAsync(ordenId, copiasAutorizadas.Select(c => porId[c.OrdenLineaId] with { Estado = AutorizacionesDelCliente.Autorizada, Autorizada = c.Cantidad, NoRequerida = 0m }), ct);
        if (reservaError is not null)
        {
            return Resultado.Fallo<AutorizacionRespuesta>(reservaError);
        }

        // 5. Cada línea rechazada deja su recomendación: su hallazgo pasa a «recomendación» o nace uno con origen «rechazo». Una sola lista por unidad.
        var rechazadas = copias.Where(c => !autorizadasIds.Contains(c.OrdenLineaId)).Select(c => porId[c.OrdenLineaId]).ToList();
        var recomendaciones = await RecomendacionesAsync(actor, ordenId, rechazadas, ahora, ct);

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
        var tocadas = copias.Select(c => c.OrdenLineaId).Concat(cargoId is { } cid ? [cid] : []).ToHashSet();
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
            ["lineasSustituidas"] = Array.Empty<object>(),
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
