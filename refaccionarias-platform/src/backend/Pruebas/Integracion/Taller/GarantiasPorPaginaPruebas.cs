using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1206 (SPEC-TAL-004 §6.1 punto 10; AC-TAL-20): <c>GET /tal/garantias</c> hace un número fijo de consultas por página, con una unidad distinta y real por garantía, sin cambiar la
/// respuesta. El tiempo solo se mide y se anota. Siembra por SQL, literales propios (L4) y datos ficticios.
/// </summary>
public sealed class GarantiasPorPaginaPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/tal/garantias";
    private const int Total = 240;
    private const int EnOtraSucursal = 5;

    private const string Digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    private static string Numeros(int desde, int hasta) =>
        $"(SELECT a.d + 10 * b.d + 100 * c.d AS n FROM {Digitos} a, {Digitos} b, {Digitos} c WHERE a.d + 10 * b.d + 100 * c.d >= {desde} AND a.d + 10 * b.d + 100 * c.d < {hasta}) x";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string IdSql(string expresion) => $"UNHEX(LPAD(HEX({expresion}), 32, '0'))";

    private static string IdTexto(long numero) => Guid.ParseExact(numero.ToString("x32", CultureInfo.InvariantCulture), "N").ToString();

    /// <summary>Órdenes, líneas y garantías con identificador <c>base + n</c>. Límite de uso 500 en todas; una de cada diez vencida por fecha; <c>desde</c> se repite para exigir el desempate.</summary>
    private static string[] Garantias(Guid sucursal, long orden, long linea, long garantia, string numeros, string prefijo, string unidad)
    {
        var empresa = Bin(EscenarioDeSesion.EmpresaId);
        var suc = Bin(sucursal);
        return
        [
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, "
            + "motivo_ingreso, asesor_id, entregada_en, creado_en) "
            + $"SELECT {IdSql($"{orden} + n")}, {empresa}, {suc}, '{prefijo}', 1000 + n, CONCAT('{prefijo}', 1000 + n), 'entregada', UTC_TIMESTAMP(3), {IdSql("7000000 + n")}, 'Cliente ficticio', {unidad}, "
            + $"{IdSql("8000000")}, CONCAT('LOTE-', n), 'Unidad ficticia', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM {numeros}",
            "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
            + "cantidad_presupuestada, cantidad_autorizada, estado, creado_en) "
            + $"SELECT {IdSql($"{linea} + n")}, {empresa}, {suc}, {IdSql($"{orden} + n")}, 1, {IdSql("8100000")}, 'mano_obra', {IdSql("8200000")}, CONCAT('REF-', n), 'Trabajo ficticio', 'H87', 'Pieza', 0, 1, 1, "
            + $"'autorizada', UTC_TIMESTAMP(3) FROM {numeros}",
            "INSERT INTO tal_garantia (id, empresa_id, sucursal_id, orden_id, orden_linea_id, unidad_id, tipo, desde, vigente_hasta_fecha, uso_inicial, vigente_hasta_uso, creado_en) "
            + $"SELECT {IdSql($"{garantia} + n")}, {empresa}, {suc}, {IdSql($"{orden} + n")}, {IdSql($"{linea} + n")}, {unidad}, 'mano_obra', DATE '2026-01-01' + INTERVAL (n % 20) DAY, "
            + $"IF(n % 10 = 0, DATE '2000-01-01', DATE '2099-12-31'), 100, 500, UTC_TIMESTAMP(3) FROM {numeros}",
        ];
    }

    /// <summary>Unidades reales copiadas de la del mundo, cada una con su propietario vigente. Lectura según <c>n % 3</c>: debajo del límite, encima y sin lectura.</summary>
    private static string[] Unidades(string unidadBase, string cliente) =>
    [
        "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, estado, creado_en) "
        + $"SELECT {IdSql("9000000 + n")}, u.empresa_id, u.tipo_unidad_id, CONCAT('IT1206-', n), u.descripcion, u.medida_uso, CASE n % 3 WHEN 0 THEN 100 WHEN 1 THEN 900 END, u.estado, u.creado_en "
        + $"FROM ter_unidad u, {Numeros(0, Total)} WHERE u.id = UUID_TO_BIN('{unidadBase}')",
        "INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, creado_en) "
        + $"SELECT {IdSql("9500000 + n")}, {Bin(EscenarioDeSesion.EmpresaId)}, {IdSql("9000000 + n")}, UUID_TO_BIN('{cliente}'), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM {Numeros(0, Total)}",
    ];

    private static bool Activa(int n) => n % 10 != 0 && n % 3 != 1;

    private static string? Motivo(int n) => n % 10 == 0 ? "fecha" : n % 3 == 1 ? "uso" : null;

    private static List<string> Ids(JsonElement pagina) => [.. pagina.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("id").GetString()!)];

    private static async Task<JsonElement> LeerAsync(EscenarioDeSesion e, string ruta, string token)
    {
        var r = await e.ObtenerAsync(ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo;
    }

    private async Task MedirAsync(EscenarioDeSesion e, string nombre, string extra, string token)
    {
        Task<int> ConsultasAsync(int tamano) =>
            OrdenesDeLaPeticion.ContarAsync(e.Cadena, async () => Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}?tamano={tamano}{extra}", token)).Estado));

        var con50 = await ConsultasAsync(50);
        var con5 = await ConsultasAsync(5);
        var tiempos = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            _ = await LeerAsync(e, $"{Ruta}?tamano=50{extra}", token);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        salida.WriteLine(string.Create(
            CultureInfo.InvariantCulture, $"IT-1206 {nombre}: {con50} consultas con 50 y {con5} con 5; mediana {tiempos.OrderBy(t => t).ElementAt(2):0} ms"));
        Assert.True(Math.Abs(con50 - con5) <= 1, $"{nombre}: con 50 renglones hizo {con50} consultas y con 5, {con5}.");
        Assert.True(con50 < 30, $"{nombre}: hizo {con50} consultas por página (tope 30).");
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_TAL_20_garantias_de_240_unidades_consultas_fijas_por_pagina_y_la_misma_respuesta()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var unidad = IdSql("9000000 + n");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + string.Join("; ", [
                .. Unidades(m.Unidad, m.Cliente),
                .. Garantias(EscenarioDeSesion.SucursalId, 100_000, 200_000, 300_000, Numeros(0, Total), "G", unidad),
                // Las mismas unidades (la 0 entre ellas) en otra sucursal: ni se listan ni cuentan.
                .. Garantias(EscenarioDeSesion.OtraSucursalId, 400_000, 500_000, 600_000, Numeros(0, EnOtraSucursal), "X", unidad),
            ])
            + "; SET FOREIGN_KEY_CHECKS = 1");
        Assert.Equal(Total + EnOtraSucursal, await e.ContarAsync("tal_garantia"));

        // Orden propio de la prueba: desde descendente y, a igualdad, identificador descendente.
        var orden = Enumerable.Range(0, Total).OrderByDescending(n => n % 20).ThenByDescending(n => n).ToList();
        string[] Esperados(IEnumerable<int> numeros) => [.. numeros.Select(n => IdTexto(300_000 + n))];

        var primera = await LeerAsync(e, $"{Ruta}?pagina=1&tamano=50", m.Lector);
        var segunda = await LeerAsync(e, $"{Ruta}?pagina=2&tamano=50", m.Lector);
        Assert.Equal(Total, primera.GetProperty("total").GetInt32());
        Assert.Equal(Total, segunda.GetProperty("total").GetInt32());
        Assert.Equal(Esperados(orden.Take(50)), Ids(primera));
        Assert.Equal(Esperados(orden.Skip(50).Take(50)), Ids(segunda));

        // Activa y motivo de cada una: lectura debajo, encima, sin lectura y vencida por fecha.
        var todas = new List<JsonElement>();
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            todas.AddRange((await LeerAsync(e, $"{Ruta}?pagina={pagina}&tamano=100", m.Lector)).GetProperty("datos").EnumerateArray());
        }

        Assert.Equal(
            orden.Select(n => (Id: IdTexto(300_000 + n), Activa: Activa(n), Motivo: Motivo(n))).ToList(),
            todas.Select(g => (Id: g.GetProperty("id").GetString()!, Activa: g.GetProperty("activa").GetBoolean(),
                Motivo: g.TryGetProperty("motivoInactiva", out var x) ? x.GetString() : null)).ToList());

        var activas = await LeerAsync(e, $"{Ruta}?activas=true&tamano=100", m.Lector);
        var inactivas = await LeerAsync(e, $"{Ruta}?activas=false&tamano=100", m.Lector);
        Assert.Equal(Enumerable.Range(0, Total).Count(Activa), activas.GetProperty("total").GetInt32());
        Assert.Equal(Enumerable.Range(0, Total).Count(n => !Activa(n)), inactivas.GetProperty("total").GetInt32());
        Assert.All(activas.GetProperty("datos").EnumerateArray(), g => Assert.True(g.GetProperty("activa").GetBoolean()));
        Assert.All(inactivas.GetProperty("datos").EnumerateArray(), g => Assert.False(g.GetProperty("activa").GetBoolean()));

        var deUnidad = await LeerAsync(e, $"{Ruta}?unidadId={IdTexto(9_000_000)}", m.Lector);
        Assert.Equal(1, deUnidad.GetProperty("total").GetInt32());
        Assert.Equal(Esperados([0]), Ids(deUnidad));

        await MedirAsync(e, "sin filtro", string.Empty, m.Lector);
        await MedirAsync(e, "activas=true", "&activas=true", m.Lector);
    }
}
