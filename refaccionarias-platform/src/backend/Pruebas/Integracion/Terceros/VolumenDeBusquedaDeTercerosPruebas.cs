using System.Diagnostics;
using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-1040 (SPEC-TER-001 §14.9; NFR-REN-01 como referencia de regresión, no como aceptación): lista y búsqueda de terceros y unidades con volumen.
/// Solo con <c>PLATAFORMA_VOLUMEN_TER=1</c>; no corre en la CI normal. Volumen supuesto, dato ficticio: 200,000 terceros de una empresa (50,000 con dos contactos con teléfono),
/// 100,000 unidades, y una segunda empresa de ruido con 20,000 terceros y 10,000 unidades con los mismos nombres, identificadores y teléfonos.
/// Meta: mediana de cinco corridas (tras una de calentamiento) de cada consulta ≤ 1 s y ningún plan que recorra una tabla completa.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeBusquedaDeTercerosPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Terceros = 200_000;
    private const int ConContactos = 50_000;
    private const int Unidades = 100_000;
    private const int TercerosDeRuido = 20_000;
    private const int UnidadesDeRuido = 10_000;
    private const int ConPorcentaje = 7;
    private const int Muestras = 5;
    private const int MetaEnMs = 1_000;

    private static readonly string Empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
    private static readonly string Ruido = $"UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')";

    [FactDeVolumenTer(Timeout = 580_000)]
    public async Task IT_1040_la_lista_y_la_busqueda_de_terceros_y_unidades_con_volumen_no_cruzan_empresas_y_tardan_a_lo_sumo_un_segundo()
    {
        var total = Stopwatch.StartNew();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin");
        await PoblarAsync(e);
        // La primera lista crea el «público en general» de la empresa.
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/ter/terceros", admin)).Estado);
        salida.WriteLine($"Carga: {total.Elapsed.TotalSeconds:F0} s");

        // Terceros propios: los sembrados, los siete con «%» y el público en general.
        const int Propios = Terceros + ConPorcentaje + 1;
        var lentas = new List<string>();

        async Task<RespuestaHttp> MedirAsync(string ruta, int esperados, int tope)
        {
            var calentamiento = await e.ObtenerAsync(ruta, admin);
            Assert.True(calentamiento.Estado == HttpStatusCode.OK, calentamiento.Texto);
            var tiempos = new List<long>();
            var ultima = calentamiento;
            for (var i = 0; i < Muestras; i++)
            {
                var reloj = Stopwatch.StartNew();
                ultima = await e.ObtenerAsync(ruta, admin);
                reloj.Stop();
                Assert.True(ultima.Estado == HttpStatusCode.OK, ultima.Texto);
                tiempos.Add(reloj.ElapsedMilliseconds);
            }

            tiempos.Sort();
            var mediana = tiempos[Muestras / 2];
            var filas = ultima.Cuerpo.GetProperty("datos").GetArrayLength();
            salida.WriteLine($"MEDIDA {ruta}: mediana {mediana} ms ({string.Join('/', tiempos)}), filas {filas}, total {ultima.Cuerpo.GetProperty("total").GetInt32()}");
            Assert.Equal(esperados, ultima.Cuerpo.GetProperty("total").GetInt32());
            Assert.True(filas <= tope, $"{ruta}: {filas} filas con tope {tope}");
            Assert.DoesNotContain("Ajen", ultima.Texto, StringComparison.Ordinal);
            if (mediana > MetaEnMs)
            {
                lentas.Add($"{ruta}: {mediana} ms");
            }

            return ultima;
        }

        const string T = "/api/v1/ter/terceros";
        _ = await MedirAsync($"{T}?q=Talleres%20Ficticios%200042", 20, 50);
        _ = await MedirAsync($"{T}?q=Ficticios%20000123", 1, 50);
        _ = await MedirAsync($"{T}?q=FIC000123456", 1, 50);
        _ = await MedirAsync($"{T}?q=5500012345", 1, 50);
        _ = await MedirAsync($"{T}?rol=proveedor", Terceros / 10, 50);
        _ = await MedirAsync($"{T}?rol=proveedor&q=Ficticios%200001", 10, 50);
        var profunda = await MedirAsync($"{T}?pagina=100&tamano=50", Propios, 50);
        Assert.Equal(50, profunda.Cuerpo.GetProperty("datos").GetArrayLength());

        // Tope de página (M2): pedir 100,000 filas de una búsqueda con 1,000 coincidencias trae 200.
        var tope = await MedirAsync($"{T}?q=Ficticios%20001&tamano=100000", 1_000, 200);
        Assert.Equal(200, tope.Cuerpo.GetProperty("datos").GetArrayLength());

        // El comodín se busca tal cual (M3) y un contacto inactivo no cuenta (M4).
        _ = await MedirAsync($"{T}?q=%25", ConPorcentaje, 50);
        _ = await MedirAsync($"{T}?q=9990000001", 0, 50);

        var unidad = await MedirAsync("/api/v1/ter/unidades?q=ECO-000123", 1, 50);
        Assert.Equal("ECO-000123", unidad.Cuerpo.GetProperty("datos")[0].GetProperty("identificador").GetString());
        _ = await MedirAsync("/api/v1/ter/unidades?q=ficticia%20000456", 1, 50);

        // Duplicados de un tercero con gemelo en la otra empresa (mismo identificador y teléfono).
        var id = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ter_tercero WHERE empresa_id = {Empresa} AND identificador_fiscal = 'FIC000000123'");
        var rutaDuplicados = $"{T}/{id}/duplicados";
        var tiemposDeDuplicados = new List<long>();
        var duplicados = await e.ObtenerAsync(rutaDuplicados, admin);
        for (var i = 0; i < Muestras; i++)
        {
            var reloj = Stopwatch.StartNew();
            duplicados = await e.ObtenerAsync(rutaDuplicados, admin);
            tiemposDeDuplicados.Add(reloj.ElapsedMilliseconds);
            Assert.True(duplicados.Estado == HttpStatusCode.OK, duplicados.Texto);
        }

        tiemposDeDuplicados.Sort();
        var coincidencias = duplicados.Cuerpo.GetProperty("coincidencias").EnumerateArray().ToList();
        salida.WriteLine($"MEDIDA {T}/{{id}}/duplicados: mediana {tiemposDeDuplicados[Muestras / 2]} ms ({string.Join('/', tiemposDeDuplicados)}), coincidencias {coincidencias.Count}");
        Assert.DoesNotContain("Ajen", duplicados.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(coincidencias, c => c.GetProperty("tercero").GetProperty("id").GetString() == id);
        if (tiemposDeDuplicados[Muestras / 2] > MetaEnMs)
        {
            lentas.Add($"{rutaDuplicados}: {tiemposDeDuplicados[Muestras / 2]} ms");
        }

        var recorren = await PlanesAsync(e, id);
        Assert.True(lentas.Count == 0 && recorren.Count == 0, $"Más de {MetaEnMs} ms: {string.Join("; ", lentas)}. Recorren la tabla: {string.Join("; ", recorren)}");
    }

    /// <summary><c>EXPLAIN</c> de las consultas que hace el producto (las mismas condiciones); devuelve las que recorren una tabla completa.</summary>
    private async Task<List<string>> PlanesAsync(EscenarioDeSesion e, string id)
    {
        var telefonos = "EXISTS (SELECT 1 FROM ter_contacto c WHERE c.tercero_id = t.id AND c.activo = 1 AND (c.telefono LIKE '%Q%' OR c.telefono_alterno LIKE '%Q%'))";
        string Terceros(string q, string qn) =>
            $"t.empresa_id = {Empresa} AND (t.nombre LIKE '%{q}%' OR t.nombre_comercial LIKE '%{q}%' OR t.identificador_fiscal LIKE '%{q}%' OR t.nombre_busqueda LIKE '%{qn}%' OR "
            + telefonos.Replace("Q", q, StringComparison.Ordinal) + ")";
        var rol = "EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.rol = 'proveedor')";
        const string Pagina = " ORDER BY t.nombre, t.id LIMIT 50";
        const string UnidadesDe = "FROM ter_unidad u JOIN ter_unidad_propietario p ON p.unidad_id = u.id AND p.hasta IS NULL ";
        var filtroDeUnidades = $"u.empresa_id = {Empresa} AND u.estado = 'activa' AND (u.identificador LIKE '%ECO-000123%' OR u.descripcion LIKE '%ECO-000123%')";
        var consultas = new (string Nombre, string Sql)[]
        {
            ("nombre inicio, conteo", "SELECT COUNT(*) FROM ter_tercero t WHERE " + Terceros("Talleres Ficticios 0042", "talleres ficticios 0042")),
            ("nombre inicio, página", "SELECT t.id FROM ter_tercero t WHERE " + Terceros("Talleres Ficticios 0042", "talleres ficticios 0042") + Pagina),
            ("nombre mitad, conteo", "SELECT COUNT(*) FROM ter_tercero t WHERE " + Terceros("Ficticios 000123", "ficticios 000123")),
            ("RFC, conteo", "SELECT COUNT(*) FROM ter_tercero t WHERE " + Terceros("FIC000123456", "fic000123456")),
            ("teléfono, conteo", "SELECT COUNT(*) FROM ter_tercero t WHERE " + Terceros("5500012345", "5500012345")),
            ("rol, conteo", $"SELECT COUNT(*) FROM ter_tercero t WHERE t.empresa_id = {Empresa} AND {rol}"),
            ("rol, página", $"SELECT t.id FROM ter_tercero t WHERE t.empresa_id = {Empresa} AND {rol}{Pagina}"),
            ("lista, conteo", $"SELECT COUNT(*) FROM ter_tercero t WHERE t.empresa_id = {Empresa}"),
            ("lista, página 100", $"SELECT t.id FROM ter_tercero t WHERE t.empresa_id = {Empresa} ORDER BY t.nombre, t.id LIMIT 50 OFFSET 4950"),
            ("unidades, conteo", $"SELECT COUNT(*) {UnidadesDe}WHERE {filtroDeUnidades}"),
            ("unidades, página", $"SELECT u.id {UnidadesDe}JOIN ter_tipo_unidad tu ON tu.id = u.tipo_unidad_id JOIN ter_tercero t ON t.id = p.tercero_id WHERE {filtroDeUnidades} ORDER BY u.identificador, u.id LIMIT 50"),
            ("duplicados, RFC", $"SELECT id FROM ter_tercero WHERE empresa_id = {Empresa} AND identificador_fiscal_clave = 'FIC000000123'"),
            ("duplicados, teléfono", $"SELECT DISTINCT tercero_id FROM ter_contacto WHERE empresa_id = {Empresa} AND activo = 1 AND (telefono = '5500000123' OR telefono_alterno = '5500000123')"),
            ("duplicados, nombre", $"SELECT id, nombre_busqueda FROM ter_tercero WHERE empresa_id = {Empresa} AND longitud_busqueda BETWEEN (SELECT longitud_busqueda - 1 FROM ter_tercero WHERE id = UUID_TO_BIN('{id}')) AND (SELECT longitud_busqueda + 1 FROM ter_tercero WHERE id = UUID_TO_BIN('{id}')) LIMIT 20000"),
        };

        var recorren = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var (nombre, sql) in consultas)
        {
            await using var orden = new MySqlCommand("EXPLAIN " + sql, conexion) { CommandTimeout = 120 };
            await using var lector = await orden.ExecuteReaderAsync();
            var filas = new List<string>();
            while (await lector.ReadAsync())
            {
                string Campo(string columna) => Convert.ToString(lector.GetValue(lector.GetOrdinal(columna)), CultureInfo.InvariantCulture) is { Length: > 0 } v ? v : "-";
                filas.Add($"{Campo("table")}:{Campo("type")}:{Campo("key")}:{Campo("rows")}");
                if (Campo("type") == "ALL")
                {
                    recorren.Add($"{nombre} ({Campo("table")})");
                }
            }

            salida.WriteLine($"PLAN {nombre}: {string.Join(" | ", filas)}");
        }

        return recorren;
    }

    private static async Task PoblarAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        async Task SqlAsync(string sql)
        {
            await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 300 };
            _ = await orden.ExecuteNonQueryAsync();
        }

        await SqlAsync("SET foreign_key_checks = 0");
        await SqlAsync("CREATE TEMPORARY TABLE numeros_ter (i INT NOT NULL PRIMARY KEY)");
        await SqlAsync(
            "INSERT INTO numeros_ter (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + $"SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= {Terceros}");

        const string Nombre = "CONCAT(ELT(1 + MOD(i, 5), 'Transportes', 'Refacciones', 'Autobuses', 'Fletes', 'Talleres'), ' Ficticios ', LPAD(i, 6, '0'))";
        // La empresa propia (marca «t») y la de ruido (marca «r», con los mismos datos y el nombre terminado en «Ajeno»).
        foreach (var (empresa, marca, sufijo, cuantos, cuantasUnidades) in new[]
        {
            (Empresa, "t", "", Terceros, Unidades),
            (Ruido, "r", " Ajeno", TercerosDeRuido, UnidadesDeRuido),
        })
        {
            var tercero = $"UNHEX(MD5(CONCAT('{marca}', i)))";
            await SqlAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, identificador_fiscal, identificador_fiscal_clave, nombre_busqueda, creado_en) "
                + $"SELECT {tercero}, {empresa}, 'moral', CONCAT({Nombre}, '{sufijo}'), CONCAT('FIC', LPAD(i, 9, '0')), CONCAT('FIC', LPAD(i, 9, '0')), LOWER(CONCAT({Nombre}, '{sufijo}')), UTC_TIMESTAMP(3) "
                + $"FROM numeros_ter WHERE i <= {cuantos}");
            await SqlAsync(
                "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('{marca}c', i))), {empresa}, {tercero}, 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM numeros_ter WHERE i <= {cuantos}");
            await SqlAsync(
                "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('{marca}p', i))), {empresa}, {tercero}, 'proveedor', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM numeros_ter WHERE i <= {cuantos} AND MOD(i, 10) = 0");
            foreach (var (clave, lada, principal) in new[] { ("a", "55", 1), ("b", "33", 0) })
            {
                await SqlAsync(
                    "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, es_principal, creado_en) "
                    + $"SELECT UNHEX(MD5(CONCAT('{marca}{clave}', i))), {empresa}, {tercero}, 'Contacto Ficticio', CONCAT('{lada}', LPAD(i, 8, '0')), {principal}, UTC_TIMESTAMP(3) "
                    + $"FROM numeros_ter WHERE i <= {Math.Min(ConContactos, cuantos)}");
            }

            await SqlAsync(
                "INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES "
                + $"(UNHEX(MD5('{marca}tipo')), {empresa}, 'VOL', 'Tipo ficticio', 'kilometros', UTC_TIMESTAMP(3))");
            await SqlAsync(
                "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('{marca}u', i))), {empresa}, UNHEX(MD5('{marca}tipo')), CONCAT('ECO-', LPAD(i, 6, '0')), CONCAT('Unidad ficticia ', LPAD(i, 6, '0'), '{sufijo}'), 'kilometros', UTC_TIMESTAMP(3) "
                + $"FROM numeros_ter WHERE i <= {cuantasUnidades}");
            await SqlAsync(
                "INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('{marca}o', i))), {empresa}, UNHEX(MD5(CONCAT('{marca}u', i))), {tercero}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM numeros_ter WHERE i <= {cuantasUnidades}");
        }

        await SqlAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('pct', i))), {Empresa}, 'moral', CONCAT('Oferta 10% Ficticia ', i), CONCAT('oferta 10% ficticia ', i), UTC_TIMESTAMP(3) FROM numeros_ter WHERE i <= {ConPorcentaje}");
        await SqlAsync(
            "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, activo, creado_en) "
            + $"VALUES (UNHEX(MD5('inactivo')), {Empresa}, UNHEX(MD5('t60001')), 'Contacto Inactivo', '9990000001', 0, UTC_TIMESTAMP(3))");
        await SqlAsync("SET foreign_key_checks = 1");
        await SqlAsync("ANALYZE TABLE ter_tercero, ter_tercero_rol, ter_contacto, ter_unidad, ter_unidad_propietario");

        Assert.Equal(Terceros + ConPorcentaje, await e.ContarAsync("ter_tercero", $"empresa_id = {Empresa}"));
        Assert.Equal(TercerosDeRuido, await e.ContarAsync("ter_tercero", $"empresa_id = {Ruido}"));
        Assert.Equal(Unidades, await e.ContarAsync("ter_unidad", $"empresa_id = {Empresa}"));
    }
}

/// <summary>Un <c>Fact</c> que sale como omitido si no se pide la medición con <c>PLATAFORMA_VOLUMEN_TER=1</c>.</summary>
public sealed class FactDeVolumenTerAttribute : FactAttribute
{
    public FactDeVolumenTerAttribute()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_TER") != "1")
        {
            Skip = "Medición de volumen: solo con PLATAFORMA_VOLUMEN_TER=1.";
        }
    }
}
