using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// La base de las pruebas de exportación: el servicio de fondo se revisa cada <c>segundosEntreRevisiones</c> segundos. Con 3600 no interfiere (la prueba procesa a mano, con el mismo
/// caso de uso que el servicio) y una sola clase lo activa (<see cref="ReportesExportacionConServicioPruebas"/>). El valor se restaura al terminar; las pruebas de integración van una a la vez
/// (una sola colección), así que nadie más lo lee en medio.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public abstract class PruebaDeExportacion : PruebaDeIntegracion, IDisposable
{
    private const string Variable = "Reportes__Exportacion__SegundosEntreRevisiones";
    private readonly string? anterior = Environment.GetEnvironmentVariable(Variable);

    protected PruebaDeExportacion(MySqlDesechable mysql, string segundosEntreRevisiones)
        : base(mysql) =>
        Environment.SetEnvironmentVariable(Variable, segundosEntreRevisiones);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, anterior);
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// IT-056 parte 4, SPEC-REP-001 §6.1 punto 4 e I14: abre el archivo de verdad (la hoja con <c>SpreadsheetDocument.Open</c>, el PDF por su texto) y lo compara con el JSON de la pantalla; costo, fórmulas,
/// segundo plano, descarga, caducidad, reinicio, concurrencia, módulo apagado y aislamiento. Los datos son los de <see cref="ConjuntoDeMargenes"/> (ficticios, importes escritos a mano allí).
/// </summary>
public sealed partial class ReportesExportacionPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Corto = "desde=2026-11-29&hasta=2026-12-01";
    private const string Largo = "desde=2026-06-01&hasta=2026-12-01";   // pasa de rep.periodo_maximo_dias: va a segundo plano

    private static string Ruta(string reporte, string consulta) => $"/api/v1/rep/{reporte}?{consulta}";

    private static async Task<(RespuestaHttp R, byte[] Bytes)> PedirAsync(ConjuntoDeMargenes c, string reporte, string token, string consulta)
    {
        var r = await c.E.ObtenerAsync(Ruta(reporte, consulta), token);
        return (r, await r.Original.Content.ReadAsByteArrayAsync());
    }

    private static async Task<(string Titulo, IReadOnlyDictionary<string, (string Titulo, string Tipo)> Totales)> DefinicionAsync(ConjuntoDeMargenes c, string token, string reporte)
    {
        var lista = await c.E.ObtenerAsync("/api/v1/rep", token);
        var d = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == reporte);
        return (d.GetProperty("titulo").GetString()!, d.GetProperty("totales").EnumerateArray().ToDictionary(t => t.GetProperty("clave").GetString()!, t => (t.GetProperty("titulo").GetString()!, t.GetProperty("tipo").GetString()!)));
    }

    private static async Task<Guid> EncolarAsync(ConjuntoDeMargenes c, string token, string reporte = "margenes", string formato = "xlsx", string extra = "", string periodo = Largo)
    {
        var r = await c.E.ObtenerAsync(Ruta(reporte, $"{periodo}&formato={formato}{extra}"), token);
        Assert.True(r.Estado == HttpStatusCode.Accepted, r.Texto);
        Assert.Equal("pendiente", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal($"/api/v1/rep/exportaciones/{r.Cuerpo.GetProperty("exportacionId").GetString()}", r.Original.Headers.Location?.OriginalString);
        return Guid.Parse(r.Cuerpo.GetProperty("exportacionId").GetString()!);
    }

    /// <summary>Lo que hace el servicio de fondo en cada vuelta, con el mismo caso de uso.</summary>
    private static Task<bool> ProcesarAsync(ConjuntoDeMargenes c) => c.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None));

    private static Task<RespuestaHttp> EstadoAsync(ConjuntoDeMargenes c, string token, Guid id) => c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", token);

    private static async Task<(RespuestaHttp R, byte[] Bytes)> DescargarAsync(ConjuntoDeMargenes c, string token, Guid id)
    {
        var r = await c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", token);
        return (r, await r.Original.Content.ReadAsByteArrayAsync());
    }

    private static Task<long> EnBitacoraAsync(ConjuntoDeMargenes c, string accion) =>
        c.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'rep_exportacion' AND accion = '{accion}'");

    private static readonly string[] PermisosConMargen = ["rep.margen.consultar", "cat.costo.consultar", "rep.ventas.consultar", "core.bitacora.consultar"];

    private static string Revocar(string nombreAcceso, string permiso) =>
        "DELETE rp FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id JOIN core_asignacion_rol a ON a.rol_id = rp.rol_id JOIN core_usuario u ON u.id = a.usuario_id "
        + $"WHERE u.nombre_acceso = '{nombreAcceso}' AND p.codigo = '{permiso}'";

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_I14_la_hoja_y_el_pdf_abiertos_de_verdad_dicen_lo_mismo_que_el_json_de_la_pantalla()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;

        (string Reporte, string Agrupar)[] casos = [("margenes", string.Empty), ("margenes", "&agrupar=categoria"), ("ventas-bajo-margen", string.Empty), ("ventas", "&agrupar=dia"), ("devoluciones", string.Empty)];
        foreach (var (reporte, agrupar) in casos)
        {
            var json = await c.E.ObtenerAsync(Ruta(reporte, $"{Corto}{agrupar}&tamano=200"), c.Margen);
            Assert.True(json.Estado == HttpStatusCode.OK, json.Texto);
            var (titulo, totales) = await DefinicionAsync(c, c.Margen, reporte);

            var (hoja, xlsx) = await PedirAsync(c, reporte, c.Margen, $"{Corto}{agrupar}&formato=xlsx");
            Assert.True(hoja.Estado == HttpStatusCode.OK, hoja.Texto);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", hoja.Original.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", hoja.Original.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal($"{reporte}_S1_2026-11-29_2026-12-01.xlsx", hoja.Original.Content.Headers.ContentDisposition?.FileName);
            Assert.Equal("nosniff", hoja.Original.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("no-store", hoja.Original.Headers.CacheControl?.ToString());
            Assert.Empty(ArchivosDeReporte.ErroresDeFormato(xlsx));
            ArchivosDeReporte.AssertSinFormulasNiVinculosNiMacros(xlsx);
            ArchivosDeReporte.AssertHojaIgualAlJson(xlsx, json.Cuerpo, totales, reporte);
            var hojas = ArchivosDeReporte.Hojas(xlsx);
            Assert.Equal(["Reporte", "Datos del reporte"], hojas.Select(h => h.Nombre));
            Assert.Equal(titulo, hojas[0].Texto(1, 0));
            Assert.Equal($"Periodo: {Corto.Replace("desde=", string.Empty, StringComparison.Ordinal).Replace("&hasta=", " a ", StringComparison.Ordinal)}", hojas[0].Texto(3, 0));
            Assert.Contains("Generado por Persona con-margen el 2026-11-30 12:00 (America/Mexico_City)", hojas[0].Texto(5, 0), StringComparison.Ordinal);

            var (pdf, bytes) = await PedirAsync(c, reporte, c.Margen, $"{Corto}{agrupar}&formato=pdf");
            Assert.True(pdf.Estado == HttpStatusCode.OK, pdf.Texto);
            Assert.Equal("application/pdf", pdf.Original.Content.Headers.ContentType?.MediaType);
            Assert.Equal($"{reporte}_S1_2026-11-29_2026-12-01.pdf", pdf.Original.Content.Headers.ContentDisposition?.FileName);
            ArchivosDeReporte.AssertPdfDiceLoDelJson(bytes, json.Cuerpo, totales, titulo);
        }

        // Las exportaciones en línea quedan en la bitácora (reporte, filtros, formato y filas), sin contenido; consultar en pantalla no se registra.
        Assert.Equal(casos.Length * 2, await EnBitacoraAsync(c, "exportar"));
        var valores = await c.E.ConsultarEscalarAsync<string>("SELECT CAST(valores_nuevos AS CHAR) FROM core_bitacora WHERE entidad = 'rep_exportacion' AND accion = 'exportar' ORDER BY creado_en LIMIT 1");
        Assert.Contains("\"reporte\"", valores, StringComparison.Ordinal);
        Assert.DoesNotContain("Artículo", valores, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_4_sin_cat_costo_consultar_no_hay_costo_ni_margen_en_ninguna_parte_del_archivo_ni_oculto_en_linea_ni_en_segundo_plano()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        string[] valoresDeCosto = ["82.47", "210.47", "289.53", "117.53", "109.5", "37.5", "62.5", "57.91", "58.77", "54.75"];

        foreach (var reporte in new[] { "margenes", "ventas-bajo-margen" })
        {
            var con = JsonElement.Parse((await c.ConsultarAsync(reporte, c.Margen, "&tamano=200")).Texto);
            var sin = JsonElement.Parse((await c.ConsultarAsync(reporte, c.SinCosto, "&tamano=200")).Texto);
            var titulosDeCosto = con.GetProperty("columnas").EnumerateArray().Select(x => x.GetProperty("titulo").GetString()!).Except(sin.GetProperty("columnas").EnumerateArray().Select(x => x.GetProperty("titulo").GetString()!)).ToList();
            Assert.Contains("Costo", titulosDeCosto);
            Assert.Contains("Margen", titulosDeCosto);
            var prohibidos = valoresDeCosto.Concat(titulosDeCosto).ToList();

            // Control: quien tiene el permiso sí los ve, de modo que la búsqueda de abajo sí detecta lo que busca.
            var (_, conXlsx) = await PedirAsync(c, reporte, c.Margen, $"{Corto}&formato=xlsx");
            Assert.Contains("Costo", ArchivosDeReporte.TodoElTexto(conXlsx), StringComparison.Ordinal);
            var (_, conPdf) = await PedirAsync(c, reporte, c.Margen, $"{Corto}&formato=pdf");
            Assert.True(ArchivosDeReporte.PdfContiene(ArchivosDeReporte.TextoDelPdf(conPdf), "Costo"));

            var idEncolada = await EncolarAsync(c, c.SinCosto, reporte);
            var idEncoladaPdf = await EncolarAsync(c, c.SinCosto, reporte, "pdf");
            Assert.True(await ProcesarAsync(c));
            Assert.True(await ProcesarAsync(c));
            Assert.Equal(0, await c.E.ConsultarEscalarAsync<long>($"SELECT con_costo FROM rep_exportacion WHERE id = UUID_TO_BIN('{idEncolada}')"));

            var archivos = new List<(string Texto, string Donde)>();
            var (enLineaXlsx, enLineaXlsxBytes) = await PedirAsync(c, reporte, c.SinCosto, $"{Corto}&formato=xlsx");
            Assert.True(enLineaXlsx.Estado == HttpStatusCode.OK, enLineaXlsx.Texto);
            archivos.Add((ArchivosDeReporte.TodoElTexto(enLineaXlsxBytes), "hoja en línea"));
            var (enLineaPdf, enLineaPdfBytes) = await PedirAsync(c, reporte, c.SinCosto, $"{Corto}&formato=pdf");
            Assert.True(enLineaPdf.Estado == HttpStatusCode.OK, enLineaPdf.Texto);
            archivos.Add((ArchivosDeReporte.TextoDelPdf(enLineaPdfBytes), "PDF en línea"));
            var (d1, hojaEncolada) = await DescargarAsync(c, c.SinCosto, idEncolada);
            Assert.True(d1.Estado == HttpStatusCode.OK, d1.Texto);
            archivos.Add((ArchivosDeReporte.TodoElTexto(hojaEncolada), "hoja en segundo plano"));
            var (d2, pdfEncolado) = await DescargarAsync(c, c.SinCosto, idEncoladaPdf);
            Assert.True(d2.Estado == HttpStatusCode.OK, d2.Texto);
            archivos.Add((ArchivosDeReporte.TextoDelPdf(pdfEncolado), "PDF en segundo plano"));

            foreach (var (texto, donde) in archivos)
            {
                foreach (var prohibido in prohibidos)
                {
                    Assert.False(texto.Contains(prohibido, StringComparison.Ordinal), $"{reporte}, {donde}: sin permiso de costo el archivo trae «{prohibido}».");
                }

                Assert.True(texto.Contains("200.00", StringComparison.Ordinal) || texto.Contains("550.00", StringComparison.Ordinal), $"{reporte}, {donde}: el archivo debe traer lo de venta.");
            }

            // Y sin rep.margen.consultar no se exporta, aunque se tenga el permiso de costo.
            var sinMargen = await c.E.ObtenerAsync(Ruta(reporte, $"{Corto}&formato=xlsx"), c.SinMargen);
            Assert.Equal(HttpStatusCode.Forbidden, sinMargen.Estado);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_un_texto_que_empieza_con_igual_mas_menos_o_arroba_se_ve_tal_cual_y_no_es_formula_en_ninguna_hoja()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        string[] nombres = ["=SUMA(1;1)", "+HIPERVINCULO(\"http://ejemplo.invalido\")", "-2+3", "@SUMA(1)", "=cmd|' /C calc'!A0"];
        for (var i = 0; i < nombres.Length; i++)
        {
            var id = await c.E.ProductoAsync(c.M.T, "FX-" + i, 58m, existencia: 10m, costo: 5m, nombre: nombres[i]);
            _ = await c.M.VenderAsync([new LineaDePrueba(id, 1)]);
        }

        var (r, xlsx) = await PedirAsync(c, "margenes", c.Margen, $"{Corto}&formato=xlsx");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        ArchivosDeReporte.AssertSinFormulasNiVinculosNiMacros(xlsx);
        Assert.Empty(ArchivosDeReporte.ErroresDeFormato(xlsx));
        var hojas = ArchivosDeReporte.Hojas(xlsx);
        foreach (var nombre in nombres)
        {
            var celdas = hojas.SelectMany(h => h.Filas.Values.SelectMany(f => f)).Where(x => x.Valor == nombre).ToList();
            Assert.True(celdas.Count >= 1, $"El nombre «{nombre}» debe verse tal cual en la hoja.");
            Assert.All(celdas, x =>
            {
                Assert.Equal("inlineStr", x.Tipo);
                Assert.True(x.Prefijo, $"«{nombre}» debe llevar quotePrefix.");
                Assert.False(x.EsFormula);
            });
        }

        // El PDF no ejecuta nada, pero muestra el texto tal cual.
        var (_, pdf) = await PedirAsync(c, "margenes", c.Margen, $"{Corto}&formato=pdf");
        var texto = ArchivosDeReporte.TextoDelPdf(pdf);
        Assert.All(nombres, n => Assert.True(ArchivosDeReporte.PdfContiene(texto, n), n));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT056_8_tabulador_y_retorno_al_inicio_tampoco_son_formula_y_los_caracteres_que_xml_no_admite_se_quitan()
    {
        await Task.CompletedTask;
        using var salida = new MemoryStream();
        await using (var escritor = new EscritorDeHoja(salida))
        {
            IReadOnlyList<Plataforma.Reportes.Dominio.ColumnaDeReporte> columnas = [new("nombre", "Nombre", "texto"), new("importe", "Importe", "importe")];
            escritor.Iniciar(new EncabezadoDeArchivo("Empresa", "Sucursal", "Prueba", "Al momento", [], "Quien", new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), "UTC"), columnas);
            escritor.Filas(
            [
                new Dictionary<string, object?> { ["nombre"] = "\t=1+1", ["importe"] = 12.34m },
                new Dictionary<string, object?> { ["nombre"] = "\r=1+1", ["importe"] = 5.67m },
                new Dictionary<string, object?> { ["nombre"] = "=1+1\u0001fin", ["importe"] = null },
            ]);
            escritor.Terminar([], []);
        }

        var xlsx = salida.ToArray();
        ArchivosDeReporte.AssertSinFormulasNiVinculosNiMacros(xlsx);
        var hoja = ArchivosDeReporte.Hojas(xlsx)[0];
        Assert.Equal("\t=1+1", hoja.Texto(8, 0));
        Assert.EndsWith("=1+1", hoja.Texto(9, 0), StringComparison.Ordinal);   // el retorno es un salto de línea para XML al leerlo; sigue siendo texto con quotePrefix
        Assert.Equal("=1+1fin", hoja.Texto(10, 0));   // el carácter de control se quita y el resto no se altera
        Assert.All(new uint[] { 8, 9, 10 }, f => Assert.True(hoja.Fila(f)[0].Prefijo && hoja.Fila(f)[0].Tipo == "inlineStr"));
        Assert.Equal(12.34m, hoja.Fila(8)[1].Numero);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_en_segundo_plano_202_con_avance_descarga_y_aviso_y_repetir_la_peticion_no_la_duplica()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var enLinea = await PedirAsync(c, "margenes", c.Margen, $"{Corto}&formato=xlsx");

        var id = await EncolarAsync(c, c.Margen);
        var repetida = await EncolarAsync(c, c.Margen);
        Assert.Equal(id, repetida);   // la misma persona, reporte, filtros y formato: la que ya está en curso
        Assert.Equal(1, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion"));
        Assert.NotEqual(id, await EncolarAsync(c, c.Margen, formato: "pdf"));   // otro formato es otra exportación

        // Avance: pendiente, no se puede descargar todavía (409), y al terminar lista con filas y vigencia.
        var antes = await EstadoAsync(c, c.Margen, id);
        Assert.Equal(("pendiente", "margenes", "xlsx"), (antes.Cuerpo.GetProperty("estado").GetString(), antes.Cuerpo.GetProperty("reporte").GetString(), antes.Cuerpo.GetProperty("formato").GetString()));
        Assert.Equal("Márgenes", antes.Cuerpo.GetProperty("titulo").GetString());
        Assert.Equal("2026-06-01", antes.Cuerpo.GetProperty("filtros").GetProperty("desde").GetString());
        var temprano = await DescargarAsync(c, c.Margen, id);
        Assert.Equal(HttpStatusCode.Conflict, temprano.R.Estado);
        Assert.Equal("rep.exportacion.no_lista", temprano.R.Codigo);

        Assert.True(await ProcesarAsync(c));
        var despues = await EstadoAsync(c, c.Margen, id);
        Assert.Equal("lista", despues.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(4, despues.Cuerpo.GetProperty("filas").GetInt32());
        var termino = despues.Cuerpo.GetProperty("terminadoEn").GetDateTimeOffset();
        Assert.Equal(termino.AddHours(72), despues.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());   // rep.exportacion_horas por omisión
        Assert.Equal(JsonValueKind.Null, despues.Cuerpo.GetProperty("error").ValueKind);
        var lista = await c.E.ObtenerAsync("/api/v1/rep/exportaciones", c.Margen);
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(id.ToString(), lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("id").GetString()).Last());   // de la más reciente a la más antigua

        var descarga = await DescargarAsync(c, c.Margen, id);
        Assert.True(descarga.R.Estado == HttpStatusCode.OK, descarga.R.Texto);
        Assert.Equal("margenes_S1_2026-06-01_2026-12-01.xlsx", descarga.R.Original.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal("no-store", descarga.R.Original.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", descarga.R.Original.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Empty(ArchivosDeReporte.ErroresDeFormato(descarga.Bytes));

        // El archivo del segundo plano es el mismo de la petición en línea: mismas filas, mismas celdas y mismos totales (de la fila de columnas en adelante).
        var a = ArchivosDeReporte.Hojas(descarga.Bytes)[0];
        var b = ArchivosDeReporte.Hojas(enLinea.Bytes)[0];
        Assert.Equal(b.Ultima, a.Ultima);
        for (var f = 7u; f <= a.Ultima; f++)
        {
            Assert.Equal(b.Fila(f).Select(x => (x.Tipo, x.Valor, x.Prefijo)), a.Fila(f).Select(x => (x.Tipo, x.Valor, x.Prefijo)));
        }

        Assert.Equal("Periodo: 2026-06-01 a 2026-12-01", a.Texto(3, 0));
        Assert.Equal(termino.AddHours(0).UtcDateTime, await c.E.ConsultarEscalarAsync<DateTime>($"SELECT terminado_en FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')"));

        // Aviso: el evento de terminada, una sola vez, y la bitácora de pedir, generar y descargar, sin contenido.
        Assert.Equal(1, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'rep.exportacion.terminada'"));
        Assert.Equal(2, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'rep.exportacion.solicitada'"));
        Assert.Equal((2L, 1L, 1L), (await EnBitacoraAsync(c, "solicitar"), await EnBitacoraAsync(c, "generar"), await EnBitacoraAsync(c, "descargar")));
        Assert.DoesNotContain("Artículo", await c.E.ConsultarEscalarAsync<string>("SELECT COALESCE(GROUP_CONCAT(CAST(valores_nuevos AS CHAR)), '') FROM core_bitacora WHERE entidad = 'rep_exportacion'"), StringComparison.Ordinal);

        // Con tres en curso la cuarta es 422; al terminar una, otra vez cabe.
        var tercera = await EncolarAsync(c, c.Margen, periodo: "desde=2026-06-02&hasta=2026-12-01");
        Assert.Equal(3, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado IN ('pendiente', 'procesando')") + 1);
        var cuarta = await c.E.ObtenerAsync(Ruta("margenes", "desde=2026-06-03&hasta=2026-12-01&formato=xlsx"), c.Margen);
        Assert.True(cuarta.Estado == HttpStatusCode.Accepted, cuarta.Texto);   // en curso: el PDF y la tercera; con la cuarta serían tres
        var quinta = await c.E.ObtenerAsync(Ruta("margenes", "desde=2026-06-04&hasta=2026-12-01&formato=xlsx"), c.Margen);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, quinta.Estado);
        Assert.Equal("rep.exportacion.demasiadas_en_curso", quinta.Codigo);
        var repetidaConTres = await c.E.ObtenerAsync(Ruta("margenes", "desde=2026-06-03&hasta=2026-12-01&formato=xlsx"), c.Margen);
        Assert.Equal(HttpStatusCode.Accepted, repetidaConTres.Estado);   // repetir la que ya está en curso no es otra más
        Assert.Equal(cuarta.Cuerpo.GetProperty("exportacionId").GetString(), repetidaConTres.Cuerpo.GetProperty("exportacionId").GetString());
        Assert.True(await ProcesarAsync(c));
        var otraVez = await c.E.ObtenerAsync(Ruta("margenes", "desde=2026-06-04&hasta=2026-12-01&formato=xlsx"), c.Margen);
        Assert.Equal(HttpStatusCode.Accepted, otraVez.Estado);
        Assert.NotEqual(Guid.Empty, tercera);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_el_encabezado_lleva_la_razon_social_de_CORE_y_los_filtros_con_nombre_nunca_con_identificador_en_linea_y_en_segundo_plano()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var vendedor = await c.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'vendedor-propio'");
        var sinVentas = await c.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'sin-margen'");
        var producto = await c.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM cat_concepto WHERE codigo = 'M-PA'");

        // La persona que aparece en el periodo sale por su nombre; la que no aparece y un filtro sin fuente de opciones se dicen «aplicado», sin su identificador.
        var consulta = $"{Corto}&agrupar=dia&vendedorId={vendedor}&formato=xlsx";
        var (r, xlsx) = await PedirAsync(c, "ventas", c.Margen, consulta);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var hoja = ArchivosDeReporte.Hojas(xlsx)[0];
        Assert.Equal("Empresa Ficticia Uno · Sucursal Uno", hoja.Texto(2, 0));
        Assert.Equal("Filtros: Agrupar por: dia; Vendedor: Persona vendedor-propio", hoja.Texto(4, 0));
        var datos = ArchivosDeReporte.Hojas(xlsx)[1];
        Assert.Contains(datos.Filas.Values, f => f.Count == 2 && f[0].Valor == "Empresa" && f[1].Valor == "Empresa Ficticia Uno");

        // El producto vendido sale por código y nombre (IT-081); un identificador que no es de un cliente del periodo se dice «aplicado».
        var otras = new[] { $"vendedorId={sinVentas}", $"conceptoId={producto}", $"clienteId={sinVentas}" };
        foreach (var (filtro, esperado) in new[] { (otras[0], "Vendedor: aplicado"), (otras[1], "Producto: M-PA · Artículo M-PA"), (otras[2], "Cliente: aplicado") })
        {
            var (resuelto, bytes) = await PedirAsync(c, "ventas", c.Margen, $"{Corto}&agrupar=dia&{filtro}&formato=xlsx");
            Assert.True(resuelto.Estado == HttpStatusCode.OK, resuelto.Texto);
            var texto = ArchivosDeReporte.TodoElTexto(bytes);
            Assert.Contains(esperado, texto, StringComparison.Ordinal);
            Assert.DoesNotContain(sinVentas, texto, StringComparison.Ordinal);
            Assert.DoesNotContain(producto, texto, StringComparison.Ordinal);
        }

        // El cliente del periodo sale al exportar por el nombre copiado en su documento (IT-081).
        var cliente = Guid.NewGuid().ToString();
        await c.E.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"SELECT UUID_TO_BIN('{cliente}'), empresa_id, 'fisica', 'Cliente Ficticio Exportado', 'activo', 'cliente ficticio exportado', UTC_TIMESTAMP(3) FROM ven_documento WHERE id = UUID_TO_BIN('{c.S1}')");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET cliente_id = UUID_TO_BIN('{cliente}'), cliente_nombre = 'Cliente Ficticio Exportado' WHERE id = UUID_TO_BIN('{c.S1}')");
        var (conCliente, delCliente) = await PedirAsync(c, "ventas", c.Margen, $"{Corto}&agrupar=dia&clienteId={cliente}&formato=xlsx");
        Assert.True(conCliente.Estado == HttpStatusCode.OK, conCliente.Texto);
        var textoDelCliente = ArchivosDeReporte.TodoElTexto(delCliente);
        Assert.Contains("Cliente: Cliente Ficticio Exportado", textoDelCliente, StringComparison.Ordinal);
        Assert.DoesNotContain(cliente, textoDelCliente, StringComparison.Ordinal);

        var (_, pdf) = await PedirAsync(c, "ventas", c.Margen, $"{Corto}&agrupar=dia&vendedorId={vendedor}&formato=pdf");
        var textoPdf = ArchivosDeReporte.TextoDelPdf(pdf);
        Assert.True(ArchivosDeReporte.PdfContiene(textoPdf, "Empresa Ficticia Uno"));
        Assert.True(ArchivosDeReporte.PdfContiene(textoPdf, "Vendedor: Persona vendedor-propio"));
        Assert.False(ArchivosDeReporte.PdfContiene(textoPdf, vendedor));

        // En segundo plano no hay sesión: el encabezado sale igual, por empresa y sucursal.
        var id = await EncolarAsync(c, c.Margen, "ventas", extra: $"&agrupar=dia&vendedorId={vendedor}");
        Assert.True(await ProcesarAsync(c));
        var (d, encolada) = await DescargarAsync(c, c.Margen, id);
        Assert.True(d.Estado == HttpStatusCode.OK, d.Texto);
        var hojaEncolada = ArchivosDeReporte.Hojas(encolada)[0];
        Assert.Equal("Empresa Ficticia Uno · Sucursal Uno", hojaEncolada.Texto(2, 0));
        Assert.Equal("Filtros: Agrupar por: dia; Vendedor: Persona vendedor-propio", hojaEncolada.Texto(4, 0));

        // El contrato de CORE por empresa y sucursal, sin sesión: una sucursal que no es de la empresa no devuelve nada (BR-CORE-001).
        var propia = await c.E.EnOperacionAsync(s => s.GetRequiredService<IDatosDelComprobante>().ObtenerAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None));
        Assert.Equal(("Empresa Ficticia Uno", "EMP1", "S1", "Sucursal Uno"), (propia.Empresa!.Nombre, propia.Empresa.IdentificadorFiscal, propia.Sucursal!.Codigo, propia.Sucursal.Nombre));
        var otraEmpresa = await c.E.EnOperacionAsync(s => s.GetRequiredService<IDatosDelComprobante>().ObtenerAsync(EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, CancellationToken.None));
        Assert.Equal(("Empresa Ficticia Dos", "S3"), (otraEmpresa.Empresa!.Nombre, otraEmpresa.Sucursal!.Codigo));
        var cruzada = await c.E.EnOperacionAsync(s => s.GetRequiredService<IDatosDelComprobante>().ObtenerAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, CancellationToken.None));
        Assert.Equal((null, null), (cruzada.Empresa, cruzada.Sucursal));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_con_alcance_de_empresa_mas_filas_que_el_tope_en_memoria_es_un_error_claro_en_pantalla_y_en_archivo()
    {
        const string Variable = "Reportes__AlcanceDeEmpresa__FilasMaximas";
        var anterior = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, "3");
        try
        {
            var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
            using var escenario = c.E;

            foreach (var consulta in new[] { $"{Corto}&alcance=empresa", $"{Corto}&alcance=empresa&formato=xlsx", $"{Corto}&alcance=empresa&formato=pdf", $"{Largo}&alcance=empresa&formato=xlsx" })
            {
                var r = await c.E.ObtenerAsync(Ruta("margenes", consulta), c.Margen);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
                Assert.Equal("rep.alcance.demasiadas_filas", r.Codigo);
                Assert.Contains("\"maximo\":3", r.Texto, StringComparison.Ordinal);
                Assert.Contains("consulte una sucursal", r.Texto, StringComparison.Ordinal);
            }

            Assert.Equal(0, await c.E.ContarAsync("rep_exportacion"));

            // Dentro del tope sí se junta, con su columna de sucursal; y una sola sucursal no tiene tope.
            var cabe = await c.E.ObtenerAsync(Ruta("ventas-bajo-margen", $"{Corto}&alcance=empresa"), c.Margen);
            Assert.True(cabe.Estado == HttpStatusCode.OK, cabe.Texto);
            Assert.Equal("sucursal", cabe.Cuerpo.GetProperty("columnas")[0].GetProperty("clave").GetString());
            Assert.Equal(HttpStatusCode.OK, (await c.E.ObtenerAsync(Ruta("margenes", Corto), c.Margen)).Estado);
            var (enArchivo, xlsx) = await PedirAsync(c, "ventas-bajo-margen", c.Margen, $"{Corto}&alcance=empresa&formato=xlsx");
            Assert.True(enArchivo.Estado == HttpStatusCode.OK, enArchivo.Texto);
            Assert.Equal("Sucursal", ArchivosDeReporte.Hojas(xlsx)[0].Texto(7, 0));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, anterior);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_solo_quien_la_pidio_la_ve_otro_usuario_o_administrador_recibe_404_y_sin_permiso_al_descargar_403()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var otro = await EscenarioCatalogo.UsuarioAsync(c.E, "otro-con-margen", PermisosConMargen);
        var sinCostoDespues = await EscenarioCatalogo.UsuarioAsync(c.E, "pierde-costo", PermisosConMargen);
        var sinReporteDespues = await EscenarioCatalogo.UsuarioAsync(c.E, "pierde-reporte", PermisosConMargen);

        var propia = await EncolarAsync(c, c.Margen);
        var deCosto = await EncolarAsync(c, sinCostoDespues);
        var deReporte = await EncolarAsync(c, sinReporteDespues);
        while (await ProcesarAsync(c) && await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado = 'pendiente'") > 0)
        {
        }

        foreach (var quien in new[] { otro, c.M.T.Admin })
        {
            var estado = await EstadoAsync(c, quien, propia);
            Assert.Equal(HttpStatusCode.NotFound, estado.Estado);
            Assert.Equal("core.no_existe", estado.Codigo);
            var archivo = await DescargarAsync(c, quien, propia);
            Assert.Equal(HttpStatusCode.NotFound, archivo.R.Estado);
            Assert.Equal(0, (await c.E.ObtenerAsync("/api/v1/rep/exportaciones", quien)).Cuerpo.GetProperty("total").GetInt32());
        }

        // El archivo no se publica por la ruta de archivos de CORE.
        var archivoId = await c.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(archivo_id) FROM rep_exportacion WHERE id = UUID_TO_BIN('{propia}')");
        Assert.Equal(HttpStatusCode.NotFound, (await c.E.ObtenerAsync($"/api/v1/core/archivos/{archivoId}", c.Margen)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, c.Margen, propia)).R.Estado);

        // Los permisos se comprueban de nuevo al descargar: sin el costo (el archivo lo lleva) o sin el reporte, 403.
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, sinCostoDespues, deCosto)).R.Estado);
        await c.E.EjecutarAsync(Revocar("pierde-costo", "cat.costo.consultar"));
        var sinCosto = await DescargarAsync(c, sinCostoDespues, deCosto);
        Assert.Equal(HttpStatusCode.Forbidden, sinCosto.R.Estado);
        Assert.Equal("core.permiso.denegado", sinCosto.R.Codigo);
        await c.E.EjecutarAsync(Revocar("pierde-reporte", "rep.margen.consultar"));
        var sinReporte = await DescargarAsync(c, sinReporteDespues, deReporte);
        Assert.Equal(HttpStatusCode.Forbidden, sinReporte.R.Estado);
        Assert.Equal("core.permiso.denegado", sinReporte.R.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_el_archivo_caduca_a_las_72_horas_se_borra_el_contenido_y_queda_la_fila()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var id = await EncolarAsync(c, c.Margen);
        Assert.True(await ProcesarAsync(c));
        var archivoId = Guid.Parse(await c.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(archivo_id) FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')"));

        c.E.Reloj.Avanzar(TimeSpan.FromHours(71) + TimeSpan.FromMinutes(59));
        var token = await c.E.TokenDeAsync("con-margen");
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, token, id)).R.Estado);
        Assert.Equal(0, await c.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().CaducarVencidasAsync(CancellationToken.None)));   // todavía no

        c.E.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        token = await c.E.TokenDeAsync("con-margen");
        var vencida = await DescargarAsync(c, token, id);
        Assert.Equal(HttpStatusCode.Gone, vencida.R.Estado);
        Assert.Equal("rep.exportacion.caducada", vencida.R.Codigo);
        Assert.Equal("caducada", (await EstadoAsync(c, token, id)).Cuerpo.GetProperty("estado").GetString());   // aun antes de que la tarea la marque

        Assert.Equal(1, await c.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().CaducarVencidasAsync(CancellationToken.None)));
        Assert.Equal(0, await c.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().CaducarVencidasAsync(CancellationToken.None)));   // repetirlo no falla ni repite
        Assert.Equal("caducada", await c.E.ConsultarEscalarAsync<string>($"SELECT estado FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await c.E.ContarAsync("core_archivo", $"id = UUID_TO_BIN('{archivoId}')"));   // la fila queda...
        var abierto = await c.E.EnOperacionAsync(async s => await s.GetRequiredService<IArchivosGenerados>().AbrirAsync(EscenarioDeSesion.EmpresaId, archivoId, CancellationToken.None));
        Assert.Null(abierto);   // ...sin contenido
        Assert.Equal(1, await EnBitacoraAsync(c, "caducar"));
        Assert.Equal(HttpStatusCode.Gone, (await DescargarAsync(c, token, id)).R.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_mas_filas_que_el_maximo_es_422_y_nunca_un_archivo_cortado_ni_una_exportacion()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        await c.E.EjecutarAsync("UPDATE core_parametro_definicion SET minimo = 1 WHERE codigo IN ('rep.filas_maximas_hoja', 'rep.filas_maximas_pdf')");   // los mínimos reales (1,000 y 100) no dejan probar con cuatro filas
        await c.E.ParametroAsync(c.M.T.Admin, "rep.filas_maximas_hoja", "empresa", 3);
        await c.E.ParametroAsync(c.M.T.Admin, "rep.filas_maximas_pdf", "empresa", 3);

        foreach (var (formato, consulta) in new[] { ("xlsx", Corto), ("pdf", Corto), ("xlsx", Largo), ("pdf", Largo) })
        {
            var r = await c.E.ObtenerAsync(Ruta("margenes", $"{consulta}&formato={formato}"), c.Margen);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("rep.exportacion.demasiadas_filas", r.Codigo);
            Assert.Contains("\"filas\":4", r.Texto, StringComparison.Ordinal);
            Assert.Contains("\"maximo\":3", r.Texto, StringComparison.Ordinal);
        }

        Assert.Equal(0, await c.E.ContarAsync("rep_exportacion"));
        Assert.Equal(0, await EnBitacoraAsync(c, "exportar"));

        // En el máximo exacto sí cabe: «ventas» por día trae tres filas.
        foreach (var formato in new[] { "xlsx", "pdf" })
        {
            Assert.Equal(HttpStatusCode.OK, (await c.E.ObtenerAsync(Ruta("ventas", $"{Corto}&agrupar=dia&formato={formato}"), c.Margen)).Estado);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_el_reinicio_a_media_generacion_la_retoma_y_tras_tres_intentos_queda_fallida_sin_trazas()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var id = await EncolarAsync(c, c.Margen);
        string Fijar(string iniciado, int intentos) =>
            $"UPDATE rep_exportacion SET estado = 'procesando', iniciado_en = '{iniciado}', intentos = {intentos}, version = version + 1 WHERE id = UUID_TO_BIN('{id}')";

        // El servidor se detuvo hace un minuto: todavía no se retoma (puede estar viva en otro proceso).
        await c.E.EjecutarAsync(Fijar("2026-11-30 17:59:00", 1));
        Assert.False(await ProcesarAsync(c));
        Assert.Equal("procesando", await c.E.ConsultarEscalarAsync<string>($"SELECT estado FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')"));

        // Hace más de diez minutos: se retoma, cuenta un intento y termina.
        await c.E.EjecutarAsync(Fijar("2026-11-30 17:40:00", 1));
        Assert.True(await ProcesarAsync(c));
        Assert.Equal(("lista", 2), (await c.E.ConsultarEscalarAsync<string>($"SELECT estado FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')"), await c.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')")));
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, c.Margen, id)).R.Estado);
        Assert.False(await ProcesarAsync(c));   // nada más que hacer

        // Tres intentos ya gastados: queda fallida con su motivo y sin trazas.
        var otra = await EncolarAsync(c, c.Margen, periodo: "desde=2026-06-02&hasta=2026-12-01");
        await c.E.EjecutarAsync($"UPDATE rep_exportacion SET estado = 'procesando', iniciado_en = '2026-11-30 17:40:00', intentos = 3, version = version + 1 WHERE id = UUID_TO_BIN('{otra}')");
        Assert.True(await ProcesarAsync(c));
        var estado = await EstadoAsync(c, c.Margen, otra);
        Assert.Equal("fallida", estado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("rep.exportacion.intentos_agotados", estado.Cuerpo.GetProperty("error").GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(estado.Cuerpo.GetProperty("error").GetProperty("mensaje").GetString()));
        Assert.DoesNotContain("   at ", estado.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, (await DescargarAsync(c, c.Margen, otra)).R.Estado);
        Assert.Equal(1, await EnBitacoraAsync(c, "fallar"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_dos_procesadores_a_la_vez_generan_un_solo_archivo_por_exportacion()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var ids = new List<Guid>();
        foreach (var dia in new[] { "01", "02", "03" })
        {
            ids.Add(await EncolarAsync(c, c.Margen, periodo: $"desde=2026-06-{dia}&hasta=2026-12-01"));
        }

        async Task VueltasAsync() { while (await ProcesarAsync(c)) { } }
        await Task.WhenAll(Task.Run(VueltasAsync), Task.Run(VueltasAsync));

        Assert.Equal(3, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado = 'lista'"));
        Assert.Equal(3, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE intentos = 1"));   // ninguna se tomó dos veces
        Assert.Equal(3, await c.E.ContarAsync("core_archivo"));
        Assert.Equal(3, await EnBitacoraAsync(c, "generar"));
        Assert.Equal(3, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'rep.exportacion.terminada'"));
        foreach (var id in ids)
        {
            Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, c.Margen, id)).R.Estado);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_6_con_ventas_apagado_no_se_exporta_su_reporte()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        await c.E.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'ven', 0, UTC_TIMESTAMP(3)) ON DUPLICATE KEY UPDATE habilitado = 0");

        foreach (var (formato, periodo) in new[] { ("xlsx", Corto), ("pdf", Corto), ("xlsx", Largo) })
        {
            var r = await c.E.ObtenerAsync(Ruta("margenes", $"{periodo}&formato={formato}"), c.Margen);
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("core.modulo.deshabilitado", r.Codigo);
        }

        Assert.Equal(0, await c.E.ContarAsync("rep_exportacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_el_archivo_solo_trae_datos_de_la_empresa_de_la_sesion_y_la_exportacion_de_otra_empresa_no_se_ve()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var propia = await EncolarAsync(c, c.Margen);
        Assert.True(await ProcesarAsync(c));

        // Una exportación de otra empresa no se ve ni se descarga, aunque sea del mismo usuario.
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await c.E.EjecutarAsync($"UPDATE rep_exportacion SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}')");
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
        Assert.Equal(HttpStatusCode.NotFound, (await EstadoAsync(c, c.Margen, propia)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await DescargarAsync(c, c.Margen, propia)).R.Estado);
        Assert.Equal(0, (await c.E.ObtenerAsync("/api/v1/rep/exportaciones", c.Margen)).Cuerpo.GetProperty("total").GetInt32());

        // Con todos los documentos en otra empresa, ni la hoja ni el PDF traen una sola fila de ellos.
        var destino = $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}')";
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await c.E.EjecutarAsync($"UPDATE ven_devolucion SET {destino}");
        await c.E.EjecutarAsync($"UPDATE ven_cancelacion SET {destino}");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET {destino}");
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
        var (r, xlsx) = await PedirAsync(c, "margenes", c.Margen, $"{Corto}&formato=xlsx");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var texto = ArchivosDeReporte.TodoElTexto(xlsx);
        Assert.DoesNotContain("Artículo", texto, StringComparison.Ordinal);
        Assert.Equal(0m, ArchivosDeReporte.Hojas(xlsx)[0].Fila(ArchivosDeReporte.PrimeraFilaDeDatos + 1).Skip(2).Select(x => x.Numero).FirstOrDefault());   // la fila de totales, en cero
        var (_, pdf) = await PedirAsync(c, "margenes", c.Margen, $"{Corto}&formato=pdf");
        Assert.DoesNotContain("Artículo", ArchivosDeReporte.TextoDelPdf(pdf), StringComparison.Ordinal);
    }
}

/// <summary>El servicio de fondo de verdad, activo cada segundo: toma la exportación pendiente, la termina y la deja descargable sin que la prueba la procese a mano.</summary>
public sealed class ReportesExportacionConServicioPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "1")
{
    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_con_el_servicio_de_fondo_activo_la_exportacion_pendiente_termina_sola_y_se_descarga()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var r = await c.E.ObtenerAsync("/api/v1/rep/margenes?desde=2026-06-01&hasta=2026-12-01&formato=xlsx", c.Margen);
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var id = r.Cuerpo.GetProperty("exportacionId").GetString();

        string? estado = null;
        for (var i = 0; i < 90 && estado != "lista"; i++)
        {
            await Task.Delay(1000);
            estado = (await c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", c.Margen)).Cuerpo.GetProperty("estado").GetString();
        }

        Assert.Equal("lista", estado);
        var descarga = await c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", c.Margen);
        Assert.Equal(HttpStatusCode.OK, descarga.Estado);
        Assert.Equal(1, await c.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'rep.exportacion.terminada'"));
    }
}
