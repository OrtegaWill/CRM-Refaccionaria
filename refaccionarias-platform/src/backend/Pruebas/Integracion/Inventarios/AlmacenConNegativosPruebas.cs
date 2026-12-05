using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>IT-258 (C-03, DEC-213; BR-INV-006): un almacén con existencias negativas pendientes de regularizar no se desactiva, y el error dice cuáles faltan. Datos ficticios.</summary>
public sealed class AlmacenConNegativosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task C_03_BR_INV_006_un_almacen_con_negativos_pendientes_no_se_desactiva_y_el_error_dice_cuales_faltan()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin, "BODEGA");
        var otro = await e.AlmacenAsync(admin, "MOSTRADOR");
        var unidad = await e.UnidadAsync(admin);
        var primero = await e.ProductoAsync(admin, unidad, "C03-A");
        var segundo = await e.ProductoAsync(admin, unidad, "C03-B");

        // Existencia en cero en los dos almacenes, con su historia en el libro.
        foreach (var (producto, donde) in new[] { (primero, almacen), (segundo, almacen), (primero, otro) })
        {
            Assert.True((await e.EntradaAsync(admin, producto, donde, 1m, 5m)).EsCorrecto);
            Assert.True((await e.SalidaAsync(admin, producto, donde, 1m)).EsCorrecto);
        }

        // Un negativo de otra empresa y otro de otra sucursal (filas imposibles por la aplicación, escritas a mano) no cuentan.
        await NegativoAsync(e, primero, almacen, 7m, 0m, "entrada_compra", empresa: "UUID_TO_BIN(UUID())");
        await NegativoAsync(e, primero, almacen, 7m, 0m, "salida_venta", sucursal: "UUID_TO_BIN(UUID())");

        // Tampoco el de otro almacén ni uno ya regularizado.
        await NegativoAsync(e, primero, otro, 9m, 0m, "entrada_compra");
        await NegativoAsync(e, segundo, almacen, 6m, 6m, "entrada_compra", estado: "regularizado");

        var limpio = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { activo = false, version = 1 });
        Assert.True(limpio.Estado == HttpStatusCode.OK, limpio.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { activo = true, version = 2 })).Estado);

        await NegativoAsync(e, segundo, almacen, 4m, 0m, "salida_venta");
        await NegativoAsync(e, primero, almacen, 3m, 1m, "salida_venta", usarOtroAlmacenDeOrigen: otro);
        var bitacora = await e.ContarAsync("core_bitacora", "entidad = 'inv_almacen' AND accion = 'editar'");

        var rechazo = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { activo = false, version = 3 });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("inv.almacen.con_negativos_pendientes", rechazo.Codigo);
        var mensaje = rechazo.Cuerpo.GetProperty("mensaje").GetString()!;
        Assert.Contains("C03-A · ", mensaje, StringComparison.Ordinal);
        Assert.Contains("(faltan 2)", mensaje, StringComparison.Ordinal);
        Assert.Contains("C03-B · ", mensaje, StringComparison.Ordinal);
        Assert.Contains("(faltan 4)", mensaje, StringComparison.Ordinal);
        Assert.Equal(2, rechazo.Cuerpo.GetProperty("total").GetInt32());
        var negativos = rechazo.Cuerpo.GetProperty("negativos").EnumerateArray().ToList();
        Assert.Equal(["C03-A", "C03-B"], negativos.Select(n => n.GetProperty("codigo").GetString()!).ToArray());
        Assert.Equal([2m, 4m], negativos.Select(n => n.GetProperty("pendiente").GetDecimal()).ToArray());
        Assert.Equal(primero, negativos[0].GetProperty("conceptoId").GetString());

        // No se escribió nada.
        Assert.Equal(bitacora, await e.ContarAsync("core_bitacora", "entidad = 'inv_almacen' AND accion = 'editar'"));
        Assert.Equal(1, await e.ContarAsync("inv_almacen", $"id = UUID_TO_BIN('{almacen}') AND activo = 1 AND version = 3"));

        // Con el almacén activo se puede cambiar lo demás aunque haya negativos.
        var nombre = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { nombre = "Bodega dos", version = 3 });
        Assert.True(nombre.Estado == HttpStatusCode.OK, nombre.Texto);

        // Regularizados, se desactiva.
        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; UPDATE inv_negativo_pendiente SET cantidad_regularizada = cantidad, estado = 'regularizado' WHERE almacen_id = UUID_TO_BIN('{almacen}'); SET FOREIGN_KEY_CHECKS = 1");
        var desactivado = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { activo = false, version = 4 });
        Assert.True(desactivado.Estado == HttpStatusCode.OK, desactivado.Texto);
    }

    /// <summary>Escribe un negativo pendiente sobre un movimiento real (cada fila usa uno distinto: la llave es única).</summary>
    private static Task NegativoAsync(
        EscenarioDeSesion e, string producto, string almacen, decimal cantidad, decimal regularizada, string tipo, string empresa = "empresa_id", string sucursal = "sucursal_id",
        string estado = "pendiente", string? usarOtroAlmacenDeOrigen = null) =>
        e.EjecutarAsync(FormattableString.Invariant(
            $"SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_negativo_pendiente (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_regularizada, movimiento_id, estado, creado_en, version) SELECT UUID_TO_BIN(UUID()), {empresa}, {sucursal}, concepto_id, UUID_TO_BIN('{almacen}'), {cantidad}, {regularizada}, id, '{estado}', creado_en, 1 FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('{producto}') AND almacen_id = UUID_TO_BIN('{usarOtroAlmacenDeOrigen ?? almacen}') AND tipo = '{tipo}'; SET FOREIGN_KEY_CHECKS = 1"));
}
