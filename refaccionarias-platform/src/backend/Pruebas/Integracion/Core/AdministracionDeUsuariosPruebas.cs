using System.Net;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Rutas de usuarios y asignaciones de rol con <c>core.usuario.administrar</c> (SPEC-CORE-001 §5 y §7; criterios 7 y 11 de IT-011;
/// DEC-080). Los datos son ficticios.
/// </summary>
public sealed class AdministracionDeUsuariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Usuarios = "/api/v1/core/usuarios";

    private async Task<(EscenarioDeSesion Escenario, UsuarioDto Admin, RolDetalleDto RolAdmin, string Token)> NuevoAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (admin, rol, token) = await e.AdministradorConSesionAsync(
            "admin",
            null,
            [Plataforma.Sincronizacion.Contratos.PermisosDeSincronizacion.DispositivoAdministrar, .. Transversales.EscenarioTransversal.PermisosDeCore002]);
        return (e, admin, rol, token);
    }

    private static string DeUsuario(Guid id, string accion = "") => $"{Usuarios}/{id}{accion}";

    private static object Alta(string acceso, string nombre = "Persona Ficticia") =>
        new { nombreAcceso = acceso, nombre };

    // ---- crear, consultar y editar ----

    [Fact]
    public async Task FR_CORE_004_crear_un_usuario_responde_201_sin_contrasena_ni_resumen_y_obligado_a_cambiarla()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = " ana ", nombre = "Ana Ficticia", organizacionId = Guid.NewGuid(), estado = "desactivado" });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal($"/api/v1/core/usuarios/{r.Cuerpo.GetProperty("id").GetGuid()}", r.Original.Headers.Location?.OriginalString);
        Assert.Equal("ana", r.Cuerpo.GetProperty("nombreAcceso").GetString());
        Assert.Equal("activo", r.Cuerpo.GetProperty("estado").GetString());
        Assert.True(r.Cuerpo.GetProperty("debeCambiarContrasena").GetBoolean());
        Assert.Equal(EscenarioDeSesion.OrganizacionId, r.Cuerpo.GetProperty("organizacionId").GetGuid());
        // La temporal la genera el servidor, sale una sola vez y vence a las 48 horas (DEC-085).
        Assert.Equal(8, r.Cuerpo.GetProperty("contrasenaTemporal").GetString()!.Length);
        Assert.Equal(e.Reloj.Ahora.AddHours(48), r.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        Assert.Equal("no-store", r.Original.Headers.CacheControl?.ToString());
        Assert.DoesNotContain(r.Cuerpo.GetProperty("contrasenaTemporal").GetString()!, await e.VolcarAsync("core_usuario"), StringComparison.Ordinal);
        Assert.Equal(
            ["contrasenaTemporal", "debeCambiarContrasena", "estado", "id", "nombre", "nombreAcceso", "organizacionId", "venceEn", "version"],
            r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task FR_CORE_004_las_validaciones_de_usuario_responden_422()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        await e.PublicarAsync(Usuarios, token, Alta("ana"));

        var repetido = await e.PublicarAsync(Usuarios, token, Alta("ANA"));
        var conContrasena = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = "beto", nombre = "Beto", contrasena = "corta" });
        var vacio = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = "con espacio", nombre = " " });

        Assert.Equal("core.usuario.nombre_acceso_repetido", repetido.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetido.Estado);
        // La contraseña la genera el servidor (DEC-085): enviar una es un dato inválido, no se ignora en silencio.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, conContrasena.Estado);
        Assert.Equal("core.datos_invalidos", conContrasena.Codigo);
        Assert.Contains(conContrasena.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == "contrasena");
        Assert.Equal(["nombre", "nombreAcceso"], vacio.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("campo").GetString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task FR_CORE_004_consultar_listar_filtrar_por_estado_y_editar_el_nombre()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var ana = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo;
        await e.PublicarAsync(Usuarios, token, Alta("beto"));
        var anaId = ana.GetProperty("id").GetGuid();
        await e.PublicarAsync(DeUsuario(anaId, "/desactivar"), token);

        var uno = await e.ObtenerAsync(DeUsuario(anaId), token);
        var desactivados = await e.ObtenerAsync($"{Usuarios}?estado=desactivado", token);
        var activos = await e.ObtenerAsync($"{Usuarios}?estado=activo&tamano=1", token);
        var invalido = await e.ObtenerAsync($"{Usuarios}?estado=cualquiera", token);
        var edicion = await e.ReemplazarAsync(DeUsuario(anaId), token, new { version = uno.Cuerpo.GetProperty("version").GetInt32(), nombre = " Ana Nueva ", nombreAcceso = "otro" });
        var vieja = await e.ReemplazarAsync(DeUsuario(anaId), token, new { version = 1, nombre = "Vieja" });

        Assert.Equal("desactivado", uno.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(["ana"], desactivados.Cuerpo.GetProperty("datos").EnumerateArray().Select(u => u.GetProperty("nombreAcceso").GetString()));
        Assert.Equal(2, activos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Single(activos.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, invalido.Estado);
        Assert.Equal("Ana Nueva", edicion.Cuerpo.GetProperty("nombre").GetString());
        Assert.Equal("ana", edicion.Cuerpo.GetProperty("nombreAcceso").GetString());
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
    }

    // ---- bloquear, desbloquear, desactivar y reactivar ----

    [Fact]
    public async Task FR_CORE_004_bloquear_desbloquear_y_desactivar_cambian_el_estado_y_una_transicion_invalida_responde_409()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();

        var desbloquearActivo = await e.PublicarAsync(DeUsuario(id, "/desbloquear"), token);
        var bloqueado = await e.PublicarAsync(DeUsuario(id, "/bloquear"), token);
        var bloquearOtraVez = await e.PublicarAsync(DeUsuario(id, "/bloquear"), token);
        var desbloqueado = await e.PublicarAsync(DeUsuario(id, "/desbloquear"), token);
        var desactivado = await e.PublicarAsync(DeUsuario(id, "/desactivar"), token);
        var desactivarOtraVez = await e.PublicarAsync(DeUsuario(id, "/desactivar"), token);

        Assert.Equal(HttpStatusCode.Conflict, desbloquearActivo.Estado);
        Assert.Equal("core.usuario.transicion_invalida", desbloquearActivo.Codigo);
        Assert.Equal("bloqueado", bloqueado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, bloquearOtraVez.Estado);
        Assert.Equal("activo", desbloqueado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("desactivado", desactivado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, desactivarOtraVez.Estado);
    }

    [Fact]
    public async Task AC_IT011_7_DEC_080_un_administrador_reactiva_a_un_usuario_desactivado_y_el_usuario_vuelve_a_entrar()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioConRolAsync("ana", [], TipoDeAlcance.Sucursal);
        var id = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'ana'"));
        var antes = await e.VolcarAsync("core_asignacion_rol");
        await e.PublicarAsync(DeUsuario(id, "/desactivar"), token);
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);

        var reactivado = await e.PublicarAsync(DeUsuario(id, "/reactivar"), token);

        Assert.Equal(HttpStatusCode.OK, reactivado.Estado);
        Assert.Equal("activo", reactivado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(antes, await e.VolcarAsync("core_asignacion_rol"));
        Assert.Equal(1, await e.ContarAsync("core_usuario", "nombre_acceso = 'ana'"));
    }

    [Fact]
    public async Task AC_IT011_7_DEC_080_solo_se_reactiva_a_un_desactivado_y_un_bloqueado_sigue_bloqueado()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();

        var activo = await e.PublicarAsync(DeUsuario(id, "/reactivar"), token);
        await e.PublicarAsync(DeUsuario(id, "/bloquear"), token);
        var bloqueado = await e.PublicarAsync(DeUsuario(id, "/reactivar"), token);

        Assert.Equal(HttpStatusCode.Conflict, activo.Estado);
        Assert.Equal(HttpStatusCode.Conflict, bloqueado.Estado);
        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
    }

    // ---- asignaciones: DEC-080 ----

    private static object Asignacion(Guid rolId, string tipo, Guid alcanceId) => new { rolId, tipoAlcance = tipo, alcanceId };

    [Fact]
    public async Task FR_CORE_004_asignar_un_rol_de_la_empresa_con_alcance_de_la_empresa_o_de_una_de_sus_sucursales_responde_201()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();
        var rol = (await e.PublicarAsync("/api/v1/core/roles", token, new { nombre = "Rol de Ana", permisos = Array.Empty<object>() })).Cuerpo.GetProperty("id").GetGuid();

        var empresa = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "empresa", EscenarioDeSesion.EmpresaId));
        var sucursal = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "sucursal", EscenarioDeSesion.OtraSucursalId));
        var lista = await e.ObtenerAsync(DeUsuario(id, "/asignaciones"), token);

        Assert.Equal(HttpStatusCode.Created, empresa.Estado);
        Assert.Equal("empresa", empresa.Cuerpo.GetProperty("tipoAlcance").GetString());
        Assert.Equal(HttpStatusCode.Created, sucursal.Estado);
        Assert.Equal(2, lista.Cuerpo.GetArrayLength());
    }

    [Fact]
    public async Task AC_IT011_7_DEC_080_una_asignacion_con_alcance_de_la_organizacion_se_rechaza_con_422_y_no_se_guarda()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();
        var rol = (await e.PublicarAsync("/api/v1/core/roles", token, new { nombre = "Rol de Ana", permisos = Array.Empty<object>() })).Cuerpo.GetProperty("id").GetGuid();
        var antes = await e.VolcarAsync("core_asignacion_rol");

        var r = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "organizacion", EscenarioDeSesion.OrganizacionId));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("regla-negocio", r.Tipo);
        Assert.Equal("core.asignacion.fuera_de_la_empresa", r.Codigo);
        Assert.Equal(antes, await e.VolcarAsync("core_asignacion_rol"));
    }

    [Fact]
    public async Task AC_IT011_7_DEC_091_DEC_076_una_empresa_o_sucursal_de_otra_empresa_de_la_organizacion_responde_404_y_no_se_guarda()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();
        var rol = (await e.PublicarAsync("/api/v1/core/roles", token, new { nombre = "Rol de Ana", permisos = Array.Empty<object>() })).Cuerpo.GetProperty("id").GetGuid();
        var antes = await e.VolcarAsync("core_asignacion_rol");

        var otraEmpresa = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "empresa", EscenarioDeSesion.OtraEmpresaId));
        var otraSucursal = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "sucursal", EscenarioDeSesion.SucursalDeOtraEmpresaId));
        var inexistente = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "empresa", Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, otraEmpresa.Estado);
        Assert.Equal(HttpStatusCode.NotFound, otraSucursal.Estado);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal(inexistente.Codigo, otraEmpresa.Codigo);
        Assert.Equal(inexistente.Codigo, otraSucursal.Codigo);
        Assert.Equal(antes, await e.VolcarAsync("core_asignacion_rol"));
    }

    [Fact]
    public async Task AC_IT011_7_DEC_080_un_rol_semilla_no_se_asigna_se_copia_primero()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();
        var semilla = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_rol WHERE es_semilla = 1"));

        var directa = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(semilla, "empresa", EscenarioDeSesion.EmpresaId));
        var copia = await e.PublicarAsync($"/api/v1/core/roles/{semilla}/copiar", token, new { nombre = "Administrador de Ana" });
        var conCopia = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(copia.Cuerpo.GetProperty("id").GetGuid(), "empresa", EscenarioDeSesion.EmpresaId));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, directa.Estado);
        Assert.Equal("core.asignacion.fuera_de_la_empresa", directa.Codigo);
        Assert.Equal(HttpStatusCode.Created, copia.Estado);
        Assert.Equal(HttpStatusCode.Created, conCopia.Estado);
    }

    [Fact]
    public async Task AC_IT011_7_una_asignacion_repetida_responde_422_y_pedirla_sin_cuerpo_valido_responde_400()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();
        var rol = (await e.PublicarAsync("/api/v1/core/roles", token, new { nombre = "Rol de Ana" })).Cuerpo.GetProperty("id").GetGuid();
        await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "sucursal", EscenarioDeSesion.SucursalId));

        var repetida = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "sucursal", EscenarioDeSesion.SucursalId));
        var sinRol = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, new { tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });
        var tipoRaro = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, new { rolId = rol, tipoAlcance = "planeta", alcanceId = EscenarioDeSesion.EmpresaId });
        var numero = await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, new { rolId = rol, tipoAlcance = 1, alcanceId = EscenarioDeSesion.EmpresaId });

        Assert.Equal("core.asignacion.repetida", repetida.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, sinRol.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, tipoRaro.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, numero.Estado);
    }

    [Fact]
    public async Task FR_CORE_004_quitar_una_asignacion_responde_204_y_una_que_no_existe_404()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();
        var rol = (await e.PublicarAsync("/api/v1/core/roles", token, new { nombre = "Rol de Ana" })).Cuerpo.GetProperty("id").GetGuid();
        var asignacion = (await e.PublicarAsync(DeUsuario(id, "/asignaciones"), token, Asignacion(rol, "sucursal", EscenarioDeSesion.SucursalId))).Cuerpo.GetProperty("id").GetGuid();

        var quitada = await e.EliminarAsync(DeUsuario(id, $"/asignaciones/{asignacion}"), token);
        var otraVez = await e.EliminarAsync(DeUsuario(id, $"/asignaciones/{asignacion}"), token);

        Assert.Equal(HttpStatusCode.NoContent, quitada.Estado);
        Assert.Equal(HttpStatusCode.NotFound, otraVez.Estado);
        Assert.Equal(0, await e.ContarAsync("core_asignacion_rol", $"id = UUID_TO_BIN('{asignacion}')"));
    }

    // ---- criterio 11: el último administrador de la empresa ----

    private const string UltimoAdministrador = "core.empresa.ultimo_administrador";

    private static async Task<string> FotografiaAsync(EscenarioDeSesion e) =>
        await e.VolcarAsync("core_usuario") + await e.VolcarAsync("core_asignacion_rol") + await e.VolcarAsync("core_rol") + await e.VolcarAsync("core_rol_permiso");

    private static async Task<Guid> AsignacionDeAsync(EscenarioDeSesion e, Guid usuario, Guid rol) =>
        Guid.Parse(await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{usuario}') AND rol_id = UUID_TO_BIN('{rol}')"));

    [Fact]
    public async Task AC_IT011_11_no_se_puede_quitar_el_rol_de_administrador_al_ultimo_administrador_de_la_empresa()
    {
        var (e, admin, rol, token) = await NuevoAsync();
        using var _ = e;
        var asignacion = await AsignacionDeAsync(e, admin.Id, rol.Id);
        var antes = await FotografiaAsync(e);

        var r = await e.EliminarAsync(DeUsuario(admin.Id, $"/asignaciones/{asignacion}"), token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("regla-negocio", r.Tipo);
        Assert.Equal(UltimoAdministrador, r.Codigo);
        Assert.Equal(antes, await FotografiaAsync(e));
    }

    [Fact]
    public async Task AC_IT011_11_no_se_puede_desactivar_ni_bloquear_al_ultimo_administrador_de_la_empresa()
    {
        var (e, admin, _, token) = await NuevoAsync();
        using var _ = e;
        var antes = await FotografiaAsync(e);

        var desactivar = await e.PublicarAsync(DeUsuario(admin.Id, "/desactivar"), token);
        var bloquear = await e.PublicarAsync(DeUsuario(admin.Id, "/bloquear"), token);

        Assert.Equal(UltimoAdministrador, desactivar.Codigo);
        Assert.Equal(UltimoAdministrador, bloquear.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, desactivar.Estado);
        Assert.Equal(antes, await FotografiaAsync(e));
        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'admin'"));
    }

    [Fact]
    public async Task AC_IT011_11_no_se_puede_editar_el_rol_del_ultimo_administrador_de_modo_que_deje_de_serlo()
    {
        var (e, _, rol, token) = await NuevoAsync();
        using var _ = e;
        var antes = await FotografiaAsync(e);

        var sinPermisos = await e.ReemplazarAsync($"/api/v1/core/roles/{rol.Id}", token, new { version = rol.Version, nombre = rol.Nombre, permisos = Array.Empty<object>() });
        var soloSucursales = await e.ReemplazarAsync($"/api/v1/core/roles/{rol.Id}", token, new
        {
            version = rol.Version,
            nombre = rol.Nombre,
            permisos = new[] { new { permiso = PermisosDeCore.SucursalAdministrar, limite = (decimal?)null } },
        });

        Assert.Equal(UltimoAdministrador, sinPermisos.Codigo);
        Assert.Equal(UltimoAdministrador, soloSucursales.Codigo);
        Assert.Equal(antes, await FotografiaAsync(e));
        Assert.Equal(Transversales.EscenarioTransversal.PermisosDeLaSemilla.Count, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{rol.Id}')")); // los tres de CORE, los cinco de CORE-002 (IT-021), el de SYN (IT-018) los 13 de TER y CAT (IT-023) y los 10 de INV (IT-031)
    }

    [Fact]
    public async Task AC_IT011_11_con_dos_administradores_se_puede_quitar_uno_pero_no_el_ultimo()
    {
        var (e, admin, rol, token) = await NuevoAsync();
        using var _ = e;
        var (segundo, rolDelSegundo) = await e.CrearAdministradorAsync("admin2");
        var asignacionDelPrimero = await AsignacionDeAsync(e, admin.Id, rol.Id);
        var asignacionDelSegundo = await AsignacionDeAsync(e, segundo.Id, rolDelSegundo.Id);

        var quitaAlSegundo = await e.EliminarAsync(DeUsuario(segundo.Id, $"/asignaciones/{asignacionDelSegundo}"), token);
        var quitaAlPrimero = await e.EliminarAsync(DeUsuario(admin.Id, $"/asignaciones/{asignacionDelPrimero}"), token);

        Assert.Equal(HttpStatusCode.NoContent, quitaAlSegundo.Estado);
        Assert.Equal(UltimoAdministrador, quitaAlPrimero.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_asignacion_rol", $"id = UUID_TO_BIN('{asignacionDelPrimero}')"));
    }

    [Fact]
    public async Task AC_IT011_11_quien_no_es_administrador_se_desactiva_y_se_bloquea_sin_problema()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Usuarios, token, Alta("ana"))).Cuerpo.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(DeUsuario(id, "/bloquear"), token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(DeUsuario(id, "/desbloquear"), token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(DeUsuario(id, "/desactivar"), token)).Estado);
    }

    [Fact]
    public async Task AC_IT011_11_un_administrador_bloqueado_o_de_una_sucursal_o_de_otra_empresa_no_cuenta_como_administrador()
    {
        var (e, admin, rol, token) = await NuevoAsync();
        using var _ = e;
        // Segundo administrador, pero bloqueado: no cuenta.
        var (bloqueado, _) = await e.CrearAdministradorAsync("bloqueado");
        await e.PublicarAsync(DeUsuario(bloqueado.Id, "/bloquear"), token);
        // Administrador solo de una sucursal: no administra la empresa.
        await e.CrearUsuarioConRolAsync(
            "de-sucursal", [PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar, PermisosDeCore.SucursalAdministrar], TipoDeAlcance.Sucursal);
        // Administrador de otra empresa: no cuenta para esta.
        await e.CrearAdministradorAsync("de-otra-empresa", EscenarioDeSesion.OtraEmpresaId);
        var asignacion = await AsignacionDeAsync(e, admin.Id, rol.Id);

        var r = await e.EliminarAsync(DeUsuario(admin.Id, $"/asignaciones/{asignacion}"), token);

        Assert.Equal(UltimoAdministrador, r.Codigo);
    }

    [Fact]
    public async Task AC_IT011_11_un_administrador_de_una_empresa_no_toca_las_asignaciones_de_los_administradores_de_otra()
    {
        var (e, _, _, token) = await NuevoAsync();
        using var _ = e;
        var (deB, rolB) = await e.CrearAdministradorAsync("admin-b", EscenarioDeSesion.OtraEmpresaId);
        var asignacionB = await AsignacionDeAsync(e, deB.Id, rolB.Id);

        // El administrador de la empresa uno no puede tocar las asignaciones de la empresa dos (404), así que su último administrador queda a salvo.
        var r = await e.EliminarAsync(DeUsuario(deB.Id, $"/asignaciones/{asignacionB}"), token);

        Assert.Equal(HttpStatusCode.NotFound, r.Estado);
        Assert.Equal(1, await e.ContarAsync("core_asignacion_rol", $"id = UUID_TO_BIN('{asignacionB}')"));
    }
}
