using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-384 (P-12b): la copia de lo vendido y el margen mínimo en lote dan, concepto por concepto, lo mismo que las consultas individuales (SPEC-CAT-001 §6.1, §11; FR-CAT-011) y
/// cuestan un número fijo de consultas, no una por concepto. Datos ficticios.
/// </summary>
public sealed class PreciosPorLotePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private static async Task<long> SelectsAsync(IServiceProvider s)
    {
        await using var comando = s.GetRequiredService<IConexionOperacion>().Conexion.CreateCommand();
        comando.CommandText = "SHOW SESSION STATUS LIKE 'Com_select'";
        if (comando.Connection!.State != System.Data.ConnectionState.Open)
        {
            await comando.Connection.OpenAsync();
        }

        await using var lector = await comando.ExecuteReaderAsync();
        await lector.ReadAsync();
        return Convert.ToInt64(lector.GetString(1), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CAT_384_el_lote_da_lo_mismo_que_cada_consulta_individual_y_cuesta_un_numero_fijo_de_consultas()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var categoria = await e.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "LOTE2", nombre = "Categoría ficticia de lote" });
        Assert.True(categoria.Estado == HttpStatusCode.Created, categoria.Texto);
        var k = categoria.Propiedad("id")!;
        var propio = await e.ProductoAsync(t, "PL-1", 116m);
        var conCategoria = await e.ProductoAsync(t, "PL-2", 232m, categoriaId: k);
        var sinIva = await e.ProductoAsync(t, "PL-3", 58m, conIva: false);
        var sinMinimo = await e.ProductoAsync(t, "PL-4", 10m);
        var sinPrecio = await e.ConceptoOkAsync(t.Admin, t.Unidad, "PL-5");
        foreach (var margen in new object[] { new { conceptoId = propio, porcentaje = 20m }, new { categoriaId = k, porcentaje = 15m }, new { conceptoId = conCategoria, porcentaje = 30m } })
        {
            var r = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", t.Admin, margen);
            Assert.True(r.Estado is HttpStatusCode.Created or HttpStatusCode.OK, r.Texto);
        }

        var otros = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            otros.Add(await e.ProductoAsync(t, "PM-" + i, 50m + i, categoriaId: i % 2 == 0 ? k : null));
        }

        var ids = new[] { propio, conCategoria, sinIva, sinMinimo, sinPrecio, Guid.NewGuid().ToString() }.Concat(otros).Select(Guid.Parse).ToList();
        var lista = Guid.Parse(t.Lista);
        var ahora = e.Reloj.Ahora;
        await using var alcance = e.Servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var precios = s.GetRequiredService<IPrecios>();
        var margenes = s.GetRequiredService<IMargenesMinimos>();

        var antes = await SelectsAsync(s);
        var individuales = new Dictionary<Guid, CopiaDeLoVendido?>();
        foreach (var id in ids)
        {
            individuales[id] = await precios.CopiaParaLaLineaAsync(Empresa, id, lista, ahora, default);
        }

        var tras = await SelectsAsync(s);
        var lote = await precios.CopiasParaLasLineasAsync(Empresa, ids, lista, ahora, default);
        var trasLote = await SelectsAsync(s);

        Assert.Equal(individuales.Count(x => x.Value is not null), lote.Count);
        Assert.False(lote.ContainsKey(Guid.Parse(sinPrecio)));
        foreach (var (id, copia) in individuales)
        {
            Assert.Equal(copia is null ? null : JsonSerializer.Serialize(copia), lote.TryGetValue(id, out var delLote) ? JsonSerializer.Serialize(delLote) : null);
        }

        Assert.Equal(["IVA16"], lote[Guid.Parse(propio)].Impuestos.Select(i => i.Clave));
        Assert.Empty(lote[Guid.Parse(sinIva)].Impuestos);

        var pares = ids.Where(lote.ContainsKey).Select(id => new ConceptoConCategoria(id, lote[id].CategoriaId)).ToList();
        var minimosAntes = await SelectsAsync(s);
        var porConcepto = new Dictionary<Guid, decimal?>();
        foreach (var p in pares)
        {
            porConcepto[p.ConceptoId] = await margenes.MinimoAsync(Empresa, p.ConceptoId, p.CategoriaId, default);
        }

        var minimosTras = await SelectsAsync(s);
        var minimosLote = await margenes.MinimosAsync(Empresa, pares, default);
        var minimosFin = await SelectsAsync(s);

        Assert.Equal(porConcepto, minimosLote.ToDictionary(x => x.Key, x => x.Value));
        Assert.Equal((20m, 30m, 15m, null), (minimosLote[Guid.Parse(propio)], minimosLote[Guid.Parse(conCategoria)], minimosLote[Guid.Parse(otros[0])], minimosLote[Guid.Parse(otros[1])]));
        Assert.Null(minimosLote[Guid.Parse(sinMinimo)]);

        // Consultas: individuales proporcionales a los conceptos; en lote, las de tres tablas (conceptos, precios, impuestos) y una de márgenes.
        Assert.True(trasLote - tras <= 3, $"copias en lote: {trasLote - tras}");
        Assert.True(tras - antes >= ids.Count);
        Assert.Equal(1, minimosFin - minimosTras);
    }
}
