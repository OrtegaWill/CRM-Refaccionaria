namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>INV: dos almacenes, mínimos y existencia inicial con costos inventados (SPEC-DEMO-001 §4); el parámetro del almacén de venta (BR-INV-001: la apertura es un movimiento).</summary>
public static class MaestrosDeInventario
{
    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        var piso = (await c.Api.PostAsync("inv.almacen.piso", "/inv/almacenes", new { clave = "PISO", nombre = DatosDeLaDemo.Actual.Texto("almacenes.piso"), tipo = "vendible" }, c.Admin)).Id;
        var bodega = (await c.Api.PostAsync("inv.almacen.bodega", "/inv/almacenes", new { clave = "BODEGA", nombre = DatosDeLaDemo.Actual.Texto("almacenes.bodega"), tipo = "vendible" }, c.Admin)).Id;
        c.Ids["inv.almacen.piso"] = piso;
        c.Ids["inv.almacen.bodega"] = bodega;
        c.Contar("inv.almacenes", 2);
        await MaestrosDeCore.Parametro(c, "ven.almacen_venta", "sucursal", piso.ToString());

        // Mínimos por producto en el almacén donde está su existencia.
        foreach (var p in c.Productos)
        {
            var almacen = p.Almacen == "bodega" ? bodega : piso;
            await c.Api.PutAsync($"inv.minimo.{p.Indice + 1:D4}", "/inv/productos-almacen", new { conceptoId = p.Id, almacenId = almacen, minimo = p.Minimo, maximo = p.Minimo * 6, puntoReorden = p.Minimo + 2 }, c.Admin);
        }

        c.Contar("inv.productos_almacen", c.Productos.Count);

        // Existencia inicial: simular y aplicar (la huella ata lo aplicado a lo simulado). Los agotados no llevan línea.
        foreach (var (clave, almacen) in new[] { ("piso", piso), ("bodega", bodega) })
        {
            var lineas = c.Productos.Where(p => p.Almacen == clave && p.Existencia > 0)
                .Select(p => new { conceptoId = p.Id, cantidad = p.Existencia, costoUnitario = (decimal)p.Costo }).ToList();
            var simulada = await c.Api.PostAsync($"inv.apertura.{clave}.simular", "/inv/aperturas", new { almacenId = almacen, simular = true, lineas }, c.Admin);
            var huella = simulada.TextoDe("huella") ?? throw new FallaDeRutaException($"inv.apertura.{clave}.simular", "/inv/aperturas", simulada.Estado, "sin huella");
            await c.Api.PostAsync($"inv.apertura.{clave}.aplicar", "/inv/aperturas", new { almacenId = almacen, simular = false, huella, lineas }, c.Admin);
            c.Contar("inv.apertura_lineas", lineas.Count);
        }

        // Los productos inactivos se desactivan después de tener existencia (rutas reales del catálogo).
        foreach (var p in c.Productos.Where(p => p.Inactivo))
        {
            var actual = await c.Api.GetAsync($"cat.producto.leer.{p.Indice + 1:D4}", $"/cat/conceptos/{p.Id}", c.Admin);
            if (actual.TextoDe("estado") == "inactivo")
            {
                continue;
            }

            await c.Api.PostAsync($"cat.producto.desactivar.{p.Indice + 1:D4}", $"/cat/conceptos/{p.Id}/desactivar", new { motivo = DatosDeLaDemo.Actual.Texto("textos.productoInactivo"), version = actual.Cuerpo!.Value.Version() }, c.Admin);
        }

        c.Contar("cat.productos_inactivos", c.Productos.Count(p => p.Inactivo));
    }
}
