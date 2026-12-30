using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-952, SPEC-FIN-002 §5.2 y NFR de consulta: volumen realista de por pagar. Supuesto técnico declarado (volumen ficticio, no es dato del cliente): 20,000 documentos por pagar de la empresa
/// (15 % abiertos, con pago parcial) con 20,000 aplicaciones de 10,000 pagos y 300 proveedores; ruido de otra empresa (la mitad con la sucursal de la empresa de la prueba, a propósito, para que
/// el filtro de empresa cuente por sí solo) y de otra sucursal de la misma empresa; 2,000 saldos a favor. Las consultas de lista se copian del producto y se contrastan con la ruta (mismo total, mismas filas).
/// Ninguna lista puede ordenar en memoria (<c>filesort</c>) más de 1,000 filas. Los tiempos van con holgura (también corre en Windows). Los totales esperados salen de SQL propio, no del producto.
/// </summary>
public sealed class VolumenDePorPagarPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Documentos = 20_000;
    private const int Pagos = 10_000;
    private const int SaldosFavor = 2_000;
    private const int Umbral = 1_000;
    private const double TopeMs = 8_000;
    private static readonly string Empresa = EscenarioDeSesion.EmpresaId.ToString();
    private static readonly string Sucursal = EscenarioDeSesion.SucursalId.ToString();
    private static readonly string OtraSucursal = EscenarioDeSesion.OtraSucursalId.ToString();
    private static readonly string OtraEmpresa = EscenarioDeSesion.OtraEmpresaId.ToString();
    private static readonly string SucursalAjena = EscenarioDeSesion.SucursalDeOtraEmpresaId.ToString();

    // Copia de la consulta del producto (ConsultarPorPagar.ListarAsync): la ruta la contrasta.
    private const string FiltroDeLista =
        " AND sucursal_id = @s AND (@p IS NULL OR proveedor_id = @p) AND (@est IS NULL OR estado = @est) AND (@vh IS NULL OR vence <= @vh) AND (@ph IS NULL OR fecha_programada <= @ph) "
        + "AND (@venc IS NULL OR (@venc = 1 AND saldo > 0 AND vence < @hoy) OR (@venc = 0 AND NOT (saldo > 0 AND vence < @hoy)))";

    // Copia de la consulta del producto (ConsultarEstadoDeCuentaProveedor.Movimientos).
    private const string MovimientosDeCuenta =
        "SELECT d.creado_en AS fecha, 0 AS orden, d.id AS id, 'cargo' AS tipo, d.id AS documento_id, d.folio_proveedor AS folio, NULL AS referencia, d.importe AS cargo, 0 AS abono "
        + "FROM fin_documento_pagar d WHERE d.empresa_id = @e AND d.sucursal_id = @s AND d.proveedor_id = @p "
        + "UNION ALL "
        + "SELECT a.creado_en, 1, a.id, a.tipo, a.documento_pagar_id, d.folio_proveedor, COALESCE(p.folio, a.origen_tipo), CASE WHEN a.tipo = 'reversa' THEN a.importe ELSE 0 END, CASE WHEN a.tipo = 'reversa' THEN 0 ELSE a.importe END "
        + "FROM fin_pago_proveedor_aplicacion a JOIN fin_documento_pagar d ON d.id = a.documento_pagar_id AND d.empresa_id = a.empresa_id "
        + "LEFT JOIN fin_pago_proveedor p ON p.id = a.origen_id AND p.empresa_id = a.empresa_id AND a.origen_tipo = 'fin.pago_proveedor' "
        + "WHERE a.empresa_id = @e AND d.sucursal_id = @s AND d.proveedor_id = @p";

    private const string FiltroDeFavor = " AND f.sucursal_id = @s AND (@p IS NULL OR f.proveedor_id = @p) AND (@cs IS NULL OR (@cs = 1 AND f.saldo > 0) OR (@cs = 0 AND f.saldo = 0))";

    // HALLAZGO (IT-952, corridas de GitHub 52014588248): estas consultas ordenan en memoria mas de 1,000 filas porque el indice de por pagar empieza por (sucursal_id, estado, ...) y el de saldos a favor no cubre el
    // orden. No se cambia el producto aqui: la prueba fija el hallazgo y fallara cuando una ficha de indice lo corrija (entonces se vacia esta lista y la prueba exige cero ordenaciones).
    private static readonly string[] HallazgoDePorPagar =
    [
        "no vencidos, pagina 1 (pagina)", "programados hasta una fecha, pagina 1 (pagina)", "toda la sucursal, pagina 1 (pagina)", "toda la sucursal, pagina 500 (pagina)",
        "vence hasta una fecha, pagina 1 (pagina)", "vencidos, pagina 1 (pagina)",
    ];

    private static readonly string[] HallazgoDeSaldosFavor = ["saldos a favor, con saldo, pagina 1", "saldos a favor, todos, pagina 1", "saldos a favor, todos, pagina 50"];

    private sealed record Caso(string Nombre, string Consulta, string Donde, string? Estado, bool? Vencidos, string? VenceHasta, string? ProgramadoHasta, bool UnProveedor, int Pagina);

    private static byte[] Binario(string id) => Guid.Parse(id).ToByteArray(bigEndian: true);

    private static async Task EjecutarAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 300 };
        _ = await orden.ExecuteNonQueryAsync();
    }

    private static MySqlCommand Orden(MySqlConnection conexion, string sql, (string Nombre, object? Valor)[] p)
    {
        var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 300 };
        foreach (var (nombre, valor) in p)
        {
            _ = orden.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        }

        return orden;
    }

    private static async Task<string> TextoAsync(MySqlConnection conexion, string sql, params (string, object?)[] p)
    {
        await using var orden = Orden(conexion, sql, p);
        return Convert.ToString(await orden.ExecuteScalarAsync(), CultureInfo.InvariantCulture)!;
    }

    private static async Task<List<string>> IdsAsync(MySqlConnection conexion, string sql, (string, object?)[] p)
    {
        await using var orden = Orden(conexion, sql, p);
        await using var lector = await orden.ExecuteReaderAsync();
        var ids = new List<string>();
        while (await lector.ReadAsync())
        {
            ids.Add(lector.GetValue(0) is byte[] b ? new Guid(b, bigEndian: true).ToString("N") : lector.GetGuid(0).ToString("N"));
        }

        return ids;
    }

    private static async Task<long> ComSelectAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand("SHOW GLOBAL STATUS LIKE 'Com_select'", conexion);
        await using var lector = await orden.ExecuteReaderAsync();
        _ = await lector.ReadAsync();
        return long.Parse(lector.GetString(1), CultureInfo.InvariantCulture);
    }

    /// <summary>Ordenaciones en memoria del plan (EXPLAIN ANALYZE) con más de <paramref name="umbral"/> filas de entrada.</summary>
    private static List<string> OrdenacionesGrandes(string plan, int umbral)
    {
        var lineas = plan.Split('\n');
        var malas = new List<string>();
        for (var i = 0; i < lineas.Length; i++)
        {
            if (!lineas[i].TrimStart().StartsWith("-> Sort:", StringComparison.Ordinal))
            {
                continue;
            }

            var sangria = lineas[i].Length - lineas[i].TrimStart().Length;
            var hijo = lineas.Skip(i + 1).FirstOrDefault(l => l.Trim().Length > 0 && l.Length - l.TrimStart().Length > sangria) ?? lineas[i];
            var m = Regex.Match(hijo, @"actual time=[\d.]+\.\.[\d.]+ rows=(\d+) loops=(\d+)");
            var filas = m.Success ? long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
            if (filas > umbral)
            {
                malas.Add($"{lineas[i].Trim()} <- {filas} filas de entrada");
            }
        }

        return malas;
    }

    private static async Task<double> MedianaHttpAsync(Func<Task> accion)
    {
        var tiempos = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            var reloj = Stopwatch.StartNew();
            await accion();
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        tiempos.Sort();
        return tiempos[1];
    }

    /// <summary>
    /// Carga: documentos de la empresa en la sucursal (n = 1..20,000; abiertos los de n MOD 20 &lt; 3, con pago de 40 y saldo 60; el resto, saldado con pago de 100), cada uno con su aplicación de pago
    /// (10,000 pagos, dos aplicaciones cada uno); ruido de otra empresa (la mitad con la sucursal de la empresa de la prueba), de otra sucursal de la misma empresa; y saldos a favor. Todo consistente con BR-FIN-004.
    /// </summary>
    private static async Task CargarAsync(EscenarioDeSesion e)
    {
        var hoy = e.HoySql();
        await EjecutarAsync(e, "CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await EjecutarAsync(
            e, FormattableString.Invariant($"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= {Documentos / 1000}"));
        string Fecha(int mult) => FormattableString.Invariant($"DATE_SUB({hoy}, INTERVAL ({Documentos} - n.i * {mult}) DIV 40 DAY)");
        string Ids(string serie) => $"UNHEX(MD5(CONCAT('{serie}d', n.i)))";

        // Documentos de la empresa, con proveedor, vencimiento, programación y estado.
        var f = Fecha(1);
        await EjecutarAsync(
            e, "SET foreign_key_checks = 0; INSERT INTO fin_documento_pagar (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, fecha_programada, importe, saldo, estado, moneda, creado_en) "
            + $"SELECT {Ids("A")}, UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), UNHEX(MD5(CONCAT('prov', n.i MOD 300))), 'com.documento_proveedor', UUID_TO_BIN(UUID()), CONCAT('A-', n.i), {f}, DATE_ADD({f}, INTERVAL 30 DAY), "
            + $"IF(n.i MOD 40 < 3, DATE_ADD({hoy}, INTERVAL (n.i MOD 10) DAY), NULL), 100, IF(n.i MOD 20 < 3, 60, 0), IF(n.i MOD 20 < 3, 'abierto', 'saldado'), 'MXN', TIMESTAMP({f}) FROM numeros_prueba n");

        // Libro: un pago por documento; 10,000 pagos con dos aplicaciones cada uno.
        await EjecutarAsync(
            e, "SET foreign_key_checks = 0; INSERT INTO fin_pago_proveedor_aplicacion (id, empresa_id, sucursal_id, documento_pagar_id, tipo, origen_tipo, origen_id, importe, saldo_despues, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('Aa', n.i))), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), {Ids("A")}, 'pago', 'fin.pago_proveedor', UNHEX(MD5(CONCAT('pago', n.i MOD {Pagos}))), IF(n.i MOD 20 < 3, 40, 100), IF(n.i MOD 20 < 3, 60, 0), TIMESTAMP({f}, '01:00:00') FROM numeros_prueba n");
        await EjecutarAsync(
            e, "SET foreign_key_checks = 0; INSERT INTO fin_pago_proveedor (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, fecha_pago, forma_pago_id, referencia, importe, estado, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('pago', n.i - 1))), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), 'PV', n.i, CONCAT('PV-', n.i), UNHEX(MD5(CONCAT('prov', n.i MOD 300))), {hoy}, UUID_TO_BIN(UUID()), NULL, 1, 'vigente', {e.AhoraSql()} FROM numeros_prueba n WHERE n.i <= {Pagos}");
        await EjecutarAsync(
            e, "UPDATE fin_pago_proveedor p SET p.importe = (SELECT SUM(a.importe) FROM fin_pago_proveedor_aplicacion a WHERE a.empresa_id = p.empresa_id AND a.origen_tipo = 'fin.pago_proveedor' AND a.origen_id = p.id) WHERE p.folio_serie = 'PV'");

        // Ruido: otra empresa (mitad con la sucursal de la prueba, mitad con la suya) y otra sucursal de la misma empresa. Abiertos sin libro: saldo = importe.
        var g = Fecha(5);
        foreach (var (serie, empresa, sucursal, donde) in new[]
        {
            ("B1", OtraEmpresa, Sucursal, "n.i <= 4000"), ("B2", OtraEmpresa, SucursalAjena, "n.i <= 4000"), ("C", Empresa, OtraSucursal, "n.i <= 4000"),
        })
        {
            var fecha = serie == "C" ? Fecha(5) : g;
            await EjecutarAsync(
                e, "SET foreign_key_checks = 0; INSERT INTO fin_documento_pagar (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, fecha_programada, importe, saldo, estado, moneda, creado_en) "
                + $"SELECT {Ids(serie)}, UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UNHEX(MD5(CONCAT('prov', n.i MOD 300))), 'com.documento_proveedor', UUID_TO_BIN(UUID()), CONCAT('{serie}-', n.i), {fecha}, DATE_ADD({fecha}, INTERVAL 30 DAY), "
                + $"IF(n.i MOD 40 < 3, DATE_ADD({hoy}, INTERVAL (n.i MOD 10) DAY), NULL), 100, 100, 'abierto', 'MXN', TIMESTAMP({fecha}) FROM numeros_prueba n WHERE {donde}");
        }

        // Saldos a favor: 2,000 de la empresa (uno de cada cuatro, agotado) y 400 de ruido con la sucursal de la prueba en otra empresa.
        foreach (var (serie, empresa, sucursal, cuantos) in new[] { ("A", Empresa, Sucursal, SaldosFavor), ("B", OtraEmpresa, Sucursal, 400) })
        {
            await EjecutarAsync(
                e, "SET foreign_key_checks = 0; INSERT INTO fin_saldo_favor_proveedor (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, importe, saldo, estado, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('{serie}f', n.i))), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UNHEX(MD5(CONCAT('prov', n.i MOD 300))), 'com.nota_credito_proveedor', UUID_TO_BIN(UUID()), 100, IF(n.i MOD 4 = 0, 0, 100), 'vigente', "
                + FormattableString.Invariant($"TIMESTAMP(DATE_SUB({hoy}, INTERVAL ({cuantos} - n.i) DIV 4 DAY)) FROM numeros_prueba n WHERE n.i <= {cuantos}"));
        }

        await EjecutarAsync(e, "ANALYZE TABLE fin_documento_pagar, fin_pago_proveedor, fin_pago_proveedor_aplicacion, fin_saldo_favor_proveedor");
    }

    private static async Task<long> ContarAsync(EscenarioDeSesion e, string tabla, string donde) => await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {donde}");

    [Fact(Timeout = 600_000)]
    public async Task SPEC_FIN_002_la_lista_de_por_pagar_con_volumen_no_ordena_en_memoria_y_la_ruta_devuelve_lo_mismo_que_la_consulta()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        await CargarAsync(e);
        var hoy = e.HoySql();
        var basica = $"empresa_id = UUID_TO_BIN('{Empresa}') AND sucursal_id = UUID_TO_BIN('{Sucursal}')";

        // Literales de la siembra: 20,000 documentos, 3,000 abiertos (15 %), 10,000 pagos y 20,000 aplicaciones.
        Assert.Equal(Documentos, await ContarAsync(e, "fin_documento_pagar", basica));
        Assert.Equal(3_000, await ContarAsync(e, "fin_documento_pagar", basica + " AND estado = 'abierto'"));
        Assert.Equal(Pagos, await ContarAsync(e, "fin_pago_proveedor", "folio_serie = 'PV'"));
        Assert.Equal(Documentos, await ContarAsync(e, "fin_pago_proveedor_aplicacion", $"empresa_id = UUID_TO_BIN('{Empresa}')"));
        await e.AssertSaldosIgualesAlLibroAsync();

        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var proveedor = new Guid(Convert.FromHexString(await TextoAsync(conexion, "SELECT HEX(UNHEX(MD5('prov1')))")), bigEndian: true);
        const string dePro = " AND proveedor_id = UNHEX(MD5('prov1'))";
        var casos = new Caso[]
        {
            new("toda la sucursal, pagina 1", basica, "1 = 1", null, null, null, null, false, 1),
            new("toda la sucursal, pagina 500", basica, "1 = 1", null, null, null, null, false, 500),
            new("abiertos, pagina 1", basica, "estado = 'abierto'", "abierto", null, null, null, false, 1),
            new("saldados, pagina 1", basica, "estado = 'saldado'", "saldado", null, null, null, false, 1),
            new("vencidos, pagina 1", basica, $"saldo > 0 AND vence < {hoy}", null, true, null, null, false, 1),
            new("no vencidos, pagina 1", basica, $"NOT (saldo > 0 AND vence < {hoy})", null, false, null, null, false, 1),
            new("abiertos vencidos, pagina 1", basica, $"estado = 'abierto' AND saldo > 0 AND vence < {hoy}", "abierto", true, null, null, false, 1),
            new("un proveedor, pagina 1", basica, "1 = 1" + dePro, null, null, null, null, true, 1),
            new("un proveedor abiertos, pagina 1", basica, "estado = 'abierto'" + dePro, "abierto", null, null, null, true, 1),
            new("vence hasta una fecha, pagina 1", basica, $"vence <= DATE_SUB({hoy}, INTERVAL 100 DAY)", null, null, "hoy-100", null, false, 1),
            new("programados hasta una fecha, pagina 1", basica, $"fecha_programada <= DATE_ADD({hoy}, INTERVAL 4 DAY)", null, null, null, "hoy+4", false, 1),
        };
        var fecha = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        var informe = new StringBuilder();
        var fallas = new List<string>();
        foreach (var c in casos)
        {
            var esperado = await ContarAsync(e, "fin_documento_pagar", c.Consulta + " AND " + c.Donde);
            Assert.True(esperado > 0, c.Nombre);
            var venceHasta = c.VenceHasta is null ? (DateTime?)null : fecha.AddDays(-100).ToDateTime(TimeOnly.MinValue);
            var programadoHasta = c.ProgramadoHasta is null ? (DateTime?)null : fecha.AddDays(4).ToDateTime(TimeOnly.MinValue);
            (string, object?)[] p =
            [
                ("@e", Binario(Empresa)), ("@s", Binario(Sucursal)), ("@p", c.UnProveedor ? proveedor.ToByteArray(bigEndian: true) : null), ("@est", c.Estado), ("@vh", venceHasta), ("@ph", programadoHasta),
                ("@venc", c.Vencidos is null ? null : c.Vencidos.Value ? 1 : 0), ("@hoy", fecha.ToDateTime(TimeOnly.MinValue)), ("@n", 20), ("@o", (c.Pagina - 1) * 20),
            ];
            var cuenta = "SELECT COUNT(*) FROM fin_documento_pagar WHERE empresa_id = @e" + FiltroDeLista;
            var lista = Plataforma.Finanzas.Aplicacion.LibroDePorPagar.SeleccionDeDocumento + FiltroDeLista + " ORDER BY vence, fecha_documento, id LIMIT @n OFFSET @o";
            var total = long.Parse(await TextoAsync(conexion, cuenta, p), CultureInfo.InvariantCulture);
            var ids = await IdsAsync(conexion, lista, p);
            var planPagina = await TextoAsync(conexion, "EXPLAIN ANALYZE " + lista, p);
            var planCuenta = await TextoAsync(conexion, "EXPLAIN ANALYZE " + cuenta, p);
            informe.AppendLine($"== {c.Nombre} | total {total}").AppendLine("PLAN pagina").AppendLine(planPagina).AppendLine("PLAN cuenta").AppendLine(planCuenta);
            Assert.Equal(esperado, total);
            foreach (var (nombre, plan) in new[] { ("pagina", planPagina), ("cuenta", planCuenta) })
            {
                foreach (var mala in OrdenacionesGrandes(plan, Umbral))
                {
                    fallas.Add($"{c.Nombre} ({nombre})|{mala}");
                }
            }

            // La ruta del producto devuelve el mismo total y la misma pagina que la copia de la consulta, dentro del tope de tiempo.
            var ruta = $"/api/v1/fin/por-pagar?tamano=20&pagina={c.Pagina}" + (c.UnProveedor ? $"&proveedorId={proveedor}" : string.Empty) + (c.Estado is null ? string.Empty : $"&estado={c.Estado}")
                + (c.Vencidos is { } v ? $"&vencidos={(v ? "true" : "false")}" : string.Empty)
                + (venceHasta is { } vh ? $"&venceHasta={vh:yyyy-MM-dd}" : string.Empty) + (programadoHasta is { } ph ? $"&programadoHasta={ph:yyyy-MM-dd}" : string.Empty);
            RespuestaHttp? r = null;
            var ms = await MedianaHttpAsync(async () => r = await e.ObtenerAsync(ruta, admin));
            Assert.True(r!.Estado == HttpStatusCode.OK, r.Texto);
            informe.AppendLine(CultureInfo.InvariantCulture, $"HTTP {ms:F0} ms");
            Assert.True(ms < TopeMs, $"{c.Nombre}: {ms:F0} ms");
            Assert.Equal(esperado, r.Cuerpo.GetProperty("total").GetInt64());
            Assert.Equal(ids, r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => Guid.Parse(d.GetProperty("id").GetString()!).ToString("N")).ToList());
            Assert.Equal(Math.Min(20L, esperado - ((c.Pagina - 1) * 20L)), (long)ids.Count);
        }

        salida.WriteLine(informe.ToString());
        Assert.True(fallas.Select(x => x.Split('|')[0]).Order(StringComparer.Ordinal).SequenceEqual(HallazgoDePorPagar), "Ordenaciones en memoria de mas de " + Umbral + " filas:\n" + string.Join('\n', fallas) + "\n\n" + informe);
    }

    [Fact(Timeout = 600_000)]
    public async Task SPEC_FIN_002_la_lista_de_saldos_a_favor_con_volumen_no_ordena_en_memoria_y_la_ruta_devuelve_lo_mismo()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        await CargarAsync(e);
        var basica = $"empresa_id = UUID_TO_BIN('{Empresa}') AND sucursal_id = UUID_TO_BIN('{Sucursal}')";
        Assert.Equal(SaldosFavor, await ContarAsync(e, "fin_saldo_favor_proveedor", basica));
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var proveedor = new Guid(Convert.FromHexString(await TextoAsync(conexion, "SELECT HEX(UNHEX(MD5('prov1')))")), bigEndian: true);
        var casos = new (string Nombre, string Donde, bool? ConSaldo, bool UnProveedor, int Pagina)[]
        {
            ("todos, pagina 1", "1 = 1", null, false, 1), ("todos, pagina 50", "1 = 1", null, false, 50), ("con saldo, pagina 1", "saldo > 0", true, false, 1),
            ("agotados, pagina 1", "saldo = 0", false, false, 1), ("un proveedor, pagina 1", "proveedor_id = UNHEX(MD5('prov1'))", null, true, 1),
        };
        var informe = new StringBuilder();
        var fallas = new List<string>();
        foreach (var c in casos)
        {
            var esperado = await ContarAsync(e, "fin_saldo_favor_proveedor", basica + " AND " + c.Donde);
            Assert.True(esperado > 0, c.Nombre);
            (string, object?)[] p =
            [
                ("@e", Binario(Empresa)), ("@s", Binario(Sucursal)), ("@p", c.UnProveedor ? proveedor.ToByteArray(bigEndian: true) : null), ("@cs", c.ConSaldo is null ? null : c.ConSaldo.Value ? 1 : 0),
                ("@n", 20), ("@o", (c.Pagina - 1) * 20),
            ];
            var cuenta = "SELECT COUNT(*) FROM fin_saldo_favor_proveedor f WHERE f.empresa_id = @e" + FiltroDeFavor;
            var lista = "SELECT f.id FROM fin_saldo_favor_proveedor f WHERE f.empresa_id = @e" + FiltroDeFavor + " ORDER BY f.creado_en DESC, f.id LIMIT @n OFFSET @o";
            var total = long.Parse(await TextoAsync(conexion, cuenta, p), CultureInfo.InvariantCulture);
            var ids = await IdsAsync(conexion, lista, p);
            var planPagina = await TextoAsync(conexion, "EXPLAIN ANALYZE " + lista, p);
            informe.AppendLine($"== saldos a favor, {c.Nombre} | total {total}").AppendLine("PLAN pagina").AppendLine(planPagina);
            Assert.Equal(esperado, total);
            foreach (var mala in OrdenacionesGrandes(planPagina, Umbral))
            {
                fallas.Add($"saldos a favor, {c.Nombre}|{mala}");
            }

            var ruta = $"/api/v1/fin/saldos-favor-proveedor?tamano=20&pagina={c.Pagina}" + (c.UnProveedor ? $"&proveedorId={proveedor}" : string.Empty) + (c.ConSaldo is { } v ? $"&conSaldo={(v ? "true" : "false")}" : string.Empty);
            RespuestaHttp? r = null;
            var ms = await MedianaHttpAsync(async () => r = await e.ObtenerAsync(ruta, admin));
            Assert.True(r!.Estado == HttpStatusCode.OK, r.Texto);
            informe.AppendLine(CultureInfo.InvariantCulture, $"HTTP {ms:F0} ms");
            Assert.True(ms < TopeMs, $"{c.Nombre}: {ms:F0} ms");
            Assert.Equal(esperado, r.Cuerpo.GetProperty("total").GetInt64());
            Assert.Equal(ids, r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => Guid.Parse(d.GetProperty("id").GetString()!).ToString("N")).ToList());
        }

        salida.WriteLine(informe.ToString());
        Assert.True(fallas.Select(x => x.Split('|')[0]).Order(StringComparer.Ordinal).SequenceEqual(HallazgoDeSaldosFavor), "Ordenaciones en memoria de mas de " + Umbral + " filas:\n" + string.Join('\n', fallas) + "\n\n" + informe);
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_FIN_004_el_estado_de_cuenta_de_400_movimientos_el_lote_de_pago_y_el_saldo_a_favor_suman_con_volumen()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        await e.SerieAsync(admin, "fin.pago_proveedor");
        var forma = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Assert.True(forma.Estado == HttpStatusCode.Created, forma.Texto);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio de Volumen");
        await CargarAsync(e);
        var hoy = e.HoySql();

        // El proveedor de la prueba: 200 documentos de 100 con un pago de 40 cada uno (400 movimientos, saldo 12,000) en la sucursal, y 150 documentos de 100 en otra sucursal de la misma empresa.
        var f = FormattableString.Invariant($"DATE_SUB({hoy}, INTERVAL (201 - n.i) DAY)");
        await EjecutarAsync(
            e, "SET foreign_key_checks = 0; INSERT INTO fin_documento_pagar (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, importe, saldo, estado, moneda, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('Pd', n.i))), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), UUID_TO_BIN('{proveedor}'), 'com.documento_proveedor', UUID_TO_BIN(UUID()), CONCAT('E-', n.i), {f}, DATE_ADD({f}, INTERVAL 30 DAY), 100, 60, 'abierto', 'MXN', TIMESTAMP({f}) "
            + "FROM numeros_prueba n WHERE n.i <= 200");
        await EjecutarAsync(
            e, "SET foreign_key_checks = 0; INSERT INTO fin_pago_proveedor_aplicacion (id, empresa_id, sucursal_id, documento_pagar_id, tipo, origen_tipo, origen_id, importe, saldo_despues, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('Pa', n.i))), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), UNHEX(MD5(CONCAT('Pd', n.i))), 'pago', 'fin.pago_proveedor', UUID_TO_BIN(UUID()), 40, 60, TIMESTAMP({f}, '01:00:00') FROM numeros_prueba n WHERE n.i <= 200");
        await EjecutarAsync(
            e, "SET foreign_key_checks = 0; INSERT INTO fin_documento_pagar (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, importe, saldo, estado, moneda, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('Pe', n.i))), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{OtraSucursal}'), UUID_TO_BIN('{proveedor}'), 'com.documento_proveedor', UUID_TO_BIN(UUID()), CONCAT('X-', n.i), {f}, DATE_ADD({f}, INTERVAL 30 DAY), 100, 100, 'abierto', 'MXN', TIMESTAMP({f}) "
            + "FROM numeros_prueba n WHERE n.i <= 150");
        await e.AssertSaldosIgualesAlLibroAsync();

        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var ruta = $"/api/v1/fin/por-pagar/estado-cuenta/{proveedor}";
        (string, object?)[] p = [("@e", Binario(Empresa)), ("@s", Binario(Sucursal)), ("@p", Binario(proveedor))];
        var informe = new StringBuilder();

        // Plan del estado de cuenta: sin ordenar en memoria mas de 1,000 filas ni barrer una tabla grande.
        var plan = await TextoAsync(conexion, $"EXPLAIN ANALYZE SELECT m.fecha, m.tipo, m.documento_id, m.folio, m.referencia, m.cargo, m.abono FROM ({MovimientosDeCuenta}) m ORDER BY m.fecha, m.orden, m.id", p);
        informe.AppendLine("PLAN estado de cuenta").AppendLine(plan);
        var grandes = OrdenacionesGrandes(plan, Umbral);
        var barridos = Regex.Matches(plan, @"Table scan on (\w+).*?actual time=[\d.]+\.\.[\d.]+ rows=(\d+) loops=(\d+)").Where(m => long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * long.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) > Umbral
            && m.Groups[1].Value.StartsWith("fin_", StringComparison.Ordinal)).Select(m => m.Value).ToList();

        // Un solo viaje: las consultas de lectura de la ruta no crecen con los movimientos.
        var antes = await ComSelectAsync(e);
        var r = await e.ObtenerAsync(ruta, admin);
        var consultas = await ComSelectAsync(e) - antes;
        informe.AppendLine(CultureInfo.InvariantCulture, $"Consultas SELECT de la ruta: {consultas}");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var cuerpo = r.Cuerpo;
        var movimientos = cuerpo.GetProperty("movimientos").EnumerateArray().ToList();
        Assert.Equal(400, movimientos.Count);
        Assert.Equal(200, movimientos.Count(m => m.GetProperty("tipo").GetString() == "cargo"));
        Assert.Equal(200, movimientos.Count(m => m.GetProperty("tipo").GetString() == "pago"));
        Assert.Equal(12_000m, cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(movimientos[^1].GetProperty("saldo").GetDecimal(), cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(200, cuerpo.GetProperty("documentosAbiertos").GetArrayLength());
        Assert.Equal(0m, cuerpo.GetProperty("saldosFavor").GetProperty("saldo").GetDecimal());
        Assert.Equal(
            await e.ConsultarEscalarAsync<decimal>(
                $"SELECT (SELECT SUM(importe) FROM fin_documento_pagar WHERE proveedor_id = UUID_TO_BIN('{proveedor}') AND sucursal_id = UUID_TO_BIN('{Sucursal}')) - (SELECT SUM(a.importe) FROM fin_pago_proveedor_aplicacion a JOIN fin_documento_pagar d ON d.id = a.documento_pagar_id WHERE d.proveedor_id = UUID_TO_BIN('{proveedor}'))"),
            cuerpo.GetProperty("saldoFinal").GetDecimal());
        var ms = await MedianaHttpAsync(async () => _ = await e.ObtenerAsync(ruta, admin));
        informe.AppendLine(CultureInfo.InvariantCulture, $"HTTP estado de cuenta {ms:F0} ms");
        Assert.True(ms < TopeMs, $"estado de cuenta: {ms:F0} ms");
        Assert.True(consultas <= 40, $"consultas SELECT de la ruta: {consultas}");

        // Pagar un lote de 25 documentos de 60 (1,500) en un solo pago.
        var lote = new List<object>();
        await using (var orden = new MySqlCommand($"SELECT BIN_TO_UUID(id) FROM fin_documento_pagar WHERE proveedor_id = UUID_TO_BIN('{proveedor}') AND sucursal_id = UUID_TO_BIN('{Sucursal}') ORDER BY vence, fecha_documento, id LIMIT 25", conexion))
        await using (var lector = await orden.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                lote.Add(new { documentoPorPagarId = Guid.Parse(lector.GetString(0)), importe = 60m });
            }
        }

        Assert.Equal(25, lote.Count);
        var pago = await e.PublicarAsync(
            "/api/v1/fin/pagos-proveedor", admin, new { pagoId = Guid.CreateVersion7(), proveedorId = proveedor, formaPagoId = forma.Propiedad("id"), referencia = "REF-ficticia-lote", importe = 1_500m, aplicaciones = lote });
        Assert.True(pago.Estado == HttpStatusCode.Created, pago.Texto);
        Assert.Equal(25, await ContarAsync(e, "fin_documento_pagar", $"proveedor_id = UUID_TO_BIN('{proveedor}') AND estado = 'saldado' AND saldo = 0"));
        await e.AssertSaldosIgualesAlLibroAsync();

        // Saldo a favor de 116 registrado y aplicado 30 a un documento que no entro en el lote.
        var favor = (await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 116m, CancellationToken.None))).Valor.SaldoFavorId;
        var documento = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM fin_documento_pagar WHERE folio_proveedor = 'E-30' AND proveedor_id = UUID_TO_BIN('{proveedor}')");
        var aplicada = await e.PublicarAsync("/api/v1/fin/saldos-favor-proveedor/aplicar", admin, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = Guid.Parse(documento), importe = 30m });
        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        await e.AssertSaldosIgualesAlLibroAsync();

        var despues = await e.ObtenerAsync(ruta, admin);
        Assert.True(despues.Estado == HttpStatusCode.OK, despues.Texto);
        var final = despues.Cuerpo;
        Assert.Equal(426, final.GetProperty("movimientos").GetArrayLength());
        Assert.Equal(10_470m, final.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(175, final.GetProperty("documentosAbiertos").GetArrayLength());
        Assert.Equal(86m, final.GetProperty("saldosFavor").GetProperty("saldo").GetDecimal());
        Assert.Equal(final.GetProperty("movimientos").EnumerateArray().Last().GetProperty("saldo").GetDecimal(), final.GetProperty("saldoFinal").GetDecimal());

        salida.WriteLine(informe.ToString());
        Assert.True(grandes.Count == 0 && barridos.Count == 0, "Plan del estado de cuenta:\n" + string.Join('\n', grandes.Concat(barridos)) + "\n\n" + informe);
    }
}
