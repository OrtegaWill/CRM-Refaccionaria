using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1200 (SPEC-SYN-001 §5, §6 y §9; CA-314-09 para iPhone y iPad): el perfil de iOS (<c>equipo.mobileconfig</c>) se descarga una sola vez y
/// vence a los 5 minutos, como el <c>.p12</c> de Android que ya prueba <c>ActivacionDeMovilPruebas</c>. Contra Kestrel real; literales propios (L4);
/// datos ficticios.
/// </summary>
public sealed class DescargaUnicaDelPerfilDeIosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/syn/activacion/movil";

    private static Task<RespuestaHttp> ActivarAsync(MontajeConCertificadoDeCliente m, object cuerpo) => m.EnviarAsync(HttpMethod.Post, Ruta, null, null, null, cuerpo);

    private static async Task<(HttpStatusCode Estado, byte[] Bytes, string? Tipo, string? Nombre, string? Cache)> DescargarAsync(MontajeConCertificadoDeCliente m, string ruta)
    {
        using var cliente = m.Cliente(null);
        using var r = await cliente.GetAsync(ruta);
        return (r.StatusCode, await r.Content.ReadAsByteArrayAsync(), r.Content.Headers.ContentType?.MediaType, r.Content.Headers.ContentDisposition?.FileName, r.Headers.CacheControl?.ToString());
    }

    private static string Texto((HttpStatusCode Estado, byte[] Bytes, string? Tipo, string? Nombre, string? Cache) r) => Encoding.UTF8.GetString(r.Bytes);

    /// <summary>El cuerpo de un 404 sin el identificador de correlación de la petición (32 hexadecimales), que cambia en cada llamada.</summary>
    private static string SinCorrelacion(string texto) => Regex.Replace(texto, "[0-9a-fA-F]{32}", "#");

    private static void AssertNoExiste((HttpStatusCode Estado, byte[] Bytes, string? Tipo, string? Nombre, string? Cache) r)
    {
        Assert.Equal(HttpStatusCode.NotFound, r.Estado);
        Assert.Contains("\"core.no_existe\"", Texto(r), StringComparison.Ordinal);
    }

    /// <summary>Activa una tableta con <c>plataforma = "ios"</c> y devuelve su id y la ruta del perfil.</summary>
    private static async Task<(string Id, string Descarga)> ActivarTabletaAsync(EscenarioDeSesion e, MontajeConCertificadoDeCliente m, string admin, string nombre)
    {
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, nombre, "tableta");
        var r = await ActivarAsync(m, new { codigo, plataforma = "ios" });
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(id, r.Propiedad("dispositivoId"));
        var descarga = r.Propiedad("descarga")!;
        Assert.Matches("^/api/v1/syn/activacion/movil/[0-9A-F]{64}$", descarga);
        return (id, descarga);
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_ios_el_perfil_se_descarga_una_sola_vez_y_la_segunda_da_404_igual_que_una_ficha_inventada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (_, descarga) = await ActivarTabletaAsync(e, m, await e.AdministradorAsync(), "Tableta 1");

        var primera = await DescargarAsync(m, descarga);
        var segunda = await DescargarAsync(m, descarga);
        var inventada = await DescargarAsync(m, $"{Ruta}/{new string('0', 64)}");

        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        Assert.Equal("application/x-apple-aspen-config", primera.Tipo);
        Assert.Equal("equipo.mobileconfig", primera.Nombre);
        Assert.Equal("no-store", primera.Cache);
        Assert.StartsWith("<?xml", Texto(primera), StringComparison.Ordinal);
        AssertNoExiste(segunda);
        AssertNoExiste(inventada);
        Assert.Equal(SinCorrelacion(Texto(inventada)), SinCorrelacion(Texto(segunda)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_ios_de_seis_descargas_a_la_vez_solo_una_recibe_el_perfil()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (_, descarga) = await ActivarTabletaAsync(e, m, await e.AdministradorAsync(), "Tableta 1");

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => DescargarAsync(m, descarga))));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(5, respuestas.Count(r => r.Estado == HttpStatusCode.NotFound));
        Assert.All(respuestas.Where(r => r.Estado == HttpStatusCode.NotFound), AssertNoExiste);
        Assert.Equal("application/x-apple-aspen-config", respuestas.Single(r => r.Estado == HttpStatusCode.OK).Tipo);
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_ios_el_perfil_vale_antes_de_5_minutos_y_a_los_5_minutos_da_404()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (_, aTiempo) = await ActivarTabletaAsync(e, m, admin, "Tableta 1");
        var (_, tarde) = await ActivarTabletaAsync(e, m, admin, "Tableta 2");

        e.Reloj.Avanzar(TimeSpan.FromSeconds(290));
        var vigente = await DescargarAsync(m, aTiempo);
        Assert.Equal(HttpStatusCode.OK, vigente.Estado);
        Assert.Equal("application/x-apple-aspen-config", vigente.Tipo);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(11));
        AssertNoExiste(await DescargarAsync(m, tarde));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_ios_la_descarga_fallida_no_crea_ni_cambia_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, descarga) = await ActivarTabletaAsync(e, m, await e.AdministradorAsync(), "Tableta 1");
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(m, descarga)).Estado);
        var equipos = await e.ContarAsync("syn_dispositivo");
        var bitacora = await e.ContarAsync("core_bitacora");
        var bandeja = await e.ContarAsync("syn_bandeja_salida");
        var codigos = await e.ContarAsync("syn_codigo_activacion");

        AssertNoExiste(await DescargarAsync(m, descarga));

        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{ActivacionDeEquipoPruebas.DePc(id)} AND estado = 'activa' AND sistema = 'iOS'"));
        Assert.Equal(equipos, await e.ContarAsync("syn_dispositivo"));
        Assert.Equal(bitacora, await e.ContarAsync("core_bitacora"));
        Assert.Equal(bandeja, await e.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(codigos, await e.ContarAsync("syn_codigo_activacion"));
    }
}
