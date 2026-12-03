using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Ventas.Aplicacion;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-047 parte 2, SPEC-VEN-002 §5.1: PDF (DEC-154), sección del historial del cliente, <c>unidadId</c> y volumen. Los nombres del contrato van escritos aquí (L4). Datos ficticios.
/// </summary>
public sealed class CotizacionesComplementoPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/cotizaciones";
    private static readonly string[] PermisosDeCotizar = [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear", "ter.tercero.consultar"];

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Vendedor, string Cliente, string Producto);

    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", PermisosDeCotizar);
        var cliente = await e.ClienteAsync(t, "Cliente de PDF");
        var producto = await e.ProductoAsync(t, "PDF-1", 100m, existencia: 100m, costo: 47.31m);
        return new Mundo(e, t, vendedor, cliente, producto);
    }

    private static Task<RespuestaHttp> CotizarAsync(Mundo m, string token, string? unidad = null, string? cliente = null, string? id = null) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, Ruta, token,
            new
            {
                cotizacionId = id ?? EscenarioVentas.NuevoId(),
                clienteId = cliente ?? m.Cliente,
                unidadId = unidad,
                lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 2m } },
                totalEsperado = 200m,
                observaciones = "Entrega en mostrador",
            },
            null);

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_unidadId_se_guarda_si_es_activa_y_del_cliente_y_si_no_es_422_unidad_no_valida()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var unidades = await e.UsuarioConLimitesAsync("unidades", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, propia) = await e.TipoYUnidadAsync(unidades, m.Cliente, "UNI-1");
        var otroCliente = await e.ClienteAsync(m.T, "Otro cliente");
        var (_, ajena) = await e.TipoYUnidadAsync(unidades, otroCliente, "UNI-2");

        e.Reloj.Avanzar(TimeSpan.FromMinutes(5)); // el escenario fija la hora: la propiedad de la unidad ya debe regir al cotizar
        var buena = await CotizarAsync(m, m.Vendedor, propia);
        Assert.True(buena.Estado == HttpStatusCode.Created, buena.Texto);
        Assert.Equal(propia, buena.Propiedad("unidadId"));
        Assert.Equal(propia, (await e.ObtenerAsync($"{Ruta}/{buena.Propiedad("id")}", m.Vendedor)).Propiedad("unidadId"));

        foreach (var invalida in new[] { ajena, Guid.NewGuid().ToString() })
        {
            var r = await CotizarAsync(m, m.Vendedor, invalida);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.cotizacion.unidad_no_valida"), (r.Estado, r.Codigo));
        }

        Assert.Equal(1, await e.ContarAsync("ven_cotizacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_el_pdf_sale_inline_con_el_folio_sin_costo_ni_margen_y_solo_para_quien_puede_ver_la_cotizacion()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var unidades = await e.UsuarioConLimitesAsync("unidades", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, unidad) = await e.TipoYUnidadAsync(unidades, m.Cliente, "PLACA-9");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var creada = await CotizarAsync(m, m.Vendedor, unidad);
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var id = creada.Propiedad("id")!;
        var folio = creada.Propiedad("folio")!;

        var pdf = await e.ObtenerAsync($"{Ruta}/{id}/pdf", m.Vendedor);
        Assert.Equal(HttpStatusCode.OK, pdf.Estado);
        Assert.Equal("application/pdf", pdf.Original.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"inline; filename=\"cotizacion-{folio}.pdf\"", pdf.Original.Content.Headers.ContentDisposition?.ToString());
        Assert.StartsWith("%PDF-", pdf.Texto, StringComparison.Ordinal);
        Assert.True(pdf.Original.Content.Headers.ContentLength > 5_000, "El PDF trae la tipografía incluida y varias páginas de contenido.");

        // El contenido sale del objeto guardado: folio, cliente, unidad, línea con su copia y total; nunca costo ni margen; el encabezado sin configurar se omite.
        var detalle = (await e.EnProcesoAsync(m.Vendedor, async s => Plataforma.Compartido.Resultado.Correcto((await s.GetRequiredService<ConsultarCotizaciones>().ObtenerAsync(Guid.Parse(id), CancellationToken.None))!))).Valor;
        var textos = GeneradorDePdfDeCotizacion.Textos(new DatosDelPdf(detalle, new DateOnly(2026, 12, 2), "Matriz", "PLACA-9", "Unidad de prueba", new EncabezadoDelNegocio(null, null)));
        var todo = string.Join('\n', textos);
        Assert.Contains($"Cotización {folio}", todo, StringComparison.Ordinal);
        Assert.Contains("Cliente: Cliente de PDF", todo, StringComparison.Ordinal);
        Assert.Contains("Unidad: PLACA-9 - Unidad de prueba", todo, StringComparison.Ordinal);
        Assert.Contains("PDF-1", todo, StringComparison.Ordinal);
        Assert.Contains("Total: 200.00", todo, StringComparison.Ordinal);
        Assert.Contains("Observaciones: Entrega en mostrador", todo, StringComparison.Ordinal);
        Assert.DoesNotContain("47.31", todo, StringComparison.Ordinal);
        Assert.DoesNotContain("argen", todo, StringComparison.Ordinal);
        Assert.DoesNotContain("osto", todo, StringComparison.Ordinal);
        var sinEncabezado = GeneradorDePdfDeCotizacion.Textos(new DatosDelPdf(detalle, new DateOnly(2026, 12, 2), null, null, null, new EncabezadoDelNegocio(null, null)));
        Assert.DoesNotContain(sinEncabezado, t => t.StartsWith("Sucursal:", StringComparison.Ordinal) || t.StartsWith("Unidad:", StringComparison.Ordinal));
        var conEncabezado = GeneradorDePdfDeCotizacion.Textos(new DatosDelPdf(detalle, new DateOnly(2026, 12, 2), null, null, null, new EncabezadoDelNegocio("Negocio Ficticio", "XAXX010101000")));
        Assert.Equal(["Negocio Ficticio", "XAXX010101000"], conEncabezado.Take(2));

        // Visibilidad (criterio 7): otro vendedor sin consultar_todas no la ve; con el permiso sí; inexistente, 404.
        var otro = await e.UsuarioConLimitesAsync("otro", PermisosDeCotizar);
        var supervisor = await e.UsuarioConLimitesAsync("jefe", [.. PermisosDeCotizar, "ven.cotizacion.consultar_todas"]);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), ((await e.ObtenerAsync($"{Ruta}/{id}/pdf", otro)).Estado, (await e.ObtenerAsync($"{Ruta}/{id}/pdf", otro)).Codigo));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{id}/pdf", supervisor)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{Guid.NewGuid()}/pdf", m.Vendedor)).Estado);
        var sinPermiso = await e.UsuarioConLimitesAsync("lector", ["ter.tercero.consultar"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Ruta}/{id}/pdf", sinPermiso)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_06_el_historial_del_cliente_trae_las_cotizaciones_propias_y_todas_con_consultar_todas()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var otro = await e.UsuarioConLimitesAsync("otro", PermisosDeCotizar);
        var supervisor = await e.UsuarioConLimitesAsync("jefe", [.. PermisosDeCotizar, "ven.cotizacion.consultar_todas"]);
        var sinPermiso = await e.UsuarioConLimitesAsync("lector", ["ter.tercero.consultar"]);
        var mia = await CotizarAsync(m, m.Vendedor);
        _ = await CotizarAsync(m, otro);

        static System.Text.Json.JsonElement Seccion(RespuestaHttp r) =>
            r.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("modulo").GetString() == "ven");

        var ruta = $"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=ven";
        var propias = Seccion(await e.ObtenerAsync(ruta, m.Vendedor));
        Assert.Equal(1, propias.GetProperty("total").GetInt32());
        var elemento = propias.GetProperty("elementos")[0];
        Assert.Equal(("cotizacion", mia.Propiedad("id"), mia.Propiedad("folio"), "abierta"), (elemento.GetProperty("tipo").GetString(), elemento.GetProperty("id").GetString(), elemento.GetProperty("folio").GetString(), elemento.GetProperty("estado").GetString()));
        Assert.Equal(200m, elemento.GetProperty("importe").GetDecimal());
        Assert.Equal(2, Seccion(await e.ObtenerAsync(ruta, supervisor)).GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync(ruta, sinPermiso)).Cuerpo.GetProperty("secciones").GetArrayLength());
    }

    [Fact(Timeout = 600_000)]
    public async Task NFR_REN_con_100000_cotizaciones_la_lista_y_el_historial_responden_en_menos_de_un_segundo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var supervisor = await e.UsuarioConLimitesAsync("jefe", [.. PermisosDeCotizar, "ven.cotizacion.consultar_todas"]);
        const int Total = 100_000;
        var guardia = Stopwatch.StartNew();
        await e.EjecutarAsync("CREATE TABLE numeros_cot (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync("SET SESSION cte_max_recursion_depth = 200000; INSERT INTO numeros_cot (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000) SELECT i FROM n");
        await e.EjecutarAsync(
            "SET unique_checks = 0; SET foreign_key_checks = 0; "
            + "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, "
            + "creado_por, creado_en, version) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'VOL-', n.i, CONCAT('VOL-', LPAD(n.i, 7, '0')), UUID_TO_BIN('{m.Cliente}'), "
            + "'Cliente de PDF', (SELECT id FROM core_usuario WHERE nombre_acceso = 'admin'), IF(n.i MOD 3 = 0, 'vencida', 'abierta'), '2099-01-01', 'MXN', 1, 100, 0, 16, 116, REPEAT('c', 64), "
            + "(SELECT id FROM core_usuario WHERE nombre_acceso = 'admin'), DATE_ADD('2025-01-01', INTERVAL n.i * 30 SECOND), 1 FROM numeros_cot n");
        await e.EjecutarAsync("ANALYZE TABLE ven_cotizacion");
        Assert.Equal(Total, await e.ContarAsync("ven_cotizacion"));
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s");

        async Task Medir(string nombre, string ruta, string token)
        {
            _ = await e.ObtenerAsync(ruta, token); // la primera calienta el plan y las conexiones
            var tiempos = new List<double>();
            for (var i = 0; i < 5; i++)
            {
                var reloj = Stopwatch.StartNew();
                var r = await e.ObtenerAsync(ruta, token);
                reloj.Stop();
                Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            salida.WriteLine($"{nombre}: peor {tiempos[^1]:0} ms, mediana {tiempos[2]:0} ms");
            Assert.True(tiempos[^1] < 1000, $"{nombre} tardó {tiempos[^1]:0} ms con {Total} cotizaciones.");
        }

        await Medir("lista", $"{Ruta}?pagina=1&tamano=50", supervisor);
        await Medir("lista con estado", $"{Ruta}?pagina=1&tamano=50&estado=vencida", supervisor);
        await Medir("lista por folio", $"{Ruta}?folio=VOL-0050000", supervisor);
        await Medir("lista por cliente", $"{Ruta}?clienteId={m.Cliente}&pagina=1&tamano=50", supervisor);
        await Medir("historial del cliente", $"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=ven", supervisor);
    }
}
