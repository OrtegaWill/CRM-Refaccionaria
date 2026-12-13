using System.Diagnostics;
using System.Globalization;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// SPEC-CRM-001 §6.1 punto 13: volumen supuesto (para medir, no dato del cliente). Se enciende con <c>PLATAFORMA_VOLUMEN_CRM=1</c> y no corre en la CI (como VolumenDeReportesPruebas).
/// 500,000 interacciones, 300,000 tareas (2,000 abiertas), 200,000 cotizaciones (3,000 abiertas) y 30 usuarios de reparto. Metas: pendientes 300 ms; listas y sección del historial 500 ms;
/// indicadores de un mes 2 s; ninguna consulta recorre una tabla completa.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeCrmPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeCrm(mysql)
{
    private static async Task<List<string>> ExplainAsync(string cadena, string consulta)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand("EXPLAIN " + consulta, conexion);
        await using var lector = await orden.ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add($"{lector.GetString(lector.GetOrdinal("table"))}:{(lector.IsDBNull(lector.GetOrdinal("type")) ? "-" : lector.GetString(lector.GetOrdinal("type")))}:{(lector.IsDBNull(lector.GetOrdinal("key")) ? "-" : lector.GetString(lector.GetOrdinal("key")))}:{(lector.IsDBNull(lector.GetOrdinal("rows")) ? "-" : Convert.ToString(lector.GetValue(lector.GetOrdinal("rows")), CultureInfo.InvariantCulture))}");
        }

        return filas;
    }

    private const int Muestras = 5;

    // F-1: la aplicación corre con el reloj fijo de la prueba; la siembra y las consultas usan ese mismo día y no el de la base.
    private static string Fijar(EscenarioDeSesion e, string sql) =>
        sql.Replace("UTC_DATE()", $"'{e.Dia(0)}'", StringComparison.Ordinal)
            .Replace("UTC_TIMESTAMP(3)", $"'{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'", StringComparison.Ordinal);

    /// <summary>F-2: una petición de calentamiento sin medir y la mediana de cinco; la meta se compara con la mediana.</summary>
    private async Task<(long Ms, RespuestaHttp R)> MedirAsync(EscenarioDeSesion e, string ruta, string token)
    {
        var calentamiento = await e.ObtenerAsync(ruta, token);
        Assert.Equal(System.Net.HttpStatusCode.OK, calentamiento.Estado);
        var tiempos = new List<long>();
        RespuestaHttp ultima = calentamiento;
        for (var i = 0; i < Muestras; i++)
        {
            var reloj = Stopwatch.StartNew();
            ultima = await e.ObtenerAsync(ruta, token);
            reloj.Stop();
            Assert.Equal(System.Net.HttpStatusCode.OK, ultima.Estado);
            tiempos.Add(reloj.ElapsedMilliseconds);
        }

        tiempos.Sort();
        salida.WriteLine($"{ruta}: mediana {tiempos[Muestras / 2]} ms, peor {tiempos[^1]} ms ({string.Join("/", tiempos)})");
        return (tiempos[Muestras / 2], ultima);
    }

    private static int TotalDeSeccion(RespuestaHttp r, string modulo) =>
        r.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("modulo").GetString() == modulo).GetProperty("total").GetInt32();

    [Fact(Timeout = 3_000_000)]
    public async Task NFR_CRM_volumen_pendientes_listas_historial_e_indicadores_dentro_de_sus_metas_y_sin_recorrer_tablas_completas()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_CRM") != "1")
        {
            return;
        }

        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var supervisor = await e.UsuarioAsync("supervisorvol", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear, EscenarioCrm.CotizacionTodas);
        var (modelo, _) = await e.CotizarAsync(m, supervisor.Token);
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var usuario = $"UUID_TO_BIN('{supervisor.Id}')";
        var cliente = $"UUID_TO_BIN('{m.Cliente}')";
        // El cliente que se abre tiene 5,000 interacciones, tareas y cotizaciones (SPEC-CRM-001 §6.1 punto 13); el resto del volumen es de otro.
        var resto = $"UUID_TO_BIN('{await e.TerceroOkAsync(m.T.Admin, "Cliente Resto")}')";
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= 500000");

        // 200,000 cotizaciones clonadas de la real: 3,000 abiertas; el resto, convertidas o vencidas en los últimos 30 días.
        await e.EjecutarAsync(Fijar(e,
            "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, unidad_id, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, "
            + "impuestos, total, perdida_motivo_id, perdida_comentario, observaciones, huella, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version) "
            + "SELECT UNHEX(MD5(CONCAT('c', n.i))), t.empresa_id, t.sucursal_id, t.folio_serie, 1000 + n.i, CONCAT('V-', n.i), IF(n.i <= 5000, t.cliente_id, " + resto + "), t.cliente_nombre, NULL, "
            + "CASE WHEN n.i % 67 = 0 THEN 'abierta' WHEN n.i % 2 = 0 THEN 'convertida' ELSE 'vencida' END, "
            + "CASE WHEN n.i % 67 = 0 THEN DATE_ADD(UTC_DATE(), INTERVAL n.i % 10 DAY) ELSE DATE_SUB(UTC_DATE(), INTERVAL 1 + n.i % 30 DAY) END, "
            + "t.moneda, t.precios_con_impuesto, t.subtotal, t.descuento_total, t.impuestos, t.total, NULL, NULL, NULL, SHA2(CONCAT('h', n.i), 256), t.creado_en, t.creado_por, NULL, "
            + "DATE_SUB(UTC_TIMESTAMP(3), INTERVAL n.i % 30 DAY), NULL, 1 FROM ven_cotizacion t JOIN numeros_prueba n ON n.i <= 200000 WHERE t.id = UUID_TO_BIN('" + modelo + "')"));
        await e.EjecutarAsync(Fijar(e,
            "INSERT INTO crm_interaccion (id, empresa_id, sucursal_id, tercero_id, contacto_id, tipo, momento, resumen, relacionado_tipo, relacionado_id, relacionado_folio, creado_en, creado_por, dispositivo_id) "
            + $"SELECT UNHEX(MD5(CONCAT('i', n.i))), {empresa}, {sucursal}, IF(n.i <= 5000, {cliente}, {resto}), NULL, 'nota', DATE_SUB(UTC_TIMESTAMP(3), INTERVAL n.i MINUTE), CONCAT('Nota de volumen ', n.i), "
            + "CASE WHEN n.i % 5 = 0 THEN 'ven.cotizacion' END, CASE WHEN n.i % 5 = 0 THEN UNHEX(MD5(CONCAT('c', n.i % 200000 + 1))) END, CASE WHEN n.i % 5 = 0 THEN CONCAT('V-', n.i % 200000 + 1) END, "
            + $"UTC_TIMESTAMP(3), {usuario}, NULL FROM numeros_prueba n"));
        await e.EjecutarAsync(Fijar(e,
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, resultado, cerrada_en, cerrada_por, origen, creado_en, creado_por, version) "
            + $"SELECT UNHEX(MD5(CONCAT('t', n.i))), {empresa}, {sucursal}, IF(n.i <= 5000, {cliente}, {resto}), CONCAT('Tarea de volumen ', n.i), {usuario}, "
            + "CASE WHEN n.i <= 2000 THEN DATE_ADD(UTC_DATE(), INTERVAL n.i % 9 - 3 DAY) ELSE DATE_SUB(UTC_DATE(), INTERVAL 30 DAY) END, CASE WHEN n.i <= 2000 THEN 'abierta' ELSE 'cerrada' END, "
            + $"CASE WHEN n.i > 2000 THEN 'Hecho' END, CASE WHEN n.i > 2000 THEN UTC_TIMESTAMP(3) END, NULL, 'manual', UTC_TIMESTAMP(3), {usuario}, 1 FROM numeros_prueba n WHERE n.i <= 300000"));
        await e.EjecutarAsync("ANALYZE TABLE ven_cotizacion, crm_interaccion, crm_tarea");

        // F-1: lo sembrado debe caer en la ventana del reloj de la aplicación (30 nov), no en la del día real en que se corre.
        Assert.Equal(1112, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM crm_tarea WHERE estado = 'abierta' AND fecha_compromiso <= '{e.Dia(1)}'"));
        Assert.Equal(597, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'abierta' AND vigente_hasta >= '{e.Dia(0)}' AND vigente_hasta <= '{e.Dia(1)}'"));

        var pendientes = await MedirAsync(e, "/api/v1/crm/pendientes", supervisor.Token);
        var seguimiento = await MedirAsync(e, "/api/v1/crm/seguimiento?vista=abiertos&tamano=50", supervisor.Token);
        var tareas = await MedirAsync(e, "/api/v1/crm/tareas?alcance=equipo", supervisor.Token);
        var historial = await MedirAsync(e, $"/api/v1/ter/terceros/{m.Cliente}/historial", supervisor.Token);
        var indicadores = await MedirAsync(e, $"/api/v1/crm/indicadores?desde={e.Dia(-29)}&hasta={e.Dia(0)}", supervisor.Token);

        // IT-318: el historial completo suma sus secciones; se mide además la segunda llamada (sin arranque en frío) y cada sección por separado con ?modulo= (la meta es por sección).
        var segunda = await MedirAsync(e, $"/api/v1/ter/terceros/{m.Cliente}/historial", supervisor.Token);
        var seccionCrm = await MedirAsync(e, $"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=crm", supervisor.Token);
        var seccionVen = await MedirAsync(e, $"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=ven", supervisor.Token);
        Assert.Equal(10_000, TotalDeSeccion(seccionCrm.R, "crm"));

        // La lista de interacciones del tercero (Interacciones.ListarAsync) no filtra por sucursal: es una lista, meta 500 ms.
        var interacciones = await MedirAsync(e, $"/api/v1/crm/interacciones?terceroId={m.Cliente}", supervisor.Token);
        Assert.Equal(5_000, interacciones.R.Cuerpo.GetProperty("total").GetInt32());
        var interaccionesSegunda = await MedirAsync(e, $"/api/v1/crm/interacciones?terceroId={m.Cliente}", supervisor.Token);

        // Las mismas condiciones que HistorialDeSeguimiento (sin rango de fechas): conteo por tabla y primera página de cada rama.
        var delCliente = $"empresa_id = {empresa} AND sucursal_id = {sucursal} AND tercero_id = {cliente}";
        var sinSucursal = $"empresa_id = {empresa} AND tercero_id = {cliente}";
        const string PorTercero = "ix_crm_interaccion_tercero";
        const string PorSucursal = "ix_crm_interaccion_tercero_sucursal";
        const string DeTarea = "ix_crm_tarea_tercero";
        var delTercero = new (string Tabla, string[] Indices, bool Ordenada, string Consulta)[]
        {
            ("crm_interaccion", [PorSucursal], false, $"SELECT COUNT(*) FROM crm_interaccion WHERE {delCliente}"),
            ("crm_tarea", [DeTarea], false, $"SELECT COUNT(*) FROM crm_tarea WHERE {delCliente}"),
            ("crm_interaccion", [PorSucursal, PorTercero], true, $"SELECT id, resumen FROM crm_interaccion WHERE {delCliente} ORDER BY momento DESC, id DESC LIMIT 20"),
            ("crm_tarea", [DeTarea], true, $"SELECT id, asunto FROM crm_tarea WHERE {delCliente} ORDER BY creado_en DESC, id DESC LIMIT 20"),
            ("crm_interaccion", [PorTercero, PorSucursal], false, $"SELECT COUNT(*) FROM crm_interaccion WHERE {sinSucursal}"),
            ("crm_interaccion", [PorTercero], true, $"SELECT id, resumen FROM crm_interaccion WHERE {sinSucursal} ORDER BY momento DESC, id DESC LIMIT 20"),
        };
        var planes = new List<(string Tabla, string[] Indices, bool Ordenada, string[] Fila, string Analisis)>();
        foreach (var (tabla, indices, ordenada, consulta) in delTercero)
        {
            var plan = await ExplainAsync(e.Cadena, consulta);
            var analisis = await e.ConsultarEscalarAsync<string>("EXPLAIN ANALYZE " + consulta);
            salida.WriteLine("EXPLAIN tercero: " + string.Join(" | ", plan) + " <- " + consulta);
            salida.WriteLine("ANALYZE tercero: " + analisis);
            planes.Add((tabla, indices, ordenada, plan.Single().Split(':'), analisis!));
        }

        var hoy = e.Dia(0);
        var consultas = new[]
        {
            $"SELECT COUNT(*) FROM ven_cotizacion WHERE empresa_id = {empresa} AND sucursal_id = {sucursal} AND estado = 'abierta' AND vigente_hasta >= '{hoy}' AND vigente_hasta <= '{e.Dia(1)}'",
            $"SELECT id FROM crm_tarea WHERE empresa_id = {empresa} AND sucursal_id = {sucursal} AND responsable_id = {usuario} AND estado = 'abierta' AND fecha_compromiso <= '{e.Dia(1)}' ORDER BY fecha_compromiso, id LIMIT 5",
            $"SELECT COUNT(*) FROM crm_interaccion WHERE empresa_id = {empresa} AND relacionado_tipo = 'ven.cotizacion' AND relacionado_id = UNHEX(MD5('c5'))",
            $"SELECT COUNT(*) FROM ven_cotizacion WHERE empresa_id = {empresa} AND sucursal_id = {sucursal} AND estado = 'convertida' AND actualizado_en >= UTC_TIMESTAMP(3) - INTERVAL 30 DAY AND actualizado_en < UTC_TIMESTAMP(3)",
        };
        foreach (var consulta in consultas.Select(c => Fijar(e, c)))
        {
            var plan = await ExplainAsync(e.Cadena, consulta);
            salida.WriteLine("EXPLAIN: " + string.Join(" | ", plan) + " <- " + consulta[..Math.Min(90, consulta.Length)].ToString(CultureInfo.InvariantCulture));
            Assert.DoesNotContain(plan, f => f.Split(':')[1] == "ALL");
        }

        // El cierre de convertidas no tiene índice por actualizado_en: se deja escrito lo que cuesta.
        salida.WriteLine("ANALYZE: " + await e.ConsultarEscalarAsync<string>("EXPLAIN ANALYZE " + Fijar(e, consultas[^1])));

        // IT-318: primero lo que demuestra el índice (cada sección, segunda llamada y plan); después, las metas originales sin cambios.
        Assert.True(segunda.Ms <= 500, $"historial, segunda llamada {segunda.Ms} ms");
        Assert.True(seccionCrm.Ms <= 500, $"sección crm del historial {seccionCrm.Ms} ms");
        Assert.True(seccionVen.Ms <= 500, $"sección ven del historial {seccionVen.Ms} ms");
        Assert.True(interacciones.Ms <= 500, $"lista de interacciones del tercero {interacciones.Ms} ms");
        Assert.True(interaccionesSegunda.Ms <= 500, $"lista de interacciones del tercero, segunda llamada {interaccionesSegunda.Ms} ms");
        Assert.All(planes, p =>
        {
            Assert.Equal(p.Tabla, p.Fila[0]);
            Assert.Contains(p.Fila[2], p.Indices);

            // La página sale en el orden del índice: ordenar aparte las miles de filas del tercero es la regresión que hay que ver.
            if (p.Ordenada)
            {
                Assert.DoesNotContain("Sort", p.Analisis, StringComparison.Ordinal);
            }
        });

        Assert.True(pendientes.Ms <= 300, $"pendientes {pendientes.Ms} ms");
        Assert.True(seguimiento.Ms <= 500, $"seguimiento {seguimiento.Ms} ms");
        Assert.True(tareas.Ms <= 500, $"tareas {tareas.Ms} ms");
        Assert.True(historial.Ms <= 500, $"historial {historial.Ms} ms");
        Assert.True(indicadores.Ms <= 2000, $"indicadores {indicadores.Ms} ms");
    }
}
