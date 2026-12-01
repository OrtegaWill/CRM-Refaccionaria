using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>Generador de contraseñas temporales que entrega, en orden, las que la prueba le dé (y cuenta cuántas pidieron).</summary>
public sealed class GeneradorDeTemporalesDePrueba(params string[] secuencia) : IGeneradorDeContrasenaTemporal
{
    private readonly Queue<string> _cola = new(secuencia);

    public int Llamadas { get; private set; }

    public string Generar()
    {
        Llamadas++;
        return _cola.Dequeue();
    }
}

/// <summary>
/// Política de acceso completa (IT-015; DEC-085, DEC-088, DEC-091, DEC-099), por HTTP y por los casos de uso, contra MySQL 8.4 real y
/// los guiones reales. Los bloqueos y la vida de la sesión se prueban con un reloj falso. Los datos son ficticios.
/// </summary>
public sealed class PoliticaDeAccesoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Base = "/api/v1/core";
    private const string Usuarios = Base + "/usuarios";
    private const string Sesiones = Base + "/sesiones";
    private const string TerminalDeB = "terminal-de-la-empresa-b-ficticia";

    /// <summary>Una contraseña que cumple la política: ocho caracteres, sin el nombre y fuera de la lista de comunes.</summary>
    private const string Buena = "Kd7qPw2x";

    private static readonly string[] PermisosDeAdministrador =
        [PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar];

    private static string DeUsuario(Guid id, string accion = "") => $"{Usuarios}/{id}{accion}";

    /// <summary>
    /// Escenario con un administrador de la empresa uno ya con sesión. Con <paramref name="politicaReal"/> se aplican los valores
    /// reales de DEC-085 (4 a 8 caracteres) después de crear a los administradores, que usan contraseñas largas de prueba.
    /// </summary>
    private async Task<(EscenarioDeSesion E, UsuarioDto Admin, string Token)> NuevoAsync(bool politicaReal = false, Action<IServiceCollection>? servicios = null)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: servicios);
        var (admin, _, token) = await e.AdministradorConSesionAsync();
        // Quienes las pruebas necesitan además del administrador se crean antes de aplicar la política real, que no admite las
        // contraseñas largas de prueba: un administrador de la empresa dos (con su terminal) y alguien sin permisos.
        e.Verificador.Conocer(TerminalDeB, new(Guid.NewGuid(), EscenarioDeSesion.SucursalDeOtraEmpresaId, EstadoDeDispositivo.Activo));
        await e.CrearAdministradorAsync("admin-b", EscenarioDeSesion.OtraEmpresaId);
        await e.LiberarDelCambioDeContrasenaAsync((await e.CrearUsuarioAsync("sin-permisos")).Id);
        if (politicaReal)
        {
            e.AplicarPoliticaReal();
        }

        return (e, admin, token);
    }

    /// <summary>
    /// Da de alta por HTTP. Con <paramref name="conAcceso"/> el usuario recibe además un rol sin permisos en la sucursal, para poder
    /// iniciar sesión (sin ninguna asignación, el inicio de sesión se rechaza); sin él queda sin asignaciones.
    /// </summary>
    private static async Task<Guid> AltaAsync(EscenarioDeSesion e, string token, string acceso, string contrasena = Buena, bool conAcceso = true)
    {
        var r = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = acceso, nombre = "Persona " + acceso });
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var id = r.Cuerpo.GetProperty("id").GetGuid();
        // El servidor entrega una temporal al azar; la prueba la cambia por una conocida, dejando el resto de la cuenta como nació.
        await e.EjecutarAsync($"UPDATE core_usuario SET resumen_contrasena = '{DerivacionDeContrasena.Derivar(contrasena, 1000)}' WHERE id = UUID_TO_BIN('{id}')");
        if (conAcceso)
        {
            var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
                EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("rol-" + acceso, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
            var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
                EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId, SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None));
            Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        }

        return id;
    }

    private static void AssertPolitica(RespuestaHttp r, string campo, params string[] reglas)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("regla-negocio", r.Tipo);
        Assert.Equal("core.usuario.contrasena_no_cumple_politica", r.Codigo);
        Assert.Equal(
            reglas,
            r.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d =>
            {
                Assert.Equal(campo, d.GetProperty("campo").GetString());
                return d.GetProperty("mensaje").GetString();
            }));
    }

    private static async Task<string> TokenAnaAsync(EscenarioDeSesion e) => (await e.IniciarCorrectamenteAsync("ana", Buena)).Tokens.TokenAcceso;

    private static async Task<string> TokenDeTerminalDeBAsync(EscenarioDeSesion e) =>
        (await e.IniciarAsync("admin-b", dispositivo: TerminalDeB)).Valor.Sesion!.Tokens.TokenAcceso;

    // ---- criterio 2: la política, regla por regla, en el alta, el cambio y el restablecimiento ----

    [Theory]
    [InlineData("abc", "largo")]
    [InlineData("123456789", "largo")]
    [InlineData("Ana-K7q", "contiene-usuario")]
    [InlineData("ANA-k7Qx", "contiene-usuario")]
    [InlineData("PASSWORD", "comun")]
    [InlineData("Hola1234", "comun")]
    public async Task AC_IT015_2_el_alta_con_una_contrasena_elegida_rechaza_cada_regla_y_no_guarda_nada(string contrasena, string regla)
    {
        var (e, _, _) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var antes = await e.ContarAsync("core_usuario");

        var r = await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, "ana", "Ana Ficticia", contrasena, OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.Equal("core.usuario.contrasena_no_cumple_politica", r.Error!.Codigo);
        Assert.Equal([regla], r.Error.Detalle.Select(d => d.Mensaje));
        Assert.Equal(antes, await e.ContarAsync("core_usuario"));
    }

    [Fact]
    public async Task AC_IT015_2_el_alta_por_http_genera_la_temporal_que_cumple_la_politica_la_muestra_una_vez_y_vence_en_48_horas()
    {
        var generador = new GeneradorDeTemporalesDePrueba("abc", "xxanaxxx", "password", "Hn6vWp3s");
        var (e, _, token) = await NuevoAsync(politicaReal: true, servicios: s => s.AddSingleton<IGeneradorDeContrasenaTemporal>(generador));
        using var _ = e;

        var r = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = "ana", nombre = "Ana Ficticia" });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal("Hn6vWp3s", r.Cuerpo.GetProperty("contrasenaTemporal").GetString());
        Assert.Equal(4, generador.Llamadas);
        Assert.Equal(e.Reloj.Ahora.AddHours(48), r.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        Assert.Equal("no-store", r.Original.Headers.CacheControl?.ToString());
        var id = r.Cuerpo.GetProperty("id").GetGuid();
        Assert.DoesNotContain("Hn6vWp3s", await e.VolcarAsync("core_usuario"), StringComparison.Ordinal);
        Assert.Equal(48, await e.ConsultarEscalarAsync<long>($"SELECT TIMESTAMPDIFF(HOUR, creado_en, contrasena_temporal_vence_en) FROM core_usuario WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(EscenarioDeSesion.EmpresaId.ToString(), await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(empresa_origen_id) FROM core_usuario WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{id}') AND debe_cambiar_contrasena = 1"));
    }

    [Fact]
    public async Task AC_IT015_2_el_alta_por_http_rechaza_una_contrasena_en_el_cuerpo_y_no_guarda_nada()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var antes = await e.ContarAsync("core_usuario");

        var r = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = "ana", nombre = "Ana Ficticia", contrasena = Buena });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        Assert.Equal(antes, await e.ContarAsync("core_usuario"));
    }

    [Theory]
    [InlineData("abc", "largo")]
    [InlineData("Ana-K7q", "contiene-usuario")]
    [InlineData("12345678", "comun")]
    [InlineData(Buena, "repetida")]
    public async Task AC_IT015_2_el_cambio_rechaza_cada_regla_con_su_detalle_y_no_cambia_la_contrasena(string nueva, string regla)
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        await AltaAsync(e, token, "ana");
        var tokenAna = await TokenAnaAsync(e);
        var antes = await e.ConsultarEscalarAsync<string>("SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = 'ana'");

        var r = await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = Buena, contrasenaNueva = nueva });

        AssertPolitica(r, "contrasenaNueva", regla);
        Assert.Equal(antes, await e.ConsultarEscalarAsync<string>("SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = 'ana'"));
    }

    [Fact]
    public async Task AC_IT015_2_el_cambio_no_repite_ni_la_actual_ni_la_anterior_y_se_compara_con_la_derivacion()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        await AltaAsync(e, token, "ana");
        var tokenAna = await TokenAnaAsync(e);
        const string Segunda = "Zq4mTr8w";
        const string Tercera = "Hn6vWp3s";

        Assert.Equal(HttpStatusCode.NoContent, (await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = Buena, contrasenaNueva = Segunda })).Estado);
        var volverALaAnterior = await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = Segunda, contrasenaNueva = Buena });
        var quedarseConLaActual = await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = Segunda, contrasenaNueva = Segunda });
        var otra = await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = Segunda, contrasenaNueva = Tercera });

        AssertPolitica(volverALaAnterior, "contrasenaNueva", "repetida");
        AssertPolitica(quedarseConLaActual, "contrasenaNueva", "repetida");
        Assert.Equal(HttpStatusCode.NoContent, otra.Estado);
        var volcado = await e.VolcarAsync("core_usuario");
        Assert.DoesNotContain(Segunda, volcado, StringComparison.Ordinal);
        Assert.DoesNotContain(Tercera, volcado, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT015_2_la_regla_repetida_no_sirve_para_adivinar_la_contrasena_actual_sin_contar_el_fallo()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        await AltaAsync(e, token, "ana");
        var tokenAna = await TokenAnaAsync(e);

        // Con la actual equivocada, la respuesta es la de la actual equivocada y cuenta como fallo: nunca «repetida».
        var r = await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = "Zq4mTr8w", contrasenaNueva = Buena });

        Assert.Equal("core.usuario.contrasena_actual_incorrecta", r.Codigo);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario WHERE nombre_acceso = 'ana'"));
    }

    [Fact]
    public async Task AC_IT015_2_el_restablecimiento_genera_una_temporal_que_cumple_las_cuatro_reglas_y_pide_otra_si_no()
    {
        var generador = new GeneradorDeTemporalesDePrueba("abc", "xxanaxxx", "password", "Zq4mTr8w", Buena, "Hn6vWp3s");
        var (e, _, token) = await NuevoAsync(politicaReal: true, servicios: s => s.AddSingleton<IGeneradorDeContrasenaTemporal>(generador));
        using var _ = e;
        var ana = await AltaAsync(e, token, "ana");
        // Con una contraseña propia y una anterior, para que «repetida» valga contra las dos.
        var tokenAna = await TokenAnaAsync(e);
        await e.PublicarAsync($"{Sesiones}/contrasena", tokenAna, new { contrasenaActual = Buena, contrasenaNueva = "Zq4mTr8w" });

        var r = await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("Hn6vWp3s", r.Cuerpo.GetProperty("contrasenaTemporal").GetString());
        // 1: largo, 2: contiene el usuario, 3: común, 4: la actual, 5: la anterior, 6: la buena.
        Assert.Equal(6, generador.Llamadas);
    }

    [Fact]
    public async Task AC_IT015_2_la_contrasena_temporal_real_son_ocho_caracteres_aleatorios_distintos_cada_vez()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var ana = await AltaAsync(e, token, "ana");
        var vistas = new HashSet<string>();

        for (var i = 0; i < 5; i++)
        {
            var r = await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token);
            var temporal = r.Cuerpo.GetProperty("contrasenaTemporal").GetString()!;
            Assert.Equal(8, temporal.Length);
            vistas.Add(temporal);
        }

        Assert.Equal(5, vistas.Count);
    }

    // ---- criterio 3: el restablecimiento ----

    [Fact]
    public async Task AC_IT015_3_restablecer_responde_200_con_la_temporal_una_sola_vez_cierra_las_sesiones_y_marca_el_cambio_pendiente()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var ana = await AltaAsync(e, token, "ana");
        var viejo1 = await TokenAnaAsync(e);
        var viejo2 = await TokenAnaAsync(e);
        await e.LiberarDelCambioDeContrasenaAsync(ana);

        var r = await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("no-store", r.Original.Headers.CacheControl?.ToString());
        Assert.Equal(["contrasenaTemporal", "venceEn"], r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var temporal = r.Cuerpo.GetProperty("contrasenaTemporal").GetString()!;
        Assert.Equal(8, temporal.Length);
        Assert.Equal(e.Reloj.Ahora.AddHours(48), r.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());

        // No queda en claro en ninguna parte de la base.
        Assert.DoesNotContain(temporal, await e.VolcarAsync("core_usuario") + await e.VolcarAsync("core_sesion"), StringComparison.Ordinal);
        // Las dos sesiones de Ana se cerraron con el motivo del restablecimiento; el administrador conserva la suya.
        Assert.Equal(2, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'contrasena_restablecida'"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync($"{Sesiones}/permisos", viejo1)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync($"{Sesiones}/permisos", viejo2)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Usuarios, token)).Estado);
        // La cuenta queda pendiente de cambio: la vieja ya no sirve, la temporal sí, y solo para cambiarla.
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana", Buena)).Valor.Rechazo);
        var nueva = await e.IniciarCorrectamenteAsync("ana", temporal);
        Assert.True(nueva.DebeCambiarContrasena);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Usuarios, nueva.Tokens.TokenAcceso)).Estado);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await e.PublicarAsync($"{Sesiones}/contrasena", nueva.Tokens.TokenAcceso, new { contrasenaActual = temporal, contrasenaNueva = "Zq4mTr8w" })).Estado);
    }

    [Fact]
    public async Task AC_IT015_3_la_temporal_vencida_da_el_401_de_siempre_y_solo_el_administrador_la_restablece_otra_vez()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var ana = await AltaAsync(e, token, "ana");
        var temporal = (await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token)).Cuerpo.GetProperty("contrasenaTemporal").GetString()!;

        e.Reloj.Avanzar(TimeSpan.FromHours(48).Subtract(TimeSpan.FromSeconds(1)));
        var aTiempo = await e.IniciarAsync("ana", temporal);
        Assert.Equal(RechazoDeInicio.Ninguno, aTiempo.Valor.Rechazo);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        var vencida = await e.PostAsync(Sesiones, new { nombreAcceso = "ana", contrasena = temporal });

        Assert.Equal(HttpStatusCode.Unauthorized, vencida.StatusCode);
        var cuerpo = await EscenarioDeSesion.LeerJsonAsync(vencida);
        Assert.Equal("core.sesion.credenciales_o_acceso_no_validos", cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'contrasena_temporal_vencida'"));
        // Una temporal vencida no es un fallo de contraseña: no cuenta para el bloqueo.
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario WHERE nombre_acceso = 'ana'"));

        var tokenAdmin = await e.TokenDeAsync("admin");
        var otra = (await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), tokenAdmin)).Cuerpo.GetProperty("contrasenaTemporal").GetString()!;
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana", otra)).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT015_3_el_alta_tambien_vence_a_las_48_horas()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        await AltaAsync(e, token, "ana");

        e.Reloj.Avanzar(TimeSpan.FromHours(48));

        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana", Buena)).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT015_3_la_sesion_abierta_con_una_temporal_deja_de_valer_cuando_la_temporal_vence()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        await AltaAsync(e, token, "ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana", Buena);
        Assert.True((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);

        e.Reloj.Avanzar(TimeSpan.FromMinutes(14));
        Assert.True((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        e.Reloj.Avanzar(TimeSpan.FromHours(48));

        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT015_3_otra_empresa_recibe_404_al_restablecer_y_quien_no_administra_o_no_existe_el_usuario_tambien_falla()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var ana = await AltaAsync(e, token, "ana");
        var tokenB = await TokenDeTerminalDeBAsync(e);
        var sinPermisos = await e.TokenDeAsync("sin-permisos");
        await e.PublicarAsync(DeUsuario(ana, "/desactivar"), token);

        var deB = await e.EnviarAsync(HttpMethod.Post, DeUsuario(ana, "/restablecer-contrasena"), tokenB, new { }, TerminalDeB);
        var sin = await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), sinPermisos);
        var inexistente = await e.PublicarAsync(DeUsuario(Guid.NewGuid(), "/restablecer-contrasena"), token);
        var desactivado = await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token);

        Assert.Equal(HttpStatusCode.NotFound, deB.Estado);
        Assert.Equal("core.no_existe", deB.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, sin.Estado);
        Assert.Equal("core.permiso.denegado", sin.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal(HttpStatusCode.Conflict, desactivado.Estado);
        Assert.Equal(0, await e.ContarAsync("core_usuario", "debe_cambiar_contrasena = 1 AND estado = 'activo'"));
    }

    [Fact]
    public async Task AC_IT015_3_restablecer_libera_una_cuenta_bloqueada_por_intentos_y_deja_en_paz_un_bloqueo_de_administrador()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var ana = await AltaAsync(e, token, "ana");
        var beto = await AltaAsync(e, token, "beto");
        await e.PublicarAsync(DeUsuario(beto, "/bloquear"), token);
        for (var ciclo = 0; ciclo < 3; ciclo++)
        {
            for (var i = 0; i < 5; i++)
            {
                await e.IniciarAsync("ana", "incorrecta-1");
            }

            e.Reloj.Avanzar(TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos + 1));
        }

        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_usuario WHERE id = UUID_TO_BIN('{ana}')"));
        token = await e.TokenDeAsync("admin");

        var deAna = await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token);
        var deBeto = await e.PublicarAsync(DeUsuario(beto, "/restablecer-contrasena"), token);

        Assert.Equal(HttpStatusCode.OK, deAna.Estado);
        Assert.Equal(HttpStatusCode.OK, deBeto.Estado);
        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_usuario WHERE id = UUID_TO_BIN('{ana}')"));
        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_usuario WHERE id = UUID_TO_BIN('{beto}')"));
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana", deAna.Cuerpo.GetProperty("contrasenaTemporal").GetString()!)).Valor.Rechazo);
    }

    // ---- criterio 4: bloqueos, con reloj falso ----

    private static async Task FallarAsync(EscenarioDeSesion e, string acceso, int veces)
    {
        for (var i = 0; i < veces; i++)
        {
            Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync(acceso, "incorrecta-1")).Valor.Rechazo);
        }
    }

    [Fact]
    public async Task AC_IT015_4_el_quinto_fallo_bloquea_quince_minutos_y_queda_el_registro_con_usuario_hora_y_terminal()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        var ana = await e.CrearUsuarioAsync("ana");

        await FallarAsync(e, "ana", 4);
        Assert.Equal(0, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_temporal_aplicado'"));
        await FallarAsync(e, "ana", 1);

        // Con la cuenta bloqueada, ni la contraseña correcta entra.
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_temporal_aplicado'"));
        Assert.Equal(1, await e.ContarAsync(
            "core_sesion",
            $"motivo = 'bloqueo_temporal_aplicado' AND estado = 'rechazada' AND usuario_id = UUID_TO_BIN('{ana.Id}') AND dispositivo_id = UUID_TO_BIN('{EscenarioDeSesion.DispositivoId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        Assert.Equal(
            e.Reloj.Ahora.UtcDateTime,
            DateTime.SpecifyKind(await e.ConsultarEscalarAsync<DateTime>("SELECT creado_en FROM core_sesion WHERE motivo = 'bloqueo_temporal_aplicado'"), DateTimeKind.Utc));

        e.Reloj.Avanzar(TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos).Subtract(TimeSpan.FromSeconds(1)));
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT015_4_un_acceso_correcto_reinicia_el_contador_de_fallos_seguidos()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");

        await FallarAsync(e, "ana", 4);
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
        await FallarAsync(e, "ana", 4);

        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(0, await e.ContarAsync("core_sesion", "motivo LIKE 'bloqueo%'"));
    }

    [Fact]
    public async Task AC_IT015_4_el_tercer_bloqueo_del_dia_exige_al_administrador_y_el_desbloqueo_lo_libera()
    {
        var (e, _, token) = await NuevoAsync();
        using var _ = e;
        var ana = await e.CrearUsuarioAsync("ana");
        var paso = TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos + 1);

        await FallarAsync(e, "ana", 5);
        e.Reloj.Avanzar(paso);
        await FallarAsync(e, "ana", 5);
        e.Reloj.Avanzar(paso);
        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
        await FallarAsync(e, "ana", 5);

        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.Equal(2, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_temporal_aplicado'"));
        Assert.Equal(1, await e.ContarAsync("core_sesion", $"motivo = 'bloqueo_exige_administrador' AND usuario_id = UUID_TO_BIN('{ana.Id}') AND dispositivo_id IS NOT NULL"));
        // Esperar no lo libera, ni siquiera un rato largo del mismo día.
        e.Reloj.Avanzar(TimeSpan.FromHours(3));
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);

        token = await e.TokenDeAsync("admin");
        var libera = await e.PublicarAsync(DeUsuario(ana.Id, "/desbloquear"), token);

        Assert.Equal(HttpStatusCode.OK, libera.Estado);
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT bloqueos_del_dia FROM core_usuario WHERE nombre_acceso = 'ana'"));
        // Con los contadores en cero, vuelve a tener cinco intentos y no se bloquea al primer fallo.
        await FallarAsync(e, "ana", 4);
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT015_4_el_dia_se_cuenta_en_la_zona_horaria_de_la_empresa_y_no_en_utc()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        await e.CrearUsuarioAsync("ana");
        // En UTC los cuatro bloqueos caen el 30 de noviembre; en la Ciudad de México, el primero es del 29 y los otros tres del 30.
        var horas = new[]
        {
            new DateTimeOffset(2026, 11, 30, 3, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 30, 7, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 30, 7, 30, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero),
        };

        for (var i = 0; i < 3; i++)
        {
            e.Reloj.Ahora = horas[i];
            await FallarAsync(e, "ana", 5);
        }

        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT bloqueos_del_dia FROM core_usuario WHERE nombre_acceso = 'ana'"));

        e.Reloj.Ahora = horas[3];
        await FallarAsync(e, "ana", 5);

        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
    }

    [Fact]
    public async Task AC_IT015_4_el_bloqueo_es_por_cuenta_y_no_por_terminal_ni_por_otra_cuenta()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");
        await e.CrearUsuarioAsync("beto");

        await FallarAsync(e, "ana", 5);

        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("beto")).Valor.Rechazo);
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    [Fact]
    public async Task DEC_099_10_reactivar_a_un_usuario_reinicia_su_contador_y_su_bloqueo_temporal()
    {
        var (e, _, token) = await NuevoAsync();
        using var _ = e;
        var ana = await e.CrearUsuarioAsync("ana");
        await FallarAsync(e, "ana", 5);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT bloqueos_del_dia FROM core_usuario WHERE nombre_acceso = 'ana'"));

        await e.PublicarAsync(DeUsuario(ana.Id, "/desactivar"), token);
        var reactiva = await e.PublicarAsync(DeUsuario(ana.Id, "/reactivar"), token);

        Assert.Equal(HttpStatusCode.OK, reactiva.Estado);
        Assert.Equal(0, await e.ContarAsync("core_usuario", "nombre_acceso = 'ana' AND (intentos_fallidos <> 0 OR bloqueos_del_dia <> 0 OR bloqueado_hasta IS NOT NULL)"));
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    // ---- criterio 5: alcance para administrar ----

    [Fact]
    public async Task AC_IT015_5_un_administrador_de_una_sola_sucursal_recibe_403_en_las_tres_areas_y_el_de_toda_la_empresa_pasa()
    {
        var (e, _, tokenEmpresa) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioConRolAsync("de-sucursal", PermisosDeAdministrador, TipoDeAlcance.Sucursal);
        var tokenSucursal = await e.TokenDeAsync("de-sucursal");

        foreach (var ruta in new[] { Usuarios, $"{Base}/roles", $"{Base}/sucursales" })
        {
            var denegado = await e.ObtenerAsync(ruta, tokenSucursal);
            Assert.Equal(HttpStatusCode.Forbidden, denegado.Estado);
            Assert.Equal("core.permiso.denegado", denegado.Codigo);
            Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, tokenEmpresa)).Estado);
        }

        // Los permisos propios que la sesión informa tampoco incluyen los tres.
        var permisos = (await e.ObtenerAsync($"{Sesiones}/permisos", tokenSucursal)).Cuerpo.GetProperty("permisos").EnumerateArray().Select(p => p.GetProperty("permiso").GetString());
        Assert.Empty(permisos.Intersect(PermisosDeAdministrador));
    }

    [Fact]
    public async Task AC_IT015_5_asignar_un_alcance_mayor_que_el_propio_da_422_y_uno_igual_o_menor_pasa()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        var (deSucursal, _) = await e.CrearUsuarioConRolAsync("de-sucursal", PermisosDeAdministrador, TipoDeAlcance.Sucursal);
        var ana = await e.CrearUsuarioAsync("ana", alcance: null);
        var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("operador", null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var origen = new OrigenDelCambio(deSucursal.Id, EscenarioDeSesion.DispositivoId);

        Task<Plataforma.Compartido.Resultado<AsignacionRolDto>> Asignar(TipoDeAlcance tipo, Guid alcance) =>
            e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
                EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, ana.Id, rol.Id, tipo, alcance, SolicitanteDePrueba.Total, origen, CancellationToken.None));

        var aLaEmpresa = await Asignar(TipoDeAlcance.Empresa, EscenarioDeSesion.EmpresaId);
        var aOtraSucursal = await Asignar(TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId);
        var aLaPropia = await Asignar(TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);

        Assert.Equal("core.asignacion.alcance_excede_el_propio", aLaEmpresa.Error!.Codigo);
        Assert.Equal("core.asignacion.alcance_excede_el_propio", aOtraSucursal.Error!.Codigo);
        Assert.True(aLaPropia.EsCorrecto, aLaPropia.Error?.Mensaje);
        Assert.Equal(1, await e.ContarAsync("core_asignacion_rol", $"usuario_id = UUID_TO_BIN('{ana.Id}')"));
    }

    // ---- criterio 6: usuarios sin asignaciones ----

    [Fact]
    public async Task AC_IT015_6_otra_empresa_no_ve_restablece_ni_asigna_a_un_usuario_sin_asignaciones_y_la_propia_si()
    {
        var (e, _, token) = await NuevoAsync(politicaReal: true);
        using var _ = e;
        var tokenB = await TokenDeTerminalDeBAsync(e);
        var rolB = (await e.EnviarAsync(HttpMethod.Get, $"{Base}/roles", tokenB, dispositivo: TerminalDeB)).Cuerpo.GetProperty("datos").EnumerateArray().First(r => !r.GetProperty("esSemilla").GetBoolean()).GetProperty("id").GetGuid();
        var ana = await AltaAsync(e, token, "ana", Buena, conAcceso: false);

        Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync(HttpMethod.Get, DeUsuario(ana), tokenB, dispositivo: TerminalDeB)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync(HttpMethod.Post, DeUsuario(ana, "/restablecer-contrasena"), tokenB, new { }, TerminalDeB)).Estado);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await e.EnviarAsync(HttpMethod.Post, DeUsuario(ana, "/asignaciones"), tokenB, new { rolId = rolB, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.OtraEmpresaId }, TerminalDeB)).Estado);
        var lista = await e.EnviarAsync(HttpMethod.Get, Usuarios, tokenB, dispositivo: TerminalDeB);
        Assert.DoesNotContain(lista.Cuerpo.GetProperty("datos").EnumerateArray(), u => u.GetProperty("id").GetGuid() == ana);

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(DeUsuario(ana), token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token)).Estado);
    }

    [Fact]
    public async Task AC_IT015_6_un_usuario_sin_asignaciones_sigue_visible_para_su_empresa_de_origen_aunque_su_creador_ya_no_este()
    {
        var (e, _, token) = await NuevoAsync();
        using var _ = e;
        var (segundo, rolSegundo, tokenSegundo) = await e.AdministradorConSesionAsync("segundo-admin");
        e.AplicarPoliticaReal();
        var ana = await AltaAsync(e, tokenSegundo, "ana", Buena, conAcceso: false);
        Assert.Equal(segundo.Id.ToString(), await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(creado_por) FROM core_usuario WHERE id = UUID_TO_BIN('{ana}')"));

        // El creador deja la empresa: se le quita la asignación y se le desactiva.
        var asignacion = (await e.ObtenerAsync(DeUsuario(segundo.Id, "/asignaciones"), token)).Cuerpo.EnumerateArray().Single().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await e.EliminarAsync(DeUsuario(segundo.Id, $"/asignaciones/{asignacion}"), token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(DeUsuario(segundo.Id, "/desactivar"), token)).Estado);

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(DeUsuario(ana), token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(DeUsuario(ana, "/restablecer-contrasena"), token)).Estado);
        Assert.NotEqual(Guid.Empty, rolSegundo.Id);
    }

    // ---- criterio 7: nombre repetido ----

    [Fact]
    public async Task AC_IT015_7_un_nombre_que_existe_en_otra_empresa_responde_como_un_dato_invalido_y_en_la_misma_empresa_conserva_su_error()
    {
        var (e, _, token) = await NuevoAsync();
        using var _ = e;
        var tokenB = await TokenDeTerminalDeBAsync(e);
        await AltaAsync(e, token, "ana", "Kd7qPw2x-largo-ok", conAcceso: false);

        var deOtraEmpresa = await e.EnviarAsync(HttpMethod.Post, Usuarios, tokenB, new { nombreAcceso = "ANA", nombre = "Otra Ana" }, TerminalDeB);
        var invalido = await e.EnviarAsync(HttpMethod.Post, Usuarios, tokenB, new { nombreAcceso = "con espacio", nombre = "Otra" }, TerminalDeB);
        var deLaMisma = await e.PublicarAsync(Usuarios, token, new { nombreAcceso = "ana", nombre = "Otra Ana" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, deOtraEmpresa.Estado);
        Assert.Equal("core.datos_invalidos", deOtraEmpresa.Codigo);
        Assert.Equal(invalido.Estado, deOtraEmpresa.Estado);
        Assert.Equal(invalido.Tipo, deOtraEmpresa.Tipo);
        Assert.Equal(invalido.Codigo, deOtraEmpresa.Codigo);
        Assert.Equal(invalido.Propiedad("mensaje"), deOtraEmpresa.Propiedad("mensaje"));
        Assert.DoesNotContain("existe", deOtraEmpresa.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("repetid", deOtraEmpresa.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("core.usuario.nombre_acceso_repetido", deLaMisma.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, deLaMisma.Estado);
    }

    // ---- criterio 8: vida de la sesión ----

    [Fact]
    public async Task AC_IT015_8_la_sesion_tiene_un_tope_de_diez_horas_desde_el_inicio_que_ninguna_renovacion_extiende()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");
        var inicio = e.Reloj.Ahora;
        var tope = inicio.AddHours(10);
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        Assert.Equal(inicio.AddMinutes(15), sesion.Tokens.AccesoVenceEn);
        Assert.Equal(tope, sesion.Tokens.RenovacionVenceEn);
        var renovacion = sesion.Tokens.TokenRenovacion;
        var acceso = sesion.Tokens.TokenAcceso;

        var renovaciones = 0;
        while (e.Reloj.Ahora.AddMinutes(14) < tope)
        {
            e.Reloj.Avanzar(TimeSpan.FromMinutes(14));
            Assert.True((await e.ValidarAsync(acceso)).EsCorrecto);
            var tokens = (await e.RenovarAsync(renovacion)).Valor.Tokens!;
            Assert.Equal(tope, tokens.RenovacionVenceEn);
            Assert.True(tokens.AccesoVenceEn <= tope);
            (acceso, renovacion) = (tokens.TokenAcceso, tokens.TokenRenovacion);
            renovaciones++;
        }

        Assert.True(renovaciones >= 40);
        // En la última renovación el acceso se recorta al tope.
        e.Reloj.Ahora = tope.AddMinutes(-5);
        var ultima = (await e.RenovarAsync(renovacion)).Valor.Tokens!;
        Assert.Equal(tope, ultima.AccesoVenceEn);
        // Al llegar al tope, ni el acceso ni la renovación sirven.
        e.Reloj.Ahora = tope;
        Assert.False((await e.ValidarAsync(ultima.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(ultima.TokenRenovacion)).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'renovacion_vencida'"));
    }

    [Fact]
    public async Task AC_IT015_8_por_http_el_inicio_y_la_renovacion_informan_el_mismo_tope_de_diez_horas()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");
        var inicio = e.Reloj.Ahora;

        var login = await EscenarioDeSesion.LeerJsonAsync(await e.PostAsync(Sesiones, new { nombreAcceso = "ana", contrasena = EscenarioDeSesion.Contrasena }));
        e.Reloj.Avanzar(TimeSpan.FromHours(3));
        var renovada = await EscenarioDeSesion.LeerJsonAsync(await e.PostAsync($"{Sesiones}/renovar", new { tokenRenovacion = login.GetProperty("tokens").GetProperty("tokenRenovacion").GetString() }));

        Assert.Equal(inicio.AddHours(10), login.GetProperty("tokens").GetProperty("renovacionVenceEn").GetDateTimeOffset());
        Assert.Equal(inicio.AddHours(10), renovada.GetProperty("renovacionVenceEn").GetDateTimeOffset());
        Assert.Equal(inicio.AddHours(3).AddMinutes(15), renovada.GetProperty("accesoVenceEn").GetDateTimeOffset());
    }

    // ---- criterio 9: verificar la contraseña ----

    private static async Task<RespuestaHttp> VerificarPorHttpAsync(EscenarioDeSesion e, string token, string contrasena) =>
        await e.PublicarAsync($"{Sesiones}/verificar", token, new { contrasena });

    [Fact]
    public async Task AC_IT015_9_verificar_responde_204_si_es_correcta_o_401_con_los_intentos_restantes_exactos_y_no_abre_sesion()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");
        var token = (await e.IniciarCorrectamenteAsync("ana")).Tokens.TokenAcceso;
        var sesionesAntes = await e.ContarAsync("core_sesion", "estado = 'activa'");

        var bien = await VerificarPorHttpAsync(e, token, EscenarioDeSesion.Contrasena);
        Assert.Equal(HttpStatusCode.NoContent, bien.Estado);
        foreach (var restantes in new[] { 4, 3, 2, 1 })
        {
            var mal = await VerificarPorHttpAsync(e, token, "incorrecta-1");
            Assert.Equal(HttpStatusCode.Unauthorized, mal.Estado);
            Assert.Equal("autenticacion", mal.Tipo);
            Assert.Equal("core.sesion.credenciales_o_acceso_no_validos", mal.Codigo);
            Assert.Equal(restantes, mal.Cuerpo.GetProperty("intentosRestantes").GetInt32());
            Assert.Equal(["codigo", "correlacion", "detalle", "intentosRestantes", "mensaje", "tipo"], mal.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        }

        var quinto = await VerificarPorHttpAsync(e, token, "incorrecta-1");
        var conLaCorrecta = await VerificarPorHttpAsync(e, token, EscenarioDeSesion.Contrasena);

        Assert.Equal(0, quinto.Cuerpo.GetProperty("intentosRestantes").GetInt32());
        Assert.Equal(HttpStatusCode.Unauthorized, conLaCorrecta.Estado);
        Assert.Equal(0, conLaCorrecta.Cuerpo.GetProperty("intentosRestantes").GetInt32());
        Assert.Equal(sesionesAntes, await e.ContarAsync("core_sesion", "estado = 'activa'"));
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_temporal_aplicado'"));
        // La cuenta quedó bloqueada también para iniciar sesión.
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT015_9_un_acierto_reinicia_los_intentos_y_el_inicio_de_sesion_no_revela_intentos_restantes()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");
        var token = (await e.IniciarCorrectamenteAsync("ana")).Tokens.TokenAcceso;

        Assert.Equal(3, (await VerificarPorHttpAsync(e, token, "incorrecta-1")).Cuerpo.GetProperty("intentosRestantes").GetInt32() - 1);
        Assert.Equal(3, (await VerificarPorHttpAsync(e, token, "incorrecta-1")).Cuerpo.GetProperty("intentosRestantes").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await VerificarPorHttpAsync(e, token, EscenarioDeSesion.Contrasena)).Estado);
        Assert.Equal(4, (await VerificarPorHttpAsync(e, token, "incorrecta-1")).Cuerpo.GetProperty("intentosRestantes").GetInt32());

        var login = await e.PostAsync(Sesiones, new { nombreAcceso = "ana", contrasena = "incorrecta-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.DoesNotContain("intentosRestantes", await login.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT015_9_los_fallos_al_verificar_cuentan_para_los_tres_bloqueos_del_dia()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        var ana = await e.CrearUsuarioAsync("ana");
        ResultadoDeVerificacion? ultimo = null;

        for (var bloqueo = 0; bloqueo < 3; bloqueo++)
        {
            for (var i = 0; i < 5; i++)
            {
                ultimo = (await e.VerificarAsync(ana.Id, "incorrecta-1")).Valor;
            }

            e.Reloj.Avanzar(TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos + 1));
        }

        Assert.False(ultimo!.Correcta);
        Assert.Equal(0, ultimo.IntentosRestantes);
        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_exige_administrador'"));
        Assert.Equal(0, (await e.VerificarAsync(ana.Id, EscenarioDeSesion.Contrasena)).Valor.IntentosRestantes);
    }

    [Fact]
    public async Task AC_IT015_9_verificar_esta_permitida_con_la_contrasena_pendiente_y_exige_sesion_y_terminal()
    {
        var (e, _, _) = await NuevoAsync();
        using var _ = e;
        await e.CrearUsuarioAsync("ana");
        var pendiente = await e.IniciarCorrectamenteAsync("ana");
        Assert.True(pendiente.DebeCambiarContrasena);

        Assert.Equal(HttpStatusCode.NoContent, (await VerificarPorHttpAsync(e, pendiente.Tokens.TokenAcceso, EscenarioDeSesion.Contrasena)).Estado);
        var sinSesion = await e.EnviarAsync(HttpMethod.Post, $"{Sesiones}/verificar", token: null, new { contrasena = "x" });
        var sinTerminal = await e.EnviarAsync(HttpMethod.Post, $"{Sesiones}/verificar", pendiente.Tokens.TokenAcceso, new { contrasena = "x" }, dispositivo: null);
        var malFormada = await e.EnviarAsync(HttpMethod.Post, $"{Sesiones}/verificar", pendiente.Tokens.TokenAcceso, cuerpo: null);

        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.Estado);
        Assert.Equal("core.sesion.no_valida", sinSesion.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, sinTerminal.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, malFormada.Estado);
    }

    // ---- DEC-099, 9: baja de una sucursal ya suspendida ----

    [Fact]
    public async Task DEC_099_9_dar_de_baja_una_sucursal_ya_suspendida_vuelve_a_preguntar_a_los_modulos()
    {
        var impedimento = new ImpedimentoDePrueba();
        var (e, _, token) = await NuevoAsync(servicios: s => s.AddSingleton<IImpedimentoSuspension>(impedimento));
        using var _ = e;
        var sucursal = $"{Base}/sucursales/{EscenarioDeSesion.OtraSucursalId}";
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{sucursal}/suspender", token)).Estado);

        // Después de suspenderse, un módulo tiene trabajo en esa sucursal.
        impedimento.Motivos = ["Hay un turno abierto."];
        var baja = await e.PublicarAsync($"{sucursal}/baja", token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, baja.Estado);
        Assert.Equal("core.sucursal.suspension_impedida", baja.Codigo);
        Assert.Equal("suspendida", (await e.ObtenerAsync(sucursal, token)).Cuerpo.GetProperty("estado").GetString());
        impedimento.Motivos = [];
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{sucursal}/baja", token)).Estado);
        Assert.Equal(EscenarioDeSesion.OtraSucursalId, impedimento.UltimaSucursalConsultada);
    }

    // ---- pruebas de utilería ----

    [Fact]
    public async Task La_politica_real_se_aplica_a_las_opciones_del_anfitrion()
    {
        var (e, _, _) = await NuevoAsync(politicaReal: true);
        using var _ = e;

        var o = e.Servicios.GetRequiredService<IOptions<OpcionesDeSesion>>().Value;

        Assert.Equal((4, 8), (o.LongitudMinimaContrasena, o.LongitudMaximaContrasena));
    }
}
