using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1207 (SPEC-TAL-003 §6.1): <c>GET /tal/mis-actividades</c> con 3 000 actividades de un técnico y 30 000 líneas de refacción. La petición no lee más de
/// <see cref="TopeDeFilasLeidas"/> filas (AC-1207-2), sin y con <c>ANALYZE TABLE</c>, y la respuesta no cambia (AC-1207-3, BR-CORE-001, BR-CORE-002). El tiempo solo se anota.
/// Siembra por SQL, literales propios (L4) y datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeMisActividadesPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string MisActividades = "/api/v1/tal/mis-actividades";
    private const int Base = 3_000;

    // T de AC-1207-2, en lecturas Handler_read% de toda la petición: la forma corregida lee 13 743 filas sin ANALYZE TABLE y 31 983 con él (la peor); margen de 8 017 (25 %) por las variaciones de plan.
    // Sin la paginación previa lee 51 252 (sin ANALYZE TABLE) y 69 492 (con él); sin los dos FORCE INDEX, 1 630 802 sin ANALYZE TABLE.
    private const long TopeDeFilasLeidas = 40_000;

    private static readonly string Digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    /// <summary>Los números de 0 a <paramref name="cuantos"/> (excluido), hasta 10 000.</summary>
    private static string Numeros(int cuantos) =>
        $"(SELECT a.d + 10 * b.d + 100 * c.d + 1000 * f.d AS n FROM {Digitos} a, {Digitos} b, {Digitos} c, {Digitos} f WHERE a.d + 10 * b.d + 100 * c.d + 1000 * f.d < {cuantos}) x";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string IdSql(string expresion) => $"UNHEX(LPAD(HEX({expresion}), 32, '0'))";

    private static string IdTexto(long numero) => Guid.ParseExact(numero.ToString("x32", CultureInfo.InvariantCulture), "N").ToString();

    // Fechas prometidas y de creación repetidas; una de cada siete órdenes sin fecha.
    private static string Ordenes(Guid empresa, Guid sucursal, long baseId, int cuantas, string prefijo, int folioBase) =>
        "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, "
        + "motivo_ingreso, asesor_id, fecha_prometida, creado_en) "
        + $"SELECT {IdSql($"{baseId} + n")}, {Bin(empresa)}, {Bin(sucursal)}, '{prefijo}', {folioBase} + n, CONCAT('{prefijo}', {folioBase} + n), 'autorizada', UTC_TIMESTAMP(3), "
        + $"{IdSql("7000000 + n")}, CONCAT('Cliente de volumen ', n), {IdSql("9000000 + n")}, {IdSql("8000000")}, CONCAT('VOL-', n), 'Unidad de volumen', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), "
        + $"IF(n % 7 = 0, NULL, TIMESTAMP('2030-01-01 00:00:00') + INTERVAL (n % 50) HOUR), UTC_TIMESTAMP(3) FROM {Numeros(cuantas)}";

    /// <summary>Diez líneas de refacción autorizadas por orden; quedan pendientes las primeras <c>n % 10</c> y las demás ya están consumidas.</summary>
    private static string Lineas(Guid empresa, Guid sucursal, long baseLinea, long baseOrden, int cuantas) =>
        "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
        + "cantidad_presupuestada, cantidad_autorizada, cantidad_consumida, estado, creado_en) "
        + $"SELECT {IdSql($"{baseLinea} + n * 10 + k.d")}, {Bin(empresa)}, {Bin(sucursal)}, {IdSql($"{baseOrden} + n")}, k.d + 1, {IdSql("8100000")}, 'refaccion', {IdSql("8200000")}, CONCAT('REF-', n), "
        + $"'Pieza ficticia', 'H87', 'Pieza', 0, 2, 2, IF(k.d < n % 10, 0, 2), 'autorizada', UTC_TIMESTAMP(3) FROM {Numeros(cuantas)}, {Digitos} k";

    private static string Actividades(Guid empresa, Guid sucursal, long baseId, long baseOrden, Guid tecnico, int cuantas, string estado = "IF(n % 2 = 0, 'pendiente', 'pausada')") =>
        "INSERT INTO tal_actividad (id, empresa_id, sucursal_id, orden_id, clase, descripcion, tecnico_id, estado, creado_en) "
        + $"SELECT {IdSql($"{baseId} + n")}, {Bin(empresa)}, {Bin(sucursal)}, {IdSql($"{baseOrden} + n")}, 'trabajo', CONCAT('Actividad ficticia ', n), {Bin(tecnico)}, "
        + $"{estado}, TIMESTAMP('2029-01-01 00:00:00') + INTERVAL (n % 30) MINUTE FROM {Numeros(cuantas)}";

    /// <summary>Un tramo cerrado antiguo cada cinco actividades y uno abierto cada tres (y en la que está en curso): solo el abierto cuenta.</summary>
    private static string[] Tramos(Guid empresa, Guid sucursal, long baseActividad, Guid tecnico, int cuantas)
    {
        string Sentencia(long baseTramo, string inicio, string fin, string cuales) =>
            "INSERT INTO tal_actividad_tramo (id, empresa_id, sucursal_id, actividad_id, tecnico_id, inicio, fin, creado_en) "
            + $"SELECT {IdSql($"{baseTramo} + n")}, {Bin(empresa)}, {Bin(sucursal)}, {IdSql($"{baseActividad} + n")}, {Bin(tecnico)}, {inicio}, {fin}, UTC_TIMESTAMP(3) FROM {Numeros(cuantas)} WHERE {cuales}";
        const string Inicio = "TIMESTAMP('2029-02-01 00:00:00') + INTERVAL n SECOND";
        return
        [
            Sentencia(1_100_000, "TIMESTAMP('2028-01-01 00:00:00')", "TIMESTAMP('2028-01-01 01:00:00')", "n % 5 = 0"),
            Sentencia(1_200_000, Inicio, "NULL", "n % 3 = 0 OR n = 1"),
        ];
    }

    private static Task SembrarSqlAsync(EscenarioDeSesion e, params string[] sentencias) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Join("; ", sentencias) + "; SET FOREIGN_KEY_CHECKS = 1");

    private static async Task<JsonElement> LeerAsync(EscenarioDeSesion e, string ruta, string token)
    {
        var r = await e.ObtenerAsync(ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo;
    }

    /// <summary>
    /// Filas leídas por el servidor desde que arrancó: la suma de los <c>Handler_read%</c> de <c>SHOW GLOBAL STATUS</c>. Son globales y no de sesión porque la petición corre en la conexión de la
    /// aplicación y no en la de la prueba; la colección corre sola. No depende de <c>performance_schema.events_statements_summary_by_digest</c>, que en la CI se llena y deja de anotar.
    /// </summary>
    private static async Task<long> LecturasAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SHOW GLOBAL STATUS LIKE 'Handler_read%'", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var suma = 0L;
        while (await lector.ReadAsync())
        {
            suma += long.Parse(lector.GetString(1), CultureInfo.InvariantCulture);
        }

        return suma;
    }

    /// <summary>Los índices que fija el <c>FORCE INDEX</c> de la consulta, con literales propios (L4): si uno cambia de nombre, falla aquí y no como un error 500.</summary>
    private static async Task AfirmarIndicesFijadosAsync(EscenarioDeSesion e)
    {
        foreach (var (tabla, indice) in new[] { ("tal_actividad_tramo", "ix_tal_actividad_tramo_actividad_id_inicio"), ("tal_orden_linea", "ix_tal_orden_linea_orden_id_estado") })
        {
            var columnas = await e.ContarAsync("information_schema.statistics", $"table_schema = DATABASE() AND table_name = '{tabla}' AND index_name = '{indice}'");
            Assert.True(columnas > 0, $"No existe el índice {indice} en {tabla}: la consulta de «mis actividades» lo fija con FORCE INDEX.");
        }
    }

    private async Task MedirAsync(EscenarioDeSesion e, string momento, string token)
    {
        const string Ruta = $"{MisActividades}?pagina=1&tamano=50";
        _ = await LeerAsync(e, Ruta, token);
        var antes = await LecturasAsync(e);
        _ = await LeerAsync(e, Ruta, token);
        var lecturas = await LecturasAsync(e) - antes;
        var tiempos = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            _ = await LeerAsync(e, Ruta, token);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        salida.WriteLine(string.Create(
            CultureInfo.InvariantCulture, $"IT-1207 {momento}: {lecturas} filas leídas; mediana {tiempos.Order().ElementAt(2):0} ms (de {string.Join(", ", tiempos.Select(t => t.ToString("0", CultureInfo.InvariantCulture)))})"));
        // Contar el total ya lee cada actividad: menos que eso es que el servidor no contó la petición.
        Assert.True(lecturas >= Base, $"{momento}: el contador de lecturas no registró la petición ({lecturas} filas).");
        Assert.True(lecturas <= TopeDeFilasLeidas, $"{momento}: la petición leyó {lecturas} filas (tope {TopeDeFilasLeidas}).");
    }

    [Theory(Timeout = 280_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC_1207_mis_actividades_con_3000_lee_pocas_filas_y_no_cambia_la_respuesta(bool conAnalyze)
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await EscenarioTaller.MundoAsync(e);
        await AfirmarIndicesFijadosAsync(e);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.actividad.registrar"]);
        var token = await e.TokenDeAsync("mecanico");
        var (emp, suc, otra, otraEmp) = (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.OtraEmpresaId);
        var (propio, ajeno, deOtraSucursal) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        string Tecnico(Guid id, Guid empresa, Guid sucursal, string usuario) =>
            $"INSERT INTO tal_tecnico (id, empresa_id, sucursal_id, usuario_id, creado_en) VALUES ({Bin(id)}, {Bin(empresa)}, {Bin(sucursal)}, {usuario}, UTC_TIMESTAMP(3))";

        // La actividad 1 del técnico está en curso: va primero. Las demás, pendientes o pausadas.
        const string Estado = "IF(n = 1, 'en_curso', IF(n % 2 = 0, 'pendiente', 'pausada'))";
        await SembrarSqlAsync(
            e,
            [
                Tecnico(propio, emp, suc, Bin(mecanico.Id)), Tecnico(ajeno, emp, suc, $"(SELECT id FROM core_usuario WHERE id <> {Bin(mecanico.Id)} LIMIT 1)"),
                Tecnico(deOtraSucursal, emp, otra, Bin(mecanico.Id)),
                Ordenes(emp, suc, 100_000, Base, "A", 10_000),
                Lineas(emp, suc, 200_000, 100_000, Base),
                // Una línea pendiente de otra sucursal en cada cuarta orden: no cuenta (BR-CORE-001).
                "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
                    + "cantidad_presupuestada, cantidad_autorizada, estado, creado_en) "
                    + $"SELECT {IdSql("1300000 + n")}, {Bin(emp)}, {Bin(otra)}, {IdSql("100000 + n")}, 11, {IdSql("8100000")}, 'refaccion', {IdSql("8200000")}, 'AJENA', 'Pieza ajena', 'H87', 'Pieza', 0, 2, 2, "
                    + $"'autorizada', UTC_TIMESTAMP(3) FROM {Numeros(Base)} WHERE n % 4 = 0",
                Actividades(emp, suc, 300_000, 100_000, propio, Base, Estado),
                .. Tramos(emp, suc, 300_000, propio, Base),
                Ordenes(emp, suc, 450_000, 20, "T", 80_000),
                Actividades(emp, suc, 550_000, 450_000, propio, 20, "'terminada'"),
                Ordenes(emp, otra, 400_000, 20, "X", 90_000),
                Actividades(emp, otra, 500_000, 400_000, deOtraSucursal, 20),
                Ordenes(emp, suc, 600_000, 20, "Y", 95_000),
                Actividades(emp, suc, 700_000, 600_000, ajeno, 20),
                Ordenes(otraEmp, suc, 800_000, 20, "Z", 98_000),
                // La otra empresa apunta al mismo técnico: solo el filtro de empresa la deja fuera.
                Actividades(otraEmp, suc, 900_000, 800_000, propio, 20),
            ]);
        if (conAnalyze)
        {
            await e.EjecutarAsync("ANALYZE TABLE tal_orden, tal_orden_linea, tal_actividad, tal_actividad_tramo, tal_tecnico");
        }

        await MedirAsync(e, conAnalyze ? "con ANALYZE" : "sin ANALYZE", token);

        static string Ruta(int pagina, string extra = "") => $"{MisActividades}?pagina={pagina}&tamano=50{extra}";

        var primera = await LeerAsync(e, Ruta(1), token);
        var segunda = await LeerAsync(e, Ruta(2), token);
        Assert.Equal(Base, primera.GetProperty("total").GetInt32());
        Assert.Equal(Base, segunda.GetProperty("total").GetInt32());

        // Orden propio de la prueba: en curso primero; promesa, sin promesa al final; creación; identificador.
        var esperado = Enumerable.Range(0, Base).OrderBy(n => n == 1 ? 0 : 1).ThenBy(n => n % 7 == 0 ? 1 : 0).ThenBy(n => n % 7 == 0 ? 0 : n % 50).ThenBy(n => n % 30).ThenBy(n => n).Take(100).ToList();
        List<JsonElement> filas = [.. primera.GetProperty("datos").EnumerateArray(), .. segunda.GetProperty("datos").EnumerateArray()];
        Assert.Equal(esperado.Select(n => IdTexto(300_000 + n)), filas.Select(f => f.GetProperty("id").GetString()!));
        Assert.All(filas, f => Assert.StartsWith("A", f.GetProperty("folio").GetString()!, StringComparison.Ordinal));
        foreach (var (n, fila) in esperado.Zip(filas).Skip(50))
        {
            Assert.Equal(n % 10, fila.GetProperty("refaccionesPendientes").GetInt32());
            var tramo = fila.GetProperty("tramoAbiertoDesde");
            if (n % 3 == 0)
            {
                Assert.Equal(new DateTimeOffset(2029, 2, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(n), tramo.GetDateTimeOffset());
            }
            else
            {
                Assert.Equal(JsonValueKind.Null, tramo.ValueKind);
            }
        }

        // La segunda página tiene filas con y sin tramo abierto y con refacciones pendientes distintas.
        Assert.Contains(esperado.Skip(50), n => n % 3 == 0);
        Assert.Contains(esperado.Skip(50), n => n % 3 != 0);
        Assert.True(esperado.Skip(50).Select(n => n % 10).Distinct().Count() > 1);

        var pausadas = await LeerAsync(e, Ruta(1, "&estado=pausada"), token);
        Assert.Equal((Base / 2) - 1, pausadas.GetProperty("total").GetInt32());
    }
}
