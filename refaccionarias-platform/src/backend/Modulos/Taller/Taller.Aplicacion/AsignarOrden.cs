using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Asignar, consultar y retirar técnicos de una orden (SPEC-TAL-003 §6.1 puntos 1, 2, 4 y 9; BR-TAL-016 es de V1: aquí solo advertencias). La orden se toma con <c>FOR UPDATE</c> primero (modelo común E),
/// así que dos asignaciones del mismo papel se serializan y la segunda ve a la primera. El técnico y la bahía se leen con <c>FOR SHARE</c>: quien los desactiva espera a que esta asignación termine.
/// La fila 2 de la tabla B (<c>recibida</c> a <c>en_diagnostico</c>) la ejecuta <see cref="Orden.CambiarEstado"/>.
/// </summary>
public sealed class AsignarOrden(IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, IUsuarios usuarios, RegistroDeTaller registro, IReloj reloj)
{
    public const int MotivoMaximo = 300;
    public static readonly IReadOnlyList<string> Papeles = ["diagnostico", "responsable", "apoyo"];

    private const string ColumnasDeAsignacion = "a.id, a.orden_id, o.folio, a.papel, a.tecnico_id, t.usuario_id, a.bahia_id, a.desde, a.hasta, a.motivo_cambio, a.version";

    private const string DeAsignacion = "FROM tal_asignacion a INNER JOIN tal_orden o ON o.id = a.orden_id INNER JOIN tal_tecnico t ON t.id = a.tecnico_id";

    private sealed record FilaAsignacion(Guid Id, Guid OrdenId, string Folio, string Papel, Guid TecnicoId, Guid UsuarioId, Guid? BahiaId, DateTimeOffset Desde, DateTimeOffset? Hasta, string? Motivo, int Version);

    private static FilaAsignacion Leer(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetGuid(4), l.GetGuid(5), Utiles.GuidONulo(l, 6), ComandosSql.Fecha(l, 7), ComandosSql.FechaONula(l, 8), Utiles.TextoONulo(l, 9), l.GetInt32(10));

    private async Task<IReadOnlyList<AsignacionDto>> ADtosAsync(IReadOnlyList<FilaAsignacion> filas, CancellationToken ct)
    {
        var nombres = await usuarios.ObtenerAsync(filas.Select(f => f.UsuarioId).Distinct(), ct);
        return [.. filas.Select(f => new AsignacionDto(f.Id, f.OrdenId, f.Folio, f.Papel, new ReferenciaDeTercero(f.TecnicoId, nombres.TryGetValue(f.UsuarioId, out var u) ? u.Nombre : string.Empty), f.BahiaId, f.Desde, f.Hasta, f.Motivo, f.Version))];
    }

