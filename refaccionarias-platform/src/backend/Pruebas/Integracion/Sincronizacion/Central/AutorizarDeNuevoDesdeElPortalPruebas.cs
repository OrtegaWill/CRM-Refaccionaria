using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-852 parte A (DEC-314 decisión 2, DEC-315 P3 y P4, ADR-018 decisión 7; SPEC-SYN-001 §5, §6.3 y §7): la orden <c>altaPc</c> en la sucursal sobre una PC
/// existente <c>activa</c> o <c>revocada</c> (autorizar de nuevo). Códigos y estados como literales propios (L4); datos ficticios.
/// </summary>
public sealed class AutorizarDeNuevoDesdeElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Montaje(SucursalEnlazada e, NavegadorDePortal a, LicenciaDePrueba licencia) : IAsyncDisposable
    {
        public LicenciaDePrueba Licencia { get; } = licencia;

        public SucursalEnlazada E { get; } = e;

        public NavegadorDePortal A { get; } = a;

        public EscenarioCentral C => E.Central;

        public ValueTask DisposeAsync() => E.DisposeAsync();
    }

    private sealed record Respuesta(HttpStatusCode Estado, JsonElement Cuerpo, string Texto)
    {
        public string Prop(string nombre) => Cuerpo.GetProperty(nombre).GetString()!;
    }

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Hex(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    private async Task<Montaje> MontarAsync()
    {
        var licencia = new LicenciaDePrueba();
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" },
            serviciosSucursal: s => s.AddScoped<ILicencias>(_ => new LicenciasDePrueba(licencia)));
        const string correo = "dueno.852@ficticia.invalid";
        var c = e.Central;
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return new Montaje(e, n, licencia);
    }

    private static Task<Respuesta> AltaAsync(Montaje m, string nombre, string clave) =>
        PostAsync(m, $"/sucursales/{S1}/pcs", new { nombre, tipo = "caja" }, clave);

    private static Task<Respuesta> OtroCodigoAsync(Montaje m, Guid pcId) => PostAsync(m, $"/pcs/{pcId}/codigo", new { }, null);

    private static async Task<Respuesta> PostAsync(Montaje m, string ruta, object cuerpo, string? clave)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(cuerpo, Json);
        var servidor = (TestServer)m.C.Servicios.GetRequiredService<IServer>();
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            c.Request.Path = "/api/v1/portal" + ruta;
            c.Connection.RemoteIpAddress = IPAddress.Parse(m.A.Origen);
            c.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            c.Request.Headers.Cookie = "__Host-portal=" + m.A.Cookie;
            c.Request.Headers["X-Marca-Portal"] = m.A.Marca;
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
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        return new Respuesta((HttpStatusCode)contexto.Response.StatusCode, json, texto);
    }

    private static async Task SincronizarAsync(Montaje m)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
    }

    /// <summary>Una <c>altaPc</c> pendiente copiada de otra, con el dispositivo, el nombre y el resumen dados (la que la sucursal debe rechazar).</summary>
    private static Task<int> InsertarAltaAsync(Montaje m, Guid ordenId, Guid origen, Guid dispositivo, string nombre, string resumen)
    {
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        return m.C.EjecutarSqlAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"SELECT {Bin(ordenId)}, organizacion_id, empresa_id, sucursal_id, tipo, JSON_SET(cuerpo, '$.dispositivoId', '{dispositivo}', '$.nombre', '{nombre}', '$.resumen', '{resumen}'), "
            + $"solicitada_por, vence_en, 'pendiente', '{m.C.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}' FROM syn_orden WHERE id = {Bin(origen)}");
    }

    private static async Task<(string Estado, string Detalle)> RecibidaAsync(Montaje m, Guid ordenId) => (
        await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(ordenId)}"),
        await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(ordenId)}"));

    /// <summary>Monta la sucursal con la PC dada de alta, sincronizada y activada; devuelve su id, el id de la orden original y el nombre.</summary>
    private static async Task<(Guid Pc, Guid Orden, string Codigo)> ActivaAsync(Montaje m, string nombre)
    {
        var r = await AltaAsync(m, nombre, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        await SincronizarAsync(m);
        var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());
        var activada = await m.E.Sucursal.ActivarAsync(r.Prop("codigo"), pc);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        return (Guid.Parse(r.Prop("dispositivoId")), Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!), r.Prop("codigo"));
    }

    private static Task<string> EstadoAsync(Montaje m, Guid pc) =>
        m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pc)}");

    private static Task<long> CodigosAsync(Montaje m, string resumen) =>
        m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_codigo_activacion WHERE resumen = UNHEX('{resumen}')");

    private static async Task<Guid> OrdenAsync(Montaje m, long n, Guid origen, Guid pc, string nombre, string resumen)
    {
        var id = Guid.Parse($"00000000-0000-7000-8000-{n:D12}");
        _ = await InsertarAltaAsync(m, id, origen, pc, nombre, resumen);
        await SincronizarAsync(m);
        return id;
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852A_1_BR_CORE_003_una_alta_sobre_una_pc_activa_guarda_otro_codigo_sin_cambiar_estado_ni_id_ni_nombre_y_anula_el_anterior()
    {
        await using var m = await MontarAsync();
        var (pc, original, _) = await ActivaAsync(m, "caja-852");
        var nuevo = Hex("resumen-852-activa");
        var orden = await OrdenAsync(m, 852001, original, pc, "nombre-del-cuerpo-852", nuevo);

        Assert.Equal("ejecutada", (await RecibidaAsync(m, orden)).Estado);
        Assert.Equal("activa", await EstadoAsync(m, pc));
        Assert.Equal(1, await m.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_dispositivo"));
        Assert.Equal("caja-852", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(pc)}"));
        Assert.Equal(1, await CodigosAsync(m, nuevo));
        // Un segundo código sin usar anula el primero (el ya usado no cuenta): su vencimiento queda antes que el del segundo.
        var segundo = Hex("resumen-852-activa-segundo");
        var otra = await OrdenAsync(m, 852006, original, pc, "caja-852", segundo);
        Assert.Equal("ejecutada", (await RecibidaAsync(m, otra)).Estado);
        Assert.Equal("activa", await EstadoAsync(m, pc));
        Assert.Equal(1, await m.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM syn_codigo_activacion a JOIN syn_codigo_activacion b ON b.resumen = UNHEX('{segundo}') WHERE a.resumen = UNHEX('{nuevo}') AND a.vence_en < b.vence_en"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852A_2_BR_CORE_003_una_alta_sobre_una_pc_revocada_guarda_otro_codigo_y_la_deja_revocada_con_su_id_y_su_nombre()
    {
        await using var m = await MontarAsync();
        var (pc, original, _) = await ActivaAsync(m, "caja-852");
        await m.E.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(pc)}");
        var nuevo = Hex("resumen-852-revocada");
        var orden = await OrdenAsync(m, 852002, original, pc, "otro-nombre-852", nuevo);

        Assert.Equal("ejecutada", (await RecibidaAsync(m, orden)).Estado);
        Assert.Equal("revocada", await EstadoAsync(m, pc));
        Assert.Equal("caja-852", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(pc)}"));
        Assert.Equal(1, await CodigosAsync(m, nuevo));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852A_3_BR_CORE_003_licencia_llena_la_revocada_se_rechaza_con_el_codigo_de_reactivar_y_la_activa_se_ejecuta()
    {
        await using var m = await MontarAsync();
        var (pc, original, _) = await ActivaAsync(m, "caja-852");
        m.Licencia.Llena = true;

        var deActiva = Hex("resumen-852-licencia-activa");
        var ordenActiva = await OrdenAsync(m, 852003, original, pc, "caja-852", deActiva);
        Assert.Equal("ejecutada", (await RecibidaAsync(m, ordenActiva)).Estado);
        Assert.Equal(1, await CodigosAsync(m, deActiva));

        await m.E.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(pc)}");
        var deRevocada = Hex("resumen-852-licencia-revocada");
        var ordenRevocada = await OrdenAsync(m, 852004, original, pc, "caja-852", deRevocada);
        Assert.Equal(("rechazada", "core.licencia.tope_alcanzado"), await RecibidaAsync(m, ordenRevocada));
        Assert.Equal("revocada", await EstadoAsync(m, pc));
        Assert.Equal(0, await CodigosAsync(m, deRevocada));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852A_4_BR_CORE_003_nombre_repetido_la_revocada_cuyo_nombre_tomo_otra_pc_se_rechaza_sin_codigo_nuevo()
    {
        await using var m = await MontarAsync();
        var (pc, original, _) = await ActivaAsync(m, "caja-852");
        await m.E.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(pc)}");
        // Otra PC toma el nombre (la sucursal lo permite porque la revocada no cuenta): llega por orden, como en IT-762.
        var ocupa = Guid.Parse("00000000-0000-7000-8000-000000852101");
        _ = await InsertarAltaAsync(m, Guid.Parse("00000000-0000-7000-8000-000000852007"), original, ocupa, "caja-852", Hex("resumen-852-ocupa"));
        await SincronizarAsync(m);
        Assert.Equal(2, await m.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_dispositivo"));

        var nuevo = Hex("resumen-852-nombre");
        var orden = await OrdenAsync(m, 852005, original, pc, "caja-852", nuevo);

        Assert.Equal(("rechazada", "syn.dispositivo.nombre_repetido"), await RecibidaAsync(m, orden));
        Assert.Equal("revocada", await EstadoAsync(m, pc));
        Assert.Equal(0, await CodigosAsync(m, nuevo));
    }

    private static async Task<long> OrdenesAltaAsync(Montaje m) => Convert.ToInt64(await m.C.EscalarAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'altaPc'"));

    [Fact(Timeout = 300_000)]
    public async Task IT852B_1_BR_CORE_003_otro_codigo_desde_el_portal_sobre_una_pc_activa_emite_la_orden_y_la_sucursal_la_ejecuta_sin_cambiar_estado_ni_id()
    {
        await using var m = await MontarAsync();
        var (pc, _, _) = await ActivaAsync(m, "caja-852");
        await SincronizarAsync(m);
        Assert.Equal("activa", Convert.ToString(await m.C.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pc)}")));

        var otro = await OtroCodigoAsync(m, pc);
        Assert.True(otro.Estado == HttpStatusCode.Accepted, otro.Texto);
        var orden = Guid.Parse(otro.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        await SincronizarAsync(m);

        Assert.Equal("ejecutada", (await RecibidaAsync(m, orden)).Estado);
        Assert.Equal("activa", await EstadoAsync(m, pc));
        Assert.Equal(1, await m.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_dispositivo"));
        Assert.Equal(1, await CodigosAsync(m, Hex(otro.Prop("codigo"))));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852B_2_BR_CORE_003_otro_codigo_desde_el_portal_sobre_una_pc_revocada_se_ejecuta_y_la_deja_revocada_con_su_id_y_su_nombre()
    {
        await using var m = await MontarAsync();
        var (pc, _, _) = await ActivaAsync(m, "caja-852");
        await SincronizarAsync(m);
        await m.E.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(pc)}");
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(pc)}");

        var otro = await OtroCodigoAsync(m, pc);
        Assert.True(otro.Estado == HttpStatusCode.Accepted, otro.Texto);
        var orden = Guid.Parse(otro.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        await SincronizarAsync(m);

        Assert.Equal("ejecutada", (await RecibidaAsync(m, orden)).Estado);
        Assert.Equal("revocada", await EstadoAsync(m, pc));
        Assert.Equal("caja-852", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(pc)}"));
        Assert.Equal(1, await CodigosAsync(m, Hex(otro.Prop("codigo"))));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852B_3_BR_CORE_003_otro_codigo_desde_el_portal_sobre_una_pc_suspendida_da_409_y_no_emite_ninguna_orden()
    {
        await using var m = await MontarAsync();
        var (pc, _, _) = await ActivaAsync(m, "caja-852");
        await SincronizarAsync(m);
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE id = {Bin(pc)}");
        var antes = await OrdenesAltaAsync(m);

        var otro = await OtroCodigoAsync(m, pc);

        Assert.Equal((HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida"), (otro.Estado, otro.Prop("codigo")));
        Assert.Equal(antes, await OrdenesAltaAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT852B_4_BR_CORE_003_otro_codigo_desde_el_portal_sobre_una_revocada_cuyo_nombre_tomo_otra_pc_da_422_nombre_repetido()
    {
        await using var m = await MontarAsync();
        var (pc, _, _) = await ActivaAsync(m, "caja-852");
        await SincronizarAsync(m);
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(pc)}");
        var otra = await AltaAsync(m, "caja-852", Guid.NewGuid().ToString());
        Assert.True(otra.Estado == HttpStatusCode.Accepted, otra.Texto);
        var antes = await OrdenesAltaAsync(m);

        var otro = await OtroCodigoAsync(m, pc);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.dispositivo.nombre_repetido"), (otro.Estado, otro.Prop("codigo")));
        Assert.Equal(antes, await OrdenesAltaAsync(m));
    }
}
