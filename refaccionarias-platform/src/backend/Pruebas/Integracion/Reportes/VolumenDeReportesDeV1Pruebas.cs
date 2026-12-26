using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Aplicacion;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-965, SPEC-REP-002 §10 (volumen) y NFR-REN-06: los reportes de V1 con volumen realista de datos ficticios. En la sucursal de la sesión: 50,000 documentos por pagar abiertos en 300 proveedores y 150,000 saldos a favor vigentes;
/// 14,000 recepciones, 1,000 correcciones y 5,000 devoluciones de compra de marzo de 2026; 5,000 traspasos cerrados con faltante y daño y 3,000 traspasos entrantes en camino. De ruido, en otra sucursal de la empresa y en otra empresa:
/// documentos y saldos (hasta sumar 200,000 saldos y 90,000 documentos por pagar), recepciones, traspasos y entrantes, y movimientos fuera del periodo. Cada reporte responde en 10 s o menos, sus cifras salen de una cuenta escrita
/// aparte en C# (no del SQL que las siembra, L4), el plan de cada consulta usa índices sin leer una tabla de más de 50,000 filas ni ordenar en disco tantas, y la exportación de los traspasos corre en segundo plano.
/// Corre siempre (no depende de <c>PLATAFORMA_VOLUMEN_REP</c>); <c>PLATAFORMA_VOLUMEN_V1_ESCALA</c> (1 por omisión) divide las cantidades para una prueba rápida.
/// </summary>
public sealed class VolumenDeReportesDeV1Pruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeExportacion(mysql, "3600")
{
    private const int Proveedores = 300;
    private const string Periodo = "desde=2026-03-01&hasta=2026-03-31";
    private const string PeriodoLargo = "desde=2025-12-01&hasta=2026-03-31";   // pasa de rep.periodo_maximo_dias: la exportación va a segundo plano
    private const string Sin = "SET unique_checks = 0; SET foreign_key_checks = 0; ";
    private static readonly DateOnly Hoy = new(2026, 3, 20);

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Id(string prefijo, string numero) => $"UNHEX(MD5(CONCAT('{prefijo}', {numero})))";

    private static string Proveedor => $"UNHEX(MD5(CONCAT('v', 1 + n.i MOD {Proveedores})))";

    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static async Task EnLotesAsync(EscenarioDeSesion e, int total, Func<string, string> insertar)
    {
        for (var desde = 1; desde <= total; desde += 25_000)
        {
            await e.EjecutarAsync(Sin + insertar($"n.i BETWEEN {desde} AND {Math.Min(desde + 24_999, total)}"));
        }
    }

    // ---- datos de FIN ----

    private static string SaldoDelDocumento => "10 + (n.i MOD 97) * 1.37";

    private static string SaldoAFavor => "1 + (n.i MOD 13) * 0.5";

    private static Task DocumentosAsync(EscenarioDeSesion e, string prefijo, Guid empresa, Guid sucursal, int total, string estado, string saldo) =>
        EnLotesAsync(e, total, r =>
            "INSERT INTO fin_documento_pagar (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, importe, saldo, estado, moneda, creado_en) "
            + $"SELECT {Id(prefijo, "n.i")}, {B(empresa)}, {B(sucursal)}, {Proveedor}, 'com.compra', {Id(prefijo + "o", "n.i")}, CONCAT('{prefijo}-', n.i), '2025-12-01', DATE_ADD('2026-01-01', INTERVAL (n.i MOD 120) DAY), "
            + $"{saldo} + 5, {saldo}, '{estado}', 'MXN', '2025-12-01 00:00:00.000' FROM numeros_prueba n WHERE {r}");

    private static Task SaldosAFavorAsync(EscenarioDeSesion e, string prefijo, Guid empresa, Guid sucursal, int total, string estado) =>
        EnLotesAsync(e, total, r =>
            "INSERT INTO fin_saldo_favor_proveedor (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, importe, saldo, estado, creado_en) "
            + $"SELECT {Id(prefijo, "n.i")}, {B(empresa)}, {B(sucursal)}, {Proveedor}, 'com.nota_credito_proveedor', {Id(prefijo + "o", "n.i")}, {SaldoAFavor} + 1, {SaldoAFavor}, '{estado}', '2025-12-01 00:00:00.000' FROM numeros_prueba n WHERE {r}");

    // ---- datos de COM ----

    private static Task RecepcionesAsync(EscenarioDeSesion e, string prefijo, Guid empresa, Guid sucursal, int total, string cantidad, string costo, string cuando, MundoDeV1 m) =>
        EnLotesAsync(e, total, r =>
            "INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, importe_total, huella, creado_en) "
            + $"SELECT {Id(prefijo + "c", "n.i")}, {B(empresa)}, {B(sucursal)}, 'V', n.i, CONCAT('{prefijo}C', LPAD(n.i, 6, '0')), {Proveedor}, CONCAT('{prefijo}D', n.i), 0, REPEAT('a', 64), {cuando} FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) "
            + $"SELECT {Id(prefijo + "cl", "n.i")}, {B(empresa)}, {B(sucursal)}, {Id(prefijo + "c", "n.i")}, 1, {B(m.Producto)}, {cantidad}, {costo}, 0, {cuando} FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, almacen_id, huella, creado_en, creado_por) "
            + $"SELECT {Id(prefijo + "r", "n.i")}, {B(empresa)}, {B(sucursal)}, 'V', n.i, CONCAT('{prefijo}R', LPAD(n.i, 6, '0')), {Id(prefijo + "c", "n.i")}, 'recepcion', {B(m.Almacen)}, REPEAT('b', 64), {cuando}, {B(m.Usuario)} FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, costo_unitario, creado_en) "
            + $"SELECT {Id(prefijo + "rl", "n.i")}, {B(empresa)}, {B(sucursal)}, {Id(prefijo + "r", "n.i")}, {Id(prefijo + "cl", "n.i")}, {cantidad}, {costo}, {cuando} FROM numeros_prueba n WHERE {r}");

