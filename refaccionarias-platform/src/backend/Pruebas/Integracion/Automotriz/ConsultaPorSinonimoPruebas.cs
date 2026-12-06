using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// IT-363 (C3, P-13): la consulta por sinónimo de la búsqueda de mostrador usa índices y devuelve lo mismo que la forma anterior (<c>IN … OR … IN</c>), que aquí
/// queda escrita a mano como oráculo. BR-AUT-003 y BR-AUT-004 no cambian. Datos inventados; los normalizados se escriben a mano.
/// </summary>
public sealed class ConsultaPorSinonimoPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private static readonly Guid Ajena = EscenarioDeSesion.OtraEmpresaId;

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_001_y_BR_AUT_003_por_sinonimo_salen_los_mismos_vinculos_que_con_la_forma_anterior()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var unidad = await e.UnidadAsync(await e.AdminAutAsync());
        var tipoA = await e.TipoParteAsync("ta", "tipo", false);
        var tipoB = await e.TipoParteAsync("tb", "tipo", false);
        var tipoC = await e.TipoParteAsync("tc", "tipo", false);
        var parteA1 = await e.ParteAsync("PRB-A1", "PRBA1", tipoA, Empresa);
        var parteA2 = await e.ParteAsync("PRB-A2", "PRBA2", tipoA);
        var parteAAjena = await e.ParteAsync("PRB-A3", "PRBA3", tipoA, Ajena);
        var parteB = await e.ParteAsync("PRB-B1", "PRBB1", tipoB, Empresa);
        var parteC = await e.ParteAsync("PRB-C1", "PRBC1", tipoC, Empresa);

        var a1 = await ConceptoAsync(e, unidad, "PRB-1", Empresa);
        var a2 = await ConceptoAsync(e, unidad, "PRB-2", Empresa);
        var b = await ConceptoAsync(e, unidad, "PRB-3", Empresa);
        var c = await ConceptoAsync(e, unidad, "PRB-4", Empresa);
        var oculto = await ConceptoAsync(e, unidad, "PRB-5", Empresa);
        var deOtra = await ConceptoAsync(e, unidad, "PRB-6", Ajena);
        await VinculoAsync(e, a1, parteA1, Empresa);
        await VinculoAsync(e, a1, parteA2, Empresa); // Dos vínculos del mismo concepto: salen dos filas, como antes.
        await VinculoAsync(e, a2, parteA2, Empresa);
        await VinculoAsync(e, b, parteB, Empresa);
        await VinculoAsync(e, c, parteC, Empresa);
        await VinculoAsync(e, oculto, parteA1, Empresa, activo: false);
        await VinculoAsync(e, oculto, parteAAjena, Empresa); // Parte de otra empresa: no es visible.
        await VinculoAsync(e, deOtra, parteA1, Ajena);

        await SinonimoAsync(e, "POR TIPO", "PORTIPO", Empresa, tipo: tipoA);
        await SinonimoAsync(e, "POR PARTE", "PORPARTE", Empresa, parte: parteB);
        await SinonimoAsync(e, "DOBLE", "DOBLE", Empresa, tipo: tipoA); // La misma pieza por parte y por tipo: una sola vez por vínculo.
        await SinonimoAsync(e, "DOBLE", "DOBLE", Empresa, parte: parteA1);
        await SinonimoAsync(e, "OTRO", "OTRO", Empresa, tipo: tipoA); // Dos palabras que llevan al mismo tipo.
        await SinonimoAsync(e, "PLATAFORMA", "PLATAFORMA", null, parte: parteA2);
        await SinonimoAsync(e, "APAGADO", "APAGADO", Empresa, tipo: tipoC, activo: false);
        await SinonimoAsync(e, "AJENO", "AJENO", Ajena, tipo: tipoC);
        await SinonimoAsync(e, "PARTEAJENA", "PARTEAJENA", Empresa, parte: parteAAjena);

        var casos = new (string Texto, string[] Terminos, Guid[] Esperados)[]
        {
            ("por tipo", ["POR", "TIPO", "PORTIPO"], [a1, a1, a2]),
            ("por parte", ["POR", "PARTE", "PORPARTE"], [b]),
            ("doble", ["DOBLE"], [a1, a1, a2]),
            ("doble otro", ["DOBLE", "OTRO", "DOBLEOTRO"], [a1, a1, a2]),
            ("plataforma", ["PLATAFORMA"], [a1, a2]),
            ("portipo plataforma", ["PORTIPO", "PLATAFORMA", "PORTIPOPLATAFORMA"], [a1, a1, a2]),
            ("apagado", ["APAGADO"], []),
            ("ajeno", ["AJENO"], []),
            ("parteajena", ["PARTEAJENA"], []),
            ("sin sinonimo", ["SIN", "SINONIMO", "SINSINONIMO"], []),
            ("  ", ["NADA"], []),
        };

        foreach (var (texto, terminos, esperados) in casos)
        {
            var hallados = await PorSinonimoAsync(e, texto);

            Assert.Equal($"{texto}: {Unido(esperados)}", $"{texto}: {Unido(hallados)}");
            Assert.Equal($"{texto}: {Unido(await FormaAnteriorAsync(e, terminos))}", $"{texto}: {Unido(hallados)}");
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_AUT_003_con_mas_vinculos_que_el_tope_salen_mil_distintos_aunque_varios_sinonimos_lleguen_a_los_mismos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var unidad = await e.UnidadAsync(await e.AdminAutAsync());
        var tipoX = await e.TipoParteAsync("tx", "tipo", false);
        var tipoY = await e.TipoParteAsync("ty", "tipo", false);
        await SembrarVolumenAsync(e, unidad, partes: 1_400, tipos: [tipoX, tipoY]); // 700 de cada tipo.
        var una = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM aut_parte_referencia WHERE numero_normalizado = 'VOL000002'");
        await SinonimoAsync(e, "AAA", "AAA", Empresa, tipo: tipoX);
        await SinonimoAsync(e, "BBB", "BBB", Empresa, tipo: tipoX); // El mismo destino que AAA: sus filas repetidas no deben gastar el tope.
        await SinonimoAsync(e, "CCC", "CCC", Empresa, tipo: tipoY);
        await SinonimoAsync(e, "DDD", "DDD", Empresa, parte: Guid.Parse(una!)); // Alcanzada también por su tipo: las dos ramas la cuentan una vez.

        // Cada vínculo tiene su concepto: mil filas son mil conceptos distintos.
        var hallados = await PorSinonimoAsync(e, "aaa bbb ccc ddd");

        Assert.Equal(1000, hallados.Count);
        Assert.Equal(1000, hallados.Distinct().Count());
    }

    [Fact(Timeout = 480_000)]
    public async Task NFR_REN_01_con_cincuenta_mil_vinculos_la_consulta_por_sinonimo_lee_solo_lo_que_el_sinonimo_nombra()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var unidad = await e.UnidadAsync(await e.AdminAutAsync());
        var tipos = new List<Guid>();
        for (var i = 0; i < 100; i++)
        {
            tipos.Add(await e.TipoParteAsync($"tv{i}", "tipo", false));
        }

        var amplio = await e.TipoParteAsync("tamplio", "tipo", false);
        await SembrarVolumenAsync(e, unidad, partes: 50_000, tipos);

        // 20 000 de las 50 000 partes pasan a un tipo amplio: el peor caso de un sinónimo de tipo.
        await e.EjecutarAsync($"UPDATE aut_parte_referencia SET tipo_parte_id = UUID_TO_BIN('{amplio}') WHERE numero_normalizado <= 'VOL020000'");
        var una = Guid.Parse((await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM aut_parte_referencia WHERE numero_normalizado = 'VOL030000'"))!);
        await SinonimoAsync(e, "UNAPARTE", "UNAPARTE", Empresa, parte: una);
        await SinonimoAsync(e, "ANGOSTO", "ANGOSTO", Empresa, tipo: tipos[7]);
        await SinonimoAsync(e, "AMPLIO", "AMPLIO", Empresa, tipo: amplio);
        for (var i = 0; i < 200; i++)
        {
            await SinonimoAsync(e, $"RELLENO{i}", $"RELLENO{i}", Empresa, tipo: tipos[i % 100]);
        }

        await e.EjecutarAsync("ANALYZE TABLE aut_sinonimo, aut_parte_referencia, aut_vinculo_concepto");

        var casos = new (string Nombre, string Termino, int Filas, long MaximoDeVinculos)[]
        {
            ("sin sinónimo", "NOEXISTE", 0, 0),
            ("sinónimo de una parte", "UNAPARTE", 1, 5),
            ("sinónimo de un tipo angosto", "ANGOSTO", 300, 700),
            ("sinónimo de un tipo amplio", "AMPLIO", 1000, 5_000),
        };
        var excesos = new List<string>();
        foreach (var (nombre, termino, filas, maximo) in casos)
        {
            var anterior = Literal(SqlAnterior("@t0"), termino);
            var actual = Literal(ConsultaDeNumeros.SqlPorSinonimo("@t0"), termino);
            var plan = await PlanAsync(e, actual);
            var leidas = VinculosLeidos(plan);
            salida.WriteLine($"=== {nombre}: forma anterior, mediana {await MedianaAsync(e, anterior):0.0} ms\n{await PlanAsync(e, anterior)}");
            salida.WriteLine($"=== {nombre}: forma actual, mediana {await MedianaAsync(e, actual):0.0} ms, {leidas:0} vínculos leídos\n{plan}");

            var hallados = await PorSinonimoAsync(e, termino);

            Assert.Equal(filas, hallados.Count);
            if (leidas > maximo)
            {
                excesos.Add($"{nombre}: {leidas:0} vínculos leídos (máximo {maximo})");
            }

            if (filas < 1000)
            {
                Assert.Equal(Unido(await FormaAnteriorAsync(e, [termino])), Unido(hallados));
            }
        }

        Assert.True(excesos.Count == 0, string.Join("; ", excesos));
    }

    /// <summary>Las filas que el plan ejecutado lee de <c>aut_vinculo_concepto</c> (alias <c>v</c>): filas por vueltas de cada acceso a la tabla; uno nunca ejecutado no suma.</summary>
    private static double VinculosLeidos(string plan)
    {
        var accesos = plan.Split('\n').Where(l => l.Contains(" on v ", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(accesos);
        return accesos.Sum(l => Regex.Match(l, @"actual time=\S+ rows=(?<f>[0-9.e+]+) loops=(?<v>[0-9.e+]+)") is { Success: true } m
            ? double.Parse(m.Groups["f"].Value, CultureInfo.InvariantCulture) * double.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture)
            : l.Contains("never executed", StringComparison.Ordinal) ? 0 : throw new InvalidOperationException("Plan sin medida: " + l));
    }

    private static string Unido(IEnumerable<Guid> ids) => string.Join(",", Ordenado(ids));

    private static string[] Ordenado(IEnumerable<Guid> ids) => [.. ids.Select(i => i.ToString()).Order(StringComparer.Ordinal)];

    private static string SqlAnterior(string lista)
    {
        var origen = $"FROM aut_sinonimo s WHERE (s.empresa_id = @e OR s.empresa_id IS NULL) AND s.activo = 1 AND s.termino_normalizado IN ({lista})";
        return "SELECT v.concepto_id FROM aut_vinculo_concepto v JOIN aut_parte_referencia pr ON pr.id = v.parte_referencia_id AND (pr.empresa_id = @e OR pr.empresa_id IS NULL) "
            + $"WHERE v.empresa_id = @e AND v.activo = 1 AND (pr.id IN (SELECT s.parte_referencia_id {origen}) OR pr.tipo_parte_id IN (SELECT s.tipo_parte_id {origen})) LIMIT 1000";
    }

    private static string Literal(string sql, params string[] terminos)
    {
        for (var i = terminos.Length - 1; i >= 0; i--)
        {
            sql = sql.Replace($"@t{i}", $"'{terminos[i]}'", StringComparison.Ordinal);
        }

        return sql.Replace("@e", $"UUID_TO_BIN('{Empresa}')", StringComparison.Ordinal);
    }

    private static async Task<List<Guid>> FormaAnteriorAsync(EscenarioDeSesion e, string[] terminos) =>
        await FilasAsync(e, Literal(SqlAnterior(string.Join(", ", terminos.Select((_, i) => $"@t{i}"))), terminos));

    private static async Task<List<Guid>> FilasAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand($"SELECT BIN_TO_UUID(x.concepto_id) FROM ({sql}) x", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var filas = new List<Guid>();
        while (await lector.ReadAsync())
        {
            filas.Add(Guid.Parse(Convert.ToString(lector.GetValue(0), CultureInfo.InvariantCulture)!));
        }

        return filas;
    }

    private static async Task<IReadOnlyList<Guid>> PorSinonimoAsync(EscenarioDeSesion e, string texto)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ConsultaDeNumeros>().ConceptosPorSinonimoAsync(Empresa, texto, CancellationToken.None);
    }

    private static async Task<string> PlanAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("EXPLAIN ANALYZE " + sql, conexion);
        return Convert.ToString(await comando.ExecuteScalarAsync(), CultureInfo.InvariantCulture)!;
    }

    private static async Task<double> MedianaAsync(EscenarioDeSesion e, string sql)
    {
        var tiempos = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            _ = await FilasAsync(e, sql);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        tiempos.Sort();
        return tiempos[2];
    }

    private static async Task<Guid> ConceptoAsync(EscenarioDeSesion e, string unidad, string codigo, Guid empresa)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), 'producto', '{codigo}', 'Concepto de prueba', UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task VinculoAsync(EscenarioDeSesion e, Guid concepto, Guid parte, Guid empresa, bool activo = true) =>
        e.EjecutarAsync(
            "INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, activo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{concepto}'), UUID_TO_BIN('{parte}'), 'original', {(activo ? 1 : 0)}, UTC_TIMESTAMP(3))");

    private static Task SinonimoAsync(EscenarioDeSesion e, string termino, string normalizado, Guid? empresa, Guid? tipo = null, Guid? parte = null, bool activo = true)
    {
        static string Id(Guid? g) => g is null ? "NULL" : $"UUID_TO_BIN('{g}')";
        return e.EjecutarAsync(
            "INSERT INTO aut_sinonimo (id, empresa_id, termino, termino_normalizado, tipo_parte_id, parte_referencia_id, activo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Id(empresa)}, '{termino}', '{normalizado}', {Id(tipo)}, {Id(parte)}, {(activo ? 1 : 0)}, UTC_TIMESTAMP(3))");
    }

    /// <summary>Un concepto, una parte de la empresa y su vínculo por número (<c>VOL000001</c> en adelante), repartidos por turno entre los tipos. En bloques, para no cargar el servidor.</summary>
    private static async Task SembrarVolumenAsync(EscenarioDeSesion e, string unidad, int partes, IReadOnlyList<Guid> tipos)
    {
        const int Bloque = 2_000;
        for (var desde = 1; desde <= partes; desde += Bloque)
        {
            var numeros = Enumerable.Range(desde, Math.Min(Bloque, partes - desde + 1)).ToList();
            await e.EjecutarAsync(
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES "
                + string.Join(", ", numeros.Select(i => $"(UNHEX(MD5('c{i}')), UUID_TO_BIN('{Empresa}'), 'producto', 'VOL-C-{i:000000}', 'Producto de volumen', UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3))")));
            await e.EjecutarAsync(
                "INSERT INTO aut_parte_referencia (id, empresa_id, numero, numero_normalizado, descripcion, tipo_parte_id, creado_en) VALUES "
                + string.Join(", ", numeros.Select(i => $"(UNHEX(MD5('p{i}')), UUID_TO_BIN('{Empresa}'), 'VOL-{i:000000}', 'VOL{i:000000}', 'Parte de volumen', UUID_TO_BIN('{tipos[i % tipos.Count]}'), UTC_TIMESTAMP(3))")));
            await e.EjecutarAsync(
                "INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, creado_en) VALUES "
                + string.Join(", ", numeros.Select(i => $"(UNHEX(MD5('v{i}')), UUID_TO_BIN('{Empresa}'), UNHEX(MD5('c{i}')), UNHEX(MD5('p{i}')), 'original', UTC_TIMESTAMP(3))")));
        }
    }
}
