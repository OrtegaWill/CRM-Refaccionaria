using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-762 (menores de IT-693; SPEC-SYN-003 §6 y §8.3, SPEC-SYN-001 §7; BR-CORE-003): bordes del alta de PC por orden. Códigos y estados escritos como
/// literales propios (L4); datos ficticios. Solo pruebas: la producción no se toca.
/// </summary>
public sealed class AltaDePcBordesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Montaje(SucursalEnlazada e, NavegadorDePortal a) : IAsyncDisposable
    {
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
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" },
            serviciosSucursal: s => s.AddScoped<ILicencias>(_ => new LicenciasDePrueba(new LicenciaDePrueba())));
        const string correo = "dueno.762@ficticia.invalid";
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
        return new Montaje(e, n);
    }

    private static async Task<Respuesta> AltaAsync(Montaje m, string nombre, string clave)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { nombre, tipo = "caja" }, Json);
        var servidor = (TestServer)m.C.Servicios.GetRequiredService<IServer>();
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            c.Request.Path = $"/api/v1/portal/sucursales/{S1}/pcs";
            c.Connection.RemoteIpAddress = IPAddress.Parse(m.A.Origen);
            c.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            c.Request.Headers.Cookie = "__Host-portal=" + m.A.Cookie;
            c.Request.Headers["X-Marca-Portal"] = m.A.Marca;
            c.Request.Headers["Idempotency-Key"] = clave;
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

    [Fact(Timeout = 300_000)]
    public async Task IT762_1_BR_CORE_003_codigo_repetido_la_orden_con_un_resumen_ya_en_la_sucursal_se_rechaza_y_no_crea_otra_pc()
    {
        await using var m = await MontarAsync();
        var r = await AltaAsync(m, "caja-762", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var anterior = Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        await SincronizarAsync(m);
        Assert.Equal(1, await m.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_dispositivo"));

        var repetida = Guid.Parse("00000000-0000-7000-8000-000000762001");
        var otraPc = Guid.Parse("00000000-0000-7000-8000-000000762101");
        _ = await InsertarAltaAsync(m, repetida, anterior, otraPc, "caja-762-repetida", Hex(r.Prop("codigo")));
        await SincronizarAsync(m);

        Assert.Equal(("rechazada", "syn.dispositivo.codigo_repetido"), await RecibidaAsync(m, repetida));
        Assert.Equal(1, await m.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_dispositivo"));
        Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(otraPc)}"));
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_codigo_activacion WHERE resumen = UNHEX('{Hex(r.Prop("codigo"))}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT762_2_BR_CORE_003_transicion_invalida_una_alta_sobre_una_pc_suspendida_se_rechaza_sin_cambiar_su_estado()
    {
        await using var m = await MontarAsync();
        var r = await AltaAsync(m, "caja-762", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var pcId = Guid.Parse(r.Prop("dispositivoId"));
        var anterior = Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        await SincronizarAsync(m);
        var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());
        var activada = await m.E.Sucursal.ActivarAsync(r.Prop("codigo"), pc);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        Assert.Equal("activa", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        await m.E.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE id = {Bin(pcId)}");

        var nuevoResumen = Hex("resumen-762-distinto");
        var orden = Guid.Parse("00000000-0000-7000-8000-000000762002");
        _ = await InsertarAltaAsync(m, orden, anterior, pcId, "caja-762", nuevoResumen);
        await SincronizarAsync(m);

        Assert.Equal(("rechazada", "syn.dispositivo.transicion_invalida"), await RecibidaAsync(m, orden));
        Assert.Equal("suspendida", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_codigo_activacion WHERE resumen = UNHEX('{nuevoResumen}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT762_3_misma_clave_y_misma_sucursal_responde_alta_repetida_con_el_mismo_dispositivo_y_una_sola_fila_de_clave()
    {
        await using var m = await MontarAsync();
        var clave = Guid.NewGuid().ToString();
        var primera = await AltaAsync(m, "caja-762", clave);
        Assert.Equal(HttpStatusCode.Accepted, primera.Estado);

        var segunda = await AltaAsync(m, "caja-762", clave);
        Assert.True(segunda.Estado == HttpStatusCode.Conflict, segunda.Texto);
        Assert.Equal("syn.pc.alta_repetida", segunda.Prop("codigo"));
        Assert.Equal(primera.Prop("dispositivoId"), segunda.Prop("dispositivoId"));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_alta_de_pc_clave"));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'altaPc'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT762_4_sucursal_inexistente_da_no_existe_sin_error_de_servidor_y_sin_filas_de_clave_ni_de_orden()
    {
        await using var m = await MontarAsync();
        var ajena = Guid.NewGuid();

        // Directo al caso de uso: la ruta ya filtra la sucursal ajena (404); aquí el INSERT IGNORE descarta la llave foránea.
        await using var alcance = m.C.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var caso = new AltaDePcDelPortal(
            p.GetRequiredService<IConexionOperacion>(), p.GetRequiredService<EmitirOrden>(), p.GetRequiredService<NombresDePc>(),
            p.GetRequiredService<IReloj>(), p.GetRequiredService<IGeneradorIdentificador>());
        var sesion = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, Guid.NewGuid());
        var resultado = await caso.AltaAsync(sesion, ajena, Guid.NewGuid(), "caja-762", "caja", CancellationToken.None);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("core.no_existe", resultado.Error!.Codigo);
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_alta_de_pc_clave"));
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden"));
    }
}