    private static string Marzo => "DATE_ADD('2026-03-01 08:00:00', INTERVAL (n.i MOD 28) DAY)";

    private static string CostoDe(string recepcion) => $"5 + (({recepcion}) MOD 11) * 0.37";

    // ---- datos de INV ----

    private static Task TraspasosAsync(EscenarioDeSesion e, string prefijo, Guid origen, Guid destino, int total, string estado, string enviado, string cerrado, string enviada, string danada, string recibida, string costo, MundoDeV1 m) =>
        EnLotesAsync(e, total, r =>
            "INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, estado, solicitado_por, solicitado_en, enviado_en, cerrado_en, creado_en) "
            + $"SELECT {Id(prefijo, "n.i")}, {B(EscenarioDeSesion.EmpresaId)}, {B(origen)}, CONCAT('{prefijo}-', LPAD(n.i, 6, '0')), {B(m.Almacen)}, NULL, {B(destino)}, '{estado}', {B(m.Usuario)}, {enviado}, {enviado}, {cerrado}, {enviado} FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO inv_traspaso_linea (id, empresa_id, sucursal_id, traspaso_id, concepto_id, cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, costo_envio, creado_en) "
            + $"SELECT {Id(prefijo + "l", "n.i")}, {B(EscenarioDeSesion.EmpresaId)}, {B(origen)}, {Id(prefijo, "n.i")}, {B(m.Producto)}, {enviada}, {enviada}, {recibida}, {danada}, {costo}, {enviado} FROM numeros_prueba n WHERE {r}");

    private static Task EntrantesAsync(EscenarioDeSesion e, string prefijo, Guid destino, Guid origen, int total, string estado, string enviada, string recibida, string danada, MundoDeV1 m) =>
        EnLotesAsync(e, total, r =>
            "INSERT INTO inv_traspaso_entrante (id, empresa_id, sucursal_id, sucursal_origen_id, folio_origen, estado, enviado_en, recibido_en, creado_en) "
            + $"SELECT {Id(prefijo, "n.i")}, {B(EscenarioDeSesion.EmpresaId)}, {B(destino)}, {B(origen)}, CONCAT('{prefijo}-', n.i), '{estado}', '2026-03-09 12:00:00.000', '2026-03-09 12:00:00.000', '2026-03-09 12:00:00.000' FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO inv_traspaso_entrante_linea (id, empresa_id, sucursal_id, traspaso_entrante_id, concepto_id, cantidad_enviada, costo_envio, cantidad_recibida, cantidad_danada, creado_en) "
            + $"SELECT {Id(prefijo + "l", "n.i")}, {B(EscenarioDeSesion.EmpresaId)}, {B(destino)}, {Id(prefijo, "n.i")}, {B(m.Producto)}, {enviada}, 12.34, {recibida}, {danada}, '2026-03-09 12:00:00.000' FROM numeros_prueba n WHERE {r}");

    private sealed record MundoDeV1(Guid Producto, Guid Almacen, Guid Usuario);

    // ---- la cuenta aparte (L4): lo esperado sale de estas fórmulas en C#, no del SQL que sembró ----

    private sealed class CuentaDeProveedor
    {
        public int Documentos;
        public decimal Saldo;
        public decimal PorVencer;
        public decimal Vencido;
        public int DiasMaximo;
        public decimal Favor;
        public decimal[] Rangos = new decimal[3];
        public decimal Recibida;
        public decimal Devuelta;
        public decimal ImporteRecibido;
        public decimal ImporteDevuelto;
    }

    private static CuentaDeProveedor[] Cuentas() => [.. Enumerable.Range(0, Proveedores + 1).Select(_ => new CuentaDeProveedor())];

    private static int ProveedorDe(int i) => 1 + (i % Proveedores);

    private static decimal SaldoDe(int i) => 10m + (i % 97) * 1.37m;

    private static DateOnly VenceDe(int i) => new DateOnly(2026, 1, 1).AddDays(i % 120);

    private static decimal CostoDeRecepcion(int i) => 5m + (i % 11) * 0.37m;

    private static int CantidadDeRecepcion(int i) => 1 + (i % 9);

    private void Medida(string linea) => salida.WriteLine(linea);

