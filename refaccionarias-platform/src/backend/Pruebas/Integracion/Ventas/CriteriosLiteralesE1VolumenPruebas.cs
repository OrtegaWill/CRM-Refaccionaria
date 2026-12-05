using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Criterios de aceptación de E1 con su escenario literal (IT-327). Datos ficticios.</summary>
public sealed class CriteriosLiteralesE1VolumenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task AC_CORE_06_BR_CORE_006_cincuenta_ventas_desde_cinco_terminales_dan_folios_distintos_y_consecutivos()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "LIT-CORE06", 10m, existencia: 500m);

        // Cinco terminales: cinco PCs de mostrador activadas, cada una con su vendedor y su sesión atada a ella.
        var registra = await e.AdministradorAsync();
        var terminales = new List<(PcDePrueba Pc, string Acceso)>();
        for (var n = 1; n <= 5; n++)
        {
            var pc = await e.NuevaPcActivaAsync(registra, "Mostrador " + n, "mostrador");
            _ = await e.UsuarioConLimitesAsync("vendedor-" + n, EscenarioVentas.PermisosDeVender);
            terminales.Add((pc, (await e.SesionConPcAsync("vendedor-" + n, pc)).Acceso));
        }

        var salida = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pendientes = Enumerable.Range(0, 50).Select(async i =>
        {
            var (pc, acceso) = terminales[i % 5];
            await salida.Task;
            var cuerpo = EscenarioVentas.CuerpoDeVenta(EscenarioVentas.NuevoId(), [new LineaDePrueba(producto, 1m)], 10m);
            return await e.ConPcAsync(HttpMethod.Post, "/api/v1/ven/documentos", acceso, pc, cuerpo);
        }).ToList();
        salida.SetResult();
        var ventas = await Task.WhenAll(pendientes);

        Assert.All(ventas, v => Assert.True(v.Estado == HttpStatusCode.Created, v.Texto));
        Assert.Equal(
            Enumerable.Range(1, 50).Select(n => $"S1V-{n:D6}"),
            ventas.Select(v => v.Propiedad("folio")!).Order(StringComparer.Ordinal));
        Assert.Equal(50, await e.ContarAsync("ven_documento", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND folio_serie = 'S1V-'"));
        Assert.Equal(50L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT folio_numero) FROM ven_documento"));
        Assert.Equal(1L, await e.ConsultarEscalarAsync<long>("SELECT MIN(folio_numero) FROM ven_documento"));
        Assert.Equal(50L, await e.ConsultarEscalarAsync<long>("SELECT MAX(folio_numero) FROM ven_documento"));
        Assert.Equal(51L, await e.FolioSiguienteAsync());
        foreach (var (pc, _) in terminales)
        {
            Assert.Equal(10, await e.ContarAsync("ven_documento", $"dispositivo_id = UUID_TO_BIN('{pc.Id}')"));
            pc.Dispose();
        }
    }
}
