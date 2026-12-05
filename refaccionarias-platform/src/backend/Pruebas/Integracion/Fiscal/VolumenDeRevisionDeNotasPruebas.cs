using System.Diagnostics;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Rendimiento;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-286 (T-C de IT-276; SPEC-FIS-001 §6.1 punto 13, BR-FIS-003): medida de la tarea <c>fis.notaDeCredito.revision</c> con volumen. Una venta facturada, devuelta y con su egreso
/// timbrado se crea por el producto contra el simulador y se copia en la base: 20 000 y después 100 000 documentos amparados, con una devolución cada 33, una de cada 30 devoluciones
/// sin egreso vivo y una de cada 150 con el egreso rechazado (reintentable). No hay indicador de tiempo para esta tarea: se miden y escriben las cifras; solo se comprueba que el resultado
/// sea exacto. La carga tarda: solo corre con <c>PLATAFORMA_VOLUMEN_REN=1</c>. Datos ficticios.
/// </summary>
public sealed class VolumenDeRevisionDeNotasPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Maximo = 100_000;
    private const int UnaDevolucionCada = 33;
    private const int UnaSinEgresoCada = 30;
    private const int UnaRechazadaCada = 150;
    private const int Corridas = 3;

    [PruebaDeVolumen(Timeout = 540_000)]
    public async Task BR_FIS_003_la_revision_diaria_con_volumen_halla_exactamente_las_diferencias_y_se_mide()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var plantilla = await PlantillaAsync(m);
        await PrepararNumerosAsync(e);

        var cargados = 0;
        foreach (var hasta in new[] { 20_000, Maximo })
        {
            var carga = Stopwatch.StartNew();
            await CargarAsync(e, plantilla, cargados, hasta);
            cargados = hasta;
            await e.EjecutarAsync("ANALYZE TABLE ven_documento, ven_devolucion, ven_devolucion_linea, ven_devolucion_linea_impuesto, fis_comprobante, fis_comprobante_documento");
            salida.WriteLine($"Carga hasta {hasta}: {carga.Elapsed.TotalSeconds:0.0} s");
            await MedirAsync(e, hasta);
        }
    }

    private async Task MedirAsync(EscenarioDeSesion e, int documentos)
    {
        var devoluciones = documentos / UnaDevolucionCada;
        var sinEgreso = devoluciones / UnaSinEgresoCada;
        var reintentables = devoluciones / UnaRechazadaCada;
        Assert.Equal(documentos + 1, await e.ContarAsync("fis_comprobante_documento", "ampara_activo IS NOT NULL"));
        Assert.Equal(devoluciones + 1, await e.ContarAsync("ven_devolucion"));

        var texto = string.Empty;
        for (var corrida = 1; corrida <= Corridas; corrida++)
        {
            var antes = GC.GetTotalAllocatedBytes();
            var reloj = Stopwatch.StartNew();
            texto = await e.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().RevisarDiferenciasAsync(CancellationToken.None));
            var ms = reloj.Elapsed.TotalMilliseconds;
            var asignados = (GC.GetTotalAllocatedBytes() - antes) / (1024d * 1024d);
            salida.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"Revisión con {documentos + 1} amparados y {devoluciones + 1} devoluciones, corrida {corrida}: {ms:0} ms, {asignados:0} MB asignados, texto de {texto.Length} caracteres"));
        }

        var partes = texto.Split("; ");
        Assert.Equal(sinEgreso + 1, partes.Length);
        Assert.Equal($"devoluciones con diferencia: {sinEgreso}, reintentables: {reintentables}", partes[^1]);
        Assert.All(partes[..^1], p => Assert.EndsWith(" egresos 0.00", p, StringComparison.Ordinal));

        // Como la corre el producto: el texto queda en la bitácora de tareas; se escribe cuánto de él se conserva.
        Assert.True(await e.EnOperacionAsync(s => s.GetRequiredService<ITareasProgramadas>().EjecutarAsync(
            "fis.notaDeCredito.revision",
            async ct => await s.GetRequiredService<EmisionDeNotasDeCredito>().RevisarDiferenciasAsync(ct),
            CancellationToken.None)));
        var detalle = await e.ConsultarEscalarAsync<string>(
            "SELECT detalle FROM core_tarea_ejecucion WHERE tarea = 'fis.notaDeCredito.revision' AND resultado = 'correcto' ORDER BY inicio_en DESC, id DESC LIMIT 1");
        var completas = detalle.Split("; ").Count(p => p.EndsWith(" egresos 0.00", StringComparison.Ordinal));
        var conResumen = detalle.Contains("devoluciones con diferencia:", StringComparison.Ordinal);
        salida.WriteLine($"Bitácora de tareas: {detalle.Length} de {texto.Length} caracteres, {completas} de {sinEgreso} documentos con diferencia completos, resumen final {(conResumen ? "presente" : "perdido")}");
    }

    private sealed record Plantilla(string Documento, string Devolucion, string DevolucionLinea, string Factura, string Egreso);

    /// <summary>Venta de tres piezas cobrada, facturada y timbrada, con una devolución y su egreso timbrado.</summary>
    private static async Task<Plantilla> PlantillaAsync(MundoDeTimbrado m)
    {
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        var correcciones = new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), motivo);

        var documento = EscenarioVentas.NuevoId();
        var venta = await e.CalcularYVenderAsync(m.T.Admin, documento, [new(m.Producto, 3m)], m.Cliente);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        await correcciones.CobrarAsync(documento, await e.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')"));
        var factura = Guid.CreateVersion7();
        var facturada = await m.FacturarAsync(documento, factura);
        Assert.True(facturada.Estado == HttpStatusCode.Created, facturada.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        var linea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");
        var devolucion = EscenarioVentas.NuevoId();
        var devuelta = await correcciones.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: devolucion);
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var vuelta = await e.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(false, CancellationToken.None));
        Assert.Equal(1, vuelta.Emitidas);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(2, await e.ContarAsync("fis_comprobante", "estado = 'timbrado'"));

        var devolucionLinea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_devolucion_linea WHERE devolucion_id = UUID_TO_BIN('{devolucion}')");
        var egreso = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'");
        return new Plantilla(documento, devolucion, devolucionLinea, factura.ToString(), egreso);
    }

    /// <summary>Un renglón por documento a copiar, con los identificadores de sus copias; <c>r</c> numera las devoluciones (nulo si el documento no tiene).</summary>
    private static async Task PrepararNumerosAsync(EscenarioDeSesion e)
    {
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, r INT NULL, doc BINARY(16) NOT NULL, fac BINARY(16) NOT NULL, dev BINARY(16) NOT NULL, lin BINARY(16) NOT NULL, egr BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i, r, doc, fac, dev, lin, egr) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + $"SELECT a.i + (b.i - 1) * 1000, IF(MOD(a.i + (b.i - 1) * 1000, {UnaDevolucionCada}) = 0, (a.i + (b.i - 1) * 1000) DIV {UnaDevolucionCada}, NULL), "
            + "UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1) "
            + $"FROM n a CROSS JOIN n b WHERE b.i <= {Maximo / 1000}");
    }

    /// <summary>Copia las filas de la plantilla para los documentos (<paramref name="desde"/>, <paramref name="hasta"/>], con las restricciones de la base activas.</summary>
    private static async Task CargarAsync(EscenarioDeSesion e, Plantilla p, int desde, int hasta)
    {
        const string ConDevolucion = "n.r IS NOT NULL";
        var rechazada = $"MOD(n.r, {UnaRechazadaCada}) = 0";
        var conEgreso = $"{ConDevolucion} AND (MOD(n.r, {UnaSinEgresoCada}) <> 0 OR {rechazada})";
        for (var a = desde; a < hasta; a += 10_000)
        {
            var rango = $"n.i > {a} AND n.i <= {Math.Min(a + 10_000, hasta)}";
            await CopiarAsync(e, "ven_documento", $"p.id = UUID_TO_BIN('{p.Documento}')", rango, new()
            {
                ["id"] = "n.doc",
                ["folio_numero"] = "1000000 + n.i",
                ["folio"] = "CONCAT('VOL-', LPAD(n.i, 7, '0'))",
            });
            await CopiarAsync(e, "fis_comprobante", $"p.id = UUID_TO_BIN('{p.Factura}')", rango, new()
            {
                ["id"] = "n.fac",
                ["folio"] = "CONCAT('VF', n.i)",
                ["uuid"] = "UUID()",
            });
            await CopiarAsync(e, "fis_comprobante_documento", $"p.comprobante_id = UUID_TO_BIN('{p.Factura}')", rango, new()
            {
                ["id"] = "UUID_TO_BIN(UUID(), 1)",
                ["comprobante_id"] = "n.fac",
                ["documento_venta_id"] = "n.doc",
                ["documento_folio"] = "CONCAT('VOL-', LPAD(n.i, 7, '0'))",
            });
            await CopiarAsync(e, "ven_devolucion", $"p.id = UUID_TO_BIN('{p.Devolucion}')", $"{rango} AND {ConDevolucion}", new()
            {
                ["id"] = "n.dev",
                ["documento_id"] = "n.doc",
                ["folio_numero"] = "1000000 + n.i",
                ["folio"] = "CONCAT('VD-', n.i)",
            });
            await CopiarAsync(e, "ven_devolucion_linea", $"p.id = UUID_TO_BIN('{p.DevolucionLinea}')", $"{rango} AND {ConDevolucion}", new()
            {
                ["id"] = "n.lin",
                ["devolucion_id"] = "n.dev",
                ["documento_id"] = "n.doc",
            });
            await CopiarAsync(e, "ven_devolucion_linea_impuesto", $"p.devolucion_linea_id = UUID_TO_BIN('{p.DevolucionLinea}')", $"{rango} AND {ConDevolucion}", new()
            {
                ["id"] = "UUID_TO_BIN(UUID(), 1)",
                ["devolucion_linea_id"] = "n.lin",
            });
            await CopiarAsync(e, "fis_comprobante", $"p.id = UUID_TO_BIN('{p.Egreso}')", $"{rango} AND {conEgreso}", new()
            {
                ["id"] = "n.egr",
                ["folio"] = "CONCAT('VE', n.i)",
                ["estado"] = $"IF({rechazada}, 'rechazado', p.estado)",
                ["uuid"] = $"IF({rechazada}, NULL, UUID())",
                ["timbrado_en"] = $"IF({rechazada}, NULL, p.timbrado_en)",
            });
            await CopiarAsync(e, "fis_comprobante_documento", $"p.comprobante_id = UUID_TO_BIN('{p.Egreso}')", $"{rango} AND {conEgreso}", new()
            {
                ["id"] = "UUID_TO_BIN(UUID(), 1)",
                ["comprobante_id"] = "n.egr",
                ["documento_venta_id"] = "n.doc",
                ["documento_folio"] = "CONCAT('VOL-', LPAD(n.i, 7, '0'))",
                ["devolucion_id"] = "n.dev",
                ["activo"] = $"IF({rechazada}, 0, 1)",
            });
        }
    }

    private static async Task CopiarAsync(EscenarioDeSesion e, string tabla, string plantilla, string rango, Dictionary<string, string> cambios)
    {
        var columnas = (await e.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(column_name ORDER BY ordinal_position) FROM information_schema.columns "
            + $"WHERE table_schema = DATABASE() AND table_name = '{tabla}' AND extra NOT LIKE '%STORED GENERATED%' AND extra NOT LIKE '%VIRTUAL GENERATED%'")).Split(',');
        await e.EjecutarAsync(
            $"INSERT INTO {tabla} ({string.Join(", ", columnas)}) SELECT {string.Join(", ", columnas.Select(c => cambios.GetValueOrDefault(c, "p." + c)))} "
            + $"FROM {tabla} p CROSS JOIN numeros_prueba n WHERE {plantilla} AND {rango}");
    }
}
