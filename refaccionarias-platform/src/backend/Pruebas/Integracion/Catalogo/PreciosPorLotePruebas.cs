using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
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

    private static List<Guid> Relleno(int cuantos) => [.. Enumerable.Range(0, cuantos).Select(_ => Guid.NewGuid())];

    [Fact(Timeout = 300_000)]
    public async Task CP_CAT_384_el_lote_atraviesa_el_tope_de_200_sin_perder_ni_duplicar_conceptos_y_respeta_inactivos_y_otra_empresa()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var categoria = await e.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "TOPE", nombre = "Categoría ficticia de tope" });
        Assert.True(categoria.Estado == HttpStatusCode.Created, categoria.Texto);
        var k = Guid.Parse(categoria.Propiedad("id")!);
        var primero = Guid.Parse(await e.ProductoAsync(t, "TP-1", 100m, categoriaId: k.ToString()));
        var enMedio = Guid.Parse(await e.ProductoAsync(t, "TP-2", 200m));
        var ultimo = Guid.Parse(await e.ProductoAsync(t, "TP-3", 300m));
        var inactivo = Guid.Parse(await e.ProductoAsync(t, "TP-4", 400m));
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM cat_concepto WHERE id = UUID_TO_BIN('{inactivo}')");
        var baja = await e.PublicarAsync($"/api/v1/cat/conceptos/{inactivo}/desactivar", t.Admin, new { motivo = "Descontinuado ficticio", version });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);
        foreach (var margen in new object[] { new { conceptoId = primero, porcentaje = 11m }, new { conceptoId = ultimo, porcentaje = 33m }, new { categoriaId = k, porcentaje = 22m } })
        {
            var r = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", t.Admin, margen);
            Assert.True(r.Estado is HttpStatusCode.Created or HttpStatusCode.OK, r.Texto);
        }

        var lista = Guid.Parse(t.Lista);
        await using var alcance = e.Servicios.CreateAsyncScope();
        var precios = alcance.ServiceProvider.GetRequiredService<IPrecios>();
        var margenes = alcance.ServiceProvider.GetRequiredService<IMargenesMinimos>();
        var ahora = e.Reloj.Ahora;

        Assert.Empty(await precios.CopiasParaLasLineasAsync(Empresa, [], lista, ahora, default));
        Assert.Empty(await margenes.MinimosAsync(Empresa, [], default));

        // Tamaños 200 (justo el tope) y 201 (cruza al segundo lote), con el último concepto en la última posición y el primero repetido.
        foreach (var tamano in new[] { 200, 201 })
        {
            var ids = Relleno(tamano - 3);
            ids.Insert(0, primero);
            ids.Insert(100, enMedio);
            ids.Add(ultimo);
            ids.AddRange([primero, enMedio, inactivo]);
            var copias = await precios.CopiasParaLasLineasAsync(Empresa, ids, lista, ahora, default);
            Assert.Equal([primero, enMedio, ultimo], copias.Keys.Order());
            Assert.Equal([100m, 200m, 300m], new[] { primero, enMedio, ultimo }.Select(x => copias[x].Precio.Importe));

            var pares = ids.Select(id => new ConceptoConCategoria(id, id == primero ? k : null)).ToList();
            var minimos = await margenes.MinimosAsync(Empresa, pares, default);
            Assert.Equal(ids.Distinct().Count(), minimos.Count);
            Assert.Equal((11m, null, 33m), (minimos[primero], minimos[enMedio], minimos[ultimo]));
        }

        // Una categoría con mínimo que solo aparece en el segundo lote.
        var porCategoria = Relleno(200).Select(id => new ConceptoConCategoria(id, null)).Append(new ConceptoConCategoria(enMedio, k)).ToList();
        Assert.Equal(22m, (await margenes.MinimosAsync(Empresa, porCategoria, default))[enMedio]);

        // Otra empresa: lo que no es de la empresa no existe.
        Assert.Empty(await precios.CopiasParaLasLineasAsync(EscenarioDeSesion.OtraEmpresaId, [primero, enMedio, ultimo], lista, ahora, default));
        Assert.All(await margenes.MinimosAsync(EscenarioDeSesion.OtraEmpresaId, [new(primero, k), new(ultimo, null)], default), x => Assert.Null(x.Value));
    }

    /// <summary>
    /// IT-603 (SPEC-CAT-002 §6): con una sesión, el lote y la consulta individual resuelven igual el precio de sucursal y su origen (mutación 3), solo con la sucursal de la sesión
    /// (mutación 2) y con la política de la categoría del concepto. Sin sesión, el de la empresa.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task IT_603_AC_V2_03_el_lote_y_la_consulta_individual_resuelven_igual_el_precio_de_la_sucursal_de_la_sesion()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var gerente = await PrecioDeSucursal.GerenteAsync(e);
        var categoria = await e.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "PS603", nombre = "Categoría ficticia 603" });
        Assert.True(categoria.Estado == HttpStatusCode.Created, categoria.Texto);
        var k = categoria.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await PrecioDeSucursal.PoliticaAsync(e, t.Admin, t.Lista, -10m, 5m)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await PrecioDeSucursal.PoliticaAsync(e, t.Admin, t.Lista, -3m, 2m, categoriaId: k)).Estado);
        var deSucursal = await e.ProductoAsync(t, "PS-A", 100m);
        var deCategoria = await e.ProductoAsync(t, "PS-B", 100m, categoriaId: k);
        var sinPropio = await e.ProductoAsync(t, "PS-C", 100m);
        var alTope = await e.ProductoAsync(t, "PS-D", 200m);
        await PrecioDeSucursal.PrecioAsync(e, gerente, deSucursal, t.Lista, 95m);
        await PrecioDeSucursal.PrecioAsync(e, gerente, deCategoria, t.Lista, 98m);
        await PrecioDeSucursal.PrecioAsync(e, gerente, alTope, t.Lista, 210m);
        // La política de la categoría se aprieta después: el 98.00 de PS-B queda fuera (-1 % .. +2 %).
        var version = await e.ConsultarEscalarAsync<int>("SELECT version FROM cat_politica_precio_sucursal WHERE categoria_id IS NOT NULL");
        Assert.Equal(HttpStatusCode.OK, (await PrecioDeSucursal.PoliticaAsync(e, t.Admin, t.Lista, -1m, 2m, categoriaId: k, version: version)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        var deS2 = await e.UsuarioEnLaSegundaSucursalAsync("lote603", EscenarioCatalogo.TodosLosPermisos);
        var ids = new[] { deSucursal, deCategoria, sinPropio, alTope }.Select(Guid.Parse).ToList();
        var lista = Guid.Parse(t.Lista);

        async Task<(IReadOnlyDictionary<Guid, CopiaDeLoVendido> Lote, Dictionary<Guid, CopiaDeLoVendido?> Copias, Dictionary<Guid, PrecioVigente?> Vigentes)> ResolverAsync(IServiceProvider s)
        {
            var precios = s.GetRequiredService<IPrecios>();
            var copias = new Dictionary<Guid, CopiaDeLoVendido?>();
            var vigentes = new Dictionary<Guid, PrecioVigente?>();
            foreach (var id in ids)
            {
                copias[id] = await precios.CopiaParaLaLineaAsync(Empresa, id, lista, e.Reloj.Ahora, default);
                vigentes[id] = await precios.VigenteAsync(Empresa, id, lista, e.Reloj.Ahora, default);
            }

            return (await precios.CopiasParaLasLineasAsync(Empresa, ids, lista, e.Reloj.Ahora, default), copias, vigentes);
        }

        async Task<IReadOnlyList<(decimal, string?)>> ComoAsync(string token)
        {
            var r = await e.ComoAsync(token, async s => Plataforma.Compartido.Resultado.Correcto(await ResolverAsync(s)));
            var (lote, copias, vigentes) = r.Valor;
            foreach (var id in ids)
            {
                Assert.Equal(JsonSerializer.Serialize(copias[id]), JsonSerializer.Serialize(lote[id]));
                Assert.Equal(JsonSerializer.Serialize(vigentes[id]), JsonSerializer.Serialize(lote[id].Precio));
            }

            return [.. ids.Select(id => (lote[id].Precio.Importe, lote[id].Precio.Origen))];
        }

        Assert.Equal([(95m, "sucursal"), (100m, "empresa"), (100m, "empresa"), (210m, "sucursal")], await ComoAsync(t.Admin));
        Assert.Equal([(100m, "empresa"), (100m, "empresa"), (100m, "empresa"), (200m, "empresa")], await ComoAsync(deS2));

        // Sin sesión (un proceso de fondo), el de la empresa.
        await using var alcance = e.Servicios.CreateAsyncScope();
        var sinSesion = await ResolverAsync(alcance.ServiceProvider);
        Assert.All(ids, id => Assert.Equal("empresa", sinSesion.Lote[id].Precio.Origen));
        Assert.Equal(100m, sinSesion.Vigentes[ids[0]]!.Importe);
    }
}
