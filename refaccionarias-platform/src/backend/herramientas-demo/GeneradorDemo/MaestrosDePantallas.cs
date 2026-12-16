using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// IT-719 (DEC-270, SPEC-DEMO-001 R4 y R8): los datos maestros de las pantallas que quedaban vacías, solo por rutas reales del producto: impuestos,
/// tipos de unidad, equivalencias, márgenes, conversiones de unidad, ubicaciones, segmentos, productos por proveedor y módulos habilitados.
/// Todo con claves de idempotencia deterministas, para que reanudar no duplique (CP-DEMO-204). Las listas de verificación del taller van aparte
/// (<c>ListasDeVerificacionAsync</c>): se crean cuando la recepción ya sabe contestarlas.
/// </summary>
public static class MaestrosDePantallas
{
    /// <summary>Productos con proveedor y ubicación: los primeros activos del plan.</summary>
    private const int ProductosConProveedor = 24;

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var datos = DatosDePantallas.Actual;
        foreach (var i in datos.Lista("impuestos"))
        {
            var clave = i.GetProperty("clave").GetString()!;
            await c.Api.PostAsync("pan.impuesto." + clave.ToLowerInvariant(), "/cat/impuestos", new { clave, nombre = i.GetProperty("nombre").GetString(), tasa = i.GetProperty("tasa").GetInt32() }, c.Admin);
            c.Contar("pan.impuestos");
        }

        foreach (var t in datos.Lista("tiposDeUnidad"))
        {
            var clave = t.GetProperty("clave").GetString()!;
            await c.Api.PostAsync("pan.tipo_unidad." + clave.ToLowerInvariant(), "/ter/tipos-unidad", new { clave, nombre = t.GetProperty("nombre").GetString(), medidaUso = t.GetProperty("medidaUso").GetString() }, c.Admin);
            c.Contar("pan.tipos_unidad");
        }

        await MargenesYConversionesAsync(c);
        await EquivalenciasAsync(c);
        await UbicacionesAsync(c);

        foreach (var (s, n) in datos.Lista("segmentos").Select((s, n) => (s, n)))
        {
            await c.Api.PostAsync($"pan.segmento.{n + 1}", "/crm/segmentos", new { nombre = s.GetProperty("nombre").GetString(), criterios = s.GetProperty("criterios") }, c.Admin);
            c.Contar("pan.segmentos");
        }

