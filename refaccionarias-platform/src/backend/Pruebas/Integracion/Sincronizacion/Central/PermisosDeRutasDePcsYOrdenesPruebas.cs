using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-822 (SPEC-SYN-003 §6, BR-CORE-003): el 403 propio (<c>core.permiso.denegado</c>, sin orden ni bitácora) de las rutas de PCs y órdenes del portal sin
/// <c>syn.dispositivo.administrar</c> (PCs) o <c>syn.enlace.administrar</c> (órdenes), con control positivo del mismo permiso. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PermisosDeRutasDePcsYOrdenesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, NavegadorDePortal sin, NavegadorDePortal disp, NavegadorDePortal enlace) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        /// <summary>Solo <c>syn.estado.consultar</c>.</summary>
        public NavegadorDePortal Sin { get; } = sin;

        /// <summary>Solo <c>syn.dispositivo.administrar</c>.</summary>
        public NavegadorDePortal Disp { get; } = disp;

        /// <summary>Solo <c>syn.enlace.administrar</c>.</summary>
        public NavegadorDePortal Enlace { get; } = enlace;

        public EscenarioCentral C => E.Central;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            await E.DisposeAsync();
        }
    }

    private sealed record Respuesta(HttpStatusCode Estado, JsonElement Cuerpo, string Texto)
    {
        public string Codigo => Cuerpo.ValueKind == JsonValueKind.Object && Cuerpo.TryGetProperty("codigo", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()! : string.Empty;
    }

    private static string Bin(object id) => $"UUID_TO_BIN('{id}')";

    private async Task<Montaje> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-822");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        return new Montaje(
            e, pc,
            await PersonaConPermisosAsync(e.Central, "consultor.822@ficticia.invalid", "syn.estado.consultar"),
            await PersonaConPermisosAsync(e.Central, "gestor.822@ficticia.invalid", "syn.dispositivo.administrar"),
            await PersonaConPermisosAsync(e.Central, "enlace.822@ficticia.invalid", "syn.enlace.administrar"));
    }

    /// <summary>Persona de la empresa con un rol de empresa y solo los permisos dados (sin administrar la organización), ya con sesión y segundo factor (IT-712).</summary>
    private static async Task<NavegadorDePortal> PersonaConPermisosAsync(EscenarioCentral c, string correo, params string[] permisos)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'empresa', {Bin(EscenarioDeSesion.EmpresaId)}, UTC_TIMESTAMP(3))");
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    /// <summary>POST con cookie y marca de la persona y, si se da, <c>Idempotency-Key</c> (el navegador común no la manda).</summary>
    private static async Task<Respuesta> PostAsync(Montaje m, NavegadorDePortal n, string ruta, object cuerpo, string? clave = null)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(cuerpo, Json);
        var servidor = (TestServer)m.C.Servicios.GetRequiredService<IServer>();
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            c.Request.Path = "/api/v1/portal" + ruta;
            c.Connection.RemoteIpAddress = IPAddress.Parse(n.Origen);
            c.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            c.Request.Headers.Cookie = "__Host-portal=" + n.Cookie;
            c.Request.Headers["X-Marca-Portal"] = n.Marca;
            if (clave is not null)
            {
                c.Request.Headers["Idempotency-Key"] = clave;
            }

            c.Request.ContentType = "application/json";
            c.Request.ContentLength = bytes.Length;
            c.Request.Body = new MemoryStream(bytes);
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        return new Respuesta((HttpStatusCode)contexto.Response.StatusCode, texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default, texto);
    }

    private static async Task<Respuesta> ConAsync(Montaje m, NavegadorDePortal n, string metodo, string ruta, object? cuerpo = null)
    {
        if (metodo == "POST")
        {
            return await PostAsync(m, n, ruta, cuerpo ?? new { }, ruta.EndsWith("/pcs", StringComparison.Ordinal) ? Guid.NewGuid().ToString() : null);
        }

        var r = await n.EnviarAsync(metodo, ruta, cuerpo);
        return new Respuesta(r.Estado, r.Cuerpo, r.Cuerpo.ToString());
    }

    private static Task<long> FilasAsync(Montaje m) =>
        m.E.EnCentralAsync("SELECT (SELECT COUNT(*) FROM syn_orden) * 1000 + (SELECT COUNT(*) FROM core_bitacora)");

    /// <summary>La petición sin el permiso: 403 <c>core.permiso.denegado</c>, sin cuerpo de datos y sin orden ni bitácora nuevas.</summary>
    private static async Task DenegadaAsync(Montaje m, NavegadorDePortal n, string metodo, string ruta, object? cuerpo = null)
    {
        var antes = await FilasAsync(m);
        var r = await ConAsync(m, n, metodo, ruta, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Forbidden && r.Codigo == "core.permiso.denegado", $"{metodo} {ruta}: {(int)r.Estado} {r.Texto}");
        Assert.False(r.Cuerpo.TryGetProperty("elementos", out _));
        Assert.Equal(antes, await FilasAsync(m));
    }

    private static async Task<Respuesta> PermitidaAsync(Montaje m, NavegadorDePortal n, string metodo, string ruta, HttpStatusCode esperado, object? cuerpo = null)
    {
        var r = await ConAsync(m, n, metodo, ruta, cuerpo);
        Assert.True(r.Estado == esperado, $"{metodo} {ruta}: {(int)r.Estado} {r.Texto}");
        return r;
    }

    private static async Task SincronizarAsync(Montaje m)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT822_1_BR_CORE_003_alta_de_pc_sin_syn_dispositivo_administrar_403_sin_orden_ni_bitacora_y_con_el_permiso_202()
    {
        await using var m = await MontarAsync();
        var ruta = $"/sucursales/{S1}/pcs";

        await DenegadaAsync(m, m.Sin, "POST", ruta, new { nombre = "caja-822x", tipo = "caja" });
        await DenegadaAsync(m, m.Enlace, "POST", ruta, new { nombre = "caja-822x", tipo = "caja" });

        var antes = await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'altaPc'");
        _ = await PermitidaAsync(m, m.Disp, "POST", ruta, HttpStatusCode.Accepted, new { nombre = "caja-822y", tipo = "caja" });
        Assert.Equal(antes + 1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'altaPc'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT822_2_BR_CORE_003_otro_codigo_sin_syn_dispositivo_administrar_403_y_con_el_permiso_202()
    {
        await using var m = await MontarAsync();
        var alta = await PermitidaAsync(m, m.Disp, "POST", $"/sucursales/{S1}/pcs", HttpStatusCode.Accepted, new { nombre = "caja-822z", tipo = "caja" });
        var porCrear = alta.Cuerpo.GetProperty("dispositivoId").GetString()!;

        await DenegadaAsync(m, m.Sin, "POST", $"/pcs/{porCrear}/codigo");
        await DenegadaAsync(m, m.Enlace, "POST", $"/pcs/{m.Pc.Id}/codigo");

        _ = await PermitidaAsync(m, m.Disp, "POST", $"/pcs/{porCrear}/codigo", HttpStatusCode.Accepted);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT822_3_BR_CORE_003_suspender_reactivar_y_revocar_sin_syn_dispositivo_administrar_403_y_con_el_permiso_202()
    {
        await using var m = await MontarAsync();
        foreach (var accion in new[] { "suspender", "revocar", "reactivar" })
        {
            await DenegadaAsync(m, m.Sin, "POST", $"/pcs/{m.Pc.Id}/{accion}");
            await DenegadaAsync(m, m.Enlace, "POST", $"/pcs/{m.Pc.Id}/{accion}");
        }

        _ = await PermitidaAsync(m, m.Disp, "POST", $"/pcs/{m.Pc.Id}/suspender", HttpStatusCode.Accepted);
        await SincronizarAsync(m);
        _ = await PermitidaAsync(m, m.Disp, "POST", $"/pcs/{m.Pc.Id}/reactivar", HttpStatusCode.Accepted);
        _ = await PermitidaAsync(m, m.Disp, "POST", $"/pcs/{m.Pc.Id}/revocar", HttpStatusCode.Accepted);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT822_4_BR_CORE_003_listar_pcs_sin_syn_dispositivo_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        await DenegadaAsync(m, m.Sin, "GET", $"/sucursales/{S1}/pcs");
        await DenegadaAsync(m, m.Enlace, "GET", $"/sucursales/{S1}/pcs");

        var r = await PermitidaAsync(m, m.Disp, "GET", $"/sucursales/{S1}/pcs", HttpStatusCode.OK);
        Assert.Contains(m.Pc.Id.ToString(), r.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT822_5_BR_CORE_003_listar_y_cancelar_ordenes_sin_syn_enlace_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        var alta = await PermitidaAsync(m, m.Disp, "POST", $"/sucursales/{S1}/pcs", HttpStatusCode.Accepted, new { nombre = "caja-822o", tipo = "caja" });
        var orden = alta.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!;

        await DenegadaAsync(m, m.Sin, "GET", $"/ordenes?sucursalId={S1}");
        await DenegadaAsync(m, m.Disp, "GET", $"/ordenes?sucursalId={S1}");
        await DenegadaAsync(m, m.Sin, "DELETE", $"/ordenes/{orden}");
        await DenegadaAsync(m, m.Disp, "DELETE", $"/ordenes/{orden}");
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(orden)}"));

        var lista = await PermitidaAsync(m, m.Enlace, "GET", $"/ordenes?sucursalId={S1}", HttpStatusCode.OK);
        Assert.Contains(orden, lista.Texto, StringComparison.Ordinal);
        _ = await PermitidaAsync(m, m.Enlace, "DELETE", $"/ordenes/{orden}", HttpStatusCode.OK);
        Assert.NotEqual("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(orden)}"));
    }
}
