using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Hallazgos de inspección y diagnóstico (SPEC-TAL-002 §6.1 puntos 2 y 4; IT-498, OC-09). Alta, cambio, descarte y «atender» una recomendación anterior desde otra orden de la misma unidad.
/// La orden se toma con <c>FOR UPDATE</c> primero y su versión sube en cada escritura (modelo común E); el mecánico sin asignación vigente recibe 404 (<see cref="AlcanceDelTecnico"/>).
/// Cada escritura deja renglón en la bitácora de la orden, bitácora de CORE y el evento <c>tal.hallazgo.guardado</c> con la fila completa. Nunca lleva importes.
/// </summary>
public sealed class RegistrarHallazgos(IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj)
{
    internal const string Columnas =
        "id, orden_id, numero, descripcion, gravedad, clase, origen, estado, motivo_descarte, registro_id, atendido_orden_id, creado_en, version";

    internal static HallazgoDto Leer(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetInt32(2), l.GetString(3), Utiles.TextoONulo(l, 4), l.GetString(5), l.GetString(6), l.GetString(7), Utiles.TextoONulo(l, 8), l.GetGuid(9),
            Utiles.GuidONulo(l, 10), ComandosSql.Fecha(l, 11), l.GetInt32(12));

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    private async Task<HallazgoDto?> CargarAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.PrimeroAsync(
            $"SELECT {Columnas} FROM tal_hallazgo WHERE id = @i AND empresa_id = @e AND sucursal_id = @s{(bloquear ? " FOR UPDATE" : string.Empty)}", Leer, ct,
            ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    public async Task<IReadOnlyList<HallazgoDto>?> ListarAsync(Guid ordenId, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return null;
        }

        return await sql.ListarAsync(
            $"SELECT {Columnas} FROM tal_hallazgo WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero", Leer, ct, ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    public async Task<Resultado<HallazgoRespuesta>> CrearAsync(Guid ordenId, HallazgoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = Hallazgos.Validar(p.Descripcion, p.Gravedad, p.Clase);
        if (p.HallazgoId is null || p.HallazgoId == Guid.Empty)
        {
            errores.Insert(0, new DetalleError("hallazgoId", "Es obligatorio (identificador de la terminal)."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var hallazgoId = p.HallazgoId!.Value;
        if (await CargarAsync(hallazgoId, bloquear: false, ct) is { } repetido)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.HallazgoRepetido(repetido));
        }

        if (!Hallazgos.AdmiteEstadoDeOrden(orden.Estado))
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (p.Version is { } v && v != orden.Version)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var numero = (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(numero), 0) + 1 FROM tal_hallazgo WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, @d, @g, @c, 'diagnostico', 'abierto', @u, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", hallazgoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@d", p.Descripcion!.Trim()), ("@g", p.Gravedad), ("@c", p.Clase)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición registró este hallazgo.", ex);
        }

        return await CerrarAsync(actor, orden, hallazgoId, "hallazgo_registrado", null, ahora, ct);
    }

    public async Task<Resultado<HallazgoRespuesta>> EditarAsync(Guid ordenId, Guid hallazgoId, HallazgoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = Hallazgos.Validar(p.Descripcion, p.Gravedad, p.Clase);
        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var (orden, hallazgo, error) = await CargarParaCambiarAsync(ordenId, hallazgoId, p.Version, ct);
        if (error is not null)
        {
            return Resultado.Fallo<HallazgoRespuesta>(error);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_hallazgo SET descripcion = @d, gravedad = @g, clase = @c, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@d", p.Descripcion!.Trim()), ("@g", p.Gravedad), ("@c", p.Clase), ("@i", hallazgoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        return await CerrarAsync(actor, orden!, hallazgoId, "hallazgo_editado", hallazgo, ahora, ct);
    }

    public async Task<Resultado<HallazgoRespuesta>> DescartarAsync(Guid ordenId, Guid hallazgoId, DescartarHallazgoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        if (motivo is null || motivo.Length > Hallazgos.MotivoMaximo)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.DatoInvalido("motivo", $"Es obligatorio y admite hasta {Hallazgos.MotivoMaximo} caracteres."));
        }

        var (orden, hallazgo, error) = await CargarParaCambiarAsync(ordenId, hallazgoId, p.Version, ct);
        if (error is not null)
        {
            return Resultado.Fallo<HallazgoRespuesta>(error);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_hallazgo SET estado = 'descartado', motivo_descarte = @m, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@i", hallazgoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        return await CerrarAsync(actor, orden!, hallazgoId, "hallazgo_descartado", hallazgo, ahora, ct, motivo);
    }

    /// <summary>
    /// Atender una recomendación pendiente de una orden anterior desde otra orden abierta de la misma unidad (SPEC-TAL-002 §6.1 punto 4): sale del expediente. Se bloquea la orden que la atiende
    /// (es la que se trabaja y sube su versión) y después el hallazgo.
    /// </summary>
    public async Task<Resultado<HallazgoRespuesta>> AtenderAsync(Guid hallazgoId, AtenderHallazgoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (p.OrdenId is not { } destinoId || destinoId == Guid.Empty)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.DatoInvalido("ordenId", "Es obligatorio: la orden que atiende la recomendación."));
        }