        await ProductosPorProveedorAsync(c);
        await ClavesDeClientesAsync(c);
        await ModulosHabilitadosAsync(c);
    }

    private static async Task MargenesYConversionesAsync(ContextoDeGeneracion c)
    {
        var datos = DatosDePantallas.Actual;
        var categorias = (await Ayudas.ListarTodoAsync(c, "pan.categorias", "/cat/categorias")).OrderBy(f => f.Cadena("clave"), StringComparer.Ordinal).Take(3).ToList();
        foreach (var (categoria, n) in categorias.Select((f, n) => (f, n)))
        {
            await c.Api.PutAsync($"pan.margen.{n + 1}", "/cat/margenes-minimos", new { categoriaId = categoria.IdDe(), porcentaje = datos.Numero("margenMinimo") }, c.Admin);
            c.Contar("pan.margenes");
        }

        foreach (var conversion in datos.Lista("conversiones"))
        {
            var desde = c.Unidades[conversion.GetProperty("desde").GetString()!].Id;
            var hacia = c.Unidades[conversion.GetProperty("hacia").GetString()!].Id;
            // La unidad se acaba de crear (versión 1): el cuerpo es el mismo al reanudar y la clave devuelve lo ya hecho.
            await c.Api.PutAsync(
                "pan.conversion." + conversion.GetProperty("desde").GetString()!.ToLowerInvariant(), $"/cat/unidades/{desde}",
                new { conversiones = new[] { new { haciaUnidadId = hacia, factor = conversion.GetProperty("factor").GetDecimal() } }, version = 1 }, c.Admin);
            c.Contar("pan.conversiones");
        }
    }

    /// <summary>Pares de productos de la misma familia (misma categoría), de los activos y en el orden del catálogo.</summary>
    private static async Task EquivalenciasAsync(ContextoDeGeneracion c)
    {
        var notas = DatosDePantallas.Actual.Textos("equivalencias");
        var activos = c.Productos.Where(p => !p.Inactivo).OrderBy(p => p.Indice).ToList();
        var salto = Math.Max(1, c.Volumen.Categorias);
        for (var n = 0; n < 6 && n + salto < activos.Count; n++)
        {
            var original = activos[n];
            var equivalente = activos.FirstOrDefault(p => p.Indice == original.Indice + salto);
            if (equivalente is null)
            {
                continue;
            }

            await c.Api.PostAsync(
                $"pan.equivalencia.{n + 1}", $"/cat/conceptos/{original.Id}/equivalencias",
                new { equivalenteId = equivalente.Id, direccion = n % 2 == 0 ? "bidireccional" : "direccional", nota = notas[n % notas.Length] }, c.Admin);
            c.Contar("pan.equivalencias");
        }
    }

    /// <summary>Ubicaciones por almacén (zona, pasillo, anaquel) y, para los primeros productos, su ubicación en el almacén donde está su existencia.</summary>
    private static async Task UbicacionesAsync(ContextoDeGeneracion c)
    {
        var porAlmacen = new Dictionary<string, Dictionary<string, Guid>>(StringComparer.Ordinal);
        foreach (var (almacen, ruta) in new[] { ("piso", "ubicaciones.piso"), ("bodega", "ubicaciones.bodega") })
        {
            var ids = porAlmacen[almacen] = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var u in DatosDePantallas.Actual.Lista(ruta))
            {
                var clave = u.GetProperty("clave").GetString()!;
                var padre = u.GetProperty("padre").GetString();
                ids[clave] = (await c.Api.PostAsync(
                    "pan.ubicacion." + clave.ToLowerInvariant(), "/inv/ubicaciones",
                    new { almacenId = c.Ids["inv.almacen." + almacen], padreId = padre is null ? (Guid?)null : ids[padre], nivel = u.GetProperty("nivel").GetString(), clave, nombre = u.GetProperty("nombre").GetString() }, c.Admin)).Id;
                c.Contar("pan.ubicaciones");
            }
        }

        var anaqueles = porAlmacen.ToDictionary(k => k.Key, k => k.Value.Where(x => x.Key.StartsWith("AN-", StringComparison.Ordinal)).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Value).ToList());
        foreach (var p in c.Productos.Where(p => !p.Inactivo).Take(ProductosConProveedor))
        {
            var clave = p.Almacen == "bodega" ? "bodega" : "piso";
            var lista = anaqueles[clave];
            await c.Api.PutAsync(
                $"pan.minimo.ubicacion.{p.Indice + 1:D4}", "/inv/productos-almacen",
                new { conceptoId = p.Id, almacenId = c.Ids["inv.almacen." + clave], ubicacionId = lista[p.Indice % lista.Count], version = 1 }, c.Admin);
            c.Contar("pan.productos_ubicados");
        }
    }

    /// <summary>La clave externa de los primeros clientes con crédito: con ella el CSV de saldos iniciales reconoce al cliente (SPEC-FIN-001 §14 R5).</summary>
    private static async Task ClavesDeClientesAsync(ContextoDeGeneracion c)
    {
        var prefijo = DatosDePantallas.Actual.Texto("credito.prefijoClave");
        for (var i = 1; i <= (int)DatosDePantallas.Actual.Numero("credito.clientesConClave"); i++)
        {
            if (!c.Ids.TryGetValue($"fin.credito.{i:D3}", out var id))
            {
                continue;
            }

            var clave = prefijo + i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            var actual = await c.Api.GetAsync($"pan.cliente.leer.{i}", $"/ter/terceros/{id}", c.Admin);
            if (actual.TextoDe("claveExterna") == clave)
            {
                continue;
            }

            await c.Api.PutAsync($"pan.cliente.clave.{i}", $"/ter/terceros/{id}", new { claveExterna = clave, version = actual.Cuerpo!.Value.Version() }, c.Admin);
            c.Contar("pan.claves_externas");
        }
    }

    private static async Task ProductosPorProveedorAsync(ContextoDeGeneracion c)
    {
        var proveedores = c.Ids.Where(kv => kv.Key.StartsWith("ter.proveedor.", StringComparison.Ordinal) && !kv.Key.Contains("condiciones", StringComparison.Ordinal))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).ToList();
        if (proveedores.Count == 0)
        {
            return;
        }

        foreach (var p in c.Productos.Where(p => !p.Inactivo).Take(ProductosConProveedor))
        {
            await c.Api.PostAsync(
                $"pan.producto_proveedor.{p.Indice + 1:D4}", "/com/productos-proveedor",
                new { proveedorId = proveedores[p.Indice % proveedores.Count], conceptoId = p.Id, codigoProveedor = "PV-" + p.Codigo, esPrincipal = true }, c.Admin);
            c.Contar("pan.productos_proveedor");
        }
    }

    /// <summary>
    /// <c>core_modulo_habilitado</c> solo recibe fila al habilitar o deshabilitar (sin fila, el módulo instalado está habilitado): se deshabilita y se vuelve
    /// a habilitar cada módulo opcional, dependientes primero, con el estado final igual al inicial (la demo opera con todos). CORE y SYN son obligatorios
    /// y la ruta no los deja deshabilitar: no tienen fila. Si ya hay filas (reanudación) no se repite.
    /// </summary>
    private static async Task ModulosHabilitadosAsync(ContextoDeGeneracion c)
    {
        var modulos = Ayudas.ListarTodoAsync(c, "pan.modulos", "/core/modulos");
        var filas = (await modulos).Where(m => m.GetProperty("obligatorio").ValueKind == System.Text.Json.JsonValueKind.False).ToList();
        var orden = new List<string>();
        var pendientes = filas.ToDictionary(m => m.Cadena("codigo")!, m => m.GetProperty("requiere").EnumerateArray().Select(r => r.GetString()!).Where(r => filas.Any(f => f.Cadena("codigo") == r)).ToList());
        while (pendientes.Count > 0)
        {
            var listos = pendientes.Where(p => p.Value.All(orden.Contains)).Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
            if (listos.Count == 0)
            {
                throw new FallaDeRutaException("pan.modulos", "/core/modulos", System.Net.HttpStatusCode.PreconditionFailed, "dependencias circulares");
            }

            foreach (var l in listos)
            {
                orden.Add(l);
                pendientes.Remove(l);
            }
        }

        if (await ContarHabilitadosAsync(c) >= orden.Count)
        {
            return;
        }

        foreach (var codigo in Enumerable.Reverse(orden))
        {
            await c.Api.PostAsync("pan.modulo.off." + codigo, $"/core/modulos/{codigo}/deshabilitar", null, c.Admin);
        }

        foreach (var codigo in orden)
        {
            await c.Api.PostAsync("pan.modulo.on." + codigo, $"/core/modulos/{codigo}/habilitar", null, c.Admin);
            c.Contar("pan.modulos_habilitados");
        }
    }

    private static async Task<long> ContarHabilitadosAsync(ContextoDeGeneracion c)
    {
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SELECT COUNT(*) FROM core_modulo_habilitado", conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
