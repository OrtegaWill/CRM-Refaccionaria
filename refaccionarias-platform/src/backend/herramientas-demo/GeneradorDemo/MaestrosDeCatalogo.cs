using System.Globalization;
using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// CAT: unidades, IVA, categorías (familias), marcas, productos, dos listas de precios y precios (SPEC-DEMO-001 §4). Todo sale de
/// <c>Datos/catalogo.json</c> (IT-588, DEC-270): descripciones como se escriben en mostrador, marcas y números de parte inventados, precios inventados.
/// </summary>
public static class MaestrosDeCatalogo
{
    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        var v = c.Volumen;
        var datos = DatosDeLaDemo.Actual.Catalogo;
        foreach (var u in datos.GetProperty("unidades").EnumerateArray())
        {
            var clave = u.GetProperty("clave").GetString()!;
            var id = (await c.Api.PostAsync("cat.unidad." + clave.ToLowerInvariant(), "/cat/unidades", new { clave, nombre = u.GetProperty("nombre").GetString() }, c.Admin)).Id;
            c.Unidades[clave] = (id, u.GetProperty("claveSat").GetString()!);
        }

        c.Ids["cat.unidad"] = c.Unidades["PZA"].Id;
        c.Ids["cat.unidad.servicio"] = c.Unidades["SERV"].Id;
        var impuesto = datos.GetProperty("impuesto");
        var iva = (await c.Api.PostAsync("cat.impuesto.iva", "/cat/impuestos", new { clave = impuesto.GetProperty("clave").GetString(), nombre = impuesto.GetProperty("nombre").GetString(), tasa = impuesto.GetProperty("tasa").GetInt32() }, c.Admin)).Id;
        c.Ids["cat.iva"] = iva;

        var familias = datos.GetProperty("familias").EnumerateArray().ToList();
        var categorias = new List<Guid>();
        for (var i = 0; i < v.Categorias; i++)
        {
            var nombre = familias[i % familias.Count].GetProperty("nombre").GetString()!
                + (i >= familias.Count ? " " + (i / familias.Count + 1).ToString(CultureInfo.InvariantCulture) : string.Empty);
            categorias.Add((await c.Api.PostAsync($"cat.categoria.{i:D2}", "/cat/categorias", new { clave = $"CAT{i + 1:D2}", nombre }, c.Admin)).Id);
        }

        var marcasDeDatos = datos.GetProperty("marcas").EnumerateArray().ToList();
        var marcas = new List<(Guid Id, string Prefijo, string Nombre)>();
        for (var i = 0; i < v.Marcas; i++)
        {
            var m = marcasDeDatos[i % marcasDeDatos.Count];
            var nombre = m.GetProperty("nombre").GetString()! + (i >= marcasDeDatos.Count ? " " + (i / marcasDeDatos.Count + 1).ToString(CultureInfo.InvariantCulture) : string.Empty);
            marcas.Add(((await c.Api.PostAsync($"cat.marca.{i:D2}", "/cat/marcas", new { clave = $"MRC{i + 1:D2}", nombre }, c.Admin)).Id, m.GetProperty("prefijo").GetString()!, nombre));
        }

        c.Contar("cat.categorias", categorias.Count);
        c.Contar("cat.marcas", marcas.Count);

        var listas = datos.GetProperty("listas").EnumerateArray().ToList();
        var mostrador = (await c.Api.PostAsync("cat.lista.mostrador", "/cat/listas-precio", new { clave = listas[0].GetProperty("clave").GetString(), nombre = listas[0].GetProperty("nombre").GetString(), impuestoIncluido = true }, c.Admin)).Id;
        var mayoreo = (await c.Api.PostAsync("cat.lista.mayoreo", "/cat/listas-precio", new { clave = listas[1].GetProperty("clave").GetString(), nombre = listas[1].GetProperty("nombre").GetString(), impuestoIncluido = true }, c.Admin)).Id;
        c.Ids["cat.lista.mostrador"] = mostrador;
        c.Ids["cat.lista.mayoreo"] = mayoreo;
        c.Contar("cat.listas_precio", 2);

