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
/// IT-1040 e IT-1079 (SPEC-TER-001 §14.9; NFR-REN-01 como referencia de regresión): lista y búsqueda de terceros y unidades con volumen.
/// Solo con <c>PLATAFORMA_VOLUMEN_TER=1</c>; no corre en la CI normal. Volumen supuesto, dato ficticio: terceros de una empresa (un cuarto con dos contactos con teléfono),
/// unidades en la mitad, y una segunda empresa de ruido con la décima parte y los mismos nombres, identificadores y teléfonos.
/// Con 50,000 la mediana de cinco corridas (tras una de calentamiento) de cada consulta debe ser ≤ 1 s (bloquea). Con 200,000 los tiempos solo se anotan
/// (informativa); los resultados y los planes se comprueban igual en los dos tamaños. Cada tamaño se corre por separado (≤ 10 min cada uno).
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeBusquedaDeTercerosPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    /// <summary>Tamaño de la siembra: la empresa propia y la de ruido, con la misma proporción.</summary>
    internal sealed record Tamano(int Terceros)
    {
        public int ConContactos => Terceros / 4;

        public int Unidades => Terceros / 2;

        public int TercerosDeRuido => Terceros / 10;

        public int UnidadesDeRuido => Terceros / 20;

        /// <summary>El número del tercero cuyo identificador se busca: los seis dígitos 123456 no existen con 50,000.</summary>
        public int RfcBuscado => Terceros >= 123_456 ? 123_456 : 12_345;

        /// <summary>El tercero sin contactos sembrados al que se le pone el contacto inactivo.</summary>
        public int ConContactoInactivo => ConContactos + 10_001;
    }

    private const int ConPorcentaje = 7;
    private const int Muestras = 5;
    private const int MetaEnMs = 1_000;

    private static readonly string Empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
    private static readonly string Ruido = $"UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')";

    [FactDeVolumenTer(Timeout = 580_000)]
    public Task IT_1079_con_50000_terceros_cada_consulta_es_correcta_no_cruza_empresas_y_tarda_a_lo_sumo_un_segundo() => MedirConAsync(new Tamano(50_000), exigeTiempo: true);

    [FactDeVolumenTer(Timeout = 580_000)]
    public Task IT_1079_con_200000_terceros_los_resultados_son_correctos_y_los_tiempos_se_anotan() => MedirConAsync(new Tamano(200_000), exigeTiempo: false);

    private async Task MedirConAsync(Tamano tamano, bool exigeTiempo)
    {
        var total = Stopwatch.StartNew();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin");
        await PoblarAsync(e, tamano);
        // La primera lista crea el «público en general» de la empresa.
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/ter/terceros", admin)).Estado);
        salida.WriteLine($"Carga de {tamano.Terceros} terceros: {total.Elapsed.TotalSeconds:F0} s");

        // Terceros propios: los sembrados, los siete con «%» y el público en general.
        var propios = tamano.Terceros + ConPorcentaje + 1;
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
        _ = await MedirAsync($"{T}?q=FIC{tamano.RfcBuscado:D9}", 1, 50);
        _ = await MedirAsync($"{T}?q=5500012345", 1, 50);
        _ = await MedirAsync($"{T}?rol=proveedor", tamano.Terceros / 10, 50);
        _ = await MedirAsync($"{T}?rol=proveedor&q=Ficticios%200001", 10, 50);
        // Lo que piden los selectores de cliente (taller/recepcion.ts).
        _ = await MedirAsync($"{T}?rol=cliente&q=Talleres%20Ficticios%200042", 20, 50);
        _ = await MedirAsync($"{T}?rol=cliente&q=5500012345", 1, 50);
        var profunda = await MedirAsync($"{T}?pagina=100&tamano=50", propios, 50);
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
        // Contra la siembra: la misma palabra (i mod 5 = 123 mod 5) y un solo dígito distinto de 000123.
        var parecidos = Enumerable.Range(1, tamano.Terceros)
            .Where(i => i % 5 == 123 % 5 && i.ToString("D6", CultureInfo.InvariantCulture).Zip("000123").Count(p => p.First != p.Second) == 1)
            .Select(i => $"'FIC{i:D9}'");
        var esperados = await IdsAsync(e, $"SELECT BIN_TO_UUID(id) FROM ter_tercero WHERE empresa_id = {Empresa} AND identificador_fiscal IN ({string.Join(',', parecidos)})");
        Assert.Equal(esperados.Order(StringComparer.Ordinal).ToList(), coincidencias.Select(c => c.GetProperty("tercero").GetProperty("id").GetString()!).Order(StringComparer.Ordinal).ToList());
        if (tiemposDeDuplicados[Muestras / 2] > MetaEnMs)
        {
            lentas.Add($"{rutaDuplicados}: {tiemposDeDuplicados[Muestras / 2]} ms");
        }

        var recorren = await PlanesAsync(e, id);
        salida.WriteLine($"Sobre {MetaEnMs} ms: {(lentas.Count == 0 ? "ninguna" : string.Join("; ", lentas))}");
        Assert.True(recorren.Count == 0, $"Recorren la tabla: {string.Join("; ", recorren)}");
        Assert.True(!exigeTiempo || lentas.Count == 0, $"Más de {MetaEnMs} ms: {string.Join("; ", lentas)}");
    }

    private static async Task<List<string>> IdsAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand(sql, conexion);
        await using var lector = await orden.ExecuteReaderAsync();
        var ids = new List<string>();
        while (await lector.ReadAsync())
        {
            ids.Add(lector.GetString(0));
        }

        return ids;
    }

    /// <summary><c>EXPLAIN</c> de las consultas que hace el producto (las mismas condiciones); devuelve las que recorren una tabla completa.</summary>
    private async Task<List<string>> PlanesAsync(EscenarioDeSesion e, string id)
    {
        var telefonos = $"t.id IN (SELECT c.tercero_id FROM ter_contacto c WHERE c.empresa_id = {Empresa} AND c.activo = 1 AND (c.telefono LIKE '%Q%' OR c.telefono_alterno LIKE '%Q%'))";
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
            ("rol cliente y teléfono, conteo", "SELECT COUNT(*) FROM ter_tercero t WHERE " + Terceros("5500012345", "5500012345") + " AND EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.rol = 'cliente')"),
            ("rol, conteo", $"SELECT COUNT(*) FROM ter_tercero t WHERE t.empresa_id = {Empresa} AND {rol}"),
            ("rol, página", $"SELECT t.id FROM ter_tercero t WHERE t.empresa_id = {Empresa} AND {rol}{Pagina}"),
            ("lista, conteo", $"SELECT COUNT(*) FROM ter_tercero t WHERE t.empresa_id = {Empresa}"),
            ("lista, página 100", $"SELECT t.id FROM ter_tercero t WHERE t.empresa_id = {Empresa} ORDER BY t.nombre, t.id LIMIT 50 OFFSET 4950"),
            ("unidades, conteo", $"SELECT COUNT(*) {UnidadesDe}WHERE {filtroDeUnidades}"),
            ("unidades, página", $"SELECT u.id {UnidadesDe}JOIN ter_tipo_unidad tu ON tu.id = u.tipo_unidad_id JOIN ter_tercero t ON t.id = p.tercero_id WHERE {filtroDeUnidades} ORDER BY u.identificador, u.id LIMIT 50"),
            ("duplicados, RFC", $"SELECT id FROM ter_tercero WHERE empresa_id = {Empresa} AND identificador_fiscal_clave = 'FIC000000123'"),
            ("duplicados, teléfono", $"SELECT DISTINCT tercero_id FROM ter_contacto WHERE empresa_id = {Empresa} AND activo = 1 AND (telefono = '5500000123' OR telefono_alterno = '5500000123')"),
            // El nombre del tercero buscado mide 23 caracteres: el primer lote y uno siguiente.
            ("duplicados, nombre", $"SELECT id, longitud_busqueda, nombre_busqueda FROM ter_tercero WHERE empresa_id = {Empresa} AND longitud_busqueda <= 24 AND (longitud_busqueda > 22 OR (longitud_busqueda = 22 AND id > UUID_TO_BIN('00000000-0000-0000-0000-000000000000'))) ORDER BY longitud_busqueda, id LIMIT 5000"),
            ("duplicados, nombre, lote siguiente", $"SELECT id, longitud_busqueda, nombre_busqueda FROM ter_tercero WHERE empresa_id = {Empresa} AND longitud_busqueda <= 24 AND (longitud_busqueda > 23 OR (longitud_busqueda = 23 AND id > UUID_TO_BIN('{id}'))) ORDER BY longitud_busqueda, id LIMIT 5000"),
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

    internal static async Task PoblarAsync(EscenarioDeSesion e, Tamano tamano)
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
            + $"SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= {tamano.Terceros}");

        const string Nombre = "CONCAT(ELT(1 + MOD(i, 5), 'Transportes', 'Refacciones', 'Autobuses', 'Fletes', 'Talleres'), ' Ficticios ', LPAD(i, 6, '0'))";
        // La empresa propia (marca «t») y la de ruido (marca «r», con los mismos datos y el nombre terminado en «Ajeno»).
        foreach (var (empresa, marca, sufijo, cuantos, cuantasUnidades) in new[]
        {
            (Empresa, "t", "", tamano.Terceros, tamano.Unidades),
            (Ruido, "r", " Ajeno", tamano.TercerosDeRuido, tamano.UnidadesDeRuido),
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
                    + $"FROM numeros_ter WHERE i <= {Math.Min(tamano.ConContactos, cuantos)}");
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
            + $"VALUES (UNHEX(MD5('inactivo')), {Empresa}, UNHEX(MD5('t{tamano.ConContactoInactivo}')), 'Contacto Inactivo', '9990000001', 0, UTC_TIMESTAMP(3))");
        await SqlAsync("SET foreign_key_checks = 1");
        await SqlAsync("ANALYZE TABLE ter_tercero, ter_tercero_rol, ter_contacto, ter_unidad, ter_unidad_propietario");

        Assert.Equal(tamano.Terceros + ConPorcentaje, await e.ContarAsync("ter_tercero", $"empresa_id = {Empresa}"));
        Assert.Equal(tamano.TercerosDeRuido, await e.ContarAsync("ter_tercero", $"empresa_id = {Ruido}"));
        Assert.Equal(tamano.Unidades, await e.ContarAsync("ter_unidad", $"empresa_id = {Empresa}"));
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
