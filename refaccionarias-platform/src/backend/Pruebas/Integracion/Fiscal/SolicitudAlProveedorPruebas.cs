using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// Un proveedor que sella él y no admite descuento por concepto (SPEC-FIS-002 §5.1, IT-424): imita las capacidades de CFDI Express sobre el simulador. Nunca timbra: registra los cuerpos y
/// contesta «sin red», lo que basta para probar qué se guarda y qué manda la cola. El simulador del puerto solo entiende XML sellado.
/// </summary>
internal sealed class ProveedorQueSellaElProveedor(ProveedorEspia espia) : IProveedorTimbrado
{
    public List<(string Clave, byte[] Cuerpo)> Envios { get; } = [];

    public string Clave => espia.Clave;

    public bool EsDeDesarrollo => true;

    public CapacidadesDeProveedor Capacidades => espia.Capacidades with { SellaElEmisor = false, DescuentoPorConcepto = false };

    public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c)
    {
        Envios.Add((s.ClaveDeIdempotencia, s.Xml.ToArray()));
        return Task.FromResult<ResultadoDeTimbrado>(new ResultadoDeTimbrado.NoDisponible("sin red"));
    }

    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) => espia.BuscarAsync(r, c);

    public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c) => espia.CancelarAsync(s, c);

    public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) => espia.ConsultarEstadoAsync(d, c);

    public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) => espia.DescargarAsync(uuid, tipo, c);

    public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) => espia.ProbarAsync(c);
}