    private static async Task<string> TokenDeDosSucursalesAsync(EscenarioDeSesion e, params string[] permisos)
    {
        var (usuario, rol) = await e.CrearUsuarioConRolAsync("v1-dos", permisos, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId,
            SolicitanteDePrueba.Con(permisos), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        return await e.TokenDeAsync("v1-dos");
    }

    /// <summary>Clona una fila real (la del proveedor del marco) para tener los proveedores de volumen con sus nombres.</summary>
    private static async Task ClonarProveedoresAsync(EscenarioDeSesion e, string plantilla)
    {
        var columnas = (await e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(column_name ORDER BY ordinal_position) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'ter_tercero' AND extra NOT LIKE '%GENERATED%'")).Split(',').ToList();
        var sobre = new Dictionary<string, string>
        {
            ["id"] = Id("v", "n.i"),
            ["nombre"] = "CONCAT('Proveedor de volumen ', n.i)",
            ["nombre_busqueda"] = "CONCAT('proveedor de volumen ', n.i)",
            ["identificador_fiscal_clave"] = "NULL",
        };
        var lista = string.Join(", ", columnas);
        var expresiones = string.Join(", ", columnas.Select(c => sobre.TryGetValue(c, out var x) ? x : "x." + c));
        await e.EjecutarAsync($"INSERT INTO ter_tercero ({lista}) SELECT {expresiones} FROM (SELECT * FROM ter_tercero WHERE id = UUID_TO_BIN('{plantilla}') LIMIT 1) x CROSS JOIN numeros_prueba n WHERE n.i BETWEEN 1 AND {Proveedores}");
    }

    /// <summary>Busca en un plan JSON de MySQL las lecturas de tabla completa de más de 50,000 filas y los ordenamientos en disco de tantas.</summary>
    private static List<string> ProblemasDelPlan(string etiqueta, string plan)
    {
        var problemas = new List<string>();
        using var doc = JsonDocument.Parse(plan);
        long Filas(JsonElement t) =>
            t.TryGetProperty("rows_examined_per_scan", out var a) && a.TryGetInt64(out var x) ? x
            : t.TryGetProperty("rows_produced_per_join", out var b) && b.TryGetInt64(out var y) ? y : 0;
        long Maximo(JsonElement n)
        {
            long max = 0;
            if (n.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in n.EnumerateObject())
                {
                    max = Math.Max(max, p.Name == "table" && p.Value.ValueKind == JsonValueKind.Object ? Math.Max(Filas(p.Value), Maximo(p.Value)) : Maximo(p.Value));
                }
            }
            else if (n.ValueKind == JsonValueKind.Array)
            {
                foreach (var h in n.EnumerateArray())
                {
                    max = Math.Max(max, Maximo(h));
                }
            }

            return max;
        }

        void Visitar(JsonElement n)
        {
            if (n.ValueKind == JsonValueKind.Object)
            {
                if (n.TryGetProperty("access_type", out var tipo) && tipo.GetString() == "ALL" && Filas(n) > 50_000)
                {
                    problemas.Add($"{etiqueta}: lectura completa de {(n.TryGetProperty("table_name", out var t) ? t.GetString() : "una tabla")} ({Filas(n)} filas)");
                }

                if (n.TryGetProperty("using_filesort", out var fs) && fs.ValueKind == JsonValueKind.True && Maximo(n) > 50_000)
                {
                    problemas.Add($"{etiqueta}: ordena en disco más de 50,000 filas ({Maximo(n)})");
                }

                foreach (var p in n.EnumerateObject())
                {
                    Visitar(p.Value);
                }
            }
            else if (n.ValueKind == JsonValueKind.Array)
            {
                foreach (var h in n.EnumerateArray())
                {
                    Visitar(h);
                }
            }
        }

        Visitar(doc.RootElement);
        return problemas;
    }

    private async Task<List<JsonElement>> TodasLasFilasAsync(EscenarioDeSesion e, string ruta, string token, List<string> fallas, List<string> lentas, string etiqueta)
    {
        var filas = new List<JsonElement>();
        for (var pagina = 1; ; pagina++)
        {
            var reloj = Stopwatch.StartNew();
            var r = await e.ObtenerAsync($"/api/v1/rep/{ruta}{(ruta.Contains('?', StringComparison.Ordinal) ? "&" : "?")}pagina={pagina}&tamano=200", token);
            reloj.Stop();
            Medida($"{etiqueta} página {pagina}: {reloj.Elapsed.TotalSeconds:0.00} s");
            if (r.Estado != HttpStatusCode.OK)
            {
                fallas.Add($"{etiqueta}.estado: {r.Estado} {r.Texto}");
                break;
            }

            if (reloj.Elapsed.TotalSeconds > 10)
            {
                lentas.Add($"{etiqueta} página {pagina}: {reloj.Elapsed.TotalSeconds:0.00} s");
            }

            var pagina200 = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
            filas.AddRange(pagina200);
            if (pagina200.Count < 200)
            {
                break;
            }
        }

        return filas;
    }

    private static void Igual<T>(List<string> fallas, string id, T esperado, T real)
    {
        if (!EqualityComparer<T>.Default.Equals(esperado, real))
        {
            fallas.Add($"{id}: esperado {esperado}, real {real}");
        }
    }

    [Fact(Timeout = 1_500_000)]
    public async Task IT_965_NFR_REN_06_con_volumen_los_reportes_de_compras_por_pagar_antiguedad_y_traspasos_tardan_10_segundos_o_menos_cuadran_con_la_cuenta_aparte_y_usan_indices()
    {
        var escala = int.Parse(Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_V1_ESCALA") ?? "1", CultureInfo.InvariantCulture);
        int Cuantos(int n) => Math.Max(n / escala, 1);
        var abiertos = Cuantos(50_000);
        var favorVigente = Cuantos(150_000);
        var recepciones = Cuantos(14_000);
        var correcciones = Cuantos(1_000);
        var devoluciones = Cuantos(5_000);
        var traspasos = Cuantos(5_000);
        var entrantes = Cuantos(3_000);

        var marco = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = marco.E;
        var e = marco.E;
        e.Reloj.Ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var usuario = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1"));
        var m = new MundoDeV1(Guid.Parse(marco.Producto), Guid.Parse(marco.Almacen), usuario);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "v1-lector", "rep.pagar.consultar", "rep.caja.consultar", "rep.compras.consultar", "rep.inventario.consultar", "cat.costo.consultar");
        var empresaToken = await TokenDeDosSucursalesAsync(e, "rep.pagar.consultar");
        var guardia = Stopwatch.StartNew();

        // Los rangos de antigüedad: el parámetro viene sin valor por omisión.
        await e.EjecutarAsync("DELETE FROM core_parametro_valor WHERE parametro_id = (SELECT id FROM core_parametro_definicion WHERE codigo = 'rep.antiguedad.rangos')");
        await e.EjecutarAsync($"INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) SELECT UUID_TO_BIN(UUID()), id, 'empresa', {B(EscenarioDeSesion.EmpresaId)}, '1-30,31-60,61+', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'rep.antiguedad.rangos'");

        var mayor = Math.Max(favorVigente, Math.Max(abiertos, recepciones));
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync($"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= {Math.Max(mayor, Proveedores)}");
        await ClonarProveedoresAsync(e, marco.Proveedor);

        var empresa = EscenarioDeSesion.EmpresaId;
        var s1 = EscenarioDeSesion.SucursalId;
        var s2 = EscenarioDeSesion.OtraSucursalId;
        var s3 = EscenarioDeSesion.SucursalDeOtraEmpresaId;
        var otraEmpresa = EscenarioDeSesion.OtraEmpresaId;

        // FIN: la sucursal de la sesión y, de ruido, documentos saldados, otra sucursal de la empresa y otra empresa (90,000 documentos; 200,000 saldos a favor en total).
        await DocumentosAsync(e, "da", empresa, s1, abiertos, "abierto", SaldoDelDocumento);
        await DocumentosAsync(e, "ds", empresa, s1, Cuantos(10_000), "saldado", "0");
        await DocumentosAsync(e, "db", empresa, s2, Cuantos(20_000), "abierto", "1000 + (n.i MOD 50)");
        await DocumentosAsync(e, "dc", otraEmpresa, s3, Cuantos(10_000), "abierto", "2000 + (n.i MOD 50)");
        await SaldosAFavorAsync(e, "fa", empresa, s1, favorVigente, "vigente");
        await SaldosAFavorAsync(e, "fc", empresa, s1, Cuantos(20_000), "cancelado");
        await SaldosAFavorAsync(e, "fb", empresa, s2, Cuantos(20_000), "vigente");
        await SaldosAFavorAsync(e, "fd", otraEmpresa, s3, Cuantos(10_000), "vigente");

        // COM: marzo de 2026 en la sucursal de la sesión; ruido de febrero, de otra sucursal y de otra empresa.
        await RecepcionesAsync(e, "a", empresa, s1, recepciones, "1 + (n.i MOD 9)", CostoDe("n.i"), Marzo, m);
        await RecepcionesAsync(e, "f", empresa, s1, Cuantos(3_000), "100", "7", "'2026-02-10 12:00:00.000'", m);
        await RecepcionesAsync(e, "g", empresa, s2, Cuantos(3_000), "50", "9.13", "'2026-03-10 12:00:00.000'", m);
        await RecepcionesAsync(e, "h", otraEmpresa, s3, Cuantos(1_000), "50", "9.13", "'2026-03-10 12:00:00.000'", m);
        await EnLotesAsync(e, correcciones, r =>
            "INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, corrige_a_id, almacen_id, huella, creado_en, creado_por) "
            + $"SELECT {Id("x", "n.i")}, {B(empresa)}, {B(s1)}, 'V', n.i, CONCAT('X', LPAD(n.i, 6, '0')), {Id("ac", "7 * n.i")}, 'correccion', {Id("ar", "7 * n.i")}, {B(m.Almacen)}, REPEAT('b', 64), {Marzo}, {B(usuario)} FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, costo_unitario, creado_en) "
            + $"SELECT {Id("xl", "n.i")}, {B(empresa)}, {B(s1)}, {Id("x", "n.i")}, {Id("acl", "7 * n.i")}, -1, {CostoDe("7 * n.i")}, {Marzo} FROM numeros_prueba n WHERE {r}");
        await EnLotesAsync(e, devoluciones, r =>
            "INSERT INTO com_devolucion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, recepcion_id, motivo_id, huella, creado_en, creado_por) "
            + $"SELECT {Id("d", "n.i")}, {B(empresa)}, {B(s1)}, 'V', n.i, CONCAT('DV', LPAD(n.i, 6, '0')), {Id("ar", "2 * n.i")}, {Id("m", "n.i")}, REPEAT('c', 64), {Marzo}, {B(usuario)} FROM numeros_prueba n WHERE {r}; "
            + "INSERT INTO com_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, recepcion_linea_id, origen, cantidad, almacen_id, movimiento_id, costo_unitario, costo_recepcion, creado_en) "
            + $"SELECT {Id("dl", "n.i")}, {B(empresa)}, {B(s1)}, {Id("d", "n.i")}, {Id("arl", "2 * n.i")}, 'vendible', 1, {B(m.Almacen)}, {Id("mv", "n.i")}, {CostoDe("2 * n.i")}, {CostoDe("2 * n.i")}, {Marzo} FROM numeros_prueba n WHERE {r}");

        // INV: traspasos cerrados con faltante y daño (5,000), y de ruido los enviados por la otra sucursal y los de junio de 2025; entrantes en camino.
        const string Dia = "DATE_ADD('2026-03-01 09:00:00', INTERVAL (n.i MOD 28) DAY)";
        await TraspasosAsync(e, "ta", s1, s2, traspasos, "cerrado", Dia, $"DATE_ADD({Dia}, INTERVAL 2 DAY)", "5 + (n.i MOD 7)", "n.i MOD 3", "(5 + (n.i MOD 7)) - 1 - (n.i MOD 3)", "3.5 + (n.i MOD 5) * 0.25", m);
        await TraspasosAsync(e, "tb", s2, s1, Cuantos(2_000), "enviado", Dia, "NULL", "9", "0", "0", "4", m);
        await TraspasosAsync(e, "tc", s1, s2, Cuantos(1_000), "cerrado", "'2025-06-10 09:00:00.000'", "'2025-06-12 09:00:00.000'", "9", "0", "1", "4", m);
        await EntrantesAsync(e, "ea", s1, s2, entrantes, "recibido_parcial", "4 + (n.i MOD 5)", "1", "1", m);
        await EntrantesAsync(e, "eb", s1, s2, Cuantos(1_000), "cerrado", "50", "40", "0", m);
        await EntrantesAsync(e, "ec", s2, s1, Cuantos(1_000), "recibido_parcial", "50", "1", "1", m);
        await e.EjecutarAsync("ANALYZE TABLE ter_tercero, fin_documento_pagar, fin_saldo_favor_proveedor, com_compra, com_compra_linea, com_recepcion, com_recepcion_linea, com_devolucion, com_devolucion_linea, inv_traspaso, inv_traspaso_linea, inv_traspaso_entrante, inv_traspaso_entrante_linea");
        Medida($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; documentos por pagar {await e.ContarAsync("fin_documento_pagar")}; saldos a favor {await e.ContarAsync("fin_saldo_favor_proveedor")}; recepciones {await e.ContarAsync("com_recepcion")}; devoluciones {await e.ContarAsync("com_devolucion")}; traspasos {await e.ContarAsync("inv_traspaso")}; entrantes {await e.ContarAsync("inv_traspaso_entrante")}");

        // La cuenta aparte, en C#.
        var porPagar = Cuentas();
        for (var i = 1; i <= abiertos; i++)
        {
            var c = porPagar[ProveedorDe(i)];
            var saldo = SaldoDe(i);
            var vence = VenceDe(i);
            c.Documentos++;
            c.Saldo += saldo;
            if (vence >= Hoy)
            {
                c.PorVencer += saldo;
            }
            else
            {
                c.Vencido += saldo;
                c.DiasMaximo = Math.Max(c.DiasMaximo, Hoy.DayNumber - vence.DayNumber);
            }
        }

        for (var j = 1; j <= favorVigente; j++)
        {
            porPagar[ProveedorDe(j)].Favor += 1m + (j % 13) * 0.5m;
        }

        CuentaDeProveedor[] Antiguedad(DateOnly corte)
        {
            var cuentas = Cuentas();
            for (var i = 1; i <= abiertos; i++)
            {
                var c = cuentas[ProveedorDe(i)];
                var saldo = SaldoDe(i);
                var vence = VenceDe(i);
                c.Saldo += saldo;
                if (vence >= corte)
                {
                    c.PorVencer += saldo;
                    continue;
                }

                var dias = corte.DayNumber - vence.DayNumber;
                c.Rangos[dias <= 30 ? 0 : dias <= 60 ? 1 : 2] += saldo;
            }

            return cuentas;
        }

        var compras = Cuentas();
        for (var i = 1; i <= recepciones; i++)
        {
            var c = compras[ProveedorDe(i)];
            c.Recibida += CantidadDeRecepcion(i);
            c.ImporteRecibido += CantidadDeRecepcion(i) * CostoDeRecepcion(i);
        }

        for (var j = 1; j <= correcciones; j++)
        {
            var c = compras[ProveedorDe(7 * j)];
            c.Recibida -= 1;
            c.ImporteRecibido -= CostoDeRecepcion(7 * j);
        }

        for (var d = 1; d <= devoluciones; d++)
        {
            var c = compras[ProveedorDe(2 * d)];
            c.Devuelta += 1;
            c.ImporteDevuelto += CostoDeRecepcion(2 * d);
        }

        decimal enviadoT = 0, recibidoT = 0, danadoT = 0, valorFaltante = 0, valorDanado = 0;
        for (var i = 1; i <= traspasos; i++)
        {
            var enviada = 5m + (i % 7);
            var danada = (decimal)(i % 3);
            var recibida = enviada - 1 - danada;
            var costo = 3.5m + (i % 5) * 0.25m;
            enviadoT += enviada;
            recibidoT += recibida;
            danadoT += danada;
            valorFaltante += (enviada - recibida - danada) * costo;
            valorDanado += danada * costo;
        }

        decimal enTransito = 0;
        for (var i = 1; i <= entrantes; i++)
        {
            enTransito += 4m + (i % 5) - 1 - 1;
        }

        var fallas = new List<string>();
        var lentas = new List<string>();

        // ---- por pagar ----
        var filasPorPagar = await TodasLasFilasAsync(e, "por-pagar", lector, fallas, lentas, "por-pagar");
        Igual(fallas, "por-pagar.proveedores", Proveedores, filasPorPagar.Count);
        foreach (var f in filasPorPagar)
        {
            var nombre = f.GetProperty("proveedor").GetString()!;
            var p = int.Parse(nombre[(nombre.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture);
            var c = porPagar[p];
            Igual(fallas, $"por-pagar[{p}].documentos", c.Documentos, f.GetProperty("documentos").GetInt32());
            Igual(fallas, $"por-pagar[{p}].saldo", c.Saldo, D(f, "saldo"));
            Igual(fallas, $"por-pagar[{p}].porVencer", c.PorVencer, D(f, "porVencer"));
            Igual(fallas, $"por-pagar[{p}].vencido", c.Vencido, D(f, "vencido"));
            Igual(fallas, $"por-pagar[{p}].diasMaximo", c.DiasMaximo, f.GetProperty("diasMaximo").GetInt32());
            Igual(fallas, $"por-pagar[{p}].saldoAFavor", c.Favor, D(f, "saldoAFavor"));
        }

        var rPagar = await e.ObtenerAsync("/api/v1/rep/por-pagar?tamano=200", lector);
        if (rPagar.Estado == HttpStatusCode.OK)
        {
            var t = rPagar.Cuerpo.GetProperty("totales");
            Igual(fallas, "por-pagar.totales.proveedores", Proveedores, t.GetProperty("proveedores").GetInt32());
            Igual(fallas, "por-pagar.totales.documentos", porPagar.Sum(c => (long)c.Documentos), t.GetProperty("documentos").GetInt64());
            Igual(fallas, "por-pagar.totales.saldo", porPagar.Sum(c => c.Saldo), D(t, "saldo"));
            Igual(fallas, "por-pagar.totales.porVencer", porPagar.Sum(c => c.PorVencer), D(t, "porVencer"));
            Igual(fallas, "por-pagar.totales.vencido", porPagar.Sum(c => c.Vencido), D(t, "vencido"));
            Igual(fallas, "por-pagar.totales.saldoAFavor", porPagar.Sum(c => c.Favor), D(t, "saldoAFavor"));
        }
        else
        {
            fallas.Add("por-pagar.totales.estado: " + rPagar.Texto);
        }

        // El tope de la página: 200 aunque se pida más.
        var enorme = await e.ObtenerAsync("/api/v1/rep/por-pagar?tamano=100000", lector);
        Igual(fallas, "por-pagar.pagina_con_tamano_enorme", 200, enorme.Estado == HttpStatusCode.OK ? enorme.Cuerpo.GetProperty("datos").GetArrayLength() : -1);
        Igual(fallas, "por-pagar.total_con_tamano_enorme", Proveedores, enorme.Estado == HttpStatusCode.OK ? enorme.Cuerpo.GetProperty("total").GetInt32() : -1);

        // Solo vencidos: todos los proveedores tienen vencido (los vencimientos cubren 120 días).
        var vencidos = await TodasLasFilasAsync(e, "por-pagar?soloVencidos=true", lector, fallas, lentas, "por-pagar-vencidos");
        Igual(fallas, "por-pagar-vencidos.proveedores", porPagar.Skip(1).Count(c => c.Vencido > 0), vencidos.Count);

        // De toda la empresa (alcance=empresa) suma las dos sucursales del usuario y nada de la otra empresa.
        var s2Saldo = 0m;
        for (var i = 1; i <= Cuantos(20_000); i++)
        {
            s2Saldo += 1000m + (i % 50);
        }

        var rEmpresa = await e.ObtenerAsync("/api/v1/rep/por-pagar?alcance=empresa&tamano=200", empresaToken);
        if (rEmpresa.Estado == HttpStatusCode.OK)
        {
            var t = rEmpresa.Cuerpo.GetProperty("totales");
            Igual(fallas, "por-pagar.empresa.saldo", porPagar.Sum(c => c.Saldo) + s2Saldo, D(t, "saldo"));
            Igual(fallas, "por-pagar.empresa.documentos", porPagar.Sum(c => (long)c.Documentos) + Cuantos(20_000), t.GetProperty("documentos").GetInt64());
        }
        else
        {
            fallas.Add("por-pagar.empresa.estado: " + rEmpresa.Texto);
        }

        // ---- antigüedad ----
        foreach (var (corte, parametro) in new[] { (Hoy, string.Empty), (new DateOnly(2026, 2, 15), "&corte=2026-02-15") })
        {
            var esperado = Antiguedad(corte);
            var filas = await TodasLasFilasAsync(e, "antiguedad?tipo=pagar" + parametro, lector, fallas, lentas, "antiguedad" + parametro);
            Igual(fallas, "antiguedad" + parametro + ".proveedores", Proveedores, filas.Count);
            foreach (var f in filas)
            {
                var nombre = f.GetProperty("tercero").GetString()!;
                var p = int.Parse(nombre[(nombre.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture);
                var c = esperado[p];
                var id = $"antiguedad{parametro}[{p}]";
                Igual(fallas, id + ".saldo", c.Saldo, D(f, "saldo"));
                Igual(fallas, id + ".porVencer", c.PorVencer, D(f, "porVencer"));
                Igual(fallas, id + ".rango1", c.Rangos[0], D(f, "rango1"));
                Igual(fallas, id + ".rango2", c.Rangos[1], D(f, "rango2"));
                Igual(fallas, id + ".rango3", c.Rangos[2], D(f, "rango3"));
                Igual(fallas, id + ".fueraDeRango", 0m, D(f, "fueraDeRango"));
            }

            var rA = await e.ObtenerAsync("/api/v1/rep/antiguedad?tipo=pagar&tamano=200" + parametro, lector);
            if (rA.Estado == HttpStatusCode.OK)
            {
                var t = rA.Cuerpo.GetProperty("totales");
                Igual(fallas, "antiguedad" + parametro + ".totales.saldo", esperado.Sum(c => c.Saldo), D(t, "saldo"));
                Igual(fallas, "antiguedad" + parametro + ".totales.porVencer", esperado.Sum(c => c.PorVencer), D(t, "porVencer"));
                Igual(fallas, "antiguedad" + parametro + ".totales.rango1", esperado.Sum(c => c.Rangos[0]), D(t, "rango1"));
                Igual(fallas, "antiguedad" + parametro + ".totales.rango3", esperado.Sum(c => c.Rangos[2]), D(t, "rango3"));
            }
        }

        // ---- compras por proveedor (marzo) ----
        var filasCompras = await TodasLasFilasAsync(e, "compras-proveedor?" + Periodo, lector, fallas, lentas, "compras-proveedor");
        Igual(fallas, "compras-proveedor.filas", Proveedores, filasCompras.Count);
        foreach (var f in filasCompras)
        {
            var nombre = f.GetProperty("proveedor").GetString()!;
            var p = int.Parse(nombre[(nombre.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture);
            var c = compras[p];
            var id = $"compras-proveedor[{p}]";
            Igual(fallas, id + ".cantidadRecibida", c.Recibida, D(f, "cantidadRecibida"));
            Igual(fallas, id + ".cantidadDevuelta", c.Devuelta, D(f, "cantidadDevuelta"));
            Igual(fallas, id + ".cantidadNeta", c.Recibida - c.Devuelta, D(f, "cantidadNeta"));
            Igual(fallas, id + ".importeRecibido", c.ImporteRecibido, D(f, "importeRecibido"));
            Igual(fallas, id + ".importeDevuelto", c.ImporteDevuelto, D(f, "importeDevuelto"));
            Igual(fallas, id + ".importe", c.ImporteRecibido - c.ImporteDevuelto, D(f, "importe"));
        }

        var rCompras = await e.ObtenerAsync($"/api/v1/rep/compras-proveedor?{Periodo}&tamano=200", lector);
        if (rCompras.Estado == HttpStatusCode.OK)
        {
            var t = rCompras.Cuerpo.GetProperty("totales");
            Igual(fallas, "compras-proveedor.totales.cantidadNeta", compras.Sum(c => c.Recibida - c.Devuelta), D(t, "cantidadNeta"));
            Igual(fallas, "compras-proveedor.totales.importe", compras.Sum(c => c.ImporteRecibido - c.ImporteDevuelto), D(t, "importe"));
        }

        // ---- traspasos ----
        var rTraspasos = await e.ObtenerAsync($"/api/v1/rep/traspasos?{Periodo}&tamano=200", lector);
        if (rTraspasos.Estado == HttpStatusCode.OK)
        {
            var t = rTraspasos.Cuerpo.GetProperty("totales");
            Igual(fallas, "traspasos.total", traspasos, rTraspasos.Cuerpo.GetProperty("total").GetInt32());
            Igual(fallas, "traspasos.totales.traspasos", traspasos, t.GetProperty("traspasos").GetInt32());
            Igual(fallas, "traspasos.totales.enviado", enviadoT, D(t, "enviado"));
            Igual(fallas, "traspasos.totales.recibido", recibidoT, D(t, "recibido"));
            Igual(fallas, "traspasos.totales.danado", danadoT, D(t, "danado"));
            Igual(fallas, "traspasos.totales.diferencia", enviadoT - recibidoT, D(t, "diferencia"));
        }
        else
        {
            fallas.Add("traspasos.estado: " + rTraspasos.Texto);
        }

        var reloj = Stopwatch.StartNew();
        var rDif = await e.ObtenerAsync($"/api/v1/rep/diferencias-traspaso?{Periodo}&tamano=200", lector);
        reloj.Stop();
        Medida($"diferencias-traspaso: {reloj.Elapsed.TotalSeconds:0.00} s");
        if (reloj.Elapsed.TotalSeconds > 10)
        {
            lentas.Add($"diferencias-traspaso: {reloj.Elapsed.TotalSeconds:0.00} s");
        }

        if (rDif.Estado == HttpStatusCode.OK)
        {
            var t = rDif.Cuerpo.GetProperty("totales");
            Igual(fallas, "diferencias-traspaso.total", traspasos, rDif.Cuerpo.GetProperty("total").GetInt32());
            Igual(fallas, "diferencias-traspaso.totales.faltante", (decimal)traspasos, D(t, "faltante"));
            Igual(fallas, "diferencias-traspaso.totales.valorFaltante", valorFaltante, D(t, "valorFaltante"));
            Igual(fallas, "diferencias-traspaso.totales.valorDanado", valorDanado, D(t, "valorDanado"));
        }
        else
        {
            fallas.Add("diferencias-traspaso.estado: " + rDif.Texto);
        }

        reloj.Restart();
        var rTransito = await e.ObtenerAsync("/api/v1/rep/en-transito?tamano=200", lector);
        reloj.Stop();
        Medida($"en-transito: {reloj.Elapsed.TotalSeconds:0.00} s");
        if (reloj.Elapsed.TotalSeconds > 10)
        {
            lentas.Add($"en-transito: {reloj.Elapsed.TotalSeconds:0.00} s");
        }

        if (rTransito.Estado == HttpStatusCode.OK)
        {
            var fila = rTransito.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
            Igual(fallas, "en-transito.filas", 1, fila.Count);
            Igual(fallas, "en-transito.enTransito", enTransito, fila.Count == 1 ? D(fila[0], "enTransito") : -1m);
            Igual(fallas, "en-transito.totales.enTransito", enTransito, D(rTransito.Cuerpo.GetProperty("totales"), "enTransito"));
        }
        else
        {
            fallas.Add("en-transito.estado: " + rTransito.Texto);
        }

        // ---- planes: los índices se miran con datos y sin forzarlos ----
        var emp = B(empresa);
        var suc = B(s1);
        var planes = new (string Etiqueta, string Consulta)[]
        {
            ("plan por-pagar",
                "SELECT d.proveedor_id, COUNT(*), SUM(d.saldo), SUM(CASE WHEN d.vence >= '2026-03-20' THEN d.saldo ELSE 0 END), SUM(CASE WHEN d.vence < '2026-03-20' THEN d.saldo ELSE 0 END), MAX(CASE WHEN d.vence < '2026-03-20' THEN DATEDIFF('2026-03-20', d.vence) ELSE 0 END), "
                + $"(SELECT COALESCE(SUM(f.saldo), 0) FROM fin_saldo_favor_proveedor f WHERE f.empresa_id = {emp} AND f.sucursal_id IN ({suc}) AND f.proveedor_id = d.proveedor_id AND f.estado = 'vigente') "
                + $"FROM fin_documento_pagar d WHERE d.empresa_id = {emp} AND d.sucursal_id IN ({suc}) AND d.estado = 'abierto' AND d.saldo > 0 GROUP BY d.proveedor_id"),
            ("plan antiguedad",
                "SELECT d.proveedor_id, SUM(d.saldo), SUM(CASE WHEN d.vence >= '2026-03-20' THEN d.saldo ELSE 0 END), SUM(CASE WHEN d.vence < '2026-03-20' AND DATEDIFF('2026-03-20', d.vence) >= 1 AND DATEDIFF('2026-03-20', d.vence) <= 30 THEN d.saldo ELSE 0 END) "
                + $"FROM fin_documento_pagar d WHERE d.empresa_id = {emp} AND d.sucursal_id IN ({suc}) AND d.saldo > 0 AND d.fecha_documento <= '2026-03-20' AND d.estado = 'abierto' GROUP BY d.proveedor_id"),
            ("plan compras recibidas",
                "SELECT r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id, SUM(rl.cantidad_recibida), SUM(rl.cantidad_recibida * rl.costo_unitario) FROM com_recepcion r "
                + "JOIN com_recepcion_linea rl ON rl.recepcion_id = r.id AND rl.empresa_id = r.empresa_id AND rl.sucursal_id = r.sucursal_id JOIN com_compra c ON c.id = r.compra_id AND c.empresa_id = r.empresa_id AND c.sucursal_id = r.sucursal_id "
                + $"JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id AND cl.empresa_id = r.empresa_id AND cl.sucursal_id = r.sucursal_id WHERE r.empresa_id = {emp} AND r.sucursal_id IN ({suc}) AND r.creado_en >= '2026-03-01' AND r.creado_en < '2026-04-01' "
                + "GROUP BY r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id"),
            ("plan compras devueltas",
                "SELECT r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id, SUM(dl.cantidad), SUM(dl.cantidad * dl.costo_recepcion) FROM com_devolucion d "
                + "JOIN com_devolucion_linea dl ON dl.devolucion_id = d.id AND dl.empresa_id = d.empresa_id AND dl.sucursal_id = d.sucursal_id JOIN com_recepcion_linea rl ON rl.id = dl.recepcion_linea_id AND rl.empresa_id = d.empresa_id AND rl.sucursal_id = d.sucursal_id "
                + "JOIN com_recepcion r ON r.id = rl.recepcion_id AND r.empresa_id = d.empresa_id AND r.sucursal_id = d.sucursal_id JOIN com_compra c ON c.id = r.compra_id AND c.empresa_id = d.empresa_id AND c.sucursal_id = d.sucursal_id "
                + $"JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id AND cl.empresa_id = d.empresa_id AND cl.sucursal_id = d.sucursal_id WHERE d.empresa_id = {emp} AND d.sucursal_id IN ({suc}) AND d.creado_en >= '2026-03-01' AND d.creado_en < '2026-04-01' "
                + "GROUP BY r.sucursal_id, c.proveedor_id, cl.concepto_id, r.almacen_id"),
            ("plan traspasos",
                "SELECT t.id, t.sucursal_id, t.sucursal_destino_id, t.folio, t.estado, t.enviado_en, t.cerrado_en, SUM(l.cantidad_enviada), SUM(l.cantidad_recibida), SUM(l.cantidad_danada) FROM inv_traspaso t "
                + $"JOIN inv_traspaso_linea l ON l.traspaso_id = t.id AND l.empresa_id = t.empresa_id AND l.sucursal_id = t.sucursal_id WHERE t.empresa_id = {emp} AND t.sucursal_id IN ({suc}) AND t.sucursal_destino_id IS NOT NULL AND t.enviado_en IS NOT NULL "
                + "AND t.enviado_en >= '2026-03-01' AND t.enviado_en < '2026-04-01' GROUP BY t.id, t.sucursal_id, t.sucursal_destino_id, t.folio, t.estado, t.enviado_en, t.cerrado_en ORDER BY t.enviado_en, t.folio, t.id"),
            ("plan diferencias de traspaso",
                "SELECT t.id, t.folio, t.sucursal_id, t.sucursal_destino_id, l.concepto_id, l.cantidad_enviada, l.cantidad_recibida, l.cantidad_danada, l.costo_envio, a.id, a.folio, a.estado, t.cerrado_en FROM inv_traspaso t "
                + "JOIN inv_traspaso_linea l ON l.traspaso_id = t.id AND l.empresa_id = t.empresa_id AND l.sucursal_id = t.sucursal_id LEFT JOIN inv_ajuste a ON a.id = t.ajuste_id AND a.empresa_id = t.empresa_id AND a.sucursal_id = t.sucursal_id "
                + $"WHERE t.empresa_id = {emp} AND t.sucursal_id IN ({suc}) AND t.sucursal_destino_id IS NOT NULL AND t.estado = 'cerrado' AND t.cerrado_en >= '2026-03-01' AND t.cerrado_en < '2026-04-01' AND l.cantidad_enviada - l.cantidad_recibida > 0 ORDER BY t.cerrado_en, t.folio, l.concepto_id, l.id"),
            ("plan en tránsito",
                "SELECT e.sucursal_id, l.concepto_id, SUM(l.cantidad_enviada - l.cantidad_recibida - l.cantidad_danada) FROM inv_traspaso_entrante e "
                + $"JOIN inv_traspaso_entrante_linea l ON l.traspaso_entrante_id = e.id AND l.empresa_id = e.empresa_id AND l.sucursal_id = e.sucursal_id WHERE e.empresa_id = {emp} AND e.sucursal_id IN ({suc}) AND e.estado <> 'cerrado' GROUP BY e.sucursal_id, l.concepto_id"),
        };
        var plan = new List<string>();
        foreach (var (etiqueta, consulta) in planes)
        {
            var json = await e.ConsultarEscalarAsync<string>("EXPLAIN FORMAT=JSON " + consulta);
            Medida($"{etiqueta}: {System.Text.RegularExpressions.Regex.Matches(json, "\"key\": \"([^\"]*)\"").Select(x => x.Groups[1].Value).Aggregate(string.Empty, (a, b) => a + " " + b)}");
            plan.AddRange(ProblemasDelPlan(etiqueta, json));
        }

        // ---- exportación en segundo plano del más pesado (los traspasos) ----
        var pedida = await e.ObtenerAsync($"/api/v1/rep/traspasos?{PeriodoLargo}&formato=xlsx", lector);
        if (pedida.Estado == HttpStatusCode.Accepted)
        {
            var exportacion = pedida.Cuerpo.GetProperty("exportacionId").GetString();
            var cronometro = Stopwatch.StartNew();
            Igual(fallas, "exportacion.procesada", true, await e.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)));
            cronometro.Stop();
            var estado = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{exportacion}", lector);
            Medida($"Exportación de traspasos: {cronometro.Elapsed.TotalSeconds:0.0} s; {estado.Texto}");
            Igual(fallas, "exportacion.estado", "lista", estado.Cuerpo.GetProperty("estado").GetString());
            Igual(fallas, "exportacion.filas", traspasos, estado.Cuerpo.GetProperty("filas").GetInt32());
            if (cronometro.Elapsed.TotalSeconds > 60)
            {
                lentas.Add($"exportación de traspasos: {cronometro.Elapsed.TotalSeconds:0.0} s");
            }
        }
        else
        {
            fallas.Add($"exportacion.pedida: {pedida.Estado} {pedida.Texto}");
        }

        Medida($"Total de la prueba: {guardia.Elapsed.TotalSeconds:0.0} s");
        Assert.True(fallas.Count == 0, $"{fallas.Count} comprobaciones fallaron:\n" + string.Join("\n", fallas.Take(60)));
        Assert.True(lentas.Count == 0, "Reportes de más de 10 s:\n" + string.Join("\n", lentas));
        Assert.True(plan.Count == 0, "Planes sin índice o con orden en disco:\n" + string.Join("\n", plan));
    }
}
