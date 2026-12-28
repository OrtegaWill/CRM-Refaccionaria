using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Canal de peticiones (arquitectura-core §3, SPEC-CORE-001 §6 y §9; criterios 3, 8 y 10 de IT-011): cada ruta pasa por él, en
/// este orden: dispositivo, sesión, contexto, contraseña pendiente, módulo y permiso. Los datos son ficticios.
/// </summary>
public sealed class CanalDePeticionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Cosa = "/api/v1/prueba/cosa";

    private async Task<EscenarioDeSesion> NuevoEscenarioAsync(Action<IServiceCollection>? servicios = null)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, modulos: [new ModuloDeCanalPrueba()], servicios: servicios);
        await e.SembrarPermisoDePruebaAsync(ModuloDeCanalPrueba.Leer);
        await e.SembrarPermisoDePruebaAsync(ModuloDeCanalPrueba.Escribir);
        return e;
    }

    private static void AssertError(RespuestaHttp r, HttpStatusCode estado, string tipo, string codigo)
    {
        Assert.Equal(estado, r.Estado);
        Assert.Equal("application/json", r.Original.Content.Headers.ContentType?.MediaType);
        Assert.Equal(tipo, r.Tipo);
        Assert.Equal(codigo, r.Codigo);
        Assert.False(string.IsNullOrWhiteSpace(r.Propiedad("mensaje")));
        Assert.Equal(JsonValueKindDeArreglo, r.Cuerpo.GetProperty("detalle").ValueKind);
        Assert.Equal(r.Original.Headers.GetValues("X-Correlacion").Single(), r.Propiedad("correlacion"));
    }

    private const System.Text.Json.JsonValueKind JsonValueKindDeArreglo = System.Text.Json.JsonValueKind.Array;

    // ---- criterio 3: 401 sin sesión válida ----

    [Fact]
    public async Task AC_IT011_3_PS_01_una_ruta_con_permiso_sin_token_de_usuario_responde_401_con_el_formato_del_catalogo()
    {
        using var e = await NuevoEscenarioAsync();

        var r = await e.ObtenerAsync(Cosa, token: null);

        AssertError(r, HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
    }

    [Fact]
    public async Task AC_IT011_3_PS_02_un_token_alterado_vencido_o_cerrado_responde_401()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);

        var alterado = (token[0] == 'A' ? "B" : "A") + token[1..];
        AssertError(await e.ObtenerAsync(Cosa, alterado), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
        AssertError(await e.ObtenerAsync(Cosa, "no-es-un-token"), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");

        Assert.Equal(HttpStatusCode.NoContent, (await e.EliminarAsync("/api/v1/core/sesiones", token)).Estado);
        AssertError(await e.ObtenerAsync(Cosa, token), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");

        var otro = await e.TokenDeAsync("ana");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(16));
        AssertError(await e.ObtenerAsync(Cosa, otro), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
    }

    [Fact]
    public async Task AC_IT011_3_el_esquema_de_autorizacion_debe_ser_bearer()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");

        var basico = await e.EnviarAsync(HttpMethod.Get, Cosa, token: null, cabeceras: ("Authorization", "Basic " + token));
        var sinEsquema = await e.EnviarAsync(HttpMethod.Get, Cosa, token: null, cabeceras: ("Authorization", token));

        Assert.Equal(HttpStatusCode.Unauthorized, basico.Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, sinEsquema.Estado);
    }

    // ---- criterio 3: 403 sin dispositivo (PS-03) ----

    [Fact]
    public async Task AC_IT011_3_PS_03_con_sesion_valida_pero_sin_terminal_conocida_responde_403()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");
        e.Verificador.Conocer("terminal-pendiente-ficticia", new(EscenarioDeSesion.DispositivoId, EscenarioDeSesion.SucursalId, EstadoDeDispositivo.Pendiente));
        e.Verificador.Conocer("terminal-bloqueada-ficticia", new(EscenarioDeSesion.DispositivoId, EscenarioDeSesion.SucursalId, EstadoDeDispositivo.Bloqueado));
        e.Verificador.Conocer("terminal-de-otra-sucursal", new(EscenarioDeSesion.DispositivoId, EscenarioDeSesion.OtraSucursalId, EstadoDeDispositivo.Activo));
        e.Verificador.Conocer("terminal-distinta-ficticia", new(Guid.NewGuid(), EscenarioDeSesion.SucursalId, EstadoDeDispositivo.Activo));

        foreach (var terminal in new string?[]
        {
            null, "terminal-que-nadie-conoce-000000000000", "terminal-pendiente-ficticia", "terminal-bloqueada-ficticia", "terminal-de-otra-sucursal", "terminal-distinta-ficticia",
        })
        {
            var r = await e.EnviarAsync(HttpMethod.Get, Cosa, token, dispositivo: terminal);
            AssertError(r, HttpStatusCode.Forbidden, "acceso-denegado", "core.sesion.dispositivo_no_autorizado");
        }

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);
    }

    [Fact]
    public async Task AC_IT011_3_el_orden_del_canal_es_primero_la_terminal_y_despues_la_sesion()
    {
        using var e = await NuevoEscenarioAsync();

        var sinNada = await e.EnviarAsync(HttpMethod.Get, Cosa, token: null, dispositivo: null);
        var soloTerminal = await e.ObtenerAsync(Cosa, token: null);

        Assert.Equal(HttpStatusCode.Forbidden, sinNada.Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, soloTerminal.Estado);
    }

    // ---- criterio 3: 403 sin permiso ----

    [Fact]
    public async Task AC_IT011_3_con_sesion_pero_sin_el_permiso_responde_403_y_no_dice_cual_falta()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("solo-lee", [ModuloDeCanalPrueba.Leer]);
        await e.CrearUsuarioConRolAsync("nada", []);
        var lee = await e.TokenDeAsync("solo-lee");
        var nada = await e.TokenDeAsync("nada");

        var sinPermiso = await e.ObtenerAsync(Cosa, nada);
        var escribeSoloConLeer = await e.PublicarAsync(Cosa, lee);

        AssertError(sinPermiso, HttpStatusCode.Forbidden, "acceso-denegado", "core.permiso.denegado");
        AssertError(escribeSoloConLeer, HttpStatusCode.Forbidden, "acceso-denegado", "core.permiso.denegado");
        Assert.DoesNotContain("prueba.", sinPermiso.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, lee)).Estado);
    }

    [Fact]
    public async Task AC_IT011_3_una_ruta_que_solo_pide_sesion_deja_pasar_a_quien_no_tiene_permisos_pero_no_a_quien_no_tiene_sesion()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("nada", []);
        var nada = await e.TokenDeAsync("nada");

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/prueba/solo-sesion", nada)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync("/api/v1/prueba/solo-sesion", token: null)).Estado);
    }

    [Fact]
    public async Task AC_IT011_3_una_ruta_marcada_sin_sesion_no_pide_terminal_ni_token()
    {
        using var e = await NuevoEscenarioAsync();

        var libre = await e.EnviarAsync(HttpMethod.Get, "/api/v1/prueba/libre", token: null, dispositivo: null);
        var salud = await e.EnviarAsync(HttpMethod.Get, "/api/v1/core/salud", token: "token-basura", dispositivo: "terminal-basura");

        Assert.Equal(HttpStatusCode.OK, libre.Estado);
        Assert.Equal(HttpStatusCode.OK, salud.Estado);
    }

    // ---- SPEC-CORE-001 §8: los permisos se consultan en cada petición ----

    [Fact]
    public async Task SPEC_CORE_001_8_ADR_010_un_cambio_de_rol_surte_efecto_en_la_peticion_siguiente_con_el_mismo_token()
    {
        using var e = await NuevoEscenarioAsync();
        var (usuario, rol) = await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);

        await e.EjecutarAsync($"DELETE FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{usuario.Id}')");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Cosa, token)).Estado);

        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rol.Id}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);

        await e.EjecutarAsync($"DELETE FROM core_rol_permiso WHERE rol_id = UUID_TO_BIN('{rol.Id}')");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Cosa, token)).Estado);
    }

    [Fact]
    public async Task SPEC_CORE_001_8_un_administrador_que_cambia_los_permisos_de_un_rol_lo_aplica_a_la_siguiente_peticion_de_quien_lo_tiene()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, _, admin) = await e.AdministradorConSesionAsync();
        var (_, rol) = await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);

        var edicion = await e.ReemplazarAsync($"/api/v1/core/roles/{rol.Id}", admin, new { version = rol.Version, nombre = rol.Nombre, permisos = Array.Empty<object>() });

        Assert.Equal(HttpStatusCode.OK, edicion.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Cosa, token)).Estado);
    }

    [Fact]
    public async Task SPEC_CORE_001_6_el_permiso_solo_vale_en_la_sucursal_que_cubre_su_alcance()
    {
        using var e = await NuevoEscenarioAsync();
        // Ana entra por un rol sin permisos aquí; el rol que da el permiso lo tiene en otra sucursal, luego aquí, luego en toda la empresa.
        var (ana, _) = await e.CrearUsuarioConRolAsync("ana", [], TipoDeAlcance.Sucursal);
        var rolConPermiso = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("lee", [new ConcesionSolicitada(ModuloDeCanalPrueba.Leer, null)]), SolicitanteDePrueba.Con([ModuloDeCanalPrueba.Leer]), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        Task<Plataforma.Compartido.Resultado<AsignacionRolDto>> Asignar(TipoDeAlcance tipo, Guid alcance) =>
            e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
                EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, ana.Id, rolConPermiso.Id, tipo, alcance, SolicitanteDePrueba.Con([ModuloDeCanalPrueba.Leer]), OrigenDelCambio.Anonimo, CancellationToken.None));
        var token = await e.TokenDeAsync("ana");

        Assert.True((await Asignar(TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId)).EsCorrecto);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Cosa, token)).Estado);

        Assert.True((await Asignar(TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId)).EsCorrecto);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);
    }

    [Fact]
    public async Task SPEC_CORE_001_6_un_permiso_dado_a_toda_la_empresa_vale_en_cada_una_de_sus_sucursales()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer], TipoDeAlcance.Empresa);

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, await e.TokenDeAsync("ana"))).Estado);
    }

    [Fact]
    public async Task DEC_080_un_rol_de_otra_empresa_asignado_a_mano_con_alcance_de_esta_sucursal_no_da_ningun_permiso()
    {
        using var e = await NuevoEscenarioAsync();
        var (usuario, _) = await e.CrearUsuarioConRolAsync("ana", []);
        var (_, rolAjeno) = await e.CrearUsuarioConRolAsync("dueno-del-rol", [ModuloDeCanalPrueba.Leer], TipoDeAlcance.Empresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.OtraEmpresaId);
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rolAjeno.Id}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        var token = await e.TokenDeAsync("ana");

        var r = await e.ObtenerAsync(Cosa, token);

        AssertError(r, HttpStatusCode.Forbidden, "acceso-denegado", "core.permiso.denegado");
    }

    // ---- paso «módulo habilitado» ----

    [Fact]
    public async Task AC_IT011_3_un_modulo_no_habilitado_responde_403_y_el_canal_lo_consulta_en_cada_ruta()
    {
        using var e = await NuevoEscenarioAsync(s => s.AddScoped<IModulosHabilitados>(_ => new ModulosDeshabilitadosDePrueba("prueba")));
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");

        AssertError(await e.ObtenerAsync(Cosa, token), HttpStatusCode.Forbidden, "acceso-denegado", "core.modulo.deshabilitado");
        AssertError(await e.ObtenerAsync("/api/v1/prueba/solo-sesion", token), HttpStatusCode.Forbidden, "acceso-denegado", "core.modulo.deshabilitado");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/sesiones/permisos", token)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_D_12_con_el_modulo_apagado_solo_pasa_el_GET_marcado_y_sigue_pidiendo_su_permiso()
    {
        using var e = await NuevoEscenarioAsync(s => s.AddScoped<IModulosHabilitados>(_ => new ModulosDeshabilitadosDePrueba("prueba")));
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer, ModuloDeCanalPrueba.Escribir]);
        var token = await e.TokenDeAsync("ana");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();

        // El GET marcado pasa, con la sucursal de la sesión; el de solo sesión marcado también.
        var historial = await e.ObtenerAsync("/api/v1/prueba/historial", token);
        Assert.Equal(HttpStatusCode.OK, historial.Estado);
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), historial.Propiedad("sucursal"));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/prueba/historial-sesion", sinPermisos)).Estado);

        // La marca no salta el permiso, ni la sesión, ni la terminal.
        AssertError(await e.ObtenerAsync("/api/v1/prueba/historial", sinPermisos), HttpStatusCode.Forbidden, "acceso-denegado", "core.permiso.denegado");
        AssertError(await e.ObtenerAsync("/api/v1/prueba/historial", token: null), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.EnviarAsync(HttpMethod.Get, "/api/v1/prueba/historial", token, dispositivo: null)).Estado);

        // Sin marca, el GET se niega; la escritura con el mismo permiso que la lectura marcada, también (H1).
        AssertError(await e.ObtenerAsync(Cosa, token), HttpStatusCode.Forbidden, "acceso-denegado", "core.modulo.deshabilitado");
        AssertError(await e.ObtenerAsync("/api/v1/prueba/solo-sesion", token), HttpStatusCode.Forbidden, "acceso-denegado", "core.modulo.deshabilitado");
        AssertError(await e.PublicarAsync("/api/v1/prueba/historial", token), HttpStatusCode.Forbidden, "acceso-denegado", "core.modulo.deshabilitado");
        AssertError(await e.PublicarAsync(Cosa, token), HttpStatusCode.Forbidden, "acceso-denegado", "core.modulo.deshabilitado");
    }

    [Fact]
    public async Task AC_IT011_3_hasta_que_exista_la_habilitacion_por_modulo_todos_los_modulos_estan_habilitados()
    {
        using var e = await NuevoEscenarioAsync();
        await using var alcance = e.Servicios.CreateAsyncScope();

        var paso = alcance.ServiceProvider.GetRequiredService<IModulosHabilitados>();

        // Desde IT-021 la habilitación es real: un módulo que no está en el catálogo de módulos del producto (de pruebas) se deja pasar.
        Assert.IsType<Plataforma.Core.Aplicacion.Transversales.ModulosHabilitadosPorEmpresa>(paso);
        Assert.True(await paso.EstaHabilitadoAsync("cualquiera", EscenarioDeSesion.SesionDe(Guid.NewGuid()), CancellationToken.None));
    }

    // ---- PS-06 y suspensión (IT-004, menor 3) ----

    [Fact]
    public async Task PS_06_un_usuario_bloqueado_con_sesion_activa_es_rechazado_en_la_siguiente_peticion()
    {
        using var e = await NuevoEscenarioAsync();
        var (usuario, _) = await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);

        await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        AssertError(await e.ObtenerAsync(Cosa, token), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
    }

    [Fact]
    public async Task IT004_menor_3_una_sucursal_suspendida_no_acepta_operaciones_nuevas_en_ninguna_ruta()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var (_, _, admin) = await e.AdministradorConSesionAsync("admin", EscenarioDeSesion.EmpresaId);
        var token = await e.TokenDeAsync("ana");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);

        // Se suspende la sucursal en la que opera Ana, que es también la del administrador: su propia sesión también cae. Por la ruta
        // no se puede (DEC-091, punto 3: no se suspende la sucursal de la propia sesión), así que lo hace el caso de uso, como lo haría
        // un administrador desde otra sucursal.
        var suspension = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(
            EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.Empty, OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.True(suspension.EsCorrecto);
        foreach (var ruta in new[] { Cosa, "/api/v1/prueba/solo-sesion", "/api/v1/core/sesiones/permisos", "/api/v1/core/sucursales" })
        {
            AssertError(await e.ObtenerAsync(ruta, token), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
        }

        AssertError(await e.ObtenerAsync("/api/v1/core/sucursales", admin), HttpStatusCode.Unauthorized, "autenticacion", "core.sesion.no_valida");
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    // ---- BR-CORE-002: el contexto sale de la sesión ----

    [Fact]
    public async Task BR_CORE_002_la_sucursal_sale_de_la_sesion_y_no_de_lo_que_envia_el_cliente()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        var token = await e.TokenDeAsync("ana");

        var r = await e.EnviarAsync(
            HttpMethod.Get,
            $"{Cosa}?sucursalId={EscenarioDeSesion.OtraSucursalId}&empresaId={EscenarioDeSesion.OtraEmpresaId}",
            token,
            cabeceras: [("X-Sucursal", EscenarioDeSesion.OtraSucursalId.ToString()), ("X-Empresa", EscenarioDeSesion.OtraEmpresaId.ToString())]);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(EscenarioDeSesion.SucursalId, r.Cuerpo.GetProperty("sucursal").GetGuid());
    }

    // ---- criterio 10: 404 y 405 con el formato del catálogo ----

    [Theory]
    [InlineData("/api/v1/no-existe")]
    [InlineData("/api/v1/core/no-existe")]
    [InlineData("/")]
    [InlineData("/cualquier/cosa")]
    [InlineData("/api/v1/core/usuarios/no-es-un-identificador")]
    public async Task AC_IT011_10_una_ruta_que_no_existe_responde_404_con_el_formato_de_error_del_catalogo(string ruta)
    {
        using var e = await NuevoEscenarioAsync();

        var sinSesion = await e.EnviarAsync(HttpMethod.Get, ruta, token: null, dispositivo: null);
        var conSesion = await e.ObtenerAsync(ruta, token: null);

        AssertError(sinSesion, HttpStatusCode.NotFound, "no-encontrado", "core.ruta.no_existe");
        AssertError(conSesion, HttpStatusCode.NotFound, "no-encontrado", "core.ruta.no_existe");
    }

    [Theory]
    [InlineData("POST", "/api/v1/core/salud")]
    [InlineData("DELETE", "/api/v1/core/usuarios")]
    [InlineData("PUT", "/api/v1/core/sesiones")]
    [InlineData("DELETE", "/api/v1/core/sucursales/00000000-0000-7000-8000-00000000f003")]
    [InlineData("PATCH", "/api/v1/core/roles")]
    public async Task AC_IT011_10_un_metodo_que_la_ruta_no_admite_responde_405_con_el_formato_de_error_del_catalogo(string metodo, string ruta)
    {
        using var e = await NuevoEscenarioAsync();

        var r = await e.EnviarAsync(new HttpMethod(metodo), ruta, token: null, dispositivo: null);

        AssertError(r, HttpStatusCode.MethodNotAllowed, "metodo-no-permitido", "core.ruta.metodo_no_permitido");
        Assert.NotEmpty(r.Original.Content.Headers.Allow);
    }

    [Fact]
    public async Task AC_IT011_10_una_respuesta_de_error_de_una_ruta_con_su_propio_cuerpo_no_se_sustituye()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, _, admin) = await e.AdministradorConSesionAsync();

        var r = await e.ObtenerAsync($"/api/v1/core/sucursales/{Guid.NewGuid()}", admin);

        AssertError(r, HttpStatusCode.NotFound, "no-encontrado", "core.no_existe");
    }

    // ---- criterio 8: debe cambiar contraseña ----

    [Fact]
    public async Task AC_IT011_8_mientras_deba_cambiar_su_contrasena_solo_pasan_cambiarla_cerrar_sesion_y_ver_sus_permisos()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer, PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar], liberarDelCambioDeContrasena: false);
        var inicio = await e.IniciarCorrectamenteAsync("ana");
        Assert.True(inicio.DebeCambiarContrasena);
        var token = inicio.Tokens.TokenAcceso;

        foreach (var ruta in new[] { Cosa, "/api/v1/prueba/solo-sesion", "/api/v1/core/sucursales", "/api/v1/core/usuarios", "/api/v1/core/roles", "/api/v1/core/permisos", "/api/v1/core/organizacion" })
        {
            AssertError(await e.ObtenerAsync(ruta, token), HttpStatusCode.Forbidden, "acceso-denegado", "core.sesion.debe_cambiar_contrasena");
        }

        AssertError(await e.PublicarAsync("/api/v1/core/sucursales", token, new { codigo = "X", nombre = "X" }), HttpStatusCode.Forbidden, "acceso-denegado", "core.sesion.debe_cambiar_contrasena");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/sesiones/permisos", token)).Estado);

        var otra = (await e.IniciarCorrectamenteAsync("ana")).Tokens.TokenAcceso;
        Assert.Equal(HttpStatusCode.NoContent, (await e.EliminarAsync("/api/v1/core/sesiones", otra)).Estado);
    }

    [Fact]
    public async Task AC_IT011_8_cambiar_la_contrasena_levanta_el_bloqueo_con_el_mismo_token_y_cierra_las_demas_sesiones()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer], liberarDelCambioDeContrasena: false);
        var token = (await e.IniciarCorrectamenteAsync("ana")).Tokens.TokenAcceso;
        var otraSesion = (await e.IniciarCorrectamenteAsync("ana")).Tokens.TokenAcceso;
        const string Nueva = "contrasena-nueva-ficticia-456";

        var mala = await e.PublicarAsync("/api/v1/core/sesiones/contrasena", token, new { contrasenaActual = "contrasena-incorrecta-999", contrasenaNueva = Nueva });
        var debil = await e.PublicarAsync("/api/v1/core/sesiones/contrasena", token, new { contrasenaActual = EscenarioDeSesion.Contrasena, contrasenaNueva = "corta" });

        AssertError(mala, HttpStatusCode.UnprocessableEntity, "regla-negocio", "core.usuario.contrasena_actual_incorrecta");
        AssertError(debil, HttpStatusCode.UnprocessableEntity, "regla-negocio", "core.usuario.contrasena_no_cumple_politica");
        AssertError(await e.ObtenerAsync(Cosa, token), HttpStatusCode.Forbidden, "acceso-denegado", "core.sesion.debe_cambiar_contrasena");

        var buena = await e.PublicarAsync("/api/v1/core/sesiones/contrasena", token, new { contrasenaActual = EscenarioDeSesion.Contrasena, contrasenaNueva = Nueva });

        Assert.Equal(HttpStatusCode.NoContent, buena.Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Cosa, token)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync(Cosa, otraSesion)).Estado);
        Assert.Equal(0, await e.ContarAsync("core_usuario", "debe_cambiar_contrasena = 1"));
        Assert.True(DerivacionDeContrasena.Verificar(Nueva, await e.ConsultarEscalarAsync<string>("SELECT resumen_contrasena FROM core_usuario")));
    }

    [Fact]
    public async Task AC_IT011_8_la_ruta_de_cambiar_la_contrasena_exige_sesion_y_su_cuerpo_valido()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioConRolAsync("ana", [], liberarDelCambioDeContrasena: false);
        var token = (await e.IniciarCorrectamenteAsync("ana")).Tokens.TokenAcceso;

        Assert.Equal(HttpStatusCode.Unauthorized, (await e.PublicarAsync("/api/v1/core/sesiones/contrasena", token: null, new { contrasenaActual = "x", contrasenaNueva = "y" })).Estado);
        var malFormada = await e.EnviarAsync(HttpMethod.Post, "/api/v1/core/sesiones/contrasena", token);
        Assert.Equal(HttpStatusCode.BadRequest, malFormada.Estado);
        Assert.Equal("peticion-mal-formada", malFormada.Tipo);
    }

    // ---- mis permisos ----

    [Fact]
    public async Task SPEC_CORE_001_5_mis_permisos_devuelve_solo_los_de_la_sesion_con_su_limite_y_nada_mas()
    {
        using var e = await NuevoEscenarioAsync();
        await e.SembrarPermisoDePruebaAsync("prueba.descuento.manual", admiteLimite: true);
        var (_, rol) = await e.CrearUsuarioConRolAsync("ana", [ModuloDeCanalPrueba.Leer]);
        await e.CrearUsuarioConRolAsync("beto", [ModuloDeCanalPrueba.Escribir]);
        var (_, rolConLimite) = await e.CrearUsuarioConRolAsync("con-limite", []);
        var admin = await e.AdministradorConSesionAsync("admin", null, "prueba.descuento.manual");
        var edicion = await e.ReemplazarAsync($"/api/v1/core/roles/{rolConLimite.Id}", admin.Token, new
        {
            version = rolConLimite.Version,
            nombre = rolConLimite.Nombre,
            permisos = new[] { new { permiso = "prueba.descuento.manual", limite = 12.5m } },
        });
        Assert.Equal(HttpStatusCode.OK, edicion.Estado);

        var ana = await e.ObtenerAsync("/api/v1/core/sesiones/permisos", await e.TokenDeAsync("ana"));
        var conLimite = await e.ObtenerAsync("/api/v1/core/sesiones/permisos", await e.TokenDeAsync("con-limite"));

        Assert.Equal(["prueba.cosa.leer"], ana.Cuerpo.GetProperty("permisos").EnumerateArray().Select(p => p.GetProperty("permiso").GetString()));
        var concedido = Assert.Single(conLimite.Cuerpo.GetProperty("permisos").EnumerateArray());
        Assert.Equal(12.5m, concedido.GetProperty("limite").GetDecimal());
        Assert.Equal(["permisos", "modulosDeLaPc"], ana.Cuerpo.EnumerateObject().Select(p => p.Name));
        Assert.NotEqual(Guid.Empty, rol.Id);
    }

    // ---- toda ruta pasa por el canal ----

    // Rutas que exigen además un segundo permiso que comprueba el caso de uso. Metodo y Patron como en RutaDeLaApi (plantilla de la ruta).
    private static readonly Dictionary<(string Metodo, string Patron), string> SegundoPermisoPorRuta = new()
    {
        [("POST", "/api/v1/pos/ventas")] = "ven.venta.crear", // Cobrar exige pos.cobro.registrar y, además, vender (ven.venta.crear).
        // Cotizaciones de proveedor (IT-400, SPEC-COM-002 §5.2): com.compra.registrar en la ruta y cat.costo.consultar en el caso de uso (escribir o leer un costo). Descartar solo pide el primero.
        [("POST", "/api/v1/com/cotizaciones-proveedor")] = "cat.costo.consultar",
        [("GET", "/api/v1/com/cotizaciones-proveedor")] = "cat.costo.consultar",
        [("GET", "/api/v1/com/cotizaciones-proveedor/comparacion")] = "cat.costo.consultar",
        [("GET", "/api/v1/com/cotizaciones-proveedor/{id:guid}")] = "cat.costo.consultar",
        // Orden de compra (IT-404, SPEC-COM-002 §5.3): com.compra.registrar en la ruta; escribir un costo (alta y cambio) y confirmar (el 428 lleva el importe) exigen además cat.costo.consultar. Las lecturas no: omiten los costos.
        [("POST", "/api/v1/com/ordenes")] = "cat.costo.consultar",
        [("PUT", "/api/v1/com/ordenes/{id:guid}")] = "cat.costo.consultar",
        [("POST", "/api/v1/com/ordenes/{id:guid}/confirmar")] = "cat.costo.consultar",
    };

    private sealed record RutaDeLaApi(string Metodo, string Patron, AccesoRuta Acceso)
    {
        /// <summary>Cada marcador con un valor que su restricción acepta: los numéricos (<c>:long</c>, <c>:int</c>; IT-704), un número; los demás, el id.</summary>
        public string Url(Guid id) => System.Text.RegularExpressions.Regex.Replace(
            Patron, @"\{[^}]+\}", m => m.Value.EndsWith(":long}", StringComparison.Ordinal) || m.Value.EndsWith(":int}", StringComparison.Ordinal) ? "1" : id.ToString());

        public override string ToString() => $"{Metodo} {Patron}";
    }

    private static List<RutaDeLaApi> RutasDeLaApi(EscenarioDeSesion e) =>
    [
        .. e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(r => (r.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(m => new RutaDeLaApi(m, r.RoutePattern.RawText!, r.Metadata.GetMetadata<MetadatoAcceso>()!.Acceso))),
    ];

    [Fact]
    public async Task AC_IT011_3_las_unicas_rutas_sin_sesion_son_las_tres_conocidas_y_las_demas_declaran_sesion_o_permiso()
    {
        using var e = await NuevoEscenarioAsync();

        var rutas = RutasDeLaApi(e);

        // Cuántas rutas tiene cada módulo ya no es un total global: cada módulo lo declara en Pruebas/Arquitectura/Cuentas (IT-037). Aquí solo se exige que toda ruta
        // sea de un módulo cargado y que todas pasen por el canal.
        var codigos = Plataforma.Anfitrion.Sucursal.ModulosDeSucursal.Todos.Select(m => m.Declaracion.Codigo).Append("prueba").ToList();
        Assert.NotEmpty(rutas);
        Assert.All(rutas, r => Assert.Contains(codigos, c => r.Patron.StartsWith($"/api/v1/{c}/", StringComparison.Ordinal)));
        var sinSesion = rutas.Where(r => r.Acceso.SinSesion).Select(r => r.ToString()).Where(r => !r.Contains("/api/v1/prueba/", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
        // Las tres de CORE y, desde IT-018, la activación y el desafío de SYN: la PC todavía no tiene sesión (SPEC-SYN-001 §9).
        Assert.Equal(["GET /api/v1/core/salud", "GET /api/v1/syn/activacion/movil/{ficha}", "GET /api/v1/syn/equipo", "POST /api/v1/core/sesiones", "POST /api/v1/core/sesiones/renovar", "POST /api/v1/syn/activacion", "POST /api/v1/syn/activacion/equipo", "POST /api/v1/syn/activacion/movil", "POST /api/v1/syn/desafios"], sinSesion);
        Assert.All(rutas.Where(r => !r.Acceso.SinSesion), r => Assert.True(r.Acceso.SoloSesion || !string.IsNullOrWhiteSpace(r.Acceso.Permiso), r.ToString()));
    }

    [Fact]
    public async Task AC_IT011_3_ninguna_ruta_protegida_se_ejecuta_sin_terminal_sin_sesion_o_sin_su_permiso()
    {
        using var e = await NuevoEscenarioAsync();
        var rutas = RutasDeLaApi(e).Where(r => !r.Acceso.SinSesion).ToList();
        var sinPermisos = (await e.UsuarioSinPermisosConSesionAsync()).Token;
        var porPermiso = new Dictionary<string, string>();
        foreach (var permiso in rutas.Select(r => r.Acceso.Permiso).Where(p => p is not null).Distinct().Order(StringComparer.Ordinal))
        {
            var nombre = "solo-" + permiso!.Replace('.', '-');
            await e.CrearUsuarioConRolAsync(nombre, [permiso]);
            porPermiso[permiso] = await e.TokenDeAsync(nombre);
        }

        // Con los dos permisos de cada ruta de la tabla: el segundo lo comprueba el caso de uso, no el canal.
        var conLosDos = new Dictionary<(string Metodo, string Patron), string>();
        var usuariosDeDos = new HashSet<string>();
        foreach (var (clave, segundo) in SegundoPermisoPorRuta)
        {
            var principal = rutas.Single(r => r.Metodo == clave.Metodo && r.Patron == clave.Patron).Acceso.Permiso!;
            var nombre = "dos-" + principal.Replace('.', '-') + "-" + segundo.Replace('.', '-');
            if (!usuariosDeDos.Contains(nombre))
            {
                await e.CrearUsuarioConRolAsync(nombre, [principal, segundo]);
                usuariosDeDos.Add(nombre);
            }

            conLosDos[clave] = await e.TokenDeAsync(nombre);
        }

        foreach (var ruta in rutas)
        {
            var url = ruta.Url(Guid.NewGuid());
            var metodo = new HttpMethod(ruta.Metodo);
            var clave = (ruta.Metodo, ruta.Patron);
            var tieneSegundo = SegundoPermisoPorRuta.ContainsKey(clave);

            // 1. Sin terminal ni token: 403.
            var sinNada = await e.EnviarAsync(metodo, url, token: null, dispositivo: null);
            Assert.True(sinNada.Estado == HttpStatusCode.Forbidden, $"{ruta}: sin terminal debía dar 403 y dio {(int)sinNada.Estado}.");

            // 2. Con terminal y sin token: 401.
            var sinToken = await e.EnviarAsync(metodo, url, token: null);
            Assert.True(sinToken.Estado == HttpStatusCode.Unauthorized, $"{ruta}: sin token debía dar 401 y dio {(int)sinToken.Estado}.");

            // 3. Con sesión pero sin el permiso: 403 de permiso. Cada ruta con permiso rechaza a quien tiene solo los demás.
            if (ruta.Acceso.Permiso is { } exigido)
            {
                foreach (var (permiso, token) in porPermiso.Where(p => p.Key != exigido).Append(new("(ninguno)", sinPermisos)))
                {
                    var respuesta = await e.EnviarAsync(metodo, url, token);
                    Assert.True(
                        respuesta.Estado == HttpStatusCode.Forbidden && respuesta.Codigo == "core.permiso.denegado",
                        $"{ruta}: con solo '{permiso}' debía dar 403 core.permiso.denegado y dio {(int)respuesta.Estado} {respuesta.Codigo}.");
                }

                // 3b. Con solo su permiso, una ruta con segundo permiso se rechaza en el caso de uso: 403 de permiso.
                if (tieneSegundo)
                {
                    var soloSuPermiso = await e.EnviarAsync(metodo, url, porPermiso[exigido]);
                    Assert.True(
                        soloSuPermiso.Estado == HttpStatusCode.Forbidden && soloSuPermiso.Codigo == "core.permiso.denegado",
                        $"{ruta}: con solo '{exigido}' debía dar 403 core.permiso.denegado y dio {(int)soloSuPermiso.Estado} {soloSuPermiso.Codigo}.");
                }

                // 4. Con su permiso la ruta se ejecuta: ni 401 ni 403 ni 405 ni 500.
                var conPermiso = await e.EnviarAsync(metodo, url, tieneSegundo ? conLosDos[clave] : porPermiso[exigido]);
                Assert.True(
                    conPermiso.Estado is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.MethodNotAllowed or HttpStatusCode.InternalServerError),
                    $"{ruta}: con su permiso dio {(int)conPermiso.Estado}: {conPermiso.Texto}");
            }
        }
    }
}
