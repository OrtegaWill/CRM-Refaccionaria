using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// SPEC-CORE-002 §5.1, §9 y §10 (IT-021, paso 3): la bitácora automática registra las acciones sensibles que ya existían (usuarios, roles,
/// asignaciones, sucursales y PC) sin secretos, es de solo lectura y se consulta con un rango de fechas acotado. BR-CORE-003, BR-CORE-012.
/// </summary>
public sealed class BitacoraPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private async Task<(EscenarioDeSesion Escenario, string Token, Guid AdminId)> EscenarioAsync()
    {
        var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (admin, _, token) = await e.AdministradorConSesionAsync("admin", null, [.. EscenarioTransversal.PermisosDeCore002, PermisosDeSincronizacion.DispositivoAdministrar]);
        return (e, token, admin.Id);
    }

    private static string Rango(string extra = "", string paginacion = "&tamano=200") =>
        $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(-1).ToString("O"))}&hasta={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(1).ToString("O"))}{paginacion}{extra}";

    private static async Task<IReadOnlyList<string>> AccionesAsync(EscenarioDeSesion e, string token, string entidad, string? entidadId = null)
    {
        var r = await e.ObtenerAsync(Rango($"&entidad={entidad}" + (entidadId is null ? string.Empty : $"&entidadId={entidadId}")), token);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("accion").GetString()!).Reverse()];
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_5_el_alta_y_los_cambios_de_un_usuario_incluidos_los_bloqueos_y_restablecimientos_quedan_en_la_bitacora_sin_secretos()
    {
        var (e, token, adminId) = await EscenarioAsync();
        using var _e = e;
        var alta = await e.PublicarAsync("/api/v1/core/usuarios", token, new { nombreAcceso = "nuevo", nombre = "Persona Nueva" });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        _ = await e.ReemplazarAsync($"/api/v1/core/usuarios/{id}", token, new { nombre = "Persona Cambiada", version = 1 });
        foreach (var accion in new[] { "bloquear", "desbloquear", "desactivar", "reactivar", "restablecer-contrasena" })
        {
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/usuarios/{id}/{accion}", token)).Estado);
        }

        Assert.Equal(["alta", "cambio", "bloquear", "desbloquear", "desactivar", "reactivar", "restablecer_contrasena"], await AccionesAsync(e, token, "usuario", id));

        var registros = (await e.ObtenerAsync(Rango($"&entidad=usuario&entidadId={id}&accion=alta"), token)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal(adminId.ToString(), registros.GetProperty("usuario").GetProperty("id").GetString());
        Assert.Equal(EscenarioDeSesion.DispositivoId.ToString(), registros.GetProperty("dispositivoId").GetString());
        Assert.Equal("nuevo", registros.GetProperty("valoresNuevos").GetProperty("nombreAcceso").GetString());
        Assert.False(registros.GetProperty("valoresNuevos").TryGetProperty("contrasena", out _));
        var restablecimiento = (await e.ObtenerAsync(Rango($"&entidad=usuario&entidadId={id}&accion=restablecer_contrasena"), token)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal("[modificado]", restablecimiento.GetProperty("valoresNuevos").GetProperty("contrasena").GetString());
        var bloqueo = (await e.ObtenerAsync(Rango($"&entidad=usuario&entidadId={id}&accion=bloquear"), token)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal("activo", bloqueo.GetProperty("valoresAnteriores").GetProperty("estado").GetString());
        Assert.Equal("bloqueado", bloqueo.GetProperty("valoresNuevos").GetProperty("estado").GetString());
        Assert.False(string.IsNullOrWhiteSpace(bloqueo.GetProperty("correlacion").GetString()));

        // Ninguna fila de la bitácora lleva contraseñas, resúmenes ni la contraseña temporal.
        var volcado = await e.VolcarAsync("core_bitacora");
        foreach (var prohibido in new[] { "PBKDF2", "resumen_contrasena", EscenarioDeSesion.Contrasena })
        {
            Assert.DoesNotContain(prohibido, volcado, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_5_los_roles_las_asignaciones_y_las_sucursales_quedan_en_la_bitacora()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var usuario = (await e.PublicarAsync("/api/v1/core/usuarios", token, new { nombreAcceso = "otro", nombre = "Otro" })).Propiedad("id")!;
        var rol = await e.PublicarAsync("/api/v1/core/roles", token, new { nombre = "Rol de prueba", permisos = new[] { new { permiso = PermisosDeCore_UsuarioAdministrar, limite = (decimal?)null } } });
        Assert.Equal(HttpStatusCode.Created, rol.Estado);
        var rolId = rol.Propiedad("id")!;
        _ = await e.ReemplazarAsync($"/api/v1/core/roles/{rolId}", token, new { nombre = "Rol renombrado", permisos = Array.Empty<object>(), version = rol.Cuerpo.GetProperty("version").GetInt32() });
        var asignacion = await e.PublicarAsync($"/api/v1/core/usuarios/{usuario}/asignaciones", token, new { rolId, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });
        Assert.Equal(HttpStatusCode.Created, asignacion.Estado);
        var asignacionId = asignacion.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.NoContent, (await e.EliminarAsync($"/api/v1/core/usuarios/{usuario}/asignaciones/{asignacionId}", token)).Estado);
        var sucursal = await e.PublicarAsync("/api/v1/core/sucursales", token, new { codigo = "S9", nombre = "Sucursal Nueve" });
        Assert.Equal(HttpStatusCode.Created, sucursal.Estado);
        var sucursalId = sucursal.Propiedad("id")!;
        foreach (var accion in new[] { "suspender", "reactivar", "baja" })
        {
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/sucursales/{sucursalId}/{accion}", token)).Estado);
        }

        var accionesDeRol = await AccionesAsync(e, token, "rol", rolId);
        Assert.Equal("alta", accionesDeRol[0]);
        Assert.Contains("permisos", accionesDeRol);
        Assert.Contains("cambio", accionesDeRol);
        Assert.Equal(["asignar", "quitar"], await AccionesAsync(e, token, "asignacion", asignacionId));
        Assert.Equal(["alta", "suspender", "reactivar", "baja"], await AccionesAsync(e, token, "sucursal", sucursalId));
    }

    private const string PermisosDeCore_UsuarioAdministrar = "core.usuario.administrar";

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_5_la_activacion_la_suspension_y_la_revocacion_de_una_pc_quedan_en_la_bitacora_sin_la_clave()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var registrada = await e.RegistrarAsync(token, "Caja 1");
        var id = registrada.Propiedad("id")!;
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());
        var codigo = await e.GenerarCodigoAsync(token, id);
        Assert.Equal(HttpStatusCode.Created, (await e.ActivarAsync(codigo.Propiedad("codigo"), pc)).Estado);
        foreach (var accion in new[] { "suspender", "reactivar", "revocar" })
        {
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/syn/dispositivos/{id}/{accion}", token)).Estado);
        }

        var acciones = await AccionesAsync(e, token, "pc", id);

        Assert.Equal(["alta", "activar", "suspender", "reactivar", "revocar"], acciones.Where(a => a != "cambio"));
        Assert.DoesNotContain("clavePublica", await e.VolcarAsync("core_bitacora"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_4_la_consulta_exige_el_rango_de_fechas_de_31_dias_como_maximo_y_ordena_de_lo_mas_reciente_a_lo_mas_antiguo()
    {
        var (e, token, adminId) = await EscenarioAsync();
        using var _e = e;
        foreach (var n in new[] { "uno", "dos", "tres" })
        {
            _ = await e.PublicarAsync("/api/v1/core/usuarios", token, new { nombreAcceso = n, nombre = "Persona " + n });
        }

        var sinRango = await e.ObtenerAsync("/api/v1/core/bitacora", token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinRango.Estado);
        Assert.Equal("core.datos_invalidos", sinRango.Codigo);

        var ahora = DateTimeOffset.UtcNow;
        string Fecha(DateTimeOffset f) => Uri.EscapeDataString(f.ToString("O"));
        var largo = await e.ObtenerAsync($"/api/v1/core/bitacora?desde={Fecha(ahora.AddDays(-32))}&hasta={Fecha(ahora.AddHours(1))}", token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, largo.Estado);
        var justo = await e.ObtenerAsync($"/api/v1/core/bitacora?desde={Fecha(ahora.AddDays(-30))}&hasta={Fecha(ahora.AddHours(1))}", token);
        Assert.Equal(HttpStatusCode.OK, justo.Estado);
        var invertido = await e.ObtenerAsync($"/api/v1/core/bitacora?desde={Fecha(ahora.AddHours(1))}&hasta={Fecha(ahora.AddDays(-1))}", token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invertido.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/core/bitacora?desde=ayer&hasta=hoy", token)).Estado);

        var altas = (await e.ObtenerAsync(Rango("&entidad=usuario&accion=alta"), token)).Cuerpo;
        var fechas = altas.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("creadoEn").GetDateTimeOffset()).ToList();
        Assert.True(fechas.Count >= 3);
        Assert.Equal(fechas.OrderByDescending(f => f), fechas);
        Assert.Equal(fechas.Count, altas.GetProperty("total").GetInt32());
        var primera = altas.GetProperty("datos")[0];
        foreach (var campo in new[] { "id", "creadoEn", "usuario", "dispositivoId", "entidad", "entidadId", "accion", "valoresAnteriores", "valoresNuevos", "autorizacionId", "correlacion" })
        {
            Assert.True(primera.TryGetProperty(campo, out _), campo);
        }

        // Filtros: por usuario, por acción y paginación.
        Assert.Equal(altas.GetProperty("total").GetInt32(), (await e.ObtenerAsync(Rango($"&usuarioId={adminId}&accion=alta&entidad=usuario"), token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync(Rango($"&usuarioId={Guid.NewGuid()}"), token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync(Rango("&entidad=usuario&accion=alta", "&tamano=2&pagina=1"), token)).Cuerpo.GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_la_bitacora_no_tiene_rutas_de_cambio_ni_de_borrado_y_exige_su_permiso()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();

        foreach (var metodo in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch })
        {
            var r = await e.EnviarAsync(metodo, "/api/v1/core/bitacora", token, new { });
            Assert.Equal(HttpStatusCode.MethodNotAllowed, r.Estado);
            var porId = await e.EnviarAsync(metodo, $"/api/v1/core/bitacora/{Guid.NewGuid()}", token, new { });
            Assert.True(porId.Estado is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
        }

        var antes = await e.ContarAsync("core_bitacora");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Rango(), sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync(Rango(), null)).Estado);
        Assert.Equal(antes, await e.ContarAsync("core_bitacora"));
        _ = JsonDocument.Parse("{}");
    }
}
