using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-805 (SPEC-SYN-003 §6 «Mis sesiones y factores», §8.2, §8.3 y §8.6; DEC-086): listar, agregar con confirmación y quitar los factores del usuario de la
/// sesión. Dos cuentas, sesión reciente, cierre de las demás sesiones, bitácora, tope y la carrera entre dos quitas. Datos y llaves ficticios.
/// </summary>
public sealed class PortalFactoresPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string CorreoA = "titular.a@ficticia.invalid";
    private const string CorreoB = "titular.b@ficticia.invalid";
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Habitual = "198.51.100.10";

    private static readonly Dictionary<string, string?> Ajustes = new()
    {
        ["Plataforma:Portal:LlaveDeSecretos"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Plataforma:Portal:ClaveAdicional"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Plataforma:Portal:IteracionesContrasena"] = "1000",
    };

    private sealed record Cuenta(string Correo, Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private Task<EscenarioCentral> CentralAsync() => EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?>(Ajustes));

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static string Codigo(EscenarioCentral c, byte[] secreto) => Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora));

    /// <summary>Invita y acepta: la cuenta queda pendiente de su primer código, con su único factor sin confirmar.</summary>
    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<CrearOperador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, CancellationToken.None);
        Assert.True(emitida.EsCorrecto);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        return new Cuenta(correo, Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!), Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!));
    }

    /// <summary>Entra con contraseña y un código del factor dado; avanza el reloj un paso para que el código sea nuevo.</summary>
    private static async Task<NavegadorDePortal> DentroAsync(EscenarioCentral c, Cuenta cuenta, byte[]? secreto = null)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c), Habitual);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo = cuenta.Correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, secreto ?? cuenta.Secreto) })).Estado);
        return n;
    }

    /// <summary>GET con el cuerpo en crudo: la lista de factores es un arreglo y el navegador de prueba solo lee objetos.</summary>
    private static async Task<(HttpStatusCode Estado, string Texto, string? CacheControl)> CrudoAsync(EscenarioCentral c, NavegadorDePortal n, string ruta)
    {
        var contexto = await Servidor(c).SendAsync(h =>
        {
            h.Request.Method = "GET";
            h.Request.Scheme = "https";
            h.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            h.Request.Path = "/api/v1/portal" + ruta;
            h.Connection.RemoteIpAddress = IPAddress.Parse(n.Origen);
            h.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            h.Request.Headers.Cookie = "__Host-portal=" + n.Cookie;
            h.Request.Headers["X-Marca-Portal"] = n.Marca;
        });
        using var lector = new StreamReader(contexto.Response.Body);
        return ((HttpStatusCode)contexto.Response.StatusCode, await lector.ReadToEndAsync(), contexto.Response.Headers.CacheControl.ToString());
    }

    private static async Task<(Guid Id, byte[] Secreto, string Texto)> AgregarAsync(NavegadorDePortal n, string nombre)
    {
        var r = await n.EnviarAsync("POST", "/yo/factores", new { nombre });
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var texto = r.Cuerpo.GetProperty("secreto").GetString()!;
        return (Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!), Base32.Decodificar(texto), texto);
    }

    private static async Task<(Guid Id, byte[] Secreto, string Texto)> AgregarConfirmadoAsync(EscenarioCentral c, NavegadorDePortal n, string nombre)
    {
        var f = await AgregarAsync(n, nombre);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var r = await n.EnviarAsync("POST", $"/yo/factores/{f.Id}/confirmar", new { codigo = Codigo(c, f.Secreto) });
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return f;
    }

    private static async Task<long> ContarAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql), System.Globalization.CultureInfo.InvariantCulture);

    private static Task<long> FactoresAsync(EscenarioCentral c, Guid usuario, string extra = "") =>
        ContarAsync(c, $"SELECT COUNT(*) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{usuario}') {extra}");

    [Fact(Timeout = 300_000)]
    public async Task IT805_1_lista_mis_factores_sin_secreto()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var b = await CuentaAsync(c, CorreoB);
        var navA = await DentroAsync(c, a);
        var navB = await DentroAsync(c, b);
        var sinConfirmar = await AgregarAsync(navA, "IT805_1_telefono");
        _ = await AgregarAsync(navB, "IT805_1_ajeno");

        var lista = await CrudoAsync(c, navA, "/yo/factores");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal("no-store", lista.CacheControl);
        var factores = JsonDocument.Parse(lista.Texto).RootElement;
        Assert.Equal(JsonValueKind.Array, factores.ValueKind);
        Assert.Equal(2, factores.GetArrayLength());
        var primero = factores[0];
        Assert.Equal("aplicacion", primero.GetProperty("tipo").GetString());
        Assert.Equal("Aplicación de códigos", primero.GetProperty("nombre").GetString());
        Assert.NotEqual(JsonValueKind.Null, primero.GetProperty("confirmadoEn").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, primero.GetProperty("ultimoUsoEn").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, primero.GetProperty("creadoEn").ValueKind);
        var segundo = factores[1];
        Assert.Equal(sinConfirmar.Id.ToString(), segundo.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, segundo.GetProperty("confirmadoEn").ValueKind);

        // Nunca el secreto (ni el de la lista ni el que se entregó al agregar) ni el de otro usuario.
        Assert.DoesNotContain(sinConfirmar.Texto, lista.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("secreto", lista.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("IT805_1_ajeno", lista.Texto, StringComparison.Ordinal);

        // Sin cookie no responde.
        Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)).EnviarAsync("GET", "/yo/factores")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_2_agregar_devuelve_el_secreto_una_vez_y_el_factor_sin_confirmar_no_sirve_para_entrar()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var nav = await DentroAsync(c, a);

        var r = await nav.EnviarAsync("POST", "/yo/factores", new { nombre = "  IT805_2_telefono  " });
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal("no-store", r.Encabezados.Valor("Cache-Control"));
        var id = Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!);
        var texto = r.Cuerpo.GetProperty("secreto").GetString()!;
        var secreto = Base32.Decodificar(texto);
        Assert.Equal(Totp.LongitudSecreto, secreto.Length);
        Assert.StartsWith("otpauth://totp/", r.Cuerpo.GetProperty("enlace").GetString(), StringComparison.Ordinal);
        Assert.Contains("secret=" + texto, r.Cuerpo.GetProperty("enlace").GetString(), StringComparison.Ordinal);

        // En la base: sin confirmar, con el nombre recortado y el secreto cifrado (no en claro).
        Assert.Equal("IT805_2_telefono", await c.EscalarAsync($"SELECT nombre FROM core_segundo_factor WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId, $"AND id = UUID_TO_BIN('{id}') AND confirmado_en IS NULL"));
        Assert.Equal(0L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_segundo_factor WHERE HEX(secreto_cifrado) LIKE '%{Convert.ToHexString(secreto)}%'"));

        // El factor sin confirmar no sirve para entrar: un código suyo es «código no válido».
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var otro = new NavegadorDePortal(Servidor(c), Habitual);
        Assert.Equal(HttpStatusCode.OK, (await otro.EnviarAsync("POST", "/sesiones", new { correo = a.Correo, contrasena = Contrasena })).Estado);
        var intento = await otro.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, secreto) });
        Assert.Equal(HttpStatusCode.Unauthorized, intento.Estado);
        Assert.Equal("portal.segundo_factor.codigo_no_valido", CodigoDeError(intento));
        Assert.Equal(HttpStatusCode.OK, (await otro.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, a.Secreto) })).Estado);

        // Nombre vacío, demasiado largo o repetido: 422 con el detalle del campo.
        foreach (var nombre in new[] { "   ", new string('x', 81), "it805_2_TELEFONO" })
        {
            var invalido = await nav.EnviarAsync("POST", "/yo/factores", new { nombre });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, invalido.Estado);
            Assert.Equal("core.datos_invalidos", CodigoDeError(invalido));
            Assert.Contains("nombre", invalido.Cuerpo.ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(2L, await FactoresAsync(c, a.UsuarioId));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_3_confirmar_con_codigo_correcto_lo_activa_cierra_las_demas_sesiones_y_deja_bitacora()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var primera = await DentroAsync(c, a);
        var otra = await DentroAsync(c, a);
        var f = await AgregarAsync(primera, "IT805_3_telefono");
        Assert.Equal(2L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_sesion_portal WHERE usuario_id = UUID_TO_BIN('{a.UsuarioId}') AND cerrada_en IS NULL"));

        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var r = await primera.EnviarAsync("POST", $"/yo/factores/{f.Id}/confirmar", new { codigo = Codigo(c, f.Secreto) });
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(f.Id.ToString(), r.Cuerpo.GetProperty("id").GetString());
        Assert.NotEqual(JsonValueKind.Null, r.Cuerpo.GetProperty("confirmadoEn").ValueKind);
        Assert.Equal(0L, await FactoresAsync(c, a.UsuarioId, $"AND id = UUID_TO_BIN('{f.Id}') AND confirmado_en IS NULL"));

        // Las demás sesiones se cierran; la actual sigue.
        Assert.Equal("portal.sesion.requerida", CodigoDeError(await otra.EnviarAsync("GET", "/yo/sesiones")));
        Assert.Equal(HttpStatusCode.OK, (await primera.EnviarAsync("GET", "/yo/sesiones")).Estado);
        Assert.Equal(1L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_sesion_portal WHERE usuario_id = UUID_TO_BIN('{a.UsuarioId}') AND cerrada_en IS NULL"));
        Assert.Equal(1L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_sesion_portal WHERE usuario_id = UUID_TO_BIN('{a.UsuarioId}') AND motivo_cierre = 'factores_cambiados'"));

        // Bitácora «agregar» a nombre del usuario, sin el secreto.
        Assert.Equal(1L, await ContarAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_segundo_factor' AND accion = 'agregar' AND entidad_id = UUID_TO_BIN('{f.Id}') AND usuario_id = UUID_TO_BIN('{a.UsuarioId}')"));
        Assert.Equal(0L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE CAST(valores_nuevos AS CHAR) LIKE '%{f.Texto}%'"));

        // Ya confirmado: 409. Y el factor nuevo ya sirve para entrar.
        var repetido = await primera.EnviarAsync("POST", $"/yo/factores/{f.Id}/confirmar", new { codigo = Codigo(c, f.Secreto) });
        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal("portal.factor.ya_confirmado", CodigoDeError(repetido));
        _ = await DentroAsync(c, a, f.Secreto);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_4_confirmar_con_codigo_de_otro_factor_es_codigo_no_valido()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var nav = await DentroAsync(c, a);
        var f = await AgregarAsync(nav, "IT805_4_telefono");

        // El código vigente del primer factor (que sí está confirmado) no confirma el segundo.
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var ajeno = await nav.EnviarAsync("POST", $"/yo/factores/{f.Id}/confirmar", new { codigo = Codigo(c, a.Secreto) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ajeno.Estado);
        Assert.Equal("portal.segundo_factor.codigo_no_valido", CodigoDeError(ajeno));
        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId, $"AND id = UUID_TO_BIN('{f.Id}') AND confirmado_en IS NULL"));
        Assert.Equal(0L, await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'agregar'"));

        // Código mal formado: lo mismo. El suyo, sí.
        Assert.Equal("portal.segundo_factor.codigo_no_valido", CodigoDeError(await nav.EnviarAsync("POST", $"/yo/factores/{f.Id}/confirmar", new { codigo = "12" })));
        Assert.Equal(HttpStatusCode.OK, (await nav.EnviarAsync("POST", $"/yo/factores/{f.Id}/confirmar", new { codigo = Codigo(c, f.Secreto) })).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_5_quitar_el_ultimo_confirmado_es_409_y_quitar_otro_cierra_las_demas_sesiones()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var primera = await DentroAsync(c, a);
        var otra = await DentroAsync(c, a);
        var primerFactor = Guid.Parse((string)(await c.EscalarAsync($"SELECT BIN_TO_UUID(id) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{a.UsuarioId}')"))!);

        // Con un solo confirmado (y otro sin confirmar, que no cuenta): 409 y nada cambia.
        var sinConfirmar = await AgregarAsync(primera, "IT805_5_sin_confirmar");
        var ultimo = await primera.EnviarAsync("DELETE", $"/yo/factores/{primerFactor}");
        Assert.Equal(HttpStatusCode.Conflict, ultimo.Estado);
        Assert.Equal("portal.factor.ultimo", CodigoDeError(ultimo));
        Assert.Equal(2L, await FactoresAsync(c, a.UsuarioId));

        // Quitar uno sin confirmar: 204, sin cerrar sesiones ni bitácora de sesiones.
        Assert.Equal(HttpStatusCode.NoContent, (await primera.EnviarAsync("DELETE", $"/yo/factores/{sinConfirmar.Id}")).Estado);
        Assert.Equal(HttpStatusCode.OK, (await otra.EnviarAsync("GET", "/yo/sesiones")).Estado);
        Assert.Equal(0L, await ContarAsync(c, "SELECT COUNT(*) FROM core_sesion_portal WHERE motivo_cierre = 'factores_cambiados'"));

        // Con dos confirmados, quitar uno: 204, las demás sesiones se cierran, la actual sigue y queda bitácora «quitar».
        var segundo = await AgregarConfirmadoAsync(c, primera, "IT805_5_segundo");
        var tercera = await DentroAsync(c, a);
        Assert.Equal(HttpStatusCode.NoContent, (await primera.EnviarAsync("DELETE", $"/yo/factores/{segundo.Id}")).Estado);
        Assert.Equal("portal.sesion.requerida", CodigoDeError(await tercera.EnviarAsync("GET", "/yo/sesiones")));
        Assert.Equal(HttpStatusCode.OK, (await primera.EnviarAsync("GET", "/yo/sesiones")).Estado);
        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId));
        Assert.Equal(1L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_segundo_factor' AND accion = 'quitar' AND entidad_id = UUID_TO_BIN('{segundo.Id}') AND usuario_id = UUID_TO_BIN('{a.UsuarioId}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_6_factor_de_otro_usuario_404_en_confirmar_y_en_quitar()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var b = await CuentaAsync(c, CorreoB);
        var navA = await DentroAsync(c, a);
        var navB = await DentroAsync(c, b);
        var ajenoSinConfirmar = await AgregarAsync(navB, "IT805_6_ajeno");
        var ajenoConfirmado = Guid.Parse((string)(await c.EscalarAsync($"SELECT BIN_TO_UUID(id) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{b.UsuarioId}') AND confirmado_en IS NOT NULL"))!);

        // Un código correcto del factor ajeno, desde otra cuenta, no lo confirma.
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var confirmar = await navA.EnviarAsync("POST", $"/yo/factores/{ajenoSinConfirmar.Id}/confirmar", new { codigo = Codigo(c, ajenoSinConfirmar.Secreto) });
        Assert.Equal(HttpStatusCode.NotFound, confirmar.Estado);
        Assert.Equal("core.no_existe", CodigoDeError(confirmar));
        Assert.Equal(1L, await FactoresAsync(c, b.UsuarioId, $"AND id = UUID_TO_BIN('{ajenoSinConfirmar.Id}') AND confirmado_en IS NULL"));

        foreach (var id in new[] { ajenoSinConfirmar.Id, ajenoConfirmado, Guid.NewGuid() })
        {
            var quitar = await navA.EnviarAsync("DELETE", $"/yo/factores/{id}");
            Assert.Equal(HttpStatusCode.NotFound, quitar.Estado);
            Assert.Equal("core.no_existe", CodigoDeError(quitar));
        }

        Assert.Equal(2L, await FactoresAsync(c, b.UsuarioId));
        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId));
        Assert.Equal(HttpStatusCode.OK, (await navB.EnviarAsync("GET", "/yo/sesiones")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_7_sin_segundo_factor_reciente_las_cuatro_rutas_responden_portal_sesion_confirmar()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var nav = await DentroAsync(c, a);
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));

        var id = Guid.NewGuid();
        var respuestas = new[]
        {
            await nav.EnviarAsync("GET", "/yo/factores"),
            await nav.EnviarAsync("POST", "/yo/factores", new { nombre = "IT805_7_telefono" }),
            await nav.EnviarAsync("POST", $"/yo/factores/{id}/confirmar", new { codigo = "123456" }),
            await nav.EnviarAsync("DELETE", $"/yo/factores/{id}"),
        };
        foreach (var r in respuestas)
        {
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("portal.sesion.confirmar", CodigoDeError(r));
        }

        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_8_tope_de_cinco_factores_422()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var nav = await DentroAsync(c, a);
        var agregados = new List<Guid>();
        for (var i = 2; i <= 5; i++)
        {
            agregados.Add((await AgregarAsync(nav, $"IT805_8_{i}_telefono")).Id); // confirmados o no, cuentan igual
        }

        Assert.Equal(5L, await FactoresAsync(c, a.UsuarioId));
        var sexto = await nav.EnviarAsync("POST", "/yo/factores", new { nombre = "IT805_8_6_telefono" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sexto.Estado);
        Assert.Equal("portal.factor.tope", CodigoDeError(sexto));
        Assert.Equal(5L, await FactoresAsync(c, a.UsuarioId));

        // Al quitar uno vuelve a caber.
        Assert.Equal(HttpStatusCode.NoContent, (await nav.EnviarAsync("DELETE", $"/yo/factores/{agregados[0]}")).Estado);
        _ = await AgregarAsync(nav, "IT805_8_6_telefono");
        Assert.Equal(5L, await FactoresAsync(c, a.UsuarioId));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_9_dos_quitas_a_la_vez_de_los_dos_unicos_confirmados_dejan_uno()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        var nav = await DentroAsync(c, a);
        var primero = Guid.Parse((string)(await c.EscalarAsync($"SELECT BIN_TO_UUID(id) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{a.UsuarioId}')"))!);

        // Varias rondas: cada una deja dos confirmados y los quita a la vez.
        var actual = primero;
        for (var ronda = 1; ronda <= 4; ronda++)
        {
            var otro = await AgregarConfirmadoAsync(c, nav, $"IT805_9_{ronda}_telefono");
            Assert.Equal(2L, await FactoresAsync(c, a.UsuarioId, "AND confirmado_en IS NOT NULL"));
            var respuestas = await Task.WhenAll(
                nav.EnviarAsync("DELETE", $"/yo/factores/{actual}"),
                nav.EnviarAsync("DELETE", $"/yo/factores/{otro.Id}"));
            Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], respuestas.Select(r => r.Estado).Order().ToList());
            Assert.Equal("portal.factor.ultimo", CodigoDeError(respuestas.Single(r => r.Estado == HttpStatusCode.Conflict)));
            Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId, "AND confirmado_en IS NOT NULL"));
            actual = Guid.Parse((string)(await c.EscalarAsync($"SELECT BIN_TO_UUID(id) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{a.UsuarioId}')"))!);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT805_10_la_cuenta_pendiente_factor_sigue_entrando_con_su_primer_factor()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, CorreoA);
        Assert.Equal("pendiente_factor", await c.EscalarAsync($"SELECT estado FROM core_acceso_portal WHERE correo = '{CorreoA}'"));
        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId, "AND confirmado_en IS NULL"));

        var nav = await DentroAsync(c, a);
        Assert.Equal("activo", await c.EscalarAsync($"SELECT estado FROM core_acceso_portal WHERE correo = '{CorreoA}'"));
        Assert.Equal(1L, await FactoresAsync(c, a.UsuarioId, "AND confirmado_en IS NOT NULL"));
        Assert.Equal(HttpStatusCode.OK, (await nav.EnviarAsync("GET", "/yo/sesiones")).Estado);
    }
}
