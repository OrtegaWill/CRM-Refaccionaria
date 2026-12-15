using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Anfitrion.Central;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>Un navegador de prueba ante el portal: guarda su cookie y su marca, y sale desde la dirección que se le dé.</summary>
internal sealed class NavegadorDePortal(TestServer servidor, string origen = "198.51.100.10")
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string? Cookie { get; set; }

    public string? Marca { get; set; }

    public string Origen { get; set; } = origen;

    /// <summary>Si no es nulo, va en <c>X-Forwarded-For</c> (IT-606).</summary>
    public string? ReenviadoPor { get; set; }

    public async Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> EnviarAsync(string metodo, string ruta, object? cuerpo = null, bool conMarca = true)
    {
        var bytes = cuerpo is null ? [] : JsonSerializer.SerializeToUtf8Bytes(cuerpo, Json);
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = metodo;
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            var consulta = ruta.IndexOf('?', StringComparison.Ordinal);
            c.Request.Path = "/api/v1/portal" + (consulta < 0 ? ruta : ruta[..consulta]);
            c.Request.QueryString = consulta < 0 ? Microsoft.AspNetCore.Http.QueryString.Empty : new Microsoft.AspNetCore.Http.QueryString(ruta[consulta..]);
            c.Connection.RemoteIpAddress = IPAddress.Parse(Origen);
            c.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            if (ReenviadoPor is not null)
            {
                c.Request.Headers["X-Forwarded-For"] = ReenviadoPor;
            }
            if (Cookie is not null)
            {
                c.Request.Headers.Cookie = "__Host-portal=" + Cookie;
            }

            if (conMarca && Marca is not null)
            {
                c.Request.Headers["X-Marca-Portal"] = Marca;
            }

            if (bytes.Length > 0)
            {
                c.Request.ContentType = "application/json";
                c.Request.ContentLength = bytes.Length;
                c.Request.Body = new MemoryStream(bytes);
            }
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        var encabezados = new EncabezadosDeRespuesta(contexto.Response.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase));
        if (encabezados.Valor("Set-Cookie") is { } galleta && galleta.StartsWith("__Host-portal=", StringComparison.Ordinal))
        {
            var valor = galleta["__Host-portal=".Length..].Split(';')[0];
            Cookie = valor.Length == 0 ? null : valor;
        }

        if ((int)contexto.Response.StatusCode == 200 && json.ValueKind == JsonValueKind.Object && json.TryGetProperty("marca", out var marca))
        {
            Marca = marca.GetString();
        }

        return ((HttpStatusCode)contexto.Response.StatusCode, json, encabezados);
    }
}

internal sealed record EncabezadosDeRespuesta(Dictionary<string, string> Todos)
{
    public string? Valor(string nombre) => Todos.TryGetValue(nombre, out var v) ? v : null;
}

