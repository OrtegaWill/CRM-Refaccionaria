using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-650 (SPEC-SYN-005 §5, §7 y §9; ADR-015 punto 6; ADR-016): las rutas de la sesión de emergencia en el central, por HTTP. Todo rechazo es el mismo 401, la
/// espera es 429 con <c>Retry-After</c>, el origen sale de la conexión y la sucursal no las mapea. Literales propios (L4); usuarios y contraseñas ficticios.
/// </summary>
public sealed class RutasDeSesionDeEmergenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Credencial = "Brisa-Cobre-Nido-7305";
    private const string Cajero = "cajero.ruta.emergencia";
    private const string SinPermiso = "cajero.ruta.sin.operar";
    private const string RutaDesafio = "/api/v1/syn/emergencia/sesion/desafio";
    private const string RutaSesion = "/api/v1/syn/emergencia/sesion";

    private static readonly Guid CajeroId = Guid.Parse("00000000-0000-7000-8000-000000650001");
    private static readonly Guid SinPermisoId = Guid.Parse("00000000-0000-7000-8000-000000650002");
    private static readonly Guid GerenteId = Guid.Parse("00000000-0000-7000-8000-000000650003");
    private static readonly Guid RolOperarId = Guid.Parse("00000000-0000-7000-8000-000000650011");
    private static readonly Guid RolActivarId = Guid.Parse("00000000-0000-7000-8000-000000650012");

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private sealed record Respuesta(HttpStatusCode Estado, string Texto, JsonElement Cuerpo, string? CacheControl, string? RetryAfter);

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, PcDePrueba otra) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        public PcDePrueba Otra { get; } = otra;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            Otra.Dispose();
            await E.DisposeAsync();
        }
    }

    private async Task<Montaje> MontarAsync(bool conEmergencia = true)
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-ruta-1");
        var otra = await e.Sucursal.NuevaPcActivaAsync(token, "caja-ruta-2");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        foreach (var (id, nombre) in new[] { (CajeroId, Cajero), (SinPermisoId, SinPermiso), (GerenteId, "gerente.ruta.emergencia") })
        {
            _ = await e.Central.EjecutarSqlAsync(
                "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, intentos_fallidos, debe_cambiar_contrasena, creado_en, version) "
                + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, '{nombre}', 'Persona Ficticia', 'sin-contrasena', 'activo', 0, 0, UTC_TIMESTAMP(3), 1)");
        }

        foreach (var (rol, permiso, usuario) in new[] { (RolOperarId, "syn.emergencia.operar", CajeroId), (RolActivarId, "syn.emergencia.activar", GerenteId) })
        {
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES ({Bin(rol)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'Rol ficticio {permiso}', 0, UTC_TIMESTAMP(3))");
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT IGNORE INTO core_permiso (id, codigo, modulo, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), '{permiso}', 'syn', 'Permiso de prueba', UTC_TIMESTAMP(3))");
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = '{permiso}'");
            _ = await e.Central.EjecutarSqlAsync(
                "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, UTC_TIMESTAMP(3))");
        }

        var portal = new SesionDePortal(Guid.Parse("00000000-0000-7000-8000-000000650021"), GerenteId, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, [], false);
        foreach (var usuario in new[] { CajeroId, SinPermisoId })
        {
            await using var alcance = e.Central.Servicios.CreateAsyncScope();
            var alta = await alcance.ServiceProvider.GetRequiredService<AdministrarCredencialDeEmergencia>()
                .DarDeAltaAsync(portal, EscenarioDeSesion.SucursalId, usuario, Credencial, CancellationToken.None);
            Assert.True(alta.EsCorrecto, alta.Error?.Codigo);
        }

        if (conEmergencia)
        {
            await AbrirEmergenciaAsync(e);
        }

        return new Montaje(e, pc, otra);
    }

    private static async Task AbrirEmergenciaAsync(SucursalEnlazada e)
    {
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var abierta = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>()
            .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "Servidor caído (prueba ficticia)", CancellationToken.None);
        Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
    }

    /// <summary>POST al central desde una dirección de conexión dada (el servidor de prueba no tiene una propia), con un encabezado opcional.</summary>
    private static async Task<Respuesta> PostAsync(SucursalEnlazada e, string ruta, string origen, object? cuerpo, string? reenviadoPor = null, byte[]? crudo = null)
    {
        var bytes = crudo ?? JsonSerializer.SerializeToUtf8Bytes(cuerpo, JsonSerializerOptions.Web);
        var servidor = (TestServer)e.Central.Servicios.GetRequiredService<IServer>();
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            c.Request.Path = ruta;
            c.Request.ContentType = "application/json";
            c.Request.ContentLength = bytes.Length;
            c.Request.Body = new MemoryStream(bytes);
            c.Request.Headers.UserAgent = "NavegadorFicticio/6.5";
            c.Connection.RemoteIpAddress = IPAddress.Parse(origen);
            if (reenviadoPor is not null)
            {
                c.Request.Headers["X-Forwarded-For"] = reenviadoPor;
            }
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        return new Respuesta(
            (HttpStatusCode)contexto.Response.StatusCode, texto, json, contexto.Response.Headers.CacheControl.ToString(), contexto.Response.Headers.RetryAfter.ToString());
    }

    private static Task<Respuesta> DesafioAsync(SucursalEnlazada e, Guid pcId, string origen) => PostAsync(e, RutaDesafio, origen, new { dispositivoId = pcId });

    private static async Task<string> DesafioEmitidoAsync(SucursalEnlazada e, Guid pcId, string origen)
    {
        var r = await DesafioAsync(e, pcId, origen);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return r.Cuerpo.GetProperty("desafio").GetString()!;
    }

    private static Task<Respuesta> SesionAsync(SucursalEnlazada e, string origen, Guid pcId, string? desafio, string? firma, string usuario, string? credencial, string? reenviadoPor = null) =>
        PostAsync(e, RutaSesion, origen, new { dispositivo = new { id = pcId, desafio, firma }, usuario, credencial, origen = "203.0.113.250" }, reenviadoPor);

    /// <summary>Pide el desafío por la ruta, lo firma con la PC (o con lo que se indique) y abre la sesión.</summary>
    private static async Task<Respuesta> EntrarAsync(
        Montaje m, string origen, PcDePrueba? pc = null, string usuario = Cajero, string? credencial = Credencial, Func<string, string>? firma = null, string? reenviadoPor = null)
    {
        pc ??= m.Pc;
        var desafio = await DesafioEmitidoAsync(m.E, pc.Id, origen);
        return await SesionAsync(m.E, origen, pc.Id, desafio, firma?.Invoke(desafio) ?? pc.Firmar(desafio), usuario, credencial, reenviadoPor);
    }

    /// <summary>El rechazo uniforme: 401 con el código de D2, sin caché, y el mismo cuerpo salvo la correlación.</summary>
    private static string Rechazo(Respuesta r)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, r.Estado);
        Assert.Equal("no-store", r.CacheControl);
        Assert.Equal("autenticacion", r.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal("syn.emergencia.acceso_no_valido", r.Cuerpo.GetProperty("codigo").GetString());
        Assert.False(r.Cuerpo.TryGetProperty("motivo", out _));
        return string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => p.Name + "=" + p.Value.GetRawText()));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT650_1_desafio_y_sesion_por_la_ruta_dan_un_token_de_10_horas_sin_cache_y_el_desafio_no_sirve_dos_veces()
    {
        await using var m = await MontarAsync();
        var e = m.E;

        var desafio = await DesafioAsync(e, m.Pc.Id, "10.65.0.1");
        Assert.Equal(HttpStatusCode.OK, desafio.Estado);
        Assert.Equal("no-store", desafio.CacheControl);
        Assert.True(desafio.Cuerpo.TryGetProperty("venceEn", out _));
        var texto = desafio.Cuerpo.GetProperty("desafio").GetString()!;

        var abierta = await SesionAsync(e, "10.65.0.1", m.Pc.Id, texto, m.Pc.Firmar(texto), Cajero, Credencial);
        Assert.Equal(HttpStatusCode.OK, abierta.Estado);
        Assert.Equal("no-store", abierta.CacheControl);
        var token = abierta.Cuerpo.GetProperty("token").GetString();
        Assert.Equal(e.Central.Reloj.Ahora.AddHours(10).ToUnixTimeMilliseconds(), abierta.Cuerpo.GetProperty("venceEn").GetDateTimeOffset().ToUnixTimeMilliseconds());
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var leida = await alcance.ServiceProvider.GetRequiredService<LeerSesionDeEmergencia>().EjecutarAsync(token, m.Pc.Id, CancellationToken.None);
            Assert.Equal((CajeroId, m.Pc.Id), (leida?.UsuarioId, leida?.DispositivoId));
        }

        // Mutación 2: el mismo desafío firmado, otra vez, se rechaza.
        _ = Rechazo(await SesionAsync(e, "10.65.0.1", m.Pc.Id, texto, m.Pc.Firmar(texto), Cajero, Credencial));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_sesion_emergencia"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT650_2_todo_rechazo_responde_igual_sin_decir_si_falta_emergencia_pc_firma_usuario_credencial_o_permiso()
    {
        await using var m = await MontarAsync(conEmergencia: false);
        var e = m.E;

        // Mutación 1: sin emergencia abierta, el desafío es el mismo 403 que el de una PC desconocida, y uno de la ruta normal firmado no abre sesión.
        var sinEmergencia = await DesafioAsync(e, m.Pc.Id, "10.65.1.1");
        var desconocida = await DesafioAsync(e, Guid.Parse("00000000-0000-7000-8000-000000650099"), "10.65.1.1");
        var noGuid = await PostAsync(e, RutaDesafio, "10.65.1.1", new { dispositivoId = "no-es-guid" });
        foreach (var r in new[] { sinEmergencia, desconocida, noGuid })
        {
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("no-store", r.CacheControl);
            Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Cuerpo.GetProperty("codigo").GetString());
            Assert.Equal("no-reconocida", r.Cuerpo.GetProperty("motivo").GetString());
        }

        string normal;
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            normal = (await alcance.ServiceProvider.GetRequiredService<EmitirDesafio>().EjecutarAsync(m.Pc.Id, "10.65.1.2", CancellationToken.None)).Valor.Desafio!.Desafio;
        }

        var esperado = Rechazo(await SesionAsync(e, "10.65.1.2", m.Pc.Id, normal, m.Pc.Firmar(normal), Cajero, Credencial));

        await AbrirEmergenciaAsync(e);

        // Mutación 3: credencial mala, usuario desconocido, sin credencial, sin permiso, firma de otra PC y sin dispositivo: el mismo cuerpo.
        Assert.Equal(esperado, Rechazo(await EntrarAsync(m, "10.65.2.1", credencial: "Clave-Equivocada-0650")));
        Assert.Equal(esperado, Rechazo(await EntrarAsync(m, "10.65.2.2", usuario: "nadie.existe")));
        Assert.Equal(esperado, Rechazo(await EntrarAsync(m, "10.65.2.3", credencial: null)));
        Assert.Equal(esperado, Rechazo(await EntrarAsync(m, "10.65.2.4", usuario: SinPermiso)));
        Assert.Equal(esperado, Rechazo(await EntrarAsync(m, "10.65.2.5", firma: d => m.Otra.Firmar(d))));
        Assert.Equal(esperado, Rechazo(await PostAsync(e, RutaSesion, "10.65.2.6", new { usuario = Cajero, credencial = Credencial })));

        // Mutación 1: PC revocada en el central: el desafío es el 403 de siempre y un desafío firmado de antes ya no abre sesión.
        var previo = await DesafioEmitidoAsync(e, m.Otra.Id, "10.65.3.1");
        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(m.Otra.Id)}");
        var revocada = await DesafioAsync(e, m.Otra.Id, "10.65.3.1");
        Assert.Equal(desconocida.Cuerpo.GetProperty("codigo").GetString(), revocada.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal("no-reconocida", revocada.Cuerpo.GetProperty("motivo").GetString());
        Assert.Equal(esperado, Rechazo(await SesionAsync(e, "10.65.3.1", m.Otra.Id, previo, m.Otra.Firmar(previo), Cajero, Credencial)));

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_sesion_emergencia"));
        Assert.Equal(HttpStatusCode.OK, (await EntrarAsync(m, "10.65.3.2")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT650_3_tras_los_fallos_del_limite_espera_con_429_y_Retry_After_y_el_origen_es_la_conexion_no_el_cuerpo_ni_un_proxy_sin_confianza()
    {
        await using var m = await MontarAsync();
        var e = m.E;

        // Cinco fallos de la cuenta desde un origen (UmbralPorCuentaYOrigen); el cuerpo dice otro origen y no cuenta.
        for (var i = 0; i < 5; i++)
        {
            _ = Rechazo(await EntrarAsync(m, "10.65.4.1", credencial: "Clave-Equivocada-0650"));
        }

        Assert.Equal(5, await e.EnCentralAsync("SELECT COUNT(*) FROM core_intento_de_acceso WHERE origen = '10.65.4.1' AND resultado = 'rechazado'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_intento_de_acceso WHERE origen = '203.0.113.250'"));

        // Mutación 5: con la credencial correcta y firma válida, desde ese origen, espera; ni un X-Forwarded-For sin proxy de confianza lo saca.
        foreach (var reenviado in new[] { null, "198.51.100.7" })
        {
            var desafio = await DesafioEmitidoAsync(e, m.Pc.Id, "10.65.4.1");
            var espera = await SesionAsync(e, "10.65.4.1", m.Pc.Id, desafio, m.Pc.Firmar(desafio), Cajero, Credencial, reenviado);
            Assert.Equal(HttpStatusCode.TooManyRequests, espera.Estado);
            Assert.Equal("no-store", espera.CacheControl);
            Assert.True(int.TryParse(espera.RetryAfter, System.Globalization.CultureInfo.InvariantCulture, out var segundos) && segundos >= 1, espera.RetryAfter);
            Assert.Equal("portal.acceso.espera", espera.Cuerpo.GetProperty("codigo").GetString());
        }

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_sesion_emergencia"));

        // Desde otra conexión la misma cuenta entra: el límite es por la conexión.
        Assert.Equal(HttpStatusCode.OK, (await EntrarAsync(m, "10.65.4.2")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT650_4_las_rutas_topan_el_cuerpo_a_4_KB_y_la_sucursal_no_tiene_estas_rutas()
    {
        await using var m = await MontarAsync();
        var e = m.E;

        // El servidor de prueba no aplica el tope (Kestrel sí): se comprueba que las dos rutas lo declaran, de 4 KB.
        var rutas = e.Central.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.RoutePattern.RawText is { } t && t.StartsWith("/api/v1/syn/emergencia/", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { RutaSesion, RutaDesafio }, rutas.Select(r => r.RoutePattern.RawText).Order(StringComparer.Ordinal));
        Assert.All(rutas, r => Assert.Equal(4096, r.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize));

        // Un cuerpo que no es JSON no se lee ni cuenta como intento.
        var malo = await PostAsync(e, RutaSesion, "10.65.5.1", null, crudo: Encoding.UTF8.GetBytes("{no es json"));
        Assert.Equal(HttpStatusCode.BadRequest, malo.Estado);
        Assert.Equal("no-store", malo.CacheControl);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_intento_de_acceso"));

        // Mutación 4: en la sucursal, las dos rutas no existen.
        foreach (var ruta in new[] { RutaDesafio, RutaSesion })
        {
            using var respuesta = await e.Sucursal.Cliente.PostAsJsonAsync(ruta, new { dispositivoId = m.Pc.Id });
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        }
    }
}