/// <summary>SPEC-FIS-002 §6.1 (IT-424, FX4): la solicitud guardada, la cola que la manda y la que la vuelve a armar. Claves, tipos y campos escritos aquí (L4).</summary>
public sealed class SolicitudAlProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private async Task<MundoDeTimbrado> MundoSellaElProveedorAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s =>
        {
            s.RemoveAll<IProveedorTimbrado>();
            s.AddSingleton(p => new ProveedorQueSellaElProveedor(p.GetRequiredService<ProveedorEspia>()));
            s.AddSingleton<IProveedorTimbrado>(p => p.GetRequiredService<ProveedorQueSellaElProveedor>());
        });

        // El emisor en el proveedor (merchantId, IT-592) va junto a la credencial; sin él la solicitud no se arma (fis.solicitud.falta_dato). Contenido cifrado ficticio: aquí no se descifra.
        await m.E.EjecutarAsync(
            "INSERT INTO fis_credencial (id, empresa_id, proveedor, ambiente, emisor_en_proveedor, contenido_cifrado, nonce, etiqueta, version_llave, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'simulado', 'simulado', '{EmisorEnProveedor}', 0x00, REPEAT(0x00, 12), REPEAT(0x00, 16), 1, UTC_TIMESTAMP(3))");
        return m;
    }

    private const string EmisorEnProveedor = "mer_inventado_it592";

    private static Task<string> TiposAsync(MundoDeTimbrado m, Guid id) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT COALESCE(GROUP_CONCAT(CONCAT(tipo, ':', numero) ORDER BY tipo, numero), '') FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{id}')");

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_134_un_proveedor_que_sella_guarda_la_solicitud_con_su_sha256_y_no_un_xml_sellado()
    {
        using var m = await MundoSellaElProveedorAsync();

        var id = await m.ComprobanteAsync();

        Assert.Equal("solicitud:1", await TiposAsync(m, id));
        var cuerpo = await m.E.ConsultarEscalarAsync<byte[]>($"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'solicitud'");
        var json = JsonNode.Parse(cuerpo)!.AsObject();
        Assert.False(json["pricesIncludeTax"]!.GetValue<bool>());
        Assert.Equal(6, json["lineDecimals"]!.GetValue<int>());
        Assert.Null(json["cartDiscount"]);
        Assert.Single(json["items"]!.AsArray());
        Assert.Equal(EmisorEnProveedor, json["merchantId"]!.GetValue<string>());
        Assert.Equal("01010101", json["items"]![0]!["productCode"]!.GetValue<string>());
        var sha = await m.E.ConsultarEscalarAsync<string>($"SELECT LOWER(HEX(sha256)) FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'solicitud'");
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(cuerpo)), sha);
        // Venta de una pieza de 116.00 con IVA 16 %: el concepto va a precio neto 100.000000 y la tasa.
        Assert.Equal(100m, json["items"]![0]!["unitPrice"]!.GetValue<decimal>());
        Assert.Equal(0.16m, json["items"]![0]!["ivaRate"]!.GetValue<decimal>());
        Assert.Equal("0.00", await m.E.ConsultarEscalarAsync<string>($"SELECT CAST(descuento AS CHAR) FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_134_un_proveedor_que_sella_el_emisor_sigue_guardando_el_xml_sellado()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var id = await m.ComprobanteAsync();

        Assert.Equal("sellado:1", await TiposAsync(m, id));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_135_la_cola_manda_los_bytes_guardados_y_al_rearmar_solo_cambia_la_fecha_con_clave_nueva()
    {
        using var m = await MundoSellaElProveedorAsync();
        var proveedor = m.E.Servicios.GetRequiredService<ProveedorQueSellaElProveedor>();
        var id = await m.ComprobanteAsync();
        var guardado = await m.E.ConsultarEscalarAsync<byte[]>($"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'solicitud' AND numero = 1");

        Assert.Equal(VueltaDeCola.Detener, await m.ProcesarAsync());
        Assert.Equal($"{id:N}-1", proveedor.Envios[0].Clave);
        Assert.Equal(guardado, proveedor.Envios[0].Cuerpo);

        // Sin red durante más de 70 horas: los mismos bytes ya no sirven y, como ningún envío llegó, se vuelve a armar.
        m.E.Reloj.Avanzar(TimeSpan.FromHours(71));
        Assert.Equal(VueltaDeCola.Detener, await m.ProcesarAsync());

        Assert.Equal("solicitud:1,solicitud:2", await TiposAsync(m, id));
        Assert.Equal("2", await m.E.ConsultarEscalarAsync<string>($"SELECT CAST(armado_numero AS CHAR) FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        var ultimo = proveedor.Envios[^1];
        Assert.Equal($"{id:N}-2", ultimo.Clave);
        var antes = JsonNode.Parse(guardado)!.AsObject();
        var despues = JsonNode.Parse(ultimo.Cuerpo)!.AsObject();
        Assert.NotEqual(antes["fecha"]!.GetValue<string>(), despues["fecha"]!.GetValue<string>());
        antes.Remove("fecha");
        despues.Remove("fecha");
        Assert.Equal(antes.ToJsonString(), despues.ToJsonString());
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_136_sin_clave_de_producto_se_bloquea_la_factura_con_el_producto_y_el_faltante_y_la_venta_sigue_valida()
    {
        using var m = await MundoSellaElProveedorAsync();
        var venta = await m.VentaCobradaAsync();
        await m.E.EjecutarAsync("DELETE FROM fis_clave_concepto");

        var r = await m.FacturarAsync(venta);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Contains("BR-FIS-005", r.Texto, StringComparison.Ordinal);
        Assert.Contains("claveProducto", r.Texto, StringComparison.Ordinal);
        Assert.Contains("FIS-1", r.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));
        Assert.NotEqual("cancelado", await m.E.ConsultarEscalarAsync<string>($"SELECT estado FROM ven_documento WHERE id = UUID_TO_BIN('{venta}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_137_el_parametro_de_tolerancia_existe_con_un_centavo_por_omision()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        Assert.Equal("1", await m.E.ConsultarEscalarAsync<string>("SELECT valor_por_omision FROM core_parametro_definicion WHERE codigo = 'fis.tolerancia_centavos'"));
    }
}