        var original = await CargarAsync(hallazgoId, bloquear: false, ct);
        if (original is null || await consulta.CargarAsync(original.OrdenId, bloquear: false, ct) is not { } deOrigen)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.NoExiste("El hallazgo"));
        }

        var destino = await consulta.CargarAsync(destinoId, bloquear: true, ct);
        if (destino is null || destino.Id == deOrigen.Id || destino.UnidadId != deOrigen.UnidadId)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.DatoInvalido("ordenId", "Debe ser otra orden abierta de la misma unidad."));
        }

        if (EstadosDeOrden.EsFinal(destino.Estado))
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.EstadoNoAdmitido(destino.Estado));
        }

        var hallazgo = (await CargarAsync(hallazgoId, bloquear: true, ct))!;
        if (hallazgo.Estado != Hallazgos.Abierto || hallazgo.Clase != Hallazgos.Recomendacion)
        {
            return Resultado.Fallo<HallazgoRespuesta>(ErroresTaller.HallazgoCerrado(hallazgo.Estado == Hallazgos.Abierto ? "necesario" : hallazgo.Estado));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_hallazgo SET estado = 'atendido', atendido_orden_id = @d, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@d", destinoId), ("@i", hallazgoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        return await CerrarAsync(actor, destino, hallazgoId, "recomendacion_atendida", hallazgo, ahora, ct);
    }

    /// <summary>Orden bloqueada y visible, en estado que admite hallazgos, con la versión que se consultó; hallazgo suyo, abierto y no citado por una línea ya enviada.</summary>
    private async Task<(FilaDeOrden? Orden, HallazgoDto? Hallazgo, ErrorRegla? Error)> CargarParaCambiarAsync(Guid ordenId, Guid hallazgoId, int? version, CancellationToken ct)
    {
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        var hallazgo = orden is null ? null : await CargarAsync(hallazgoId, bloquear: true, ct);
        if (orden is null || hallazgo is null || hallazgo.OrdenId != ordenId)
        {
            return (null, null, ErroresTaller.NoExiste(orden is null ? "La orden" : "El hallazgo"));
        }

        if (!Hallazgos.AdmiteEstadoDeOrden(orden.Estado))
        {
            return (null, null, ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (version is { } v && v != orden.Version)
        {
            return (null, null, ErroresTaller.VersionObsoleta("La orden"));
        }

        if (hallazgo.Estado != Hallazgos.Abierto)
        {
            return (null, null, ErroresTaller.HallazgoCerrado(hallazgo.Estado));
        }

        // «Enviada» es que la línea tiene copia en una versión que salió del borrador (tal_presupuesto_linea solo existe al enviar).
        var citado = await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_presupuesto_linea pl INNER JOIN tal_orden_linea l ON l.id = pl.orden_linea_id WHERE l.hallazgo_id = @h AND l.empresa_id = @e AND l.sucursal_id = @s", ct,
            ("@h", hallazgoId), ("@e", contexto.SesionRequerida.EmpresaId), ("@s", contexto.SesionRequerida.SucursalId));
        return citado > 0 ? (null, null, ErroresTaller.YaPresupuestado()) : (orden, hallazgo, null);
    }

    /// <summary>Sube la versión de la orden, deja el renglón, la bitácora y el evento con la fila completa.</summary>
    private async Task<Resultado<HallazgoRespuesta>> CerrarAsync(Actor actor, FilaDeOrden orden, Guid hallazgoId, string accion, HallazgoDto? antes, DateTimeOffset ahora, CancellationToken ct, string? nota = null)
    {
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@i", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var ultimo = await registro.UltimoNumeroDeEventoAsync(actor, orden.Id, ct);
        var dominio = Orden.Rehidratar(orden.Estado, orden.EstadoDesde.UtcDateTime, ultimo);
        dominio.Registrar(accion, new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, nota, JsonSerializer.Serialize(new { hallazgoId })));
        await registro.RenglonesAsync(actor, orden.Id, dominio, ct);

        var despues = (await CargarAsync(hallazgoId, bloquear: false, ct))!;
        await registro.BitacoraAsync("tal_hallazgo", hallazgoId, accion, antes is null ? null : Foto(antes), Foto(despues), ct);
        await registro.EventoAsync(actor, EventosDeTaller.HallazgoGuardado, despues, ct);
        return Resultado.Correcto(new HallazgoRespuesta(despues, orden.Version + 1));
    }

    private static Dictionary<string, object?> Foto(HallazgoDto h) => new()
    {
        ["descripcion"] = h.Descripcion,
        ["gravedad"] = h.Gravedad,
        ["clase"] = h.Clase,
        ["estado"] = h.Estado,
        ["motivoDescarte"] = h.MotivoDescarte,
        ["atendidoOrdenId"] = h.AtendidoOrdenId,
        ["version"] = h.Version,
    };
}
