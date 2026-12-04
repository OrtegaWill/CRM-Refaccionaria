using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>AC-FIS-02 (FR-FIS-005, BR-FIS-001; CP-FIS-02): a un cliente sin datos fiscales la venta se le confirma y se le cobra, y entra en la factura global del periodo. Datos ficticios.</summary>
public sealed class ClienteSinDatosFiscalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task AC_FIS_02_la_venta_a_un_cliente_sin_datos_fiscales_se_confirma_y_queda_en_la_factura_global()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var serie = await m.E.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await m.E.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "global", "fis.global.emitir", "fis.comprobante.consultar");
        var cliente = await m.E.ClienteAsync(m.T, "Cliente Sin Datos Ficticio");
        Assert.Equal(0, await m.E.ContarAsync("fis_receptor", $"tercero_id = UUID_TO_BIN('{cliente}')"));

        var id = EscenarioVentas.NuevoId();
        var venta = await m.E.CalcularYVenderAsync(m.T.Admin, id, [new(m.Producto, 1m)], cliente);
        Assert.True(venta.Estado == HttpStatusCode.Created, "AC-FIS-02: la venta no se confirmó: " + venta.Texto);
        var pago = await m.E.EnProcesoAsync(m.T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(id), Guid.CreateVersion7(), 116.00m, CancellationToken.None));
        Assert.True(pago.EsCorrecto, "AC-FIS-02: el pago no se aplicó: " + pago.Error?.Codigo);

        // Sin datos fiscales no hay factura individual.
        var individual = await m.FacturarAsync(id);
        Assert.True(individual.Estado == HttpStatusCode.UnprocessableEntity, "AC-FIS-02: " + individual.Texto);
        Assert.Equal("BR-FIS-001", individual.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));

        m.E.Reloj.Avanzar(TimeSpan.FromDays(1));
        quien = await EscenarioFiscal.UsuarioAsync(m.E, "global-manana", "fis.global.emitir", "fis.comprobante.consultar");
        var global = await m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quien,
            new { globalId = Guid.CreateVersion7(), desde = "2026-11-30", hasta = "2026-11-30", totalEsperado = 116.00m, documentosEsperados = 1 }, Guid.NewGuid().ToString());

        Assert.True(global.Estado == HttpStatusCode.Created, "AC-FIS-02: " + global.Texto);
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante", "tipo = 'global'"));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{id}') AND activo = 1"));
    }
}
