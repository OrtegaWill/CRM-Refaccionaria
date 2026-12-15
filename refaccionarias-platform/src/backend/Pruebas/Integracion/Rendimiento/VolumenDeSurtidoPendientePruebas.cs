using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Taller;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Rendimiento;

/// <summary>
/// IT-671 (pendiente de IT-523): volumen del GET de surtido pendiente de Taller con 300 órdenes de 10 refacciones cada una (3 000 líneas), sembradas por SQL. Mide la mediana de tiempo
/// (menos de 1 s), que el número de consultas no crezca con las órdenes, el orden estable de las páginas y el aislamiento por sucursal. Literales propios (L4); datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeSurtidoPendientePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/tal/surtido-pendiente";
    private const int Ordenes = 300;
    private const int LineasPorOrden = 10;
    private const int OrdenesDeOtraSucursal = 5;

    private static readonly string Digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    private static string Numeros(int tope) => $"(SELECT a.d + 10 * b.d + 100 * c.d AS n FROM {Digitos} a, {Digitos} b, {Digitos} c WHERE a.d + 10 * b.d + 100 * c.d < {tope}) x";

    private static string IdDeOrden(string n) => $"UNHEX(LPAD(HEX({n}), 32, '0'))";

    private static async Task<(EscenarioDeSesion E, string Almacenista)> SembrarAsync(MySqlDesechable mysql, string migraciones)
    {
        var e = await EscenarioTaller.CrearAsync(mysql, migraciones);
        _ = await EscenarioTaller.MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar"]);
        var token = await e.TokenDeAsync("almacenista");
        var emp = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var empresaAjena = $"UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')";
        string Orden(string empresa, string sucursal, string idExpr, string tabla, string desplazamiento) =>
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, motivo_ingreso, asesor_id, creado_en) "
            + $"SELECT {idExpr}, {empresa}, UUID_TO_BIN('{sucursal}'), 'V', {desplazamiento} + n, CONCAT('V', {desplazamiento} + n), 'autorizada', UTC_TIMESTAMP(3), "
            + "UNHEX(REPLACE(UUID(), '-', '')), CONCAT('Cliente de volumen ', n), UNHEX(REPLACE(UUID(), '-', '')), UNHEX(REPLACE(UUID(), '-', '')), CONCAT('SUR-', n), 'Unidad de volumen', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), "
            + $"UTC_TIMESTAMP(3) FROM {tabla}";
        // Cada tabla deriva de la misma serie de números; las líneas toman k de los dígitos.
        var propias = Numeros(Ordenes);
        var ajenas = Numeros(OrdenesDeOtraSucursal);
        var s = EscenarioDeSesion.SucursalId.ToString();
        var otra = EscenarioDeSesion.OtraSucursalId.ToString();
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + Orden(emp, s, IdDeOrden("(100000 + n)"), propias, "2000") + "; "
            + Orden(emp, otra, IdDeOrden("(900000 + n)"), ajenas, "9000") + "; "
            + Orden(empresaAjena, s, IdDeOrden("(950000 + n)"), ajenas, "9500") + "; "
            + LineasSql(emp, s, 100000, propias) + "; "
            + LineasSql(emp, otra, 900000, ajenas) + "; "
            + LineasSql(empresaAjena, s, 950000, ajenas) + "; "
            + SolicitudesSql(emp, s, 100000, propias) + "; "
            + "SET FOREIGN_KEY_CHECKS = 1");
        return (e, token);
    }

    /// <summary>Solicita el surtido de las líneas con k múltiplo de 3 (1 200) con una fecha que no sigue al identificador, para que perder el ORDER BY cambie el resultado.</summary>
    private static string SolicitudesSql(string emp, string sucursal, int desplazamiento, string numeros) =>
        "INSERT INTO tal_linea_surtido (id, empresa_id, sucursal_id, orden_id, solicitada_en, creado_en) "
        + $"SELECT UNHEX(LPAD(HEX(({desplazamiento} + n) * 100 + k), 32, '0')), {emp}, UUID_TO_BIN('{sucursal}'), UNHEX(LPAD(HEX({desplazamiento} + n), 32, '0')), "
        + "TIMESTAMP('2030-01-01 00:00:00') + INTERVAL ((n * 37 + k * 11) % 997) MINUTE, UTC_TIMESTAMP(3) "
        + $"FROM {numeros} JOIN (SELECT d AS k FROM {Digitos} dd WHERE d % 3 = 0) kk ON 1 = 1";

    private static string LineasSql(string emp, string sucursal, int desplazamiento, string numeros) =>
        "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
        + "cantidad_presupuestada, cantidad_autorizada, estado, creado_en) "
        + $"SELECT UNHEX(LPAD(HEX(({desplazamiento} + n) * 100 + k), 32, '0')), {emp}, UUID_TO_BIN('{sucursal}'), UNHEX(LPAD(HEX({desplazamiento} + n), 32, '0')), k + 1, UNHEX(REPLACE(UUID(), '-', '')), 'refaccion', "
        + "UNHEX(REPLACE(UUID(), '-', '')), CONCAT('REF-', n, '-', k), CONCAT('Refacción ficticia ', n, '-', k), 'H87', 'Pieza', 0, 2, 2, 'autorizada', UTC_TIMESTAMP(3) "
        + $"FROM {numeros} JOIN (SELECT d AS k FROM {Digitos} dd) kk ON 1 = 1";

    private static List<string> Lineas(JsonElement cuerpo) =>
        [.. cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("lineaId").GetString()!)];

    [Fact(Timeout = 280_000)]
    public async Task NFR_PRO_04_con_300_ordenes_de_10_refacciones_el_surtido_pendiente_responde_en_menos_de_1_s_con_consultas_fijas_orden_estable_y_sin_otra_sucursal()
    {
        var (e, token) = await SembrarAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = e;
        Assert.Equal((Ordenes + 2 * OrdenesDeOtraSucursal) * LineasPorOrden, await e.ContarAsync("tal_orden_linea"));

        // Aislamiento y total: solo las 3 000 líneas de la sucursal de la sesión.
        var primera = await e.ObtenerAsync(Ruta + "?pagina=1&tamano=50", token);
        Assert.True(primera.Estado == HttpStatusCode.OK, primera.Texto);
        Assert.Equal(Ordenes * LineasPorOrden, primera.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(50, primera.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.All(primera.Cuerpo.GetProperty("datos").EnumerateArray(), x => Assert.StartsWith("V2", x.GetProperty("folio").GetString()!, StringComparison.Ordinal)); // ni V9 de otra sucursal ni de otra empresa
        Assert.True(true);

        // Orden estable y páginas sin repeticiones ni huecos.
        var ids1 = Lineas(primera.Cuerpo);
        var otraVez = await e.ObtenerAsync(Ruta + "?pagina=1&tamano=50", token);
        Assert.Equal(ids1, Lineas(otraVez.Cuerpo));
        var segunda = await e.ObtenerAsync(Ruta + "?pagina=2&tamano=50", token);
        var ids2 = Lineas(segunda.Cuerpo);
        Assert.Empty(ids1.Intersect(ids2));
        var enUnaSola = Lineas((await e.ObtenerAsync(Ruta + "?pagina=1&tamano=100", token)).Cuerpo);
        Assert.Equal(ids1.Concat(ids2).ToList(), enUnaSola);

        // Orden de las 3 000 líneas: primero las solicitadas por fecha (n * 37 + k * 11 mod 997) e identificador y después las sin solicitar por identificador (n, k).
        var todas = new List<(int N, int K)>();
        for (var pagina = 1; pagina <= 30; pagina++)
        {
            var r = await e.ObtenerAsync($"{Ruta}?pagina={pagina}&tamano=100", token);
            Assert.Equal(100, r.Cuerpo.GetProperty("datos").GetArrayLength());
            todas.AddRange(r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()!.Split('-')).Select(c => (int.Parse(c[1]), int.Parse(c[2]))));
        }

        var esperado = Enumerable.Range(0, Ordenes).SelectMany(n => Enumerable.Range(0, LineasPorOrden).Select(k => (N: n, K: k)))
            .OrderBy(x => x.K % 3 == 0 ? 0 : 1).ThenBy(x => x.K % 3 == 0 ? (x.N * 37 + x.K * 11) % 997 : 0).ThenBy(x => x.N).ThenBy(x => x.K).ToList();
        Assert.Equal(esperado, todas);
        var ultima = await e.ObtenerAsync(Ruta + "?pagina=60&tamano=50", token);
        Assert.Equal(50, ultima.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Empty((await e.ObtenerAsync(Ruta + "?pagina=61&tamano=50", token)).Cuerpo.GetProperty("datos").EnumerateArray());

        // Tiempo: mediana de 3 por debajo de 1 s.
        var tiempos = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            var reloj = Stopwatch.StartNew();
            Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta + "?pagina=1&tamano=50", token)).Estado);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        var mediana = tiempos.OrderBy(t => t).ElementAt(1);
        Assert.True(mediana < 1000, $"La mediana fue de {mediana:0} ms ({string.Join(", ", tiempos.Select(t => t.ToString("0")))}).");

        // Consultas: no proporcionales a las órdenes de la página.
        Task<int> ConsultasAsync(string consulta) => OrdenesDeLaPeticion.ContarAsync(e.Cadena, async () => Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(consulta, token)).Estado));
        var con100 = await ConsultasAsync(Ruta + "?pagina=1&tamano=100");
        var con5 = await ConsultasAsync(Ruta + "?pagina=1&tamano=5");
        Assert.True(con100 <= con5 + 1, $"Con 100 renglones hizo {con100} consultas y con 5, {con5}.");
        Assert.True(con100 < 20, $"Hizo {con100} consultas por página.");
    }
}
