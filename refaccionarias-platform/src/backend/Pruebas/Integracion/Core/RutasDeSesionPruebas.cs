using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Rutas de sesión por HTTP (catalogo-api: /core/sesiones; IT-005, tarea T6): códigos 200, 204, 400, 401 y 403, formato de
/// error del catálogo y ausencia de secretos en las respuestas y en el registro. Los datos son ficticios.
/// </summary>
public sealed class RutasDeSesionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Inicio = "/api/v1/core/sesiones";
    private const string Renovar = "/api/v1/core/sesiones/renovar";

    private Task<EscenarioDeSesion> NuevoEscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static object Credenciales(string nombre, string contrasena = EscenarioDeSesion.Contrasena) =>
        new { nombreAcceso = nombre, contrasena };

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await EscenarioDeSesion.LeerJsonAsync(r);

    private static void AssertFormatoDeError(HttpResponseMessage respuesta, JsonElement cuerpo, string tipo)
    {
        Assert.Equal("application/json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal(tipo, cuerpo.GetProperty("tipo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(cuerpo.GetProperty("codigo").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(cuerpo.GetProperty("mensaje").GetString()));
        Assert.Equal(JsonValueKind.Array, cuerpo.GetProperty("detalle").ValueKind);
        Assert.Equal(respuesta.Headers.GetValues("X-Correlacion").Single(), cuerpo.GetProperty("correlacion").GetString());
    }

    // ---- 200 ----

    [Fact]
    public async Task AC_IT005_4_AC_IT005_10_iniciar_sesion_responde_200_con_los_tokens_y_sin_nada_mas_que_se_deba_ocultar()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        var respuesta = await e.PostAsync(Inicio, Credenciales("ana"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("no-store", respuesta.Headers.CacheControl?.ToString());
        var cuerpo = await Json(respuesta);
        Assert.Equal("Bearer", cuerpo.GetProperty("tokens").GetProperty("tipoToken").GetString());
        var acceso = cuerpo.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;
        var renovacion = cuerpo.GetProperty("tokens").GetProperty("tokenRenovacion").GetString()!;
        Assert.Equal(43, acceso.Length);
        Assert.Equal(43, renovacion.Length);
        Assert.True(cuerpo.GetProperty("debeCambiarContrasena").GetBoolean());
        Assert.Equal(EscenarioDeSesion.SucursalId, cuerpo.GetProperty("sucursalId").GetGuid());
        Assert.Equal(["debeCambiarContrasena", "sesionId", "sucursalId", "tokens", "usuarioId"], cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

        var texto = cuerpo.GetRawText();
        Assert.DoesNotContain(EscenarioDeSesion.Contrasena, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("PBKDF2", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("resumen", texto, StringComparison.OrdinalIgnoreCase);

        // El token de acceso obtenido por HTTP sirve para cerrar la sesión.
        Assert.Equal(HttpStatusCode.NoContent, (await e.CerrarPorHttpAsync(acceso)).StatusCode);
    }

    [Fact]
    public async Task AC_IT005_8_renovar_responde_200_con_tokens_nuevos_y_el_viejo_ya_no_sirve()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var inicio = await Json(await e.PostAsync(Inicio, Credenciales("ana")));
        var viejo = inicio.GetProperty("tokens").GetProperty("tokenRenovacion").GetString()!;

        var respuesta = await e.PostAsync(Renovar, new { tokenRenovacion = viejo });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("no-store", respuesta.Headers.CacheControl?.ToString());
        var cuerpo = await Json(respuesta);
        Assert.NotEqual(viejo, cuerpo.GetProperty("tokenRenovacion").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await e.CerrarPorHttpAsync(cuerpo.GetProperty("tokenAcceso").GetString())).StatusCode);

        var reutilizado = await e.PostAsync(Renovar, new { tokenRenovacion = viejo });
        Assert.Equal(HttpStatusCode.Unauthorized, reutilizado.StatusCode);
    }

    // ---- 401 ----

    [Fact]
    public async Task AC_IT005_10_todo_rechazo_de_credenciales_responde_401_con_el_mismo_cuerpo_y_no_revela_si_el_usuario_existe()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        await e.CrearUsuarioAsync("sin-rol", alcance: null);
        var bloqueado = await e.CrearUsuarioAsync("bloqueado");
        await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Core.Aplicacion.BloquearUsuario>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, bloqueado.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        var casos = new[]
        {
            Credenciales("ana", "contrasena-incorrecta-999"),
            Credenciales("nadie"),
            Credenciales("sin-rol"),
            Credenciales("bloqueado"),
            Credenciales(string.Empty),
        };
        var cuerpos = new List<JsonElement>();
        foreach (var caso in casos)
        {
            var respuesta = await e.PostAsync(Inicio, caso);
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            var cuerpo = await Json(respuesta);
            AssertFormatoDeError(respuesta, cuerpo, "autenticacion");
            cuerpos.Add(cuerpo);
        }

        Assert.Single(cuerpos.Select(c => c.GetProperty("codigo").GetString()).Distinct());
        Assert.Single(cuerpos.Select(c => c.GetProperty("mensaje").GetString()).Distinct());
        Assert.Equal("core.sesion.credenciales_o_acceso_no_validos", cuerpos[0].GetProperty("codigo").GetString());
        Assert.All(cuerpos, c => Assert.Equal(0, c.GetProperty("detalle").GetArrayLength()));
        Assert.All(cuerpos, c => Assert.DoesNotContain("ana", c.GetRawText().Replace("autenticacion", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT005_8_PS_01_PS_02_cerrar_sin_token_con_uno_alterado_o_ya_cerrado_responde_401_con_el_formato_del_catalogo()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var inicio = await Json(await e.PostAsync(Inicio, Credenciales("ana")));
        var acceso = inicio.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;

        var sin = await e.CerrarPorHttpAsync(null);
        var alterado = await e.CerrarPorHttpAsync((acceso[0] == 'A' ? "B" : "A") + acceso[1..]);
        Assert.Equal(HttpStatusCode.Unauthorized, sin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, alterado.StatusCode);
        AssertFormatoDeError(sin, await Json(sin), "autenticacion");
        AssertFormatoDeError(alterado, await Json(alterado), "autenticacion");

        e.Reloj.Avanzar(TimeSpan.FromMinutes(15));
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.CerrarPorHttpAsync(acceso)).StatusCode);
    }

    [Fact]
    public async Task AC_IT005_8_PS_07_renovar_con_un_token_alterado_o_desde_otro_dispositivo_responde_401()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var inicio = await Json(await e.PostAsync(Inicio, Credenciales("ana")));
        var renovacion = inicio.GetProperty("tokens").GetProperty("tokenRenovacion").GetString()!;
        e.Verificador.Conocer("terminal-ficticia-ajena", new(Guid.NewGuid(), EscenarioDeSesion.SucursalId, Plataforma.Core.Contratos.EstadoDeDispositivo.Activo));

        var alterado = await e.PostAsync(Renovar, new { tokenRenovacion = (renovacion[0] == 'A' ? "B" : "A") + renovacion[1..] });
        var ajeno = await e.PostAsync(Renovar, new { tokenRenovacion = renovacion }, "terminal-ficticia-ajena");

        Assert.Equal(HttpStatusCode.Unauthorized, alterado.StatusCode);
        AssertFormatoDeError(alterado, await Json(alterado), "autenticacion");
        Assert.Equal(HttpStatusCode.Unauthorized, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.PostAsync(Renovar, new { tokenRenovacion = renovacion })).StatusCode);
    }

    // ---- 403 ----

    [Fact]
    public async Task AC_IT005_5_PS_03_sin_dispositivo_o_con_uno_desconocido_responde_403_con_el_formato_del_catalogo()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        foreach (var dispositivo in new string?[] { null, "dispositivo-que-nadie-conoce-0000000000" })
        {
            var inicio = await e.PostAsync(Inicio, Credenciales("ana"), dispositivo);
            Assert.Equal(HttpStatusCode.Forbidden, inicio.StatusCode);
            var cuerpo = await Json(inicio);
            AssertFormatoDeError(inicio, cuerpo, "acceso-denegado");
            Assert.Equal("core.sesion.dispositivo_no_autorizado", cuerpo.GetProperty("codigo").GetString());

            var renovacion = await e.PostAsync(Renovar, new { tokenRenovacion = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" }, dispositivo);
            Assert.Equal(HttpStatusCode.Forbidden, renovacion.StatusCode);
        }

        // El 403 no depende de si el usuario existe ni de si la contraseña es buena: un dispositivo no reconocido no recibe pistas.
        var inexistente = await e.PostAsync(Inicio, Credenciales("nadie", "x"), null);
        Assert.Equal(HttpStatusCode.Forbidden, inexistente.StatusCode);
    }

    // ---- 400 ----

    [Theory]
    [InlineData("{ esto no es json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    public async Task Un_cuerpo_mal_formado_responde_400_con_el_formato_del_catalogo(string cuerpo)
    {
        using var e = await NuevoEscenarioAsync();
        var peticion = new HttpRequestMessage(HttpMethod.Post, Inicio) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);

        var respuesta = await e.Cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        AssertFormatoDeError(respuesta, await Json(respuesta), "peticion-mal-formada");
    }

    [Fact]
    public async Task Un_cuerpo_que_no_es_json_responde_400_y_uno_enorme_no_se_acepta()
    {
        using var e = await NuevoEscenarioAsync();
        var texto = new HttpRequestMessage(HttpMethod.Post, Inicio) { Content = new StringContent("nombreAcceso=ana", Encoding.UTF8, "text/plain") };
        var enorme = new HttpRequestMessage(HttpMethod.Post, Inicio)
        {
            Content = new StringContent("{\"nombreAcceso\":\"ana\",\"contrasena\":\"" + new string('x', 100_000) + "\"}", Encoding.UTF8, "application/json"),
        };

        Assert.Equal(HttpStatusCode.BadRequest, (await e.Cliente.SendAsync(texto)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await e.Cliente.SendAsync(enorme)).StatusCode);
    }

    // ---- registro técnico: PS-34 ----

    [Fact]
    public async Task PS_34_ni_las_contrasenas_ni_los_tokens_aparecen_en_el_registro_tecnico()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var inicio = await Json(await e.PostAsync(Inicio, Credenciales("ana")));
        var acceso = inicio.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;
        var renovacion = inicio.GetProperty("tokens").GetProperty("tokenRenovacion").GetString()!;
        await e.PostAsync(Inicio, Credenciales("ana", "contrasena-incorrecta-999"));
        await e.PostAsync(Inicio, Credenciales("nadie", "contrasena-de-nadie-777"));
        await e.PostAsync(Renovar, new { tokenRenovacion = renovacion });
        await e.CerrarPorHttpAsync(acceso);

        var lineas = e.Registro.Lineas;

        Assert.NotEmpty(lineas);
        foreach (var secreto in new[] { EscenarioDeSesion.Contrasena, "contrasena-incorrecta-999", "contrasena-de-nadie-777", acceso, renovacion, EscenarioDeSesion.TokenDeDispositivo })
        {
            Assert.DoesNotContain(
                lineas,
                l => l.Mensaje.Contains(secreto, StringComparison.Ordinal)
                    || l.Propiedades.Values.Any(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)?.Contains(secreto, StringComparison.Ordinal) == true));
        }
    }
}
