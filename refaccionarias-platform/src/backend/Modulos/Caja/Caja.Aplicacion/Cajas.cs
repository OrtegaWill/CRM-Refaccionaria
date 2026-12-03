using System.Data.Common;
using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

public sealed record PeticionDeCaja(string? Clave, string? Nombre, Guid? DispositivoId);

/// <summary>PUT parcial: un campo ausente no cambia y <c>dispositivoId</c> en <c>null</c> libera la PC.</summary>
public sealed record PeticionDeCambioDeCaja(string? Nombre, Guid? DispositivoId, bool? Activa, int? Version);

/// <summary>
/// Cajas de la sucursal (SPEC-POS-001 §5.1). Escribir pide <c>core.sucursal.administrar</c>; leer, ese permiso o <c>pos.turno.abrir</c> (para elegir caja al abrir).
/// La caja no se borra: se desactiva. La clave no se edita. Una PC en una sola caja. Las cajas reales del negocio no se siembran.
/// </summary>
public sealed class AdministrarCajas(
    IConexionOperacion operacion, ComandosSql sql, IPermisos permisos, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj,
    IDispositivoDeLaSucursal dispositivos)
{
    private const string Seleccion =
        "SELECT c.id, c.clave, c.nombre, c.pc_id, c.activa, c.version, c.creado_en, "
        + "EXISTS (SELECT 1 FROM pos_turno t WHERE t.caja_id = c.id AND t.estado = 'abierto' AND t.empresa_id = c.empresa_id AND t.sucursal_id = c.sucursal_id) FROM pos_caja c ";

    private sealed record Fila(CajaDto Caja, DateTimeOffset CreadoEn);

    private static Fila Mapa(DbDataReader l) =>
        new(new CajaDto(l.GetGuid(0), l.GetString(1), l.GetString(2), Lectura.GuidONulo(l, 3), l.GetBoolean(4), l.GetBoolean(7), l.GetInt32(5)), ComandosSql.Fecha(l, 6));

    private async Task<bool> PuedeLeerAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct) || await permisos.TieneAsync(PermisosDeCaja.TurnoAbrir, ct);

    private static Dictionary<string, object?> Valores(CajaDto c) =>
        new() { ["clave"] = c.Clave, ["nombre"] = c.Nombre, ["dispositivoId"] = c.DispositivoId, ["activa"] = c.Activa };

    private static object Evento(CajaDto c, DateTimeOffset creadoEn) =>
        new { cajaId = c.Id, clave = c.Clave, nombre = c.Nombre, dispositivoId = c.DispositivoId, activa = c.Activa, version = c.Version, creadoEn };

    public async Task<Resultado<PaginaDeDatos<CajaDto>>> ListarAsync(SesionActual sesion, bool? activa, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<CajaDto>>(ErroresCaja.PermisoDenegado());
        }

        const string Filtro = "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND (@a IS NULL OR c.activa = @a) ";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", activa)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM pos_caja c " + Filtro, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + "ORDER BY c.clave, c.id LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<CajaDto>([.. filas.Select(f => f.Caja)], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<CajaDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeLeerAsync(ct))
        {
            return Resultado.Fallo<CajaDto>(ErroresCaja.PermisoDenegado());
        }

        var fila = await LeerAsync(sesion, id, false, ct);
        return fila is null ? Resultado.Fallo<CajaDto>(ErroresCaja.NoExiste()) : Resultado.Correcto(fila.Caja);
    }

    private Task<Fila?> LeerAsync(SesionActual sesion, Guid id, bool bloquear, CancellationToken ct) =>
        sql.PrimeroAsync(Seleccion + "WHERE c.id = @id AND c.empresa_id = @e AND c.sucursal_id = @s" + (bloquear ? " FOR UPDATE" : string.Empty), Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    public Task<Resultado<CajaDto>> CrearAsync(SesionActual sesion, PeticionDeCaja datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var clave = Validacion.Texto("clave", datos.Clave, 20, true, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, true, errores);
                if (datos.DispositivoId == Guid.Empty)
                {
                    errores.Add(new DetalleError("dispositivoId", "No es un identificador válido."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.DatosInvalidos(errores));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM pos_caja WHERE empresa_id = @e AND sucursal_id = @s AND clave = @c", ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", clave)) > 0)
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaClaveRepetida());
                }

                if (datos.DispositivoId is { } nueva && !await dispositivos.EsActivoDeLaSucursalAsync(sesion.EmpresaId, sesion.SucursalId, nueva, ct))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaDispositivoInvalido());
                }

                if (datos.DispositivoId is { } pc && await PcOcupadaAsync(sesion, pc, null, ct))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaDispositivoYaAsignado());
                }

                var actor = Actor.De(sesion);
                var id = identificadores.Nuevo();
                var ahora = reloj.Ahora;
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @clave, @nombre, @pc, 1, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@clave", clave), ("@nombre", nombre), ("@pc", datos.DispositivoId)));
                }
                catch (Exception ex) when (Utiles.EsLlave(ex, "uq_pos_caja_sucursal_id_clave"))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaClaveRepetida());
                }
                catch (Exception ex) when (Utiles.EsLlave(ex, "uq_pos_caja_sucursal_id_pc_id"))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaDispositivoYaAsignado());
                }

                var creada = (await LeerAsync(sesion, id, false, ct))!;
                await registro.BitacoraAsync("pos_caja", id, "crear", null, Valores(creada.Caja), ct);
                await registro.EventoAsync(actor, EventosDeCaja.CajaRegistrada, Evento(creada.Caja, creada.CreadoEn), ct);
                return Resultado.Correcto(creada.Caja);
            },
            cancelacion);
    }

    private async Task<bool> PcOcupadaAsync(SesionActual sesion, Guid pc, Guid? exceptoCaja, CancellationToken ct) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM pos_caja WHERE empresa_id = @e AND sucursal_id = @s AND pc_id = @pc AND (@x IS NULL OR id <> @x)", ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@pc", pc), ("@x", exceptoCaja)) > 0;

    public Task<Resultado<CajaDto>> ActualizarAsync(SesionActual sesion, Guid id, PeticionDeCambioDeCaja datos, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(campos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCore.SucursalAdministrar, ct))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                var nombre = campos.Contains("nombre") ? Validacion.Texto("nombre", datos.Nombre, 200, true, errores) : null;
                if (campos.Contains("activa") && datos.Activa is null)
                {
                    errores.Add(new DetalleError("activa", "No puede ser nulo."));
                }

                if (campos.Contains("dispositivoId") && datos.DispositivoId == Guid.Empty)
                {
                    errores.Add(new DetalleError("dispositivoId", "No es un identificador válido."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.DatosInvalidos(errores));
                }

                var actual = await LeerAsync(sesion, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.NoExiste());
                }

                if (actual.Caja.Version != datos.Version)
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.VersionObsoleta());
                }

                var anterior = actual.Caja;
                var nuevoNombre = campos.Contains("nombre") ? nombre! : anterior.Nombre;
                var nuevaActiva = campos.Contains("activa") ? datos.Activa!.Value : anterior.Activa;
                var nuevaPc = campos.Contains("dispositivoId") ? datos.DispositivoId : anterior.DispositivoId;

                // Desactivar o cambiar la PC con un turno abierto dejaría a la persona cobrando en una caja que ya no es suya (§5.1).
                if (anterior.TurnoAbierto && ((anterior.Activa && !nuevaActiva) || nuevaPc != anterior.DispositivoId))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaConTurnoAbierto());
                }

                // Solo se valida la PC que cambia: una caja cuya PC ya se dio de baja se puede seguir editando sin tocar ese campo.
                if (nuevaPc is { } nueva && nuevaPc != anterior.DispositivoId && !await dispositivos.EsActivoDeLaSucursalAsync(sesion.EmpresaId, sesion.SucursalId, nueva, ct))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaDispositivoInvalido());
                }

                if (nuevaPc is { } pc && nuevaPc != anterior.DispositivoId && await PcOcupadaAsync(sesion, pc, id, ct))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaDispositivoYaAsignado());
                }

                var actor = Actor.De(sesion);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE pos_caja SET nombre = @n, pc_id = @pc, activa = @a, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, Utiles.Origen(actor, reloj.Ahora).Con(("@n", nuevoNombre), ("@pc", nuevaPc), ("@a", nuevaActiva), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                }
                catch (Exception ex) when (Utiles.EsLlave(ex, "uq_pos_caja_sucursal_id_pc_id"))
                {
                    return Resultado.Fallo<CajaDto>(ErroresCaja.CajaDispositivoYaAsignado());
                }

                var cambiada = (await LeerAsync(sesion, id, false, ct))!;
                await registro.BitacoraAsync("pos_caja", id, "actualizar", Valores(anterior), Valores(cambiada.Caja), ct);
                await registro.EventoAsync(actor, EventosDeCaja.CajaActualizada, Evento(cambiada.Caja, cambiada.CreadoEn), ct);
                return Resultado.Correcto(cambiada.Caja);
            },
            cancelacion);
    }
}
