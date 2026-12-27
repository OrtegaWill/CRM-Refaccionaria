using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Una compensación solo acepta tipos coherentes con el del movimiento original (BR-INV-001; IT-960). Datos ficticios.</summary>
public sealed class CompensacionPorParDeTiposPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 60_000)]
    public async Task BR_INV_001_la_tabla_de_pares_admite_los_que_usan_COM_VEN_y_TAL_y_nada_mas()
    {
        Assert.True(TiposDeMovimiento.CompensaA("entrada_compra", "salida_ajuste"));
        Assert.True(TiposDeMovimiento.CompensaA("entrada_compra", "salida_devolucion_proveedor"));
        Assert.True(TiposDeMovimiento.CompensaA("salida_venta", "entrada_devolucion_cliente"));
        Assert.True(TiposDeMovimiento.CompensaA("salida_consumo_orden", "entrada_devolucion_taller"));
        Assert.False(TiposDeMovimiento.CompensaA("salida_venta", "entrada_compra"));
        Assert.False(TiposDeMovimiento.CompensaA("salida_venta", "entrada_devolucion_taller"));
        Assert.False(TiposDeMovimiento.CompensaA("entrada_compra", "salida_merma"));
        Assert.False(TiposDeMovimiento.CompensaA("salida_consumo_orden", "entrada_compra"));
        Assert.False(TiposDeMovimiento.CompensaA("salida_consumo_orden", "entrada_devolucion_cliente"));
        Assert.False(TiposDeMovimiento.CompensacionesPermitidas.ContainsKey("ajuste_conteo"));
        Assert.False(TiposDeMovimiento.CompensaA("ajuste_conteo", "entrada_ajuste"));
        await Task.CompletedTask;
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_001_una_venta_compensada_con_entrada_compra_da_422_y_no_escribe_y_los_pares_reales_pasan()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var p = await e.ProductoAsync(admin, unidad, "PAR-1");
        var entrada = (await e.EntradaAsync(admin, p, almacen, 10m, 6m)).Valor[0];
        var venta = (await e.SalidaAsync(admin, p, almacen, 4m)).Valor[0];
        var antes = await e.ContarAsync("inv_movimiento");

        Task<Compartido.Resultado<ResultadoMovimiento>> Compensa(Guid original, string tipo, decimal cantidad) =>
            e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(original, EscenarioInventarios.Linea("ven.devolucion_linea"), tipo, cantidad, CancellationToken.None));

        var mala = await Compensa(venta.MovimientoId, "entrada_compra", 1m);
        Assert.False(mala.EsCorrecto, "BR-INV-001: una venta no se compensa con entrada_compra.");
        Assert.Equal("core.datos_invalidos", mala.Error!.Codigo);
        Assert.Contains(mala.Error.Detalle, d => d.Campo == "tipo" && d.Mensaje.Contains("no se compensa", StringComparison.Ordinal));
        Assert.Equal(antes, await e.ContarAsync("inv_movimiento"));
        // El sentido correcto con un tipo ajeno al original tampoco pasa, aunque venga un almacén destino.
        var otroAlmacen = await e.AlmacenAsync(admin, "OTRO");
        var conDestino = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(
            venta.MovimientoId, EscenarioInventarios.Linea("ven.devolucion_linea"), "entrada_devolucion_taller", 1m, CancellationToken.None, Guid.Parse(otroAlmacen)));
        Assert.False(conDestino.EsCorrecto, "BR-INV-001: con almacén destino el par también se valida.");
        Assert.Equal("core.datos_invalidos", conDestino.Error!.Codigo);
        Assert.Contains(conDestino.Error.Detalle, d => d.Campo == "tipo");
        Assert.Equal(antes, await e.ContarAsync("inv_movimiento"));
        // Una entrada de compra no se compensa con una salida de venta ni con una entrada.
        Assert.False((await Compensa(entrada.MovimientoId, "salida_venta", 1m)).EsCorrecto);
        Assert.Equal(antes, await e.ContarAsync("inv_movimiento"));

        Assert.True((await Compensa(venta.MovimientoId, "entrada_devolucion_cliente", 1m)).EsCorrecto);
        Assert.True((await Compensa(entrada.MovimientoId, "salida_ajuste", 1m)).EsCorrecto);
        Assert.True((await Compensa(entrada.MovimientoId, "salida_devolucion_proveedor", 1m)).EsCorrecto);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