    private async Task<FilaAsignacion?> CargarAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.PrimeroAsync(
            $"SELECT {ColumnasDeAsignacion} {DeAsignacion} WHERE a.id = @i AND a.empresa_id = @e AND a.sucursal_id = @s{(bloquear ? " FOR UPDATE" : string.Empty)}", Leer, ct,
            ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    private static object Cuerpo(AsignacionDto a) =>
        new { id = a.Id, ordenId = a.OrdenId, folio = a.Folio, papel = a.Papel, tecnicoId = a.Tecnico.Id, bahiaId = a.BahiaId, desde = a.Desde, hasta = a.Hasta, motivoCambio = a.MotivoCambio, version = a.Version };

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    public async Task<PaginaDeDatos<AsignacionDto>?> ListarAsync(Guid ordenId, ParametrosDePagina pagina, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return null;
        }

        (string, object?)[] k = [("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM tal_asignacion WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct, k);
        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeAsignacion} {DeAsignacion} WHERE a.orden_id = @o AND a.empresa_id = @e AND a.sucursal_id = @s ORDER BY a.desde, a.id LIMIT @tomar OFFSET @saltar", Leer, ct,
            [.. k, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<AsignacionDto>(await ADtosAsync(filas, ct), pagina.Pagina, pagina.Tamano, total);
    }

    private async Task<Orden> DominioAsync(FilaDeOrden o, CancellationToken ct)
    {
        var ultimo = await UltimoNumeroDeEventoAsync(o.Id, ct);
        return Orden.Rehidratar(o.Estado, o.EstadoDesde.UtcDateTime, ultimo);
    }

    /// <summary>El último número de la bitácora de la orden, solo dentro de la empresa y la sucursal de la sesión (BR-CORE-001 y 002); 0 si la orden no es de ahí.</summary>
    public async Task<int> UltimoNumeroDeEventoAsync(Guid ordenId, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        return (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(numero), 0) FROM tal_orden_evento WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    private static List<DetalleError> ValidarForma(AsignarPeticion p, string? motivo)
    {
        var errores = new List<DetalleError>();
        if (p.AsignacionId is null || p.AsignacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("asignacionId", "Es obligatorio (identificador de la terminal)."));
        }

        if (p.Papel is null || !Papeles.Contains(p.Papel))
        {
            errores.Add(new DetalleError("papel", "Debe ser diagnostico, responsable o apoyo."));
        }

        if (p.TecnicoId is null || p.TecnicoId == Guid.Empty)
        {
            errores.Add(new DetalleError("tecnicoId", "Es obligatorio."));
        }

        if (motivo is { Length: > MotivoMaximo })
        {
            errores.Add(new DetalleError("motivoCambio", $"Admite hasta {MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        return errores;
    }

    public async Task<Resultado<AsignarRespuesta>> AsignarAsync(Guid ordenId, AsignarPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.MotivoCambio);
        var errores = ValidarForma(p, motivo);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var asignacionId = p.AsignacionId!.Value;
        var papel = p.Papel!;

        // 1. La orden, bloqueada, con el alcance del mecánico: una ajena (o sin asignación para quien no ve todas) no existe.
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        // 2. El mismo identificador de terminal con otra clave de idempotencia: no repite el efecto y devuelve lo guardado.
        if (await CargarAsync(asignacionId, bloquear: false, ct) is { } repetida)
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.AsignacionRepetida((await ADtosAsync([repetida], ct))[0]));
        }

        // 3. Estado y versión.
        if (!EstadosDeOrden.AdmiteAsignacion(orden.Estado))
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        // 3b. La actividad a la que se liga (sobre todo un apoyo), si viene: de esta orden (IT-530, OC-15; cierra T-c).
        if (p.ActividadId is { } actividadId && await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_actividad WHERE id = @a AND orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@a", actividadId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) == 0)
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.DatoInvalido("actividadId", "No es una actividad de esta orden."));
        }

        // 4. Técnico y bahía de esta sucursal, activos; se leen con FOR SHARE para que nadie los desactive a media asignación.
        var tecnicoId = p.TecnicoId!.Value;
        var tecnico = await sql.ListarAsync(
            "SELECT activo FROM tal_tecnico WHERE id = @t AND empresa_id = @e AND sucursal_id = @s FOR SHARE", l => l.GetBoolean(0), ct, ("@t", tecnicoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (tecnico.Count == 0)
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.NoExiste("El técnico"));
        }

        if (!tecnico[0])
        {
            return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.TecnicoNoActivo());
        }

        IReadOnlyList<Guid>? tiposDeBahia = null;
        if (p.BahiaId is { } bahiaId)
        {
            var bahia = await sql.ListarAsync(
                "SELECT activa, tipos_unidad FROM tal_bahia WHERE id = @b AND empresa_id = @e AND sucursal_id = @s FOR SHARE", l => (Activa: l.GetBoolean(0), Tipos: Utiles.TextoONulo(l, 1)), ct,
                ("@b", bahiaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            if (bahia.Count == 0)
            {
                return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.NoExiste("La bahía"));
            }

            if (!bahia[0].Activa)
            {
                return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.BahiaNoActiva());
            }

            tiposDeBahia = bahia[0].Tipos is { } json ? JsonSerializer.Deserialize<List<Guid>>(json) : null;
        }

        // 5. Fila 2: el diagnóstico de una orden recibida exige la aceptación del cliente o el motivo de su falta (DEC-209, D4).
        var cambiaEstado = papel == "diagnostico" && orden.Estado == EstadosDeOrden.Recibida;
        if (cambiaEstado)
        {
            var recepcion = await consulta.CargarRecepcionAsync(ordenId, ct);
            if (recepcion is null || (recepcion.AceptacionArchivoId is null && recepcion.SinAceptacionMotivo is null))
            {
                return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.SinAceptacion());
            }
        }

