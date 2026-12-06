using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using MySqlConnector;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-369 (P-15, consultas-pos C5), SPEC-FIN-001 §5.1: planes y resultados de las listas de documentos por cobrar y de abonos con volumen moderado. «Antes» es la base sin los índices de
/// <c>fin/0007</c> y la condición con <c>DATE_ADD</c> sobre la columna; «después», la migración y la consulta del producto. Las dos devuelven el mismo total y la misma página, y las listas
/// ordenadas ya no ordenan en memoria. Volumen ficticio, supuesto técnico para medir: 30,000 documentos (alrededor del 11 % abiertos) y 20,000 abonos de la empresa, más 6,000 y 4,000 de
/// otra. El texto de las consultas es copia del producto y se contrasta con la ruta. Con <c>PLATAFORMA_PLANES=archivo</c> escribe planes y tiempos.
/// </summary>
public sealed class CarteraIndicesPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Documentos = 30_000;
    private const int TotalDeAbonos = 20_000;
    private const int Gracia = 0;
    private const string PorOrden = "ix_fin_documento_cobrar_empresa_id_vence_fecha_documento_id";
    private const string PorEstado = "ix_fin_documento_cobrar_empresa_id_estado_vence_fecha_documento";
    private const string DeAbonos = "ix_fin_abono_empresa_id_creado_en_id";

    private const string Comun =
        " AND (@t IS NULL OR tercero_id = @t) AND (@est IS NULL OR estado = @est) AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta) ";

    private const string Antes = Comun
        + "AND (@venc IS NULL OR (@venc = 1 AND saldo > 0 AND DATE_ADD(vence, INTERVAL @gracia DAY) < @hoy) OR (@venc = 0 AND NOT (saldo > 0 AND DATE_ADD(vence, INTERVAL @gracia DAY) < @hoy)))";

    private const string Despues = Comun
        + "AND (@venc IS NULL OR (@venc = 1 AND saldo > 0 AND vence < DATE_SUB(@hoy, INTERVAL @gracia DAY)) OR (@venc = 0 AND NOT (saldo > 0 AND vence < DATE_SUB(@hoy, INTERVAL @gracia DAY))))";

    private const string AbonosFiltro = " AND (@t IS NULL OR tercero_id = @t) AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta) AND (@folio IS NULL OR folio = @folio)";

    private sealed record Caso(string Nombre, bool EsAbono, Guid? Tercero, string? Estado, bool? Vencidos, int Pagina, string? Indice);

    [Fact(Timeout = 300_000)]
    public async Task SPEC_FIN_001_las_listas_de_cartera_y_abonos_usan_indice_para_el_orden_y_devuelven_lo_mismo()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await CargarAsync(e);
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var tercero = new Guid(Convert.FromHexString(await TextoAsync(conexion, "SELECT HEX(UNHEX(MD5('cliente7')))")), bigEndian: true);
        var casos = new Caso[]
        {
            new("por cobrar, toda la empresa, pagina 1", false, null, null, null, 1, PorOrden),
            new("por cobrar, toda la empresa, pagina 500", false, null, null, null, 500, null),
            new("por cobrar, abiertos, pagina 1", false, null, "abierto", null, 1, PorEstado),
            new("por cobrar, saldados, pagina 1", false, null, "saldado", null, 1, "ix_fin_documento_cobrar_empresa_id_"),
            new("por cobrar, vencidos, pagina 1", false, null, null, true, 1, null),
            new("por cobrar, no vencidos, pagina 1", false, null, null, false, 1, null),
            new("por cobrar, abiertos vencidos, pagina 1", false, null, "abierto", true, 1, PorEstado),
            new("por cobrar, un cliente, pagina 1", false, tercero, null, null, 1, null),
            new("por cobrar, un cliente, vencidos", false, tercero, null, true, 1, null),
            new("abonos, toda la empresa, pagina 1", true, null, null, null, 1, DeAbonos),
            new("abonos, toda la empresa, pagina 500", true, null, null, null, 500, null),
            new("abonos, un cliente, pagina 1", true, tercero, null, null, 1, null),
        };
        var informe = new StringBuilder();

        // ANTES: sin los índices nuevos y con la condición anterior.
        await EjecutarLargaAsync(e, $"ALTER TABLE fin_documento_cobrar DROP INDEX {PorOrden}, DROP INDEX {PorEstado}; ALTER TABLE fin_abono DROP INDEX {DeAbonos}");
        await EjecutarLargaAsync(e, "ANALYZE TABLE fin_documento_cobrar, fin_abono");
        var anteriores = new List<(long Total, List<string> Ids)>();
        foreach (var c in casos)
        {
            anteriores.Add(await CorrerAsync(conexion, e, c, Antes, "ANTES", informe));
        }

        // DESPUÉS: la migración real y la condición del producto.
        var creacion = Stopwatch.StartNew();
        await EjecutarLargaAsync(e, await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "fin", "0007_indices_de_cartera_y_abonos.sql")));
        informe.AppendLine(CultureInfo.InvariantCulture, $"Crear los indices: {creacion.Elapsed.TotalMilliseconds:F0} ms");
        await EjecutarLargaAsync(e, "ANALYZE TABLE fin_documento_cobrar, fin_abono");
        var fallas = new List<string>();
        for (var i = 0; i < casos.Length; i++)
        {
            var c = casos[i];
            var plan = new StringBuilder();
            var nuevo = await CorrerAsync(conexion, e, c, Despues, "DESPUES", plan);
            informe.Append(plan);
            Assert.Equal(anteriores[i].Total, nuevo.Total);
            Assert.Equal(anteriores[i].Ids, nuevo.Ids);
            Assert.NotEmpty(nuevo.Ids);

            // La ruta del producto devuelve esa misma página: la copia de la consulta no se quedó atrás.
            var ruta = c.EsAbono ? "/api/v1/fin/abonos" : "/api/v1/fin/por-cobrar";
            var r = await e.ObtenerAsync(
                $"{ruta}?tamano=20&pagina={c.Pagina}" + (c.Tercero is { } t ? $"&terceroId={t}" : string.Empty) + (c.Estado is null ? string.Empty : $"&estado={c.Estado}")
                + (c.Vencidos is { } v ? $"&vencidos={(v ? "true" : "false")}" : string.Empty), admin);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.Equal(nuevo.Total, r.Cuerpo.GetProperty("total").GetInt64());
            Assert.Equal(nuevo.Ids, r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => Guid.Parse(d.GetProperty("id").GetString()!).ToString("N").ToUpperInvariant()).ToList());

            if (c.Indice is { } indice)
            {
                var pagina = plan.ToString().Split("PLAN pagina", 2)[1];
                if (!pagina.Contains(indice, StringComparison.Ordinal) || pagina.Contains("Sort:", StringComparison.Ordinal))
                {
                    fallas.Add($"{c.Nombre}: se esperaba {indice} sin ordenar\n{pagina}");
                }
            }
        }

        // El bloqueo de documentos por identificador sigue entrando por la llave primaria: los índices nuevos no cambian qué filas se bloquean.
        var tres = anteriores[0].Ids.Take(3).Select(Convert.FromHexString).ToArray();
        var bloqueo = await TextoAsync(
            conexion, "EXPLAIN FORMAT=TREE " + LibroDeCobranza.SeleccionDeDocumento + " AND id IN (@d0, @d1, @d2) ORDER BY id FOR UPDATE",
            ("@e", Binario(EscenarioDeSesion.EmpresaId)), ("@d0", tres[0]), ("@d1", tres[1]), ("@d2", tres[2]));
        informe.AppendLine("PLAN bloqueo por identificador").AppendLine(bloqueo);

        salida.WriteLine(informe.ToString());
        if (Environment.GetEnvironmentVariable("PLATAFORMA_PLANES") is { Length: > 0 } archivo)
        {
            await File.WriteAllTextAsync(archivo, informe.ToString());
        }

        Assert.Contains("using PRIMARY", bloqueo, StringComparison.Ordinal);
        Assert.True(fallas.Count == 0, string.Join('\n', fallas));
    }

    private static byte[] Binario(Guid id) => id.ToByteArray(bigEndian: true);

    private static async Task<(long Total, List<string> Ids)> CorrerAsync(MySqlConnection conexion, EscenarioDeSesion e, Caso c, string filtroDeCartera, string momento, StringBuilder informe)
    {
        var filtro = c.EsAbono ? AbonosFiltro : filtroDeCartera;
        var cuenta = $"SELECT COUNT(*) FROM {(c.EsAbono ? "fin_abono" : "fin_documento_cobrar")} WHERE empresa_id = @e" + filtro;
        var lista = (c.EsAbono ? Plataforma.Finanzas.Aplicacion.Abonos.SeleccionDeAbono : LibroDeCobranza.SeleccionDeDocumento) + filtro
            + (c.EsAbono ? " ORDER BY creado_en DESC, id DESC" : " ORDER BY vence, fecha_documento, id") + " LIMIT @n OFFSET @o";
        (string, object?)[] p =
        [
            ("@e", Binario(EscenarioDeSesion.EmpresaId)), ("@t", c.Tercero is { } t ? Binario(t) : null), ("@est", c.Estado), ("@desde", null), ("@hasta", null), ("@folio", null),
            ("@venc", c.Vencidos is null ? null : c.Vencidos.Value ? 1 : 0), ("@gracia", Gracia), ("@hoy", e.Reloj.Ahora.UtcDateTime.Date), ("@n", 20), ("@o", (c.Pagina - 1) * 20),
        ];
        var total = 0L;
        var ids = new List<string>();
        var tiempoDeCuenta = await MedianaAsync(async () => total = Convert.ToInt64(await TextoAsync(conexion, cuenta, p), CultureInfo.InvariantCulture));
        var tiempoDePagina = await MedianaAsync(async () => ids = await IdsAsync(conexion, lista, p));
        informe.AppendLine(CultureInfo.InvariantCulture, $"== {momento} | {c.Nombre} | total {total} | cuenta {tiempoDeCuenta:F1} ms, pagina {tiempoDePagina:F1} ms");
        informe.AppendLine("PLAN cuenta").AppendLine(await TextoAsync(conexion, "EXPLAIN ANALYZE " + cuenta, p));
        informe.AppendLine("PLAN pagina").AppendLine(await TextoAsync(conexion, "EXPLAIN ANALYZE " + lista, p));
        return (total, ids);
    }

    private static async Task<double> MedianaAsync(Func<Task> accion)
    {
        var tiempos = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            await accion();
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        tiempos.Sort();
        return tiempos[2];
    }

    private static MySqlCommand Orden(MySqlConnection conexion, string sql, (string Nombre, object? Valor)[] p)
    {
        var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 120 };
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
            ids.Add(lector.GetValue(0) is byte[] b ? Convert.ToHexString(b) : lector.GetGuid(0).ToString("N").ToUpperInvariant());
        }

        return ids;
    }

    private static async Task EjecutarLargaAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 120 };
        _ = await orden.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Un documento por n: los antiguos casi todos saldados (uno de cada cien quedó sin pagar) y los 3,000 más recientes, abiertos. Plazo de 30 días; unos 40 documentos por día hacia atrás
    /// desde el «hoy» del escenario. Trescientos clientes sin ficha. La otra empresa lleva su quinta parte, para que el filtro por empresa cuente.
    /// </summary>
    private static async Task CargarAsync(EscenarioDeSesion e)
    {
        var hoy = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await EjecutarLargaAsync(e, "CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await EjecutarLargaAsync(
            e, FormattableString.Invariant($"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= {Documentos / 1000}"));
        var empresas = new (Guid Empresa, Guid Sucursal, string Serie, int Divisor)[]
        {
            (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "A-", 1),
            (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, "B-", 5),
        };
        foreach (var x in empresas)
        {
            var fecha = FormattableString.Invariant($"DATE_SUB('{hoy}', INTERVAL ({Documentos} - n.i * {x.Divisor}) DIV 40 DAY)");
            var abierto = FormattableString.Invariant($"(n.i * {x.Divisor} > {Documentos - 3000} OR n.i MOD 100 = 0)");
            await EjecutarLargaAsync(
                e, "SET foreign_key_checks = 0; INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, folio, fecha_documento, importe, saldo, vence, estado, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{x.Empresa}'), UUID_TO_BIN('{x.Sucursal}'), UNHEX(MD5(CONCAT('cliente', n.i MOD 300))), UUID_TO_BIN(UUID()), CONCAT('{x.Serie}', n.i), "
                + $"{fecha}, 100, IF({abierto}, 100, 0), DATE_ADD({fecha}, INTERVAL 30 DAY), IF({abierto}, 'abierto', 'saldado'), TIMESTAMP({fecha}) "
                + FormattableString.Invariant($"FROM numeros_prueba n WHERE n.i <= {Documentos / x.Divisor}"));
            await EjecutarLargaAsync(
                e, "SET foreign_key_checks = 0; INSERT INTO fin_abono (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, tercero_id, importe, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{x.Empresa}'), UUID_TO_BIN('{x.Sucursal}'), '{x.Serie}', n.i, CONCAT('{x.Serie}', n.i), UNHEX(MD5(CONCAT('cliente', n.i MOD 300))), 10, "
                + FormattableString.Invariant($"DATE_SUB('{hoy} 00:00:00', INTERVAL ({TotalDeAbonos} - n.i * {x.Divisor}) * 45 MINUTE) FROM numeros_prueba n WHERE n.i <= {TotalDeAbonos / x.Divisor}"));
        }
    }
}