        var altoValorDeDatos = datos.GetProperty("altoValor").EnumerateArray().ToList();
        var azar = new Random(c.Opciones.Semilla);
        var salto = Math.Max(1, v.Productos / Math.Max(1, v.ProductosDeAltoValor));
        var numeroAltoValor = 0;
        var paresUsados = new HashSet<(string Nombre, Guid Marca)>();
        for (var i = 0; i < v.Productos; i++)
        {
            var altoValor = i % salto == 0;
            var familia = i % categorias.Count;
            var k = i / categorias.Count;
            JsonElement plantilla;
            if (altoValor)
            {
                plantilla = altoValorDeDatos[numeroAltoValor++ % altoValorDeDatos.Count];
                var nombreFamilia = plantilla.GetProperty("familia").GetString();
                familia = Math.Max(0, familias.FindIndex(f => f.GetProperty("nombre").GetString() == nombreFamilia)) % categorias.Count;
            }
            else
            {
                var plantillas = familias[familia % familias.Count].GetProperty("plantillas").EnumerateArray().ToList();
                plantilla = plantillas[k % plantillas.Count];
            }

            var variantes = plantilla.GetProperty("variantes").EnumerateArray().Select(x => x.GetString()!).ToList();
            var variante = variantes[(k / 2 + i) % variantes.Count];
            var rango = plantilla.GetProperty("costo").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var costo = azar.Next(rango[0], rango[1] + 1);
            var precio = Math.Ceiling(costo * 1.45m * 1.16m);
            var nombre = $"{plantilla.GetProperty("base").GetString()} {variante}";

            // IT-718 (D4): cada producto tiene un par (nombre, marca) único: si la marca de la rotación ya lo usa, se toma la siguiente.
            var marca = marcas[(i * 7 + k) % marcas.Count];
            for (var intento = 1; !paresUsados.Add((nombre, marca.Id)); intento++)
            {
                marca = intento < marcas.Count ? marcas[((i * 7) + k + intento) % marcas.Count] : throw new InvalidOperationException("Sin marca libre para " + nombre);
            }

            var codigo = $"{marca.Prefijo}-{1001 + i:D4}";
            var detalles = plantilla.GetProperty("detalles").EnumerateArray().Select(x => x.GetString()!).ToList();
            var unidad = c.Unidades[plantilla.GetProperty("unidad").GetString()!];
            var respuesta = await c.Api.PostAsync(
                $"cat.producto.{i + 1:D4}",
                "/cat/conceptos",
                new
                {
                    tipo = "producto",
                    codigo,
                    nombre,
                    descripcion = $"{nombre}, marca {marca.Nombre}. {detalles[(i / marcas.Count + k) % detalles.Count]}.",
                    categoriaId = categorias[familia],
                    marcaId = marca.Id,
                    unidadMedidaId = unidad.Id,
                    manejaExistencias = true,
                    costoReferencia = (decimal)costo,
                    codigos = new[] { new { codigo = CodigoDeBarras(i + 1), tipo = "barras" } },
                    impuestoIds = new[] { iva },
                },
                c.Admin);
            var id = respuesta.Id;
            c.ClavesSatDeConceptos[id] = plantilla.TryGetProperty("claveSat", out var sat) ? sat.GetString()! : familias[familia % familias.Count].GetProperty("claveSat").GetString()!;
            c.NombresDeProductos[id] = nombre;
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

    /// <summary>Código de barras EAN-13 con prefijo 20 (uso interno de GS1: no choca con productos reales) y dígito verificador.</summary>
    public static string CodigoDeBarras(int numero)
    {
        var cuerpo = "20" + numero.ToString("D10", CultureInfo.InvariantCulture);
        var suma = 0;
        for (var i = 0; i < 12; i++)
        {
            suma += (cuerpo[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return cuerpo + ((10 - (suma % 10)) % 10).ToString(CultureInfo.InvariantCulture);
    }
}
