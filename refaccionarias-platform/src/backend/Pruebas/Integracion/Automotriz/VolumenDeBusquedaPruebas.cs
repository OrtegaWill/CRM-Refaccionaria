using System.Diagnostics;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// Volumen (IT-048 criterio 8, SPEC-AUT-001 §5.1 duda 4, NFR-REN-01): 50 000 conceptos, 1 000 000 de aplicaciones, 500 000 referencias cruzadas y 200 000 números alternos;
/// la búsqueda por número, la búsqueda por vehículo, las partes por vehículo y la ficha responden en menos de un segundo. Solo corre con <c>PLATAFORMA_VOLUMEN_AUT=1</c>
/// (la carga tarda minutos y la CI no la necesita). Los datos son ficticios y las tablas auxiliares se borran al terminar.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeBusquedaPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Partes = 50_000;
    private const int Configuraciones = 5_000;
    private const int Aplicaciones = 1_000_000;
    private const int Referencias = 500_000;
    private const int Alternos = 200_000;
    private const int Repeticiones = 15;

    [Fact(Timeout = 1_500_000)]
    public async Task NFR_REN_01_la_busqueda_y_las_partes_por_vehiculo_responden_en_menos_de_un_segundo_con_un_millon_de_aplicaciones()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_AUT") != "1")
        {
            return;
        }

        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.AdminAutAsync("admin", [.. EscenarioAutomotriz.Todos.Concat(EscenarioInventarios.Todos).Distinct()]);
        var unidad = await e.UnidadAsync(admin);
        var empresa = EscenarioDeSesion.EmpresaId;
        var guardia = Stopwatch.StartNew();
        var marca = await e.MarcaAsync("mvol", "Marca de prueba", empresa);
        var tipo = await e.TipoParteAsync("tvol", "tipo", false);

        await e.EjecutarAsync("SET SESSION cte_max_recursion_depth = 2000000");
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync("INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b");

        // 50 000 conceptos y 50 000 partes, con su vínculo y 4 números alternos por concepto (200 000).
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), 'producto', CONCAT('VOL-C-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Partes}");
        await e.EjecutarAsync("CREATE TABLE conceptos_prueba (n INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync("INSERT INTO conceptos_prueba (n, id) SELECT ROW_NUMBER() OVER (ORDER BY codigo), id FROM cat_concepto WHERE codigo LIKE 'VOL-C-%'");

        // Existencia real en INV: el 50 % de los conceptos con saldo en un almacén vendible (el resto, sin saldo), para que la búsqueda ordene y muestre la existencia.
        var almacen = await e.AlmacenAsync(admin);
        await e.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), a.empresa_id, a.sucursal_id, c.id, a.id, 5, 1, 0, UTC_TIMESTAMP(3) FROM conceptos_prueba c JOIN inv_almacen a ON a.id = UUID_TO_BIN('{almacen}') WHERE c.n MOD 2 = 0");
        await e.EjecutarAsync("CREATE TABLE partes_prueba (n INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO aut_parte_referencia (id, empresa_id, numero, numero_normalizado, descripcion, tipo_parte_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), CONCAT('VOL-', LPAD(i, 6, '0')), CONCAT('VOL', LPAD(i, 6, '0')), 'Parte de volumen', UUID_TO_BIN('{tipo}'), UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Partes}");
        await e.EjecutarAsync("INSERT INTO partes_prueba (n, id) SELECT i, id FROM (SELECT p.id, CAST(SUBSTRING(p.numero_normalizado, 4) AS UNSIGNED) AS i FROM aut_parte_referencia p WHERE p.numero_normalizado LIKE 'VOL%') x");
        await e.EjecutarAsync(
            "INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), c.id, p.id, 'original', UTC_TIMESTAMP(3) FROM conceptos_prueba c JOIN partes_prueba p ON p.n = c.n");
        await e.EjecutarAsync(
            "INSERT INTO aut_numero_alterno (id, empresa_id, concepto_id, numero, numero_normalizado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), c.id, CONCAT('ALT-', LPAD(c.n, 6, '0'), '-', j.i), CONCAT('ALT', LPAD(c.n, 6, '0'), j.i), UTC_TIMESTAMP(3) FROM conceptos_prueba c JOIN numeros_prueba j ON j.i <= {Alternos / Partes}");
        salida.WriteLine($"Conceptos, partes, vínculos y alternos: {guardia.Elapsed.TotalSeconds:0.0} s");

        // 5 000 configuraciones (500 modelos por 10 años) y un millón de aplicaciones: 20 configuraciones por parte, 200 partes por configuración.
        await e.EjecutarAsync("CREATE TABLE configs_prueba (n INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO aut_modelo_vehiculo (id, empresa_id, marca_id, clave, nombre, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{marca}'), CONCAT('m', i), CONCAT('Modelo de prueba ', i), UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Configuraciones / 10}");
        await e.EjecutarAsync(
            "INSERT INTO aut_configuracion (id, empresa_id, modelo_id, anio, motor, region, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), m.id, 2010 + a.i, 'Motor de prueba', 'MX', UTC_TIMESTAMP(3) FROM aut_modelo_vehiculo m JOIN numeros_prueba a ON a.i <= 10 WHERE m.clave LIKE 'm%'");
        await e.EjecutarAsync("INSERT INTO configs_prueba (n, id) SELECT ROW_NUMBER() OVER (ORDER BY id), id FROM aut_configuracion");
        for (var desde = 1; desde <= Aplicaciones; desde += 100_000)
        {
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO aut_aplicacion (id, empresa_id, parte_referencia_id, configuracion_id, tipo_parte_id, posicion, lado, fuente, estado, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{empresa}'), p.id, c.id, UUID_TO_BIN('{tipo}'), 'delantera', 'ambos', 'Fuente de prueba', 'vigente', UTC_TIMESTAMP(3) "
                + $"FROM numeros_prueba k JOIN partes_prueba p ON p.n = ((k.i - 1) MOD {Partes}) + 1 JOIN configs_prueba c ON c.n = (((p.n * 13) + (((k.i - 1) DIV {Partes}) * 250)) MOD {Configuraciones}) + 1 WHERE k.i BETWEEN {desde} AND {desde + 99_999}");
        }

        // 500 000 referencias: 10 por parte; las 5 primeras son equivalencias y las otras 5, sustituciones del destino al origen.
        for (var desde = 1; desde <= Referencias; desde += 100_000)
        {
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, fuente, estado, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{empresa}'), CONCAT('VOL-', LPAD(a.n, 6, '0')), CONCAT('VOL', LPAD(a.n, 6, '0')), CONCAT('VOL-', LPAD(b.n, 6, '0')), CONCAT('VOL', LPAD(b.n, 6, '0')), "
                + "IF(((k.i - 1) DIV " + Partes + ") + 1 <= 5, 'equivalente', 'sustitucion'), IF(((k.i - 1) DIV " + Partes + ") + 1 <= 5, 'bidireccional', 'origenADestino'), 'Fuente de prueba', 'vigente', UTC_TIMESTAMP(3) "
                + $"FROM numeros_prueba k JOIN partes_prueba a ON a.n = ((k.i - 1) MOD {Partes}) + 1 JOIN partes_prueba b ON b.n = (((a.n - 1) + ((k.i - 1) DIV {Partes}) + 1) MOD {Partes}) + 1 WHERE k.i BETWEEN {desde} AND {desde + 99_999}");
        }

        await e.EjecutarAsync("ANALYZE TABLE aut_aplicacion, aut_referencia_cruzada, aut_parte_referencia, aut_vinculo_concepto, aut_numero_alterno, cat_concepto, aut_configuracion");
        salida.WriteLine($"Carga completa: {guardia.Elapsed.TotalSeconds:0.0} s; aplicaciones {await e.ContarAsync("aut_aplicacion")}; referencias {await e.ContarAsync("aut_referencia_cruzada")}; alternos {await e.ContarAsync("aut_numero_alterno")}");
        Assert.Equal(Aplicaciones, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(Referencias, await e.ContarAsync("aut_referencia_cruzada"));
        Assert.Equal(Alternos, await e.ContarAsync("aut_numero_alterno"));

        var cfg = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(a.configuracion_id)) FROM aut_aplicacion a LIMIT 1");
        var concepto = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM conceptos_prueba WHERE n = 25000");
        var peor = new Dictionary<string, double>();

        async Task Medir(string nombre, Func<int, string> ruta, int minimo)
        {
            var tiempos = new List<double>();
            for (var i = 0; i < Repeticiones; i++)
            {
                var reloj = Stopwatch.StartNew();
                var r = await e.ObtenerAsync(ruta(i), admin);
                reloj.Stop();
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                Assert.True(r.Cuerpo.TryGetProperty("datos", out var d) ? d.GetArrayLength() >= minimo : r.Cuerpo.GetProperty("aplicaciones").GetProperty("total").GetInt32() >= minimo, nombre + ": sin resultados");
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            peor[nombre] = tiempos[^1];
            salida.WriteLine($"{nombre}: mediana {tiempos[tiempos.Count / 2]:0} ms, peor {tiempos[^1]:0} ms ({Repeticiones} corridas)");
        }

        await Medir("Búsqueda por número de parte (con 10 referencias)", i => $"/api/v1/aut/busqueda?q=VOL-{20000 + i * 97:000000}", 11);
        await Medir("Búsqueda por número alterno", i => $"/api/v1/aut/busqueda?q=ALT-{20000 + i * 97:000000}-2", 1);
        await Medir("Búsqueda por número dentro de un vehículo", i => $"/api/v1/aut/busqueda?q=VOL{20000 + i * 97:000000}&configuracionId={cfg}", 11);
        await Medir("Partes por vehículo (200 aplicaciones)", _ => $"/api/v1/aut/configuraciones/{cfg}/partes", 50);
        await Medir("Búsqueda por vehículo", _ => $"/api/v1/aut/busqueda?configuracionId={cfg}", 50);
        await Medir("Búsqueda por texto (de CAT)", i => $"/api/v1/aut/busqueda?q=Producto%20de%20volumen%20{30000 + i}", 1);
        await Medir("Ficha con 20 aplicaciones y 10 referencias", _ => $"/api/v1/aut/partes/{concepto}/ficha", 20);

        // EXPLAIN de las consultas que mueven el volumen: ninguna recorre la tabla completa (type = ALL) en las tablas grandes.
        var literales = new Dictionary<string, string> { ["@e"] = $"UNHEX('{empresa:N}')", ["@c"] = $"UNHEX('{cfg.Replace("-", string.Empty, StringComparison.Ordinal)}')", ["@n"] = "'VOL025000'", ["@k"] = $"UNHEX('{concepto.Replace("-", string.Empty, StringComparison.Ordinal)}')" };
        var consultas = new Dictionary<string, string>
        {
            ["Aplicaciones de un vehículo"] = "SELECT v.concepto_id, a.id FROM aut_aplicacion a LEFT JOIN aut_version_catalogo va ON va.alcance_clave = a.alcance_clave AND va.estado = 'activa' JOIN aut_vinculo_concepto v ON v.parte_referencia_id = a.parte_referencia_id AND v.empresa_id = @e AND v.activo = 1 WHERE a.configuracion_id = @c AND (a.empresa_id = @e OR a.empresa_id IS NULL) AND (a.estado = 'vigente' AND (a.version_desde IS NULL OR (va.numero IS NOT NULL AND a.version_desde <= va.numero AND (a.version_hasta IS NULL OR a.version_hasta > va.numero))))",
            ["Parte por número"] = "SELECT v.concepto_id FROM aut_parte_referencia p JOIN aut_vinculo_concepto v ON v.parte_referencia_id = p.id AND v.empresa_id = @e AND v.activo = 1 WHERE (p.empresa_id = @e OR p.empresa_id IS NULL) AND p.numero_normalizado IN (@n)",
            ["Alterno por número"] = "SELECT n.concepto_id FROM aut_numero_alterno n WHERE n.empresa_id = @e AND n.activo = 1 AND n.numero_normalizado IN (@n)",
            ["Referencias por origen"] = "SELECT r.numero_destino FROM aut_referencia_cruzada r WHERE (r.empresa_id = @e OR r.empresa_id IS NULL) AND r.numero_origen_normalizado IN (@n)",
            ["Referencias por destino"] = "SELECT r.numero_origen FROM aut_referencia_cruzada r WHERE (r.empresa_id = @e OR r.empresa_id IS NULL) AND r.numero_destino_normalizado IN (@n)",
            ["Aplicaciones de un concepto (ficha)"] = "SELECT a.id FROM aut_vinculo_concepto v JOIN aut_aplicacion a ON a.parte_referencia_id = v.parte_referencia_id WHERE v.concepto_id = @k AND v.empresa_id = @e AND v.activo = 1",
        };
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var (nombre, consulta) in consultas)
        {
            var sql = literales.Aggregate(consulta, (s, l) => s.Replace(l.Key, l.Value, StringComparison.Ordinal));
            await using var lector = await new MySqlCommand("EXPLAIN " + sql, conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                var tabla = lector["table"]?.ToString();
                var plan = $"{lector["type"]} key={lector["key"]} filas~{lector["rows"]}";
                salida.WriteLine($"EXPLAIN {nombre} → {tabla}: {plan}");
                Assert.True(tabla is not ("a" or "r" or "p" or "n" or "v") || lector["type"]?.ToString() is not ("ALL" or "index"), $"EXPLAIN {nombre}: {tabla} recorre toda la tabla ({plan})");
            }
        }

        await e.EjecutarAsync("DROP TABLE numeros_prueba, conceptos_prueba, partes_prueba, configs_prueba");
        Assert.All(peor, p => Assert.True(p.Value < 1000, $"{p.Key} tardó {p.Value:0} ms"));
    }
}
