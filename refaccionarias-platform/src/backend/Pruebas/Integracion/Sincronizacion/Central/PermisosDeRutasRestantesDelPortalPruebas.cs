using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-827 (SPEC-SYN-003 §6, BR-CORE-003): el 403 propio (<c>core.permiso.denegado</c>, sin orden ni bitácora) de las rutas de PCs y órdenes del portal sin
/// <c>syn.dispositivo.administrar</c> (PCs) o <c>syn.enlace.administrar</c> (órdenes), con control positivo del mismo permiso. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PermisosDeRutasRestantesDelPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, string caja, NavegadorDePortal sin, NavegadorDePortal disp, NavegadorDePortal enlace) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        /// <summary>Caja C1, ya en la copia del central, asignada a la PC.</summary>
        public string Caja { get; } = caja;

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
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" }, EscenarioCaja.Ajustes);
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-827");
        var admin = await e.Sucursal.ConPermisosAsync("admin-caja", EscenarioCaja.PermisosDeAdministrador);
        var usuario = await e.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'admin-caja'");
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) "
            + $"VALUES ({Bin(usuario)}, {Bin(EscenarioDeSesion.OrganizacionId)}, 'admin-caja', 'Persona Ficticia', 'x', UTC_TIMESTAMP(3))");
        var caja = await e.Sucursal.CajaAsync(admin, "C1", pc.Id);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        return new Montaje(
            e, pc, caja,
            await PersonaConPermisosAsync(e.Central, "consultor.827@ficticia.invalid", "syn.estado.consultar"),
            await PersonaConPermisosAsync(e.Central, "gestor.827@ficticia.invalid", "syn.dispositivo.administrar"),
            await PersonaConPermisosAsync(e.Central, "enlace.827@ficticia.invalid", "syn.enlace.administrar"));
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
    public async Task IT827_1_BR_CORE_003_renombrar_pc_sin_syn_dispositivo_administrar_403_sin_orden_ni_bitacora_y_con_el_permiso_202()
    {
        await using var m = await MontarAsync();
        var ruta = $"/pcs/{m.Pc.Id}/renombrar";
        await DenegadaAsync(m, m.Sin, "POST", ruta, new { nombre = "caja-827x" });
        await DenegadaAsync(m, m.Enlace, "POST", ruta, new { nombre = "caja-827x" });

        var antes = await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'renombrarPc'");
        _ = await PermitidaAsync(m, m.Disp, "POST", ruta, HttpStatusCode.Accepted, new { nombre = "caja-827y" });
        Assert.Equal(antes + 1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'renombrarPc'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT827_2_BR_CORE_003_historial_de_pc_sin_syn_dispositivo_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        await DenegadaAsync(m, m.Sin, "GET", $"/pcs/{m.Pc.Id}/historial");
        await DenegadaAsync(m, m.Enlace, "GET", $"/pcs/{m.Pc.Id}/historial");
        var r = await PermitidaAsync(m, m.Disp, "GET", $"/pcs/{m.Pc.Id}/historial", HttpStatusCode.OK);
        Assert.True(r.Cuerpo.TryGetProperty("elementos", out _), r.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT827_3_BR_CORE_003_reasignar_pc_sin_syn_dispositivo_administrar_403_sin_orden_y_con_el_permiso_202()
    {
        await using var m = await MontarAsync();
        var ruta = $"/pcs/{m.Pc.Id}/reasignar";
        await DenegadaAsync(m, m.Sin, "POST", ruta, new { cajaId = (string?)null });
        await DenegadaAsync(m, m.Enlace, "POST", ruta, new { cajaId = (string?)null });

        var antes = await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reasignarPc'");
        _ = await PermitidaAsync(m, m.Disp, "POST", ruta, HttpStatusCode.Accepted, new { cajaId = (string?)null });
        Assert.Equal(antes + 1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reasignarPc'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT827_4_BR_CORE_003_cajas_de_la_sucursal_sin_syn_dispositivo_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        await DenegadaAsync(m, m.Sin, "GET", $"/sucursales/{S1}/cajas");
        await DenegadaAsync(m, m.Enlace, "GET", $"/sucursales/{S1}/cajas");
        var r = await PermitidaAsync(m, m.Disp, "GET", $"/sucursales/{S1}/cajas", HttpStatusCode.OK);
        Assert.Contains(m.Caja, r.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT827_5_BR_CORE_003_codigo_y_suspender_enlace_sin_syn_enlace_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        foreach (var (ruta, cuerpo) in new (string, object?)[] { ($"/sucursales/{S1}/codigo-enlace", new { modo = "nueva" }), ($"/sucursales/{S1}/suspender-enlace", null) })
        {
            await DenegadaAsync(m, m.Sin, "POST", ruta, cuerpo);
            await DenegadaAsync(m, m.Disp, "POST", ruta, cuerpo);
        }

        _ = await PermitidaAsync(m, m.Enlace, "POST", $"/sucursales/{S1}/codigo-enlace", HttpStatusCode.OK, new { modo = "nueva" });
        _ = await PermitidaAsync(m, m.Enlace, "POST", $"/sucursales/{S1}/suspender-enlace", HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT827_6_BR_CORE_003_revocar_enlace_sin_syn_enlace_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        var ruta = $"/sucursales/{S1}/revocar-enlace";
        await DenegadaAsync(m, m.Sin, "POST", ruta);
        await DenegadaAsync(m, m.Disp, "POST", ruta);
        _ = await PermitidaAsync(m, m.Enlace, "POST", ruta, HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT827_7_BR_CORE_003_estado_de_una_sucursal_sin_syn_estado_consultar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        var ruta = $"/sucursales/{S1}/estado";
        await DenegadaAsync(m, m.Disp, "GET", ruta);
        await DenegadaAsync(m, m.Enlace, "GET", ruta);
        var r = await PermitidaAsync(m, m.Sin, "GET", ruta, HttpStatusCode.OK);
        Assert.Contains(S1.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>La lista no da 403: sin <c>syn.estado.consultar</c> no lista las sucursales (el filtro es el contrato de la ruta); con él, las lista.</summary>
    [Fact(Timeout = 300_000)]
    public async Task IT827_8_BR_CORE_003_estado_de_las_sucursales_sin_syn_estado_consultar_no_lista_ninguna_y_con_el_permiso_la_lista()
    {
        await using var m = await MontarAsync();
        foreach (var persona in new[] { m.Disp, m.Enlace })
        {
            var sin = await PermitidaAsync(m, persona, "GET", "/sucursales/estado", HttpStatusCode.OK);
            Assert.Equal(0, sin.Cuerpo.GetProperty("elementos").GetArrayLength());
            Assert.DoesNotContain(S1.ToString(), sin.Texto, StringComparison.OrdinalIgnoreCase);
        }

        var con = await PermitidaAsync(m, m.Sin, "GET", "/sucursales/estado", HttpStatusCode.OK);
        Assert.Contains(S1.ToString(), con.Texto, StringComparison.OrdinalIgnoreCase);
    }
}
