using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 4, volumen de la exportación (NFR-REN-06, criterio 7): una hoja de 200,000 filas de una sucursal (el máximo de <c>rep.filas_maximas_hoja</c>) se genera por partes en segundo plano sin llenar la
/// memoria y sin frenar una venta de mostrador simultánea; y con <c>alcance=empresa</c>, que junta las filas en memoria para ordenarlas entre sucursales, el tope propio corta con un error claro y pronto.
/// Solo corre con <c>PLATAFORMA_VOLUMEN_REP=1</c> (fuera de la CI). Datos ficticios: 200,000 autorizaciones de CORE en un mes, que el reporte <c>excepciones</c> lista una por fila.
/// </summary>
public sealed class VolumenDeExportacionPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeExportacion(mysql, "3600")
{
    /// <summary>Una prueba que pasa no muestra su salida: lo medido también va a <c>PLATAFORMA_VOLUMEN_REP_SALIDA</c>, si se fija.</summary>
    private void Medida(string linea)
    {
        salida.WriteLine(linea);
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REP_SALIDA") is { Length: > 0 } ruta)
        {
            File.AppendAllText(ruta, linea + "\n");
        }
    }

    private const int Filas = 200_000;

    [Fact(Timeout = 3_000_000)]
    public async Task AC_IT056_7_una_hoja_de_200000_filas_se_genera_por_partes_sin_frenar_la_venta_y_con_alcance_de_empresa_el_tope_corta_con_un_error_claro()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REP") != "1")
        {
            return;
        }

        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var e = c.E;
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente-volumen", ["core.bitacora.consultar", "ven.margen.autorizar"]);
        var entrada = await e.EntradaAsync(c.M.T.Admin, c.P2, c.M.T.Almacen, 100_000m, 10m);   // existencia de sobra para las ventas simultáneas
        Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);
        var usuario = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'gerente-volumen'");
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";

        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync($"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= {Filas}");
        var momento = "DATE_ADD('2024-06-01 07:00:00', INTERVAL n.i * 12 SECOND)";
        for (var desde = 1; desde <= Filas; desde += 20_000)
        {
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, valor_solicitado, unidad, solicitante_id, autorizador_id, estado, solicitada_en, "
                + $"resuelta_en, vence_en, usada_en, creado_en) SELECT UNHEX(MD5(CONCAT('a', n.i))), {empresa}, {sucursal}, 'ven.margen.autorizar', 'ven.documento', UNHEX(MD5(CONCAT('d', n.i))), 12.5, 'porcentaje', UUID_TO_BIN('{usuario}'), "
                + $"UUID_TO_BIN('{usuario}'), 'usada', {momento}, {momento}, DATE_ADD({momento}, INTERVAL 1 HOUR), {momento}, {momento} FROM numeros_prueba n WHERE n.i BETWEEN {desde} AND {Math.Min(desde + 19_999, Filas)}");
        }

        await e.EjecutarAsync("ANALYZE TABLE core_autorizacion");
        var mes = "desde=2024-06-01&hasta=2024-06-30";

        // Primero, solo la hoja de 200,000 filas: se pide (202), se genera por partes con el mismo caso de uso del servicio y se mide tiempo y memoria retenida (el escenario captura los registros de las
        // peticiones, así que la memoria no se mide mientras hay ventas).
        var pedida = await e.ObtenerAsync($"/api/v1/rep/excepciones?{mes}&formato=xlsx", gerente);
        Assert.True(pedida.Estado == HttpStatusCode.Accepted, pedida.Texto);
        var id = pedida.Cuerpo.GetProperty("exportacionId").GetString();
        using var proceso = Process.GetCurrentProcess();
        GC.Collect();
        var base0 = GC.GetTotalMemory(true);
        proceso.Refresh();
        var trabajoBase = proceso.WorkingSet64;
        long picoAdministrado = 0, picoDeTrabajo = 0;
        using var finMuestreo = new CancellationTokenSource();
        var muestreo = Task.Run(async () =>
        {
            while (!finMuestreo.IsCancellationRequested)
            {
                picoAdministrado = Math.Max(picoAdministrado, GC.GetTotalMemory(true));   // lo que sigue retenido, sin la basura por recoger
                proceso.Refresh();
                picoDeTrabajo = Math.Max(picoDeTrabajo, proceso.WorkingSet64);
                await Task.Delay(1500);
            }
        });
        var cronometro = Stopwatch.StartNew();
        Assert.True(await e.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)));
        var generacion = cronometro.Elapsed;
        await finMuestreo.CancelAsync();
        await muestreo;

        var estado = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", gerente);
        Assert.True(estado.Cuerpo.GetProperty("estado").GetString() == "lista", estado.Texto);
        Assert.Equal(Filas, estado.Cuerpo.GetProperty("filas").GetInt32());
        var descarga = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", gerente);
        Assert.Equal(HttpStatusCode.OK, descarga.Estado);
        var bytes = await descarga.Original.Content.ReadAsByteArrayAsync();
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var hoja = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(), Encoding.UTF8);
        var filasEnLaHoja = CuantasFilas(await hoja.ReadToEndAsync());
        Medida(
            $"Hoja de {Filas} filas ({bytes.Length / 1_048_576.0:0.0} MB): generación {generacion.TotalSeconds:0.0} s; filas en la hoja {filasEnLaHoja}; memoria administrada +{(picoAdministrado - base0) / 1_048_576} MB; "
            + $"conjunto de trabajo del proceso +{(picoDeTrabajo - trabajoBase) / 1_048_576} MB");
        Assert.True(filasEnLaHoja >= Filas + 8, $"La hoja trae {filasEnLaHoja} filas.");   // las filas del reporte, más el encabezado, la fila en blanco y las columnas
        Assert.True(generacion < TimeSpan.FromMinutes(5), $"La hoja tardó {generacion.TotalSeconds:0} s.");
        Assert.True(picoAdministrado - base0 < 300L * 1_048_576, $"La generación llenó la memoria: +{(picoAdministrado - base0) / 1_048_576} MB.");

        // Después, otra hoja igual (otro filtro) mientras el mostrador sigue vendiendo: ninguna venta se frena.
        var segunda = await e.ObtenerAsync($"/api/v1/rep/excepciones?{mes}&accion=ven.margen.autorizar&formato=xlsx", gerente);
        Assert.True(segunda.Estado == HttpStatusCode.Accepted, segunda.Texto);
        var ventas = new List<double>();
        using var fin = new CancellationTokenSource();
        var venta = Task.Run(async () =>
        {
            while (!fin.IsCancellationRequested)
            {
                var reloj = Stopwatch.StartNew();
                _ = await c.M.VenderAsync([new LineaDePrueba(c.P2, 1)]);
                ventas.Add(reloj.Elapsed.TotalMilliseconds);
                await Task.Delay(100);
            }
        });
        Assert.True(await e.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)));
        await fin.CancelAsync();
        await venta;
        Medida($"Ventas simultáneas con la segunda hoja: {ventas.Count}; máxima {ventas.Max():0} ms, promedio {ventas.Average():0} ms");
        Assert.NotEmpty(ventas);
        Assert.True(ventas.Max() < 5_000, $"Una venta simultánea tardó {ventas.Max():0} ms.");

        // Con alcance de empresa el orden global junta las filas en memoria: pasan 100,000 (el tope) y el error es claro, y llega pronto, sin cargarlas todas.
        foreach (var consulta in new[] { $"/api/v1/rep/excepciones?{mes}&alcance=empresa", $"/api/v1/rep/excepciones?{mes}&alcance=empresa&formato=xlsx" })
        {
            GC.Collect();
            var antes = GC.GetTotalMemory(true);
            var reloj = Stopwatch.StartNew();
            var corte = await e.ObtenerAsync(consulta, gerente);
            reloj.Stop();
            Medida($"Tope con alcance=empresa ({(consulta.Contains("formato", StringComparison.Ordinal) ? "archivo" : "pantalla")}): {reloj.Elapsed.TotalSeconds:0.00} s; memoria administrada +{(GC.GetTotalMemory(false) - antes) / 1_048_576} MB; {corte.Estado} {corte.Codigo}");
            Assert.Equal(HttpStatusCode.UnprocessableEntity, corte.Estado);
            Assert.Equal("rep.alcance.demasiadas_filas", corte.Codigo);
            Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(30), $"El tope tardó {reloj.Elapsed.TotalSeconds:0.0} s en cortar.");
        }
    }

    private static int CuantasFilas(string xml)
    {
        var n = 0;
        for (var i = xml.IndexOf("<x:row ", StringComparison.Ordinal); i >= 0; i = xml.IndexOf("<x:row ", i + 7, StringComparison.Ordinal))
        {
            n++;
        }

        return n;
    }
}