/// <summary>
/// IT-586 (SPEC-SYN-003 §6, §8.1 a §8.4, §8.6 y §11): acceso al portal central con contraseña y segundo factor TOTP, sesión por cookie <c>__Host-</c> con marca contra
/// peticiones de otros sitios, límites de intentos y bitácora de accesos. CP-SYN-81 a 84 y las cuatro mutaciones de la ficha. Datos y llaves ficticios.
/// </summary>
public sealed class PortalAccesoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Correo = "operadora@ficticia.invalid";
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Habitual = "198.51.100.10";

    private static readonly Dictionary<string, string?> Ajustes = new()
    {
        ["Plataforma:Portal:LlaveDeSecretos"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Plataforma:Portal:ClaveAdicional"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Plataforma:Portal:IteracionesContrasena"] = "1000",
    };

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private Task<EscenarioCentral> CentralAsync(params (string Clave, string Valor)[] extra)
    {
        var ajustes = new Dictionary<string, string?>(Ajustes);
        foreach (var (clave, valor) in extra)
        {
            ajustes[clave] = valor;
        }

        return EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: ajustes);
    }

    private static async Task<string> InvitacionAsync(EscenarioCentral c, string correo = Correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var r = await alcance.ServiceProvider.GetRequiredService<CrearOperador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, CancellationToken.None);
        return r.EsCorrecto ? r.Valor.Codigo : throw new InvalidOperationException(r.Error!.Codigo);
    }

    /// <summary>Invita, acepta y devuelve el secreto TOTP (la cuenta queda pendiente de su primer código).</summary>
    private static async Task<byte[]> CuentaAsync(EscenarioCentral c, string correo = Correo)
    {
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = await InvitacionAsync(c, correo), nombre = "Operadora Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        return Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
    }

    private static string Codigo(EscenarioCentral c, byte[] secreto) => Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora));

    /// <summary>Entra con contraseña y segundo factor desde el origen dado; avanza el reloj un paso para que el código sea nuevo.</summary>
    private static async Task<NavegadorDePortal> DentroAsync(EscenarioCentral c, byte[] secreto, string origen = Habitual)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c), origen);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena })).Estado);
        var r = await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, secreto) });
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return n;
    }

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    /// <summary>IT-645 (§8.2, §8.3): al recargar, la marca se recupera de la cookie sin rotar la sesión. Mutaciones 1 a 4 de la ficha.</summary>
    [Fact(Timeout = 300_000)]
    public async Task IT645_la_sesion_actual_devuelve_la_marca_derivada_sin_rotar_y_solo_con_sesion_viva()
    {
        await using var c = await CentralAsync();
        var secreto = await CuentaAsync(c);

        // Mutación 1: sin cookie (o con una que no es token) no responde.
        var sinCookie = await new NavegadorDePortal(Servidor(c)).EnviarAsync("GET", "/sesiones/actual");
        Assert.Equal(HttpStatusCode.Unauthorized, sinCookie.Estado);
        Assert.Equal("portal.sesion.requerida", CodigoDeError(sinCookie));
        Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)) { Cookie = "no-es-un-token" }.EnviarAsync("GET", "/sesiones/actual")).Estado);

        // Mutación 2: con la sola contraseña el nivel es «contrasena», con la misma marca que dio entrar.
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        var entrada = await n.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena });
        var marcaSinFactor = entrada.Cuerpo.GetProperty("marca").GetString()!;
        var actual = await n.EnviarAsync("GET", "/sesiones/actual", conMarca: false);
        Assert.Equal(HttpStatusCode.OK, actual.Estado);
        Assert.Equal("contrasena", actual.Cuerpo.GetProperty("nivel").GetString());
        Assert.Equal(marcaSinFactor, actual.Cuerpo.GetProperty("marca").GetString());
        Assert.Equal(entrada.Cuerpo.GetProperty("venceEn").GetDateTimeOffset(), actual.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        Assert.Equal("no-store", actual.Encabezados.Valor("Cache-Control"));
        Assert.Null(actual.Encabezados.Valor("Set-Cookie")); // no rota la sesión
        Assert.NotEqual(n.Cookie, marcaSinFactor);

        // Mutación 3: tras el segundo factor la marca cambia, la recuperada sirve para escribir y la de antes ya no.
        var factor = await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, secreto) });
        Assert.Equal(HttpStatusCode.OK, factor.Estado);
        var marcaCompleta = factor.Cuerpo.GetProperty("marca").GetString()!;
        Assert.NotEqual(marcaSinFactor, marcaCompleta);
        var recarga = new NavegadorDePortal(Servidor(c)) { Cookie = n.Cookie };
        var completa = await recarga.EnviarAsync("GET", "/sesiones/actual");
        Assert.Equal("completa", completa.Cuerpo.GetProperty("nivel").GetString());
        Assert.Equal(marcaCompleta, recarga.Marca);
        Assert.Equal(HttpStatusCode.OK, (await recarga.EnviarAsync("POST", "/yo/codigos-recuperacion")).Estado);
        var vieja = new NavegadorDePortal(Servidor(c)) { Cookie = n.Cookie, Marca = marcaSinFactor };
        Assert.Equal("portal.marca.no_valida", CodigoDeError(await vieja.EnviarAsync("POST", "/yo/codigos-recuperacion")));

        // Mutación 4: pedirla en otra pestaña no invalida la marca de la primera.
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/yo/codigos-recuperacion")).Estado);

        // D2: una sesión cuya marca guardada no es la derivada (abierta antes del cambio) no la recupera.
        _ = await c.EjecutarSqlAsync("UPDATE core_sesion_portal SET resumen_marca = UNHEX(SHA2('marca-de-antes', 256)) WHERE cerrada_en IS NULL");
        Assert.Equal("portal.sesion.requerida", CodigoDeError(await n.EnviarAsync("GET", "/sesiones/actual")));

        // Mutación 1: ni cerrada ni vencida.
        var otra = await DentroAsync(c, secreto);
        var galleta = otra.Cookie;
        Assert.Equal(HttpStatusCode.NoContent, (await otra.EnviarAsync("DELETE", "/sesiones/actual")).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)) { Cookie = galleta }.EnviarAsync("GET", "/sesiones/actual")).Estado);
        var vencida = await DentroAsync(c, secreto);
        c.Reloj.Avanzar(TimeSpan.FromHours(13));
        Assert.Equal(HttpStatusCode.Unauthorized, (await vencida.EnviarAsync("GET", "/sesiones/actual")).Estado);
    }

    [Fact]
    public async Task CP_SYN_81_con_la_contrasena_correcta_sin_segundo_factor_ninguna_ruta_de_datos_responde()
    {
        await using var c = await CentralAsync();
        var secreto = await CuentaAsync(c);
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal("portal.sesion.requerida", CodigoDeError(await n.EnviarAsync("GET", "/yo/sesiones")));

        var entrada = await n.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.OK, entrada.Estado);
        var galleta = entrada.Encabezados.Valor("Set-Cookie")!.ToLowerInvariant();
        Assert.All(new[] { "__host-portal=", "path=/", "secure", "httponly", "samesite=strict" }, a => Assert.Contains(a, galleta, StringComparison.Ordinal));
        Assert.Equal("no-store", entrada.Encabezados.Valor("Cache-Control"));
        var cookieSinFactor = n.Cookie;

        // Mutación 1: con la sola contraseña, ni lectura ni escritura de datos.
        var lectura = await n.EnviarAsync("GET", "/yo/sesiones");
        Assert.Equal(HttpStatusCode.Forbidden, lectura.Estado);
        Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(lectura));
        Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(await n.EnviarAsync("POST", "/yo/codigos-recuperacion")));
        Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(await n.EnviarAsync("DELETE", "/yo/sesiones/" + Guid.CreateVersion7())));

        var factor = await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, secreto) });
        Assert.Equal(HttpStatusCode.OK, factor.Estado);
        Assert.NotEqual(cookieSinFactor, n.Cookie); // §8.2: cambia de identificador al pasar el segundo factor.
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("GET", "/yo/sesiones")).Estado);
        Assert.Equal("activo", await c.EscalarAsync($"SELECT estado FROM core_acceso_portal WHERE correo = '{Correo}'"));

        var vieja = new NavegadorDePortal(Servidor(c)) { Cookie = cookieSinFactor };
        Assert.Equal(HttpStatusCode.Unauthorized, (await vieja.EnviarAsync("GET", "/yo/sesiones")).Estado);
    }

    [Fact]
    public async Task CP_SYN_82_un_codigo_TOTP_o_de_recuperacion_sirve_una_sola_vez()
    {
        await using var c = await CentralAsync();
        var secreto = await CuentaAsync(c);
        var a = new NavegadorDePortal(Servidor(c));
        var b = new NavegadorDePortal(Servidor(c));
        _ = await a.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena });
        _ = await b.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena });
        var codigo = Codigo(c, secreto);
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo })).Estado);
        var repetido = await b.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo });
        Assert.Equal(HttpStatusCode.Unauthorized, repetido.Estado);
        Assert.Equal("portal.segundo_factor.codigo_no_valido", CodigoDeError(repetido));
        Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(await b.EnviarAsync("GET", "/yo/sesiones")));

        var generados = await a.EnviarAsync("POST", "/yo/codigos-recuperacion");
        Assert.Equal(HttpStatusCode.OK, generados.Estado);
        var recuperacion = generados.Cuerpo.GetProperty("codigos")[0].GetString()!;
        Assert.Equal(10, generados.Cuerpo.GetProperty("codigos").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await b.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigoRecuperacion = recuperacion })).Estado);
        var d = new NavegadorDePortal(Servidor(c));
        _ = await d.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Unauthorized, (await d.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigoRecuperacion = recuperacion })).Estado);
        Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(c.Cadena, recuperacion));
    }

    [Fact]
    public async Task CP_SYN_83_los_intentos_desde_fuera_no_dejan_fuera_al_dueno_en_su_equipo_habitual_ni_bloquean_para_siempre()
    {
        // Espera básica de 2 minutos: así la espera sigue vigente cuando el dueño entra 30 segundos después.
        await using var c = await CentralAsync(("Plataforma:Portal:EsperaBasicaSegundos", "120"));
        var secreto = await CuentaAsync(c);
        _ = await DentroAsync(c, secreto); // Su equipo habitual: ya entró completo desde ahí.

        var atacante = new NavegadorDePortal(Servidor(c), "203.0.113.7");
        (HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados) ultimo = default;
        for (var i = 0; i < 30; i++)
        {
            ultimo = await atacante.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = "intento equivocado " + i });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, ultimo.Estado);
        Assert.Equal("portal.acceso.espera", CodigoDeError(ultimo));
        Assert.True(int.Parse(ultimo.Encabezados!.Valor("Retry-After")!, System.Globalization.CultureInfo.InvariantCulture) > 0);
        for (var i = 0; i < 15; i++)
        {
            _ = await new NavegadorDePortal(Servidor(c), "203.0.113." + (20 + i)).EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = "repartido " + i });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await new NavegadorDePortal(Servidor(c), "203.0.113.99").EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena })).Estado);

        // El dueño, desde su equipo habitual, entra en ese mismo momento.
        _ = await DentroAsync(c, secreto);
        Assert.Equal("activo", await c.EscalarAsync($"SELECT estado FROM core_acceso_portal WHERE correo = '{Correo}'"));

        // Y la espera no es definitiva: pasado el tope y la ventana, desde el origen castigado también entra.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        _ = await DentroAsync(c, secreto, "203.0.113.7");
    }

    [Fact]
    public async Task CP_SYN_84_la_respuesta_es_igual_exista_o_no_el_correo()
    {
        await using var c = await CentralAsync();
        _ = await CuentaAsync(c);
        var existe = await new NavegadorDePortal(Servidor(c), "198.51.100.21").EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = "contraseña equivocada larga" });
        var noExiste = await new NavegadorDePortal(Servidor(c), "198.51.100.22").EnviarAsync("POST", "/sesiones", new { correo = "nadie@ficticia.invalid", contrasena = "contraseña equivocada larga" });
        Assert.Equal(HttpStatusCode.Unauthorized, existe.Estado);
        Assert.Equal(existe.Estado, noExiste.Estado);
        static string SinCorrelacion(JsonElement j) => string.Join("|", j.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => p.Name + "=" + p.Value.GetRawText()));
        Assert.Equal(SinCorrelacion(existe.Cuerpo), SinCorrelacion(noExiste.Cuerpo));
        Assert.Equal("portal.acceso.no_valido", CodigoDeError(noExiste));
        Assert.Null(existe.Encabezados.Valor("Set-Cookie"));
        Assert.Null(noExiste.Encabezados.Valor("Set-Cookie"));

        // Los límites tampoco distinguen: la cuenta inexistente llega a la misma espera con los mismos intentos.
        for (var i = 0; i < 4; i++)
        {
            _ = await new NavegadorDePortal(Servidor(c), "198.51.100.21").EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = "otra equivocada " + i });
            _ = await new NavegadorDePortal(Servidor(c), "198.51.100.22").EnviarAsync("POST", "/sesiones", new { correo = "nadie@ficticia.invalid", contrasena = "otra equivocada " + i });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await new NavegadorDePortal(Servidor(c), "198.51.100.21").EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await new NavegadorDePortal(Servidor(c), "198.51.100.22").EnviarAsync("POST", "/sesiones", new { correo = "nadie@ficticia.invalid", contrasena = Contrasena })).Estado);
    }

    [Fact]
    public async Task IT586_la_invitacion_es_de_un_solo_uso_vence_y_ningun_secreto_queda_en_claro_en_la_base()
    {
        await using var c = await CentralAsync();
        var n = new NavegadorDePortal(Servidor(c));
        var codigo = await InvitacionAsync(c);
        var debil = await n.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Operadora Ficticia", contrasena = "corta" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, debil.Estado);
        Assert.Equal("portal.contrasena.no_cumple_politica", CodigoDeError(debil));

        var aceptada = await n.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Operadora Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = aceptada.Cuerpo.GetProperty("secreto").GetString()!;
        Assert.StartsWith("otpauth://totp/", aceptada.Cuerpo.GetProperty("enlace").GetString()!, StringComparison.Ordinal);
        var otra = await n.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Otra", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.NotFound, otra.Estado);
        Assert.Equal("portal.invitacion.no_valida", CodigoDeError(otra));

        var vencida = await InvitacionAsync(c, "otro@ficticia.invalid");
        c.Reloj.Avanzar(TimeSpan.FromHours(73));
        Assert.Equal(HttpStatusCode.NotFound, (await n.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = vencida, nombre = "Otro", contrasena = Contrasena })).Estado);

        Assert.Equal("pendiente_factor", await c.EscalarAsync($"SELECT estado FROM core_acceso_portal WHERE correo = '{Correo}'"));
        foreach (var literal in new[] { secreto, codigo, Contrasena })
        {
            Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(c.Cadena, literal));
        }

        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_acceso_portal' AND accion = 'aceptar_invitacion'"));
    }

    [Fact]
    public async Task IT586_marca_contra_otros_sitios_inactividad_confirmacion_reciente_salir_y_mis_sesiones()
    {
        await using var c = await CentralAsync();
        var secreto = await CuentaAsync(c);
        var n = await DentroAsync(c, secreto);
        Assert.Equal("portal.marca.no_valida", CodigoDeError(await n.EnviarAsync("POST", "/yo/codigos-recuperacion", conMarca: false)));
        var marca = n.Marca;
        n.Marca = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal("portal.marca.no_valida", CodigoDeError(await n.EnviarAsync("POST", "/yo/codigos-recuperacion")));
        n.Marca = marca;

        var otra = await DentroAsync(c, secreto, "198.51.100.30");
        var lista = await n.EnviarAsync("GET", "/yo/sesiones");
        Assert.Equal(2, lista.Cuerpo.GetProperty("elementos").GetArrayLength());
        var idOtra = lista.Cuerpo.GetProperty("elementos").EnumerateArray().Single(e => !e.GetProperty("actual").GetBoolean()).GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.NoContent, (await n.EnviarAsync("DELETE", "/yo/sesiones/" + idOtra)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otra.EnviarAsync("GET", "/yo/sesiones")).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await n.EnviarAsync("DELETE", "/yo/sesiones/" + Guid.CreateVersion7())).Estado);

        // Pasados 11 minutos sin repetir el factor, «mis sesiones» pide confirmar; repetirlo lo abre otra vez.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        Assert.Equal("portal.sesion.confirmar", CodigoDeError(await n.EnviarAsync("GET", "/yo/sesiones")));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Codigo(c, secreto) })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("GET", "/yo/sesiones")).Estado);

        // Inactividad: 31 minutos sin uso cierran la sesión.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        Assert.Equal("portal.sesion.requerida", CodigoDeError(await n.EnviarAsync("GET", "/yo/sesiones")));
        Assert.Equal("inactividad", await c.EscalarAsync("SELECT motivo_cierre FROM core_sesion_portal ORDER BY creado_en LIMIT 1"));

        var s = await DentroAsync(c, secreto);
        Assert.Equal(HttpStatusCode.NoContent, (await s.EnviarAsync("DELETE", "/sesiones/actual")).Estado);
        Assert.Null(s.Cookie);
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_intento_de_acceso WHERE resultado = 'salida'"));
        foreach (var resultado in new[] { "contrasena_correcta", "segundo_factor_correcto" })
        {
            Assert.True(Convert.ToInt64(await c.EscalarAsync($"SELECT COUNT(*) FROM core_intento_de_acceso WHERE resultado = '{resultado}'"), System.Globalization.CultureInfo.InvariantCulture) > 0);
        }
    }

    [Fact]
    public async Task IT586_el_comando_crear_operador_emite_una_invitacion_de_un_solo_uso()
    {
        await using var c = await CentralAsync();
        void Configurar(Microsoft.AspNetCore.Builder.WebApplicationBuilder b)
        {
            b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = c.Cadena;
            b.Configuration["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto;
            foreach (var (clave, valor) in Ajustes)
            {
                b.Configuration[clave] = valor;
            }
        }

        using var salida = new StringWriter();
        using var errores = new StringWriter();
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", Correo], salida, errores, Configurar));
        Assert.Equal(ComandosDelCentral.Fallido, await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", Correo, "--organizacion", Guid.CreateVersion7().ToString()], salida, errores, Configurar));
        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", Correo, "--organizacion", EscenarioDeSesion.OrganizacionId.ToString()], salida, errores, Configurar));
        var codigo = salida.ToString().Split('\n').First(l => l.StartsWith("Invitación", StringComparison.Ordinal)).Split(": ")[1].Trim();
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.Created, (await n.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Operadora Ficticia", contrasena = Contrasena })).Estado);
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_acceso_portal WHERE es_operador = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT606_sin_llaves_del_portal_el_central_no_arranca_ni_el_comando_corre()
    {
        foreach (var (clave, valor) in new (string, string?)[]
        {
            ("Plataforma:Portal:LlaveDeSecretos", null),
            ("Plataforma:Portal:ClaveAdicional", null),
            ("Plataforma:Portal:ClaveAdicional", Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))),
        })
        {
            var ajustes = new Dictionary<string, string?>(Ajustes) { [clave] = valor };
            var error = await Assert.ThrowsAsync<OptionsValidationException>(() => EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: ajustes));
            Assert.Contains("Plataforma:Portal", error.Message, StringComparison.Ordinal);
        }

        await using var c = await CentralAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var codigo = await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", Correo, "--organizacion", EscenarioDeSesion.OrganizacionId.ToString()], salida, errores, b =>
        {
            b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = c.Cadena;
            b.Configuration["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto;
        });
        Assert.Equal(ComandosDelCentral.Fallido, codigo);
        Assert.Contains("Plataforma:Portal", errores.ToString(), StringComparison.Ordinal);
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_invitacion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT606_X_Forwarded_For_solo_cuenta_si_viene_de_un_proxy_de_confianza()
    {
        const string Proxy = "198.51.100.40";
        const string Cliente = "192.0.2.50";
        const string Ajeno = "198.51.100.41";
        async Task<object?> OrigenAnotadoAsync(EscenarioCentral c, string desde, string reenviado)
        {
            _ = await new NavegadorDePortal(Servidor(c), desde) { ReenviadoPor = reenviado }.EnviarAsync("POST", "/sesiones", new { correo = "nadie@ficticia.invalid", contrasena = "equivocada " + desde });
            return await c.EscalarAsync($"SELECT origen FROM core_intento_de_acceso ORDER BY creado_en DESC, id DESC LIMIT 1");
        }

        // Sin proxies configurados no se cree ningún encabezado: el origen de los límites es la conexión.
        await using (var sin = await CentralAsync())
        {
            Assert.Equal(Proxy, await OrigenAnotadoAsync(sin, Proxy, Cliente));
            sin.Reloj.Avanzar(TimeSpan.FromSeconds(1));
            Assert.Equal("127.0.0.1", await OrigenAnotadoAsync(sin, "127.0.0.1", Cliente));
        }

        await using var con = await CentralAsync(("Plataforma:Central:ProxiesDeConfianza:0", Proxy), ("Plataforma:Central:ProxiesDeConfianza:1", "10.20.0.0/16"));
        Assert.Equal(Cliente, await OrigenAnotadoAsync(con, Proxy, Cliente));
        con.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        Assert.Equal("192.0.2.51", await OrigenAnotadoAsync(con, "10.20.3.4", "192.0.2.51"));
        con.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        Assert.Equal(Ajeno, await OrigenAnotadoAsync(con, Ajeno, "192.0.2.52"));

        // Un origen ajeno no se libra de su espera inventando otra dirección en cada intento.
        for (var i = 0; i < 25; i++)
        {
            _ = await new NavegadorDePortal(Servidor(con), Ajeno) { ReenviadoPor = "192.0.2." + (100 + i) }.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = "intento " + i });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await new NavegadorDePortal(Servidor(con), Ajeno) { ReenviadoPor = "192.0.2.200" }.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena })).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT606_los_codigos_de_recuperacion_se_guardan_con_HMAC_de_una_llave_fuera_de_la_base()
    {
        await using var c = await CentralAsync();
        var secreto = await CuentaAsync(c);
        var n = await DentroAsync(c, secreto);
        var codigos = (await n.EnviarAsync("POST", "/yo/codigos-recuperacion")).Cuerpo.GetProperty("codigos").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(10, codigos.Count);

        // Literales propios: HKDF-SHA256 de la clave adicional con el uso «portal.codigos-de-recuperacion.v1» y HMAC-SHA256 del código sin guion.
        var llave = HKDF.DeriveKey(HashAlgorithmName.SHA256, Convert.FromBase64String(Ajustes["Plataforma:Portal:ClaveAdicional"]!), 32,
            info: Encoding.UTF8.GetBytes("portal.codigos-de-recuperacion.v1"));
        var normalizado = Encoding.UTF8.GetBytes(codigos[0].Replace("-", string.Empty, StringComparison.Ordinal));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_codigo_recuperacion WHERE resumen = X'{Convert.ToHexString(HMACSHA256.HashData(llave, normalizado))}'"));
        Assert.Equal(0L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_codigo_recuperacion WHERE resumen = X'{Convert.ToHexString(SHA256.HashData(normalizado))}'"));

        // Y se verifica con esa llave: el código sirve para pasar el segundo factor.
        var otro = new NavegadorDePortal(Servidor(c));
        _ = await otro.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.OK, (await otro.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigoRecuperacion = codigos[0].ToLowerInvariant() })).Estado);
    }
}