        // 6. Reasignar el mismo papel: pide el motivo y cierra la vigente. La llave única de vigencia lo respalda en la base.
        var ahora = Utiles.Truncar(reloj.Ahora);
        var origen = Utiles.Origen(actor, ahora);
        FilaAsignacion? cerrada = null;
        var movidas = new List<Guid>();
        if (papel != "apoyo")
        {
            var vigente = await sql.PrimeroAsync(
                $"SELECT {ColumnasDeAsignacion} {DeAsignacion} WHERE a.orden_id = @o AND a.papel = @p AND a.hasta IS NULL AND a.empresa_id = @e AND a.sucursal_id = @s FOR UPDATE OF a", Leer, ct,
                ("@o", ordenId), ("@p", papel), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            if (vigente is not null)
            {
                if (motivo is null)
                {
                    return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.MotivoDeCambioRequerido());
                }

                // Otro técnico: sus actividades en curso o pausadas lo impiden; las pendientes pasan al nuevo (SPEC-TAL-003 §6.1 punto 4; IT-530, OC-15).
                if (vigente.TecnicoId != tecnicoId)
                {
                    var suyas = await sql.ListarAsync(
                        "SELECT id, estado FROM tal_actividad WHERE orden_id = @o AND tecnico_id = @t AND estado IN ('pendiente', 'en_curso', 'pausada') AND empresa_id = @e AND sucursal_id = @s ORDER BY id FOR UPDATE",
                        l => (Id: l.GetGuid(0), Estado: l.GetString(1)), ct, ("@o", ordenId), ("@t", vigente.TecnicoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
                    if (suyas.Where(a => a.Estado != Actividades.Pendiente).Select(a => a.Id).ToList() is { Count: > 0 } abiertas)
                    {
                        return Resultado.Fallo<AsignarRespuesta>(ErroresTaller.ConActividadAbierta(abiertas));
                    }

                    foreach (var (id, _) in suyas)
                    {
                        _ = await sql.EjecutarAsync(
                            $"UPDATE tal_actividad SET tecnico_id = @t, {Utiles.AsignacionDeCambio} WHERE id = @a AND estado = 'pendiente' AND empresa_id = @e AND sucursal_id = @s", ct,
                            origen.Con(("@t", tecnicoId), ("@a", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
                        movidas.Add(id);
                    }
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE tal_asignacion SET hasta = @ahora, motivo_cambio = @m, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
                    origen.Con(("@m", motivo), ("@i", vigente.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
                cerrada = vigente;
            }
        }

        // 7. Advertencias que no detienen: bahía ocupada por otra orden o de otro tipo de unidad.
        var advertencias = new List<AdvertenciaDto>();
        if (p.BahiaId is { } bahiaElegida)
        {
            var ocupada = await sql.ContarAsync(
                "SELECT COUNT(*) FROM tal_asignacion a INNER JOIN tal_orden o ON o.id = a.orden_id WHERE a.bahia_id = @b AND a.hasta IS NULL AND a.orden_id <> @o AND a.empresa_id = @e AND a.sucursal_id = @s "
                + "AND o.estado NOT IN ('entregada', 'cancelada')", ct, ("@b", bahiaElegida), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            if (ocupada > 0)
            {
                advertencias.Add(new AdvertenciaDto(ErroresTaller.BahiaOcupada, "La bahía ya tiene otra orden con asignación vigente."));
            }

            if (tiposDeBahia is not null && !tiposDeBahia.Contains(orden.UnidadTipoId))
            {
                advertencias.Add(new AdvertenciaDto("tal.bahia.tipo_unidad", "La bahía no admite el tipo de unidad de la orden."));
            }
        }

        try
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_asignacion (id, empresa_id, sucursal_id, orden_id, actividad_id, papel, tecnico_id, bahia_id, desde, motivo_cambio, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @act, @p, @t, @b, @ahora, @m, {Utiles.ValoresDeCreacion})", ct,
                origen.Con(("@id", asignacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@act", p.ActividadId), ("@p", papel), ("@t", tecnicoId), ("@b", p.BahiaId), ("@m", motivo)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Mismo identificador de terminal ganado por otra petición: se repite entera y la segunda vuelta responde 409 con lo guardado.
            throw new OperacionGanadaPorOtraException("Otra petición registró esta asignación.", ex);
        }

        // 8. La orden: solo se escribe si cambia (estado o promesa); entonces sube su versión.
        var cambiaPromesa = p.Presentes?.Contains("fechaPrometida") == true && p.FechaPrometida is { } f && Utiles.Truncar(f) != (orden.FechaPrometida is { } a ? Utiles.Truncar(a) : null);
        var dominio = await DominioAsync(orden, ct);
        var contextoDeCambio = new ContextoDeCambio(
            actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo,
            JsonSerializer.Serialize(new { asignacionId, papel, tecnicoId, bahiaId = p.BahiaId, motivoCambio = motivo, fechaPrometidaAnterior = cambiaPromesa ? orden.FechaPrometida : null }));
        dominio.Registrar("asignada", contextoDeCambio);
        if (cambiaEstado)
        {
            var cambio = dominio.CambiarEstado(EstadosDeOrden.EnDiagnostico, "asignar_diagnostico", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(new { asignacionId })));
            if (!cambio.EsCorrecto)
            {
                return Resultado.Fallo<AsignarRespuesta>(cambio.Error!);
            }
        }

        // Toda escritura sobre la orden o sus partes sube su versión (SPEC-TAL-001, modelo común E; DEC-240): asignar siempre la sube.
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET estado = @estado, estado_desde = @desde, fecha_prometida = @prom, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            origen.Con(
                ("@estado", dominio.Estado), ("@desde", cambiaEstado ? ahora : Utiles.Truncar(orden.EstadoDesde)), ("@prom", cambiaPromesa ? Utiles.Truncar(p.FechaPrometida!.Value) : orden.FechaPrometida is { } actual ? Utiles.Truncar(actual) : null),
                ("@i", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        await registro.RenglonesAsync(actor, ordenId, dominio, ct);
        var guardada = (await ADtosAsync([(await CargarAsync(asignacionId, bloquear: false, ct))!], ct))[0];
        var despues = (await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!;
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "asignada", new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.ACamelCase(orden.Estado), ["version"] = orden.Version },
            new Dictionary<string, object?> { ["estado"] = despues.Estado, ["version"] = despues.Version, ["asignacionId"] = asignacionId, ["papel"] = papel, ["tecnicoId"] = tecnicoId }, ct);
        if (cerrada is not null)
        {
            var anterior = (await ADtosAsync([(await CargarAsync(cerrada.Id, bloquear: false, ct))!], ct))[0];
            await registro.EventoAsync(actor, EventosDeTaller.AsignacionCerrada, Cuerpo(anterior), ct);
        }

        await registro.EventoAsync(actor, EventosDeTaller.AsignacionRegistrada, Cuerpo(guardada), ct);
        foreach (var id in movidas)
        {
            var version = (int)await sql.ContarAsync("SELECT version FROM tal_actividad WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@a", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            await registro.EventoAsync(
                actor, EventosDeTaller.ActividadActualizada, new { actividad = new { id, ordenId, tecnicoId, estado = Actividades.Pendiente, version }, tramo = (object?)null, folio = orden.Folio }, ct);
        }

        await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento(despues), ct);

        return Resultado.Correcto(new AsignarRespuesta(guardada, despues.Estado, advertencias, despues.Version));
    }

    public async Task<Resultado<AsignacionDto>> RetirarAsync(Guid ordenId, Guid asignacionId, RetirarPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        if (motivo is null || motivo.Length > MotivoMaximo)
        {
            return Resultado.Fallo<AsignacionDto>(ErroresTaller.DatoInvalido("motivo", $"Es obligatorio y admite hasta {MotivoMaximo} caracteres."));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        var asignacion = orden is null ? null : await CargarAsync(asignacionId, bloquear: false, ct);
        if (orden is null || asignacion is null || asignacion.OrdenId != ordenId)
        {
            return Resultado.Fallo<AsignacionDto>(ErroresTaller.NoExiste(orden is null ? "La orden" : "La asignación"));
        }

        if (!EstadosDeOrden.AdmiteAsignacion(orden.Estado))
        {
            return Resultado.Fallo<AsignacionDto>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (asignacion.Papel != "apoyo")
        {
            return Resultado.Fallo<AsignacionDto>(ErroresTaller.NoSeRetira(asignacion.Papel));
        }

        if (asignacion.Hasta is not null)
        {
            return Resultado.Fallo<AsignacionDto>(new ErrorRegla(ErroresTaller.AsignacionNoRetirable, "La asignación ya está cerrada."));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var cerradas = await sql.EjecutarAsync(
            $"UPDATE tal_asignacion SET hasta = @ahora, motivo_cambio = @m, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND hasta IS NULL", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@i", asignacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        // Otra transacción que no bloquea la orden pudo cerrarla entre la lectura y este UPDATE: sin fila cambiada no hay retiro que registrar.
        if (cerradas == 0)
        {
            return Resultado.Fallo<AsignacionDto>(new ErrorRegla(ErroresTaller.AsignacionNoRetirable, "La asignación ya está cerrada."));
        }

        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct, Utiles.Origen(actor, ahora).Con(("@i", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var dominio = await DominioAsync(orden, ct);
        dominio.Registrar("asignacion_retirada", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo, JsonSerializer.Serialize(new { asignacionId, papel = asignacion.Papel, tecnicoId = asignacion.TecnicoId })));
        await registro.RenglonesAsync(actor, ordenId, dominio, ct);
        var guardada = (await ADtosAsync([(await CargarAsync(asignacionId, bloquear: false, ct))!], ct))[0];
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "asignacion_retirada", new Dictionary<string, object?> { ["asignacionId"] = asignacionId, ["vigente"] = true },
            new Dictionary<string, object?> { ["asignacionId"] = asignacionId, ["vigente"] = false }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.AsignacionCerrada, Cuerpo(guardada), ct);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!), ct);
        return Resultado.Correcto(guardada);
    }
}
