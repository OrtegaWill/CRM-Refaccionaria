using System.Globalization;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>CAT: unidad, IVA DEMO, categorías, marcas, productos, dos listas de precios y precios (SPEC-DEMO-001 §4). Todo ficticio (DEC-251.1).</summary>
public static class MaestrosDeCatalogo
{
    private static readonly string[] Categorias =
        ["Frenos", "Suspensión", "Motor", "Eléctrico", "Filtros", "Lubricantes", "Transmisión", "Enfriamiento", "Dirección", "Encendido", "Carrocería", "Accesorios"];

    private static readonly string[] Piezas =
        ["Pieza tipo A", "Pieza tipo B", "Pieza tipo C", "Juego tipo D", "Kit tipo E", "Pieza tipo F", "Conjunto tipo G", "Pieza tipo H"];

    private static readonly string[] Letras = ["Alfa", "Beta", "Gamma", "Delta", "Épsilon", "Zeta", "Eta", "Theta", "Iota", "Kappa", "Lambda", "Mu", "Nu", "Xi", "Ómicron", "Pi", "Rho", "Sigma", "Tau", "Ípsilon"];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        var v = c.Volumen;
        var unidad = (await c.Api.PostAsync("cat.unidad.pieza", "/cat/unidades", new { clave = "PZA", nombre = "DEMO Pieza" }, c.Admin)).Id;
        var iva = (await c.Api.PostAsync("cat.impuesto.iva", "/cat/impuestos", new { clave = "IVA16", nombre = "DEMO IVA 16%", tasa = 16 }, c.Admin)).Id;
        c.Ids["cat.unidad"] = unidad;
        c.Ids["cat.iva"] = iva;

        var categorias = new List<Guid>();
        for (var i = 0; i < v.Categorias; i++)
        {
            var nombre = $"DEMO {Categorias[i % Categorias.Length]}{(i >= Categorias.Length ? " " + (i / Categorias.Length + 1).ToString(CultureInfo.InvariantCulture) : string.Empty)}";
            categorias.Add((await c.Api.PostAsync($"cat.categoria.{i:D2}", "/cat/categorias", new { clave = $"CAT{i + 1:D2}", nombre }, c.Admin)).Id);
        }

        var marcas = new List<Guid>();
        for (var i = 0; i < v.Marcas; i++)
        {
            marcas.Add((await c.Api.PostAsync($"cat.marca.{i:D2}", "/cat/marcas", new { clave = $"MRC{i + 1:D2}", nombre = $"DEMO Marca {Letras[i % Letras.Length]}" }, c.Admin)).Id);
        }

        c.Contar("cat.categorias", categorias.Count);
        c.Contar("cat.marcas", marcas.Count);

        var mostrador = (await c.Api.PostAsync("cat.lista.mostrador", "/cat/listas-precio", new { clave = "DEMO-MOSTRADOR", nombre = "DEMO Lista Mostrador", impuestoIncluido = true }, c.Admin)).Id;
        var mayoreo = (await c.Api.PostAsync("cat.lista.mayoreo", "/cat/listas-precio", new { clave = "DEMO-MAYOREO", nombre = "DEMO Lista Mayoreo", impuestoIncluido = true }, c.Admin)).Id;
        c.Ids["cat.lista.mostrador"] = mostrador;
        c.Ids["cat.lista.mayoreo"] = mayoreo;
        c.Contar("cat.listas_precio", 2);

        var azar = new Random(c.Opciones.Semilla);
        var salto = Math.Max(1, v.Productos / Math.Max(1, v.ProductosDeAltoValor));
        for (var i = 0; i < v.Productos; i++)
        {
            var altoValor = i % salto == 0;
            var costo = altoValor ? azar.Next(3000, 9000) : azar.Next(15, 900);
            var precio = Math.Ceiling(costo * 1.45m * 1.16m);
            var codigo = $"DEMO-{i + 1:D4}";
            var nombre = $"DEMO {Piezas[(i / Categorias.Length) % Piezas.Length]} {Letras[i % Letras.Length]}-{i + 1:D4}";
            var respuesta = await c.Api.PostAsync(
                $"cat.producto.{i + 1:D4}",
                "/cat/conceptos",
                new
                {
                    tipo = "producto",
                    codigo,
                    nombre,
                    descripcion = "Producto ficticio de la demostración. Sin compatibilidad real.",
                    categoriaId = categorias[i % categorias.Count],
                    marcaId = marcas[i * 7 % marcas.Count],
                    unidadMedidaId = unidad,
                    manejaExistencias = true,
                    costoReferencia = (decimal)costo,
                    codigos = new[] { new { codigo = $"DEMO{i + 1:D6}B", tipo = "barras" } },
                    impuestoIds = new[] { iva },
                },
                c.Admin);
            var id = respuesta.Id;
            await c.Api.PostAsync($"cat.precio.mostrador.{i + 1:D4}", "/cat/precios", new { conceptoId = id, listaPrecioId = mostrador, importe = precio }, c.Admin);
            await c.Api.PostAsync($"cat.precio.mayoreo.{i + 1:D4}", "/cat/precios", new { conceptoId = id, listaPrecioId = mayoreo, importe = Math.Ceiling(precio * 0.88m) }, c.Admin);

            var agotado = i % 37 == 5;
            var bajo = !agotado && i % 19 == 3;
            var minimo = agotado ? 3m : bajo ? 10m : azar.Next(5, 21);
            var existencia = agotado ? 0m : bajo ? 4m : altoValor ? 3m : minimo * 2 + azar.Next(0, 41);
            var inactivo = !agotado && !bajo && !altoValor && i % 50 == 11;
            c.Productos.Add(new ProductoDemo(i, id, codigo, costo, precio, minimo, existencia, i % 5 == 4 ? "bodega" : "piso", inactivo));
        }

        c.Contar("cat.productos", v.Productos);
        c.Contar("cat.precios", v.Productos * 2);
        await MaestrosDeCore.Parametro(c, "ven.lista_precio_por_omision", "empresa", mostrador.ToString());
    }
}
