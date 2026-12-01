using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Reglas de seguridad de la administración de CORE (DEC-091; SPEC-CORE-001 §7): sin escalada de permisos, sin autobloqueo de la
/// sucursal de la sesión y usuarios acotados por la empresa. Los datos son ficticios.
/// </summary>
public sealed class SeguridadDeLaAdministracionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Base = "/api/v1/core";
    private const string Roles = Base + "/roles";
    private const string Usuarios = Base + "/usuarios";
    private const string Descuento = "prueba.descuento.manual";
    private const string TerminalDeB = "terminal-de-la-empresa-b-ficticia";

    private async Task<EscenarioDeSesion> NuevoAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.SembrarPermisoDePruebaAsync(Descuento, admiteLimite: true);
        return e;
    }

    private static object CuerpoDeRol(string nombre, int? version, params (string Permiso, decimal? Limite)[] p) =>
        new { nombre, version, permisos = p.Select(x => new { permiso = x.Permiso, limite = x.Limite }).ToArray() };

    private static async Task<string> PermisosGuardadosAsync(EscenarioDeSesion e) =>
        await e.VolcarAsync("core_rol") + await e.VolcarAsync("core_rol_permiso") + await e.VolcarAsync("core_asignacion_rol");

    private static void AssertEscalada(RespuestaHttp r, params string[] permisosQueNoDebenSalir)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("regla-negocio", r.Tipo);
        Assert.Equal("core.rol.escalada_de_permisos", r.Codigo);
        Assert.All(permisosQueNoDebenSalir, p => Assert.DoesNotContain(p, r.Texto));
    }

    // ---- punto 2: sin escalada al crear, editar y copiar un rol ----

    [Fact]
    public async Task DEC_091_2_quien_solo_administra_roles_no_puede_crear_un_rol_con_core_sucursal_administrar()
    {
        using var e = await NuevoAsync();
        await e.CrearUsuarioConRolAsync("gestor", [PermisosDeCore.RolAdministrar]);
        var token = await e.TokenDeAsync("gestor");
        var antes = await PermisosGuardadosAsync(e);

        var escalada = await e.PublicarAsync(Roles, token, CuerpoDeRol("Escalada", null, (PermisosDeCore.SucursalAdministrar, null)));
        var mezcla = await e.PublicarAsync(Roles, token, CuerpoDeRol("Mezcla", null, (PermisosDeCore.RolAdministrar, null), (PermisosDeCore.UsuarioAdministrar, null)));

        AssertEscalada(escalada, PermisosDeCore.SucursalAdministrar);
        AssertEscalada(mezcla, PermisosDeCore.UsuarioAdministrar);
        Assert.Equal(antes, await PermisosGuardadosAsync(e));
        var propio = await e.PublicarAsync(Roles, token, CuerpoDeRol("Propio", null, (PermisosDeCore.RolAdministrar, null)));
        Assert.Equal(HttpStatusCode.Created, propio.Estado);
    }

    [Fact]
    public async Task DEC_091_2_quien_solo_administra_roles_no_puede_editar_un_rol_para_agregarle_un_permiso_que_no_tiene()
    {
        using var e = await NuevoAsync();
        var (_, _, tokenAdmin) = await e.AdministradorConSesionAsync("admin");
        await e.CrearUsuarioConRolAsync("gestor", [PermisosDeCore.RolAdministrar]);
        var token = await e.TokenDeAsync("gestor");
        var compartido = (await e.PublicarAsync(Roles, tokenAdmin, CuerpoDeRol("Compartido", null, (PermisosDeCore.SucursalAdministrar, null)))).Cuerpo;
        var id = compartido.GetProperty("id").GetGuid();
        var version = compartido.GetProperty("version").GetInt32();
        var antes = await PermisosGuardadosAsync(e);

        var agrega = await e.EnviarAsync(HttpMethod.Put, $"{Roles}/{id}", token, CuerpoDeRol("Compartido", version, (PermisosDeCore.SucursalAdministrar, null), (PermisosDeCore.UsuarioAdministrar, null)));

        AssertEscalada(agrega, PermisosDeCore.UsuarioAdministrar);
        Assert.Equal(antes, await PermisosGuardadosAsync(e));
        // Conservar lo que el rol ya concedía no es conceder nada nuevo: renombrar sin tocar los permisos sí se puede.
        var renombra = await e.EnviarAsync(HttpMethod.Put, $"{Roles}/{id}", token, CuerpoDeRol("Renombrado", version, (PermisosDeCore.SucursalAdministrar, null)));
        Assert.Equal(HttpStatusCode.OK, renombra.Estado);
    }

    [Fact]
    public async Task DEC_091_2_conservar_un_permiso_que_no_se_tiene_no_permite_subirle_el_limite()
    {
        using var e = await NuevoAsync();
        var (_, _, tokenAdmin) = await e.AdministradorConSesionAsync("admin", null, Descuento);
        await e.CrearUsuarioConRolAsync("gestor", [PermisosDeCore.RolAdministrar]);
        var token = await e.TokenDeAsync("gestor");
        var rol = (await e.PublicarAsync(Roles, tokenAdmin, CuerpoDeRol("Con tope", null, (Descuento, 5m)))).Cuerpo;
        var id = rol.GetProperty("id").GetGuid();
        var version = rol.GetProperty("version").GetInt32();

        var sube = await e.EnviarAsync(HttpMethod.Put, $"{Roles}/{id}", token, CuerpoDeRol("Con tope", version, (Descuento, 10m)));
        var quitaElTope = await e.EnviarAsync(HttpMethod.Put, $"{Roles}/{id}", token, CuerpoDeRol("Con tope", version, (Descuento, null)));

        AssertEscalada(sube, Descuento);
        AssertEscalada(quitaElTope, Descuento);
        var baja = await e.EnviarAsync(HttpMethod.Put, $"{Roles}/{id}", token, CuerpoDeRol("Con tope", version, (Descuento, 3m)));
        Assert.Equal(HttpStatusCode.OK, baja.Estado);
    }

    [Fact]
    public async Task DEC_091_2_quien_solo_administra_roles_no_puede_copiar_un_rol_con_permisos_que_no_tiene()
    {
        using var e = await NuevoAsync();
        await e.CrearUsuarioConRolAsync("gestor", [PermisosDeCore.RolAdministrar]);
        var token = await e.TokenDeAsync("gestor");
        var semilla = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_rol WHERE es_semilla = 1"));
        var propio = (await e.PublicarAsync(Roles, token, CuerpoDeRol("Solo roles", null, (PermisosDeCore.RolAdministrar, null)))).Cuerpo.GetProperty("id").GetGuid();
        var antes = await PermisosGuardadosAsync(e);

        var copiaDeSemilla = await e.PublicarAsync($"{Roles}/{semilla}/copiar", token, new { nombre = "Copia del administrador" });

        AssertEscalada(copiaDeSemilla, PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar);
        Assert.Equal(antes, await PermisosGuardadosAsync(e));
        var copiaPropia = await e.PublicarAsync($"{Roles}/{propio}/copiar", token, new { nombre = "Copia de lo propio" });
        Assert.Equal(HttpStatusCode.Created, copiaPropia.Estado);
    }

    [Fact]
    public async Task DEC_091_2_nadie_concede_un_limite_mayor_que_el_suyo_y_sin_limite_es_el_mayor()
    {
        using var e = await NuevoAsync();
        var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId,
            EscenarioDeSesion.EmpresaId,
            new DatosDeRol("Gestor con tope", [new(PermisosDeCore.RolAdministrar, null), new(Descuento, 5m)]),
            SolicitanteDePrueba.Con([Descuento]),
            OrigenDelCambio.Anonimo,
            CancellationToken.None))).Valor;
        var usuario = await e.CrearUsuarioAsync("gestor", alcance: null);
        Assert.True((await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, rol.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.EmpresaId,
            SolicitanteDePrueba.Con([Descuento]), OrigenDelCambio.Anonimo, CancellationToken.None))).EsCorrecto);
        await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        var token = await e.TokenDeAsync("gestor");

        var mayor = await e.PublicarAsync(Roles, token, CuerpoDeRol("Mayor", null, (Descuento, 10m)));
        var sinTope = await e.PublicarAsync(Roles, token, CuerpoDeRol("Sin tope", null, (Descuento, null)));
        var igual = await e.PublicarAsync(Roles, token, CuerpoDeRol("Igual", null, (Descuento, 5m)));
        var menor = await e.PublicarAsync(Roles, token, CuerpoDeRol("Menor", null, (Descuento, 3m)));

        AssertEscalada(mayor, Descuento);
        AssertEscalada(sinTope, Descuento);
        Assert.Equal(HttpStatusCode.Created, igual.Estado);
        Assert.Equal(HttpStatusCode.Created, menor.Estado);
    }

    // ---- punto 2: sin escalada al asignar un rol ----

    [Fact]
    public async Task DEC_091_2_quien_solo_administra_usuarios_no_puede_asignarse_ni_asignar_el_rol_administrador()
    {
        using var e = await NuevoAsync();
        var (_, rolAdministrador) = await e.CrearAdministradorAsync("jefe");
        var (rrhh, rolDeRrhh) = await e.CrearUsuarioConRolAsync("rrhh", [PermisosDeCore.UsuarioAdministrar]);
        var token = await e.TokenDeAsync("rrhh");
        var ana = (await e.PublicarAsync(Usuarios, token, new { nombreAcceso = "ana", nombre = "Ana Ficticia", contrasena = EscenarioDeSesion.Contrasena })).Cuerpo.GetProperty("id").GetGuid();
        var antes = await PermisosGuardadosAsync(e);

        var aOtro = await e.PublicarAsync($"{Usuarios}/{ana}/asignaciones", token, new { rolId = rolAdministrador.Id, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });
        var aSiMismo = await e.PublicarAsync($"{Usuarios}/{rrhh.Id}/asignaciones", token, new { rolId = rolAdministrador.Id, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });

        AssertEscalada(aOtro, PermisosDeCore.RolAdministrar, PermisosDeCore.SucursalAdministrar);
        AssertEscalada(aSiMismo, PermisosDeCore.RolAdministrar, PermisosDeCore.SucursalAdministrar);
        Assert.Equal(antes, await PermisosGuardadosAsync(e));
        var propio = await e.PublicarAsync($"{Usuarios}/{ana}/asignaciones", token, new { rolId = rolDeRrhh.Id, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });
        Assert.Equal(HttpStatusCode.Created, propio.Estado);
    }

    // ---- punto 3: sin autobloqueo ----

    [Fact]
    public async Task DEC_091_3_no_se_puede_suspender_ni_dar_de_baja_la_sucursal_de_la_propia_sesion()
    {
        using var e = await NuevoAsync();
        var (_, _, token) = await e.AdministradorConSesionAsync();
        var sucursal = $"{Base}/sucursales/{EscenarioDeSesion.SucursalId}";

        var suspender = await e.PublicarAsync($"{sucursal}/suspender", token);
        var baja = await e.PublicarAsync($"{sucursal}/baja", token);

        foreach (var r in new[] { suspender, baja })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("regla-negocio", r.Tipo);
            Assert.Equal("core.sucursal.es_la_de_la_sesion", r.Codigo);
        }

        Assert.Equal("activa", (await e.ObtenerAsync(sucursal, token)).Cuerpo.GetProperty("estado").GetString());
        // Desde la misma sesión sí se puede suspender otra sucursal.
        var otra = await e.PublicarAsync($"{Base}/sucursales/{EscenarioDeSesion.OtraSucursalId}/suspender", token);
        Assert.Equal(HttpStatusCode.OK, otra.Estado);
    }

    // ---- punto 1: el usuario recién creado, antes de tener asignaciones ----

    [Fact]
    public async Task DEC_091_1_un_usuario_sin_asignaciones_es_de_la_empresa_que_lo_creo_hasta_que_se_le_asigna_un_rol()
    {
        using var e = await NuevoAsync();
        e.Verificador.Conocer(TerminalDeB, new(Guid.NewGuid(), EscenarioDeSesion.SucursalDeOtraEmpresaId, EstadoDeDispositivo.Activo));
        var (_, rolA, tokenA) = await e.AdministradorConSesionAsync("admin-a");
        var (_, rolB) = await e.CrearAdministradorAsync("admin-b", EscenarioDeSesion.OtraEmpresaId);
        var tokenB = (await e.IniciarAsync("admin-b", dispositivo: TerminalDeB)).Valor.Sesion!.Tokens.TokenAcceso;

        var ana = (await e.PublicarAsync(Usuarios, tokenA, new { nombreAcceso = "ana", nombre = "Ana Ficticia", contrasena = EscenarioDeSesion.Contrasena })).Cuerpo.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Usuarios}/{ana}", tokenA)).Estado);
        var deB = await e.EnviarAsync(HttpMethod.Get, $"{Usuarios}/{ana}", tokenB, dispositivo: TerminalDeB);
        Assert.Equal(HttpStatusCode.NotFound, deB.Estado);
        var asignaDeB = await e.EnviarAsync(HttpMethod.Post, $"{Usuarios}/{ana}/asignaciones", tokenB, new { rolId = rolB.Id, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.OtraEmpresaId }, TerminalDeB);
        Assert.Equal(HttpStatusCode.NotFound, asignaDeB.Estado);

        var asignaDeA = await e.PublicarAsync($"{Usuarios}/{ana}/asignaciones", tokenA, new { rolId = rolA.Id, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });
        Assert.Equal(HttpStatusCode.Created, asignaDeA.Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Usuarios}/{ana}", tokenA)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync(HttpMethod.Get, $"{Usuarios}/{ana}", tokenB, dispositivo: TerminalDeB)).Estado);
    }

    [Fact]
    public async Task AC_IT015_6_un_usuario_sin_asignaciones_ni_empresa_de_origen_no_lo_ve_ninguna_empresa_ni_se_lo_apropia_otra()
    {
        using var e = await NuevoAsync();
        e.Verificador.Conocer(TerminalDeB, new(Guid.NewGuid(), EscenarioDeSesion.SucursalDeOtraEmpresaId, EstadoDeDispositivo.Activo));
        var (_, rolA, tokenA) = await e.AdministradorConSesionAsync("admin-a");
        var (_, rolB) = await e.CrearAdministradorAsync("admin-b", EscenarioDeSesion.OtraEmpresaId);
        var tokenB = (await e.IniciarAsync("admin-b", dispositivo: TerminalDeB)).Valor.Sesion!.Tokens.TokenAcceso;
        // Un usuario anterior a IT-015 que la migración no pudo rellenar: sin asignaciones y sin empresa de origen.
        var huerfano = await e.CrearUsuarioAsync("huerfano", alcance: null);
        await e.EjecutarAsync($"UPDATE core_usuario SET empresa_origen_id = NULL WHERE id = UUID_TO_BIN('{huerfano.Id}')");

        foreach (var (token, terminal, rol, empresa) in new[]
        {
            (tokenA, EscenarioDeSesion.LaDeDesarrollo, rolA.Id, EscenarioDeSesion.EmpresaId),
            (tokenB, TerminalDeB, rolB.Id, EscenarioDeSesion.OtraEmpresaId),
        })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync(HttpMethod.Get, $"{Usuarios}/{huerfano.Id}", token, dispositivo: terminal)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync(HttpMethod.Post, $"{Usuarios}/{huerfano.Id}/restablecer-contrasena", token, new { }, terminal)).Estado);
            Assert.Equal(
                HttpStatusCode.NotFound,
                (await e.EnviarAsync(HttpMethod.Post, $"{Usuarios}/{huerfano.Id}/asignaciones", token, new { rolId = rol, tipoAlcance = "empresa", alcanceId = empresa }, terminal)).Estado);
        }

        Assert.Equal(0, await e.ContarAsync("core_asignacion_rol", $"usuario_id = UUID_TO_BIN('{huerfano.Id}')"));
    }
}
