using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>CP-FIS-52 en secuencia (SPEC-FIS-001 F7; BR-FIS-002): primero la global, después la factura individual de una de sus ventas. Rutas, códigos e importes escritos aquí (L4).</summary>
public sealed class GlobalYDespuesIndividualPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_52_una_venta_ya_incluida_en_la_global_no_admite_factura_individual_antes_ni_despues_de_timbrar()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var e = m.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var quien = await EscenarioFiscal.UsuarioAsync(e, "global-52", "fis.global.emitir", "fis.comprobante.consultar");
        var venta = await m.VentaCobradaAsync();
        await m.VentaCobradaAsync();

        // El reloj arranca el 2026-11-30 12:00 UTC: un día después el periodo ya cerró; el vendedor y quien factura siguen con sesión.
        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        var global = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quien,
            new { globalId = Guid.CreateVersion7(), desde = "2026-11-30", hasta = "2026-11-30", totalEsperado = 232.00m, documentosEsperados = 2 }, Guid.NewGuid().ToString());
        Assert.True(global.Estado == HttpStatusCode.Created, global.Texto);
        var folioDeIngreso = await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fis.ingreso'");

        async Task SeImpideAsync()
        {
            var r = await m.FacturarAsync(venta);
            Assert.True(r.Estado == HttpStatusCode.Conflict, r.Texto);
            Assert.Equal("BR-FIS-002", r.Codigo);
            Assert.Contains("BR-FIS-002", r.Texto, StringComparison.Ordinal);
            Assert.Contains("S1G-", r.Texto, StringComparison.Ordinal);
            Assert.Equal(1, await e.ContarAsync("fis_comprobante"));
            Assert.Equal(1, await e.ContarAsync("fis_cola"));
            Assert.Equal(1, await e.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{venta}') AND activo = 1"));
            Assert.Equal(folioDeIngreso, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fis.ingreso'"));
        }

        await SeImpideAsync();
        await m.ProcesarAsync();
        Assert.Equal(1, await e.ContarAsync("fis_comprobante", "tipo = 'global' AND estado = 'timbrado'"));
        await SeImpideAsync();
    }
}
