using System.Diagnostics;
using System.Globalization;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Crm;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-070, SPEC-CRM-001 §6.1 (meta de tiempo del cierre): el índice de <c>ven/0007</c> sobre <c>ven_cotizacion</c>. La primera prueba corre siempre; la de volumen solo con
/// <c>PLATAFORMA_VOLUMEN_CIERRES=1</c> (no en la CI) y mide antes (sin el índice) y después sobre las mismas 200,000 cotizaciones del supuesto de §6.1 punto 13. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeCierresPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeCrm(mysql)
{
    private const string Indice = "ix_ven_cotizacion_empresa_id_sucursal_id_estado_actualizado_en";

    [Fact(Timeout = 180_000)]
    public async Task SPEC_CRM_001_el_indice_del_cierre_queda_por_empresa_sucursal_estado_y_actualizacion()
    {
        using var e = await EscenarioAsync();

        var columnas = await e.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics "
            + $"WHERE table_schema = DATABASE() AND table_name = 'ven_cotizacion' AND index_name = '{Indice}'");

        Assert.Equal("empresa_id,sucursal_id,estado,actualizado_en", columnas);
    }

    [Fact(Timeout = 570_000)]
    public async Task NFR_CRM_volumen_el_cierre_de_cotizaciones_mejora_con_el_indice()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_CIERRES") != "1")
        {
            return;
        }

        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var supervisor = await EscenarioCrm.UsuarioAsync(e, "supervisorvol", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear, EscenarioCrm.CotizacionTodas);
        var (modelo, _) = await e.CotizarAsync(m, supervisor.Token);
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= 200");

        // La misma distribución que VolumenDeCrmPruebas: 3,000 abiertas; el resto, convertidas o vencidas en los últimos 30 días.
        await e.EjecutarAsync(
            "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, unidad_id, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, "
            + "impuestos, total, perdida_motivo_id, perdida_comentario, observaciones, huella, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version) "
            + "SELECT UNHEX(MD5(CONCAT('c', n.i))), t.empresa_id, t.sucursal_id, t.folio_serie, 1000 + n.i, CONCAT('V-', n.i), t.cliente_id, t.cliente_nombre, NULL, "
            + "CASE WHEN n.i % 67 = 0 THEN 'abierta' WHEN n.i % 2 = 0 THEN 'convertida' ELSE 'vencida' END, "
            + "CASE WHEN n.i % 67 = 0 THEN DATE_ADD(UTC_DATE(), INTERVAL n.i % 10 DAY) ELSE DATE_SUB(UTC_DATE(), INTERVAL 1 + n.i % 30 DAY) END, "
            + "t.moneda, t.precios_con_impuesto, t.subtotal, t.descuento_total, t.impuestos, t.total, NULL, NULL, NULL, SHA2(CONCAT('h', n.i), 256), t.creado_en, t.creado_por, NULL, "
            + "DATE_SUB(UTC_TIMESTAMP(3), INTERVAL n.i % 30 DAY), NULL, 1 FROM ven_cotizacion t JOIN numeros_prueba n ON n.i <= 200000 WHERE t.id = UUID_TO_BIN('" + modelo + "')");

        var donde = $"empresa_id = {empresa} AND sucursal_id = {sucursal}";
        var consultas = new (string Nombre, string Sql)[]
        {
            ("convertidas 30 dias", $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND estado = 'convertida' AND actualizado_en >= UTC_TIMESTAMP(3) - INTERVAL 31 DAY AND actualizado_en < UTC_TIMESTAMP(3)"),
            ("convertidas 7 dias", $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND estado = 'convertida' AND actualizado_en >= UTC_TIMESTAMP(3) - INTERVAL 7 DAY AND actualizado_en < UTC_TIMESTAMP(3)"),
            ("perdidas 30 dias", $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND estado = 'perdida' AND actualizado_en >= UTC_TIMESTAMP(3) - INTERVAL 31 DAY AND vigente_hasta >= UTC_DATE() - INTERVAL 31 DAY AND (actualizado_en < UTC_TIMESTAMP(3) OR vigente_hasta <= UTC_DATE())"),
            ("vencidas 30 dias", $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND (estado = 'vencida' OR (estado = 'abierta' AND vigente_hasta < UTC_DATE())) AND vigente_hasta >= UTC_DATE() - INTERVAL 31 DAY AND vigente_hasta <= UTC_DATE()"),
            ("abiertas", $"SELECT id FROM ven_cotizacion WHERE {donde} AND estado = 'abierta' AND vigente_hasta >= UTC_DATE() ORDER BY vigente_hasta, id LIMIT 50"),
            ("lista por estado", $"SELECT id FROM ven_cotizacion WHERE {donde} AND estado = 'convertida' ORDER BY creado_en DESC, id DESC LIMIT 50"),
        };
        var rutas = new[]
        {
            $"/api/v1/crm/indicadores?desde={e.Dia(-29)}&hasta={e.Dia(0)}",
            $"/api/v1/crm/indicadores?desde={e.Dia(-6)}&hasta={e.Dia(0)}",
        };

        async Task<Dictionary<string, double>> MedirAsync(string momento)
        {
            await e.EjecutarAsync("ANALYZE TABLE ven_cotizacion");
            var medidas = new Dictionary<string, double>();
            await using var conexion = new MySqlConnection(e.Cadena);
            await conexion.OpenAsync();
            foreach (var (nombre, sql) in consultas)
            {
                var tiempos = new List<double>();
                for (var i = 0; i < 7; i++)
                {
                    var reloj = Stopwatch.StartNew();
                    await using var orden = new MySqlCommand(sql, conexion);
                    await orden.ExecuteScalarAsync();
                    tiempos.Add(reloj.Elapsed.TotalMilliseconds);
                }

                medidas[nombre] = Mediana(tiempos);
                await using var explicar = new MySqlCommand("EXPLAIN ANALYZE " + sql, conexion);
                var plan = Convert.ToString(await explicar.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
                salida.WriteLine(FormattableString.Invariant($"{momento} | {nombre}: {medidas[nombre]:F1} ms\n{plan}"));
            }

            foreach (var ruta in rutas)
            {
                var tiempos = new List<double>();
                for (var i = 0; i < 7; i++)
                {
                    var reloj = Stopwatch.StartNew();
                    var r = await e.ObtenerAsync(ruta, supervisor.Token);
                    tiempos.Add(reloj.Elapsed.TotalMilliseconds);
                    Assert.True(r.Estado == System.Net.HttpStatusCode.OK, r.Texto);
                }

                medidas[ruta] = Mediana(tiempos);
                salida.WriteLine(FormattableString.Invariant($"{momento} | {ruta}: {medidas[ruta]:F1} ms"));
            }

            return medidas;
        }

        var crearIndice = await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "ven", "0007_indice_de_cierre_de_cotizaciones.sql"));
        async Task<(Dictionary<string, double> Antes, Dictionary<string, double> Despues)> CompararAsync(string reparto)
        {
            await e.EjecutarAsync($"ALTER TABLE ven_cotizacion DROP INDEX {Indice}");
            var antes = await MedirAsync(reparto + " ANTES");
            await e.EjecutarAsync(crearIndice);
            var despues = await MedirAsync(reparto + " DESPUES");
            foreach (var (nombre, valor) in antes)
            {
                salida.WriteLine(FormattableString.Invariant($"RESUMEN {reparto} {nombre}: {valor:F1} -> {despues[nombre]:F1} ms"));
            }

            return (antes, despues);
        }

        // El supuesto de §6.1 punto 13: todo el historial cae en 30 dias, asi que el mes entero no es selectivo y el optimizador puede no usar el indice.
        var unMes = await CompararAsync("historial de 30 dias");

        // Lo que costaria si se le obligara a usarlo (solo informativo: la consulta de VEN no lleva sugerencia de indice).
        var forzada = consultas[0].Sql.Replace("FROM ven_cotizacion WHERE", $"FROM ven_cotizacion FORCE INDEX ({Indice}) WHERE", StringComparison.Ordinal);
        salida.WriteLine("FORZADA convertidas 30 dias: " + await e.ConsultarEscalarAsync<string>("EXPLAIN ANALYZE " + forzada));

        // El mismo volumen repartido en dos anios, como se acumula un historial: el mes consultado es una parte pequena.
        await e.EjecutarAsync(
            "UPDATE ven_cotizacion SET actualizado_en = DATE_SUB(UTC_TIMESTAMP(3), INTERVAL CRC32(folio) % 720 DAY), "
            + "vigente_hasta = IF(estado = 'abierta', vigente_hasta, DATE_SUB(UTC_DATE(), INTERVAL 1 + CRC32(folio) % 720 DAY))");
        var dosAnios = await CompararAsync("historial de 2 anios");

        Assert.True(unMes.Despues["convertidas 7 dias"] < unMes.Antes["convertidas 7 dias"] / 2, "El indice no mejora el cierre de una semana.");
        Assert.True(dosAnios.Despues["convertidas 30 dias"] < dosAnios.Antes["convertidas 30 dias"] / 2, "El indice no mejora el cierre del mes con historial.");
    }

    private static double Mediana(List<double> tiempos) => tiempos.Order().ElementAt(tiempos.Count / 2);
}
