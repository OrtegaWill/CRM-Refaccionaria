using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>IT-132: <c>POST /comprobantes/revisar</c> (SPEC-FIS-001 §6.1 puntos 6 y 17).</summary>
public sealed class RevisarComprobantePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/fis/comprobantes/revisar";

    [Fact(Timeout = 300_000)]
    public async Task Punto6_revisar_muestra_lo_que_se_facturaria_sin_guardar_nada_y_BR_FIS_002_si_ya_esta_amparado()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var venta = await m.VentaCobradaAsync();
        // Comprobantes, bitácoras y cola; y del núcleo, folios (siguiente y emitidos), eventos e idempotencia.
        const string Cuentas =
            "SELECT CONCAT_WS('|', (SELECT COUNT(*) FROM fis_comprobante), (SELECT COUNT(*) FROM fis_bitacora), (SELECT COUNT(*) FROM fis_cola), "
            + "(SELECT GROUP_CONCAT(CONCAT(tipo_documento, ':', siguiente, ':', folios_emitidos) ORDER BY tipo_documento, sucursal_id) FROM core_serie_folio), "
            + "(SELECT COUNT(*) FROM syn_bandeja_salida), (SELECT COUNT(*) FROM core_bitacora), (SELECT COUNT(*) FROM core_idempotencia))";
        var antes = await m.E.ConsultarEscalarAsync<string>(Cuentas);

        var r = await m.E.PublicarAsync(Ruta, m.F.Admin, new { documentoId = venta, usoCfdi = "XXX", formaPago = "01" });

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.False(r.Cuerpo.GetProperty("puedeFacturar").GetBoolean());
        var impedimento = Assert.Single(r.Cuerpo.GetProperty("impedimentos").EnumerateArray());
        Assert.Equal("usoCfdi", impedimento.GetProperty("campo").GetString());
        Assert.NotEmpty(r.Cuerpo.GetProperty("conceptos").EnumerateArray());
        Assert.Equal(r.Cuerpo.GetProperty("totalDocumento").GetDecimal(), r.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(antes, await m.E.ConsultarEscalarAsync<string>(Cuentas));

        var facturado = await m.FacturarAsync(venta);
        Assert.True(facturado.Estado == HttpStatusCode.Created, facturado.Texto);
        r = await m.E.PublicarAsync(Ruta, m.F.Admin, new { documentoId = venta });
        var ya = r.Cuerpo.GetProperty("impedimentos").EnumerateArray().Single(i => i.GetProperty("codigo").GetString() == "BR-FIS-002");
        Assert.Equal(facturado.Cuerpo.GetProperty("id").GetGuid(), ya.GetProperty("comprobanteId").GetGuid());

        Assert.Equal(HttpStatusCode.NotFound, (await m.E.PublicarAsync(Ruta, m.F.Admin, new { documentoId = Guid.NewGuid() })).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_003_revisar_exige_fis_factura_emitir()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var venta = await m.VentaCobradaAsync();
        var sinPermiso = await EscenarioFiscal.UsuarioAsync(m.E, "solo-consulta", "fis.comprobante.consultar");

        var r = await m.E.PublicarAsync(Ruta, sinPermiso, new { documentoId = venta });

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
    }
}
