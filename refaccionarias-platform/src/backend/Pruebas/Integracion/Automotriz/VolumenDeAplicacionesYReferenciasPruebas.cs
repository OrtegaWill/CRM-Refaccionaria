using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// IT-672 (NFR-REN-01, BR-AUT-001, BR-AUT-003): con 50 000 aplicaciones y 20 000 referencias cruzadas repartidas en 2 000 partes, las consultas de aplicaciones de una parte, partes por
/// vehículo, referencia cruzada por número y ficha de parte (1) cuestan las mismas consultas SQL con una parte ligera que con una pesada (sin N+1), (2) leen filas en proporción a lo que
/// devuelven (con un recorrido completo de una tabla de 50 000 filas se pasaría del tope) y (3) respetan el tope de página. Datos ficticios; el reparto es parejo salvo la parte
/// <c>VOL002000</c>, que concentra 2 024 aplicaciones y ~2 000 referencias, para tener una parte ligera y otra pesada en la misma base.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeAplicacionesYReferenciasPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Partes = 2_000;
    private const int Configuraciones = 2_500;
    private const int AplicacionesParejas = 24 * Partes;
    private const int AplicacionesPesadas = 2_000;
    private const int ReferenciasParejas = 9 * Partes;
    private const string Pesada = "VOL002000";
    private const string Ligera = "VOL000010";

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private sealed record Datos(string Admin, string ConceptoLigero, string ConceptoPesado, string ParteLigera, string PartePesada, string Configuracion);

    private async Task<(EscenarioDeSesion E, Datos D)> SembrarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var marca = await e.MarcaAsync("mvol", "Marca de prueba", Empresa);
        var tipo = await e.TipoParteAsync("tvol", "tipo", false);
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync("INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a JOIN n b ON b.i <= 60");

        // 2 000 conceptos, partes y vínculos 1 a 1: VOL000001 a VOL002000.
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('c', i))), UUID_TO_BIN('{Empresa}'), 'producto', CONCAT('VOL-C-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Partes}");
        await e.EjecutarAsync(
            "INSERT INTO aut_parte_referencia (id, empresa_id, numero, numero_normalizado, descripcion, tipo_parte_id, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('p', i))), UUID_TO_BIN('{Empresa}'), CONCAT('VOL-', LPAD(i, 6, '0')), CONCAT('VOL', LPAD(i, 6, '0')), 'Parte de volumen', UUID_TO_BIN('{tipo}'), UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Partes}");
        await e.EjecutarAsync(
            "INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('v', i))), UUID_TO_BIN('{Empresa}'), UNHEX(MD5(CONCAT('c', i))), UNHEX(MD5(CONCAT('p', i))), 'original', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Partes}");

        // 250 modelos por 10 años = 2 500 configuraciones.
        await e.EjecutarAsync(
            "INSERT INTO aut_modelo_vehiculo (id, empresa_id, marca_id, clave, nombre, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('m', i))), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{marca}'), CONCAT('m', i), CONCAT('Modelo de prueba ', i), UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Configuraciones / 10}");
        await e.EjecutarAsync(
            "INSERT INTO aut_configuracion (id, empresa_id, modelo_id, anio, motor, region, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('g', ((m.i - 1) * 10) + a.i))), UUID_TO_BIN('{Empresa}'), UNHEX(MD5(CONCAT('m', m.i))), 2010 + a.i, 'Motor de prueba', 'MX', UTC_TIMESTAMP(3) "
            + $"FROM numeros_prueba m JOIN numeros_prueba a ON a.i <= 10 WHERE m.i <= {Configuraciones / 10}");

        // 48 000 aplicaciones parejas (24 por parte) y 2 000 más en la parte pesada: 50 000. La configuración de la fila j de la parte p es ((p * 7 + j * 101) mod 2 500) + 1: distintas dentro de una parte.
        await InsertarAplicacionesAsync(e, tipo, $"SELECT ((k.i - 1) MOD {Partes}) + 1 AS p, (k.i - 1) DIV {Partes} AS j FROM numeros_prueba k WHERE k.i <= {AplicacionesParejas}");
        await InsertarAplicacionesAsync(e, tipo, $"SELECT {Partes} AS p, 23 + k.i AS j FROM numeros_prueba k WHERE k.i <= {AplicacionesPesadas}");

        // 20 000 referencias: 18 000 equivalencias (9 por parte) y 2 000 sustituciones hacia la parte pesada (origen 1 a 1 999; la 2 000 sustituye a la 1).
        await e.EjecutarAsync(
            "INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, fuente, estado, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('r', k.i))), UUID_TO_BIN('{Empresa}'), CONCAT('VOL-', LPAD(a, 6, '0')), CONCAT('VOL', LPAD(a, 6, '0')), CONCAT('VOL-', LPAD(b, 6, '0')), CONCAT('VOL', LPAD(b, 6, '0')), "
            + "'equivalente', 'bidireccional', 'Fuente de prueba', 'vigente', UTC_TIMESTAMP(3) FROM (SELECT k.i, ((k.i - 1) MOD " + Partes + ") + 1 AS a, ((((k.i - 1) MOD " + Partes + ") + ((k.i - 1) DIV " + Partes + ") + 1) MOD " + Partes + ") + 1 AS b "
            + $"FROM numeros_prueba k WHERE k.i <= {ReferenciasParejas}) k");
        await e.EjecutarAsync(
            "INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, fuente, estado, creado_en) "
            + $"SELECT UNHEX(MD5(CONCAT('s', k.i))), UUID_TO_BIN('{Empresa}'), CONCAT('VOL-', LPAD(k.i, 6, '0')), CONCAT('VOL', LPAD(k.i, 6, '0')), "
            + $"IF(k.i < {Partes}, '{Pesada[..3]}-{Pesada[3..]}', 'VOL-000001'), IF(k.i < {Partes}, '{Pesada}', 'VOL000001'), 'sustitucion', 'origenADestino', 'Fuente de prueba', 'vigente', UTC_TIMESTAMP(3) FROM numeros_prueba k WHERE k.i <= {Partes}");
        await e.EjecutarAsync("DROP TABLE numeros_prueba");
        await e.EjecutarAsync("ANALYZE TABLE aut_aplicacion, aut_referencia_cruzada, aut_parte_referencia, aut_vinculo_concepto, aut_configuracion, aut_modelo_vehiculo, cat_concepto");

        Assert.Equal(50_000, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(20_000, await e.ContarAsync("aut_referencia_cruzada"));
        string Uno(string sql) => e.ConsultarEscalarAsync<string>(sql).GetAwaiter().GetResult()!;
        var d = new Datos(
            admin,
            Uno($"SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = 'VOL-C-{Ligera[3..]}'"),
            Uno($"SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = 'VOL-C-{Pesada[3..]}'"),
            Uno($"SELECT LOWER(BIN_TO_UUID(id)) FROM aut_parte_referencia WHERE numero_normalizado = '{Ligera}'"),
            Uno($"SELECT LOWER(BIN_TO_UUID(id)) FROM aut_parte_referencia WHERE numero_normalizado = '{Pesada}'"),
            Uno("SELECT LOWER(BIN_TO_UUID(a.configuracion_id)) FROM aut_aplicacion a JOIN aut_parte_referencia p ON p.id = a.parte_referencia_id WHERE p.numero_normalizado = 'VOL000100' LIMIT 1"));
        return (e, d);
    }

    private static Task InsertarAplicacionesAsync(EscenarioDeSesion e, Guid tipo, string origen) =>
        e.EjecutarAsync(
            "INSERT INTO aut_aplicacion (id, empresa_id, parte_referencia_id, configuracion_id, tipo_parte_id, posicion, lado, fuente, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{Empresa}'), UNHEX(MD5(CONCAT('p', x.p))), UNHEX(MD5(CONCAT('g', ((x.p * 7 + x.j * 101) MOD {Configuraciones}) + 1))), UUID_TO_BIN('{tipo}'), 'delantera', 'ambos', 'Fuente de prueba', 'vigente', UTC_TIMESTAMP(3) FROM ({origen}) x");

    /// <summary>Filas que InnoDB leyó mientras corría la acción (contador global: se toma el menor de tres corridas para descontar el ruido de otras bases).</summary>
    private static async Task<long> FilasLeidasAsync(EscenarioDeSesion e, Func<Task> accion)
    {
        var menor = long.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var antes = await e.ConsultarEscalarAsync<long>("SELECT CAST(VARIABLE_VALUE AS UNSIGNED) FROM performance_schema.global_status WHERE VARIABLE_NAME = 'Innodb_rows_read'");
            await accion();
            var despues = await e.ConsultarEscalarAsync<long>("SELECT CAST(VARIABLE_VALUE AS UNSIGNED) FROM performance_schema.global_status WHERE VARIABLE_NAME = 'Innodb_rows_read'");
            menor = Math.Min(menor, despues - antes);
        }

        return menor;
    }

    private async Task<(int Consultas, long Filas, double Ms, RespuestaHttp R)> MedirAsync(EscenarioDeSesion e, string nombre, string ruta, string token)
    {
        RespuestaHttp? r = null;
        var consultas = await OrdenesDeLaPeticion.ContarAsync(e.Cadena, async () =>
        {
            r = await e.ObtenerAsync(ruta, token);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
        });
        var filas = await FilasLeidasAsync(e, async () => Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, token)).Estado));
        var reloj = Stopwatch.StartNew();
        _ = await e.ObtenerAsync(ruta, token);
        var ms = reloj.Elapsed.TotalMilliseconds;
        salida.WriteLine($"{nombre}: {consultas} consultas SQL, {filas} filas leídas, {ms:0} ms");
        Assert.True(ms < 1500, $"{nombre}: {ms:0} ms");
        return (consultas, filas, ms, r!);
    }

    [Fact(Timeout = 480_000)]
    public async Task NFR_REN_01_BR_AUT_001_las_aplicaciones_de_una_parte_cuestan_las_mismas_consultas_ligera_o_pesada_y_no_recorren_la_tabla()
    {
        var (e, d) = await SembrarAsync();
        using var _ = e;
        var ligera = await MedirAsync(e, "Aplicaciones de la parte ligera", $"/api/v1/aut/aplicaciones?parteReferenciaId={d.ParteLigera}&tamano=50", d.Admin);
        var pesada = await MedirAsync(e, "Aplicaciones de la parte pesada", $"/api/v1/aut/aplicaciones?parteReferenciaId={d.PartePesada}&tamano=50", d.Admin);

        Assert.Equal(24, ligera.R.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2_024, pesada.R.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(24, ligera.R.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(50, pesada.R.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.True(pesada.Consultas == ligera.Consultas, $"N+1: la parte pesada hizo {pesada.Consultas} consultas y la ligera {ligera.Consultas}.");
        Assert.True(ligera.Filas < 2_000, $"La parte ligera leyó {ligera.Filas} filas de 50 000 aplicaciones (¿recorrido completo?).");
        Assert.True(pesada.Filas < 20_000, $"La parte pesada leyó {pesada.Filas} filas de 50 000 aplicaciones (¿recorrido completo?).");

        // El tope de página: pedir 1 000 devuelve 200 aunque haya 2 024 (catalogo-api §1).
        var tope = await e.ObtenerAsync($"/api/v1/aut/aplicaciones?parteReferenciaId={d.PartePesada}&tamano=1000", d.Admin);
        Assert.Equal(200, tope.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(200, tope.Cuerpo.GetProperty("tamano").GetInt32());
    }

    [Fact(Timeout = 480_000)]
    public async Task NFR_REN_01_FR_AUT_008_las_partes_por_vehiculo_cuestan_las_mismas_consultas_con_pocas_o_muchas_partes_y_no_recorren_la_tabla()
    {
        var (e, d) = await SembrarAsync();
        using var _ = e;
        var pocas = await MedirAsync(e, "Partes por vehículo, página de 5", $"/api/v1/aut/configuraciones/{d.Configuracion}/partes?tamano=5", d.Admin);
        var muchas = await MedirAsync(e, "Partes por vehículo, página de 50", $"/api/v1/aut/configuraciones/{d.Configuracion}/partes?tamano=50", d.Admin);

        Assert.Equal(5, pocas.R.Cuerpo.GetProperty("datos").GetArrayLength());
        var partesDelVehiculo = await e.ConsultarEscalarAsync<long>($"SELECT COUNT(DISTINCT parte_referencia_id) FROM aut_aplicacion WHERE configuracion_id = UUID_TO_BIN('{d.Configuracion}')");
        Assert.InRange(partesDelVehiculo, 15, 50); // Unas 20 por configuración: 50 000 / 2 500.
        Assert.Equal((int)partesDelVehiculo, muchas.R.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.True(muchas.Consultas <= pocas.Consultas + 1, $"N+1: 20 partes hicieron {muchas.Consultas} consultas y 5, {pocas.Consultas}.");
        Assert.True(muchas.Filas < 3_000, $"Las partes de un vehículo leyeron {muchas.Filas} filas de 50 000 aplicaciones (¿recorrido completo?).");
        Assert.True(muchas.Consultas < 40, $"Hizo {muchas.Consultas} consultas.");
    }

    [Fact(Timeout = 480_000)]
    public async Task NFR_REN_01_BR_AUT_003_la_referencia_cruzada_por_numero_se_normaliza_cuesta_las_mismas_consultas_y_no_recorre_la_tabla()
    {
        var (e, d) = await SembrarAsync();
        using var _ = e;
        var ligera = await MedirAsync(e, "Referencias de la parte ligera", $"/api/v1/aut/referencias-cruzadas?numero={Ligera}&tamano=50", d.Admin);
        var pesada = await MedirAsync(e, "Referencias de la parte pesada", $"/api/v1/aut/referencias-cruzadas?numero={Pesada}&tamano=50", d.Admin);

        Assert.Equal(19, ligera.R.Cuerpo.GetProperty("total").GetInt32()); // 9 como origen, 9 como destino y 1 sustitución hacia la parte pesada.
        Assert.True(pesada.R.Cuerpo.GetProperty("total").GetInt32() > 2_000);
        Assert.Equal(50, pesada.R.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(ligera.Consultas, pesada.Consultas);
        Assert.True(ligera.Filas < 400, $"La parte ligera leyó {ligera.Filas} filas de 20 000 referencias (¿recorrido completo?).");
        Assert.True(pesada.Filas < 12_000, $"La parte pesada leyó {pesada.Filas} filas de 20 000 referencias (¿recorrido completo?).");

        // BR-AUT-003: el número se normaliza antes de comparar; minúsculas, guion y espacios dan lo mismo.
        var escrito = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=vol-000010%20&tamano=50", d.Admin);
        Assert.Equal(HttpStatusCode.OK, escrito.Estado);
        Assert.Equal(19, escrito.Cuerpo.GetProperty("total").GetInt32());

        var tope = await e.ObtenerAsync($"/api/v1/aut/referencias-cruzadas?numero={Pesada}&tamano=1000", d.Admin);
        Assert.Equal(200, tope.Cuerpo.GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 480_000)]
    public async Task NFR_REN_01_FR_AUT_010_la_ficha_cuesta_las_mismas_consultas_con_pocas_o_muchas_aplicaciones_y_no_recorre_la_tabla()
    {
        var (e, d) = await SembrarAsync();
        using var _ = e;
        var ligera = await MedirAsync(e, "Ficha de la parte ligera", $"/api/v1/aut/partes/{d.ConceptoLigero}/ficha?aplicacionesTamano=50", d.Admin);
        var pesada = await MedirAsync(e, "Ficha de la parte pesada", $"/api/v1/aut/partes/{d.ConceptoPesado}/ficha?aplicacionesTamano=50", d.Admin);

        Assert.Equal(24, ligera.R.Cuerpo.GetProperty("aplicaciones").GetProperty("total").GetInt32());
        Assert.Equal(2_024, pesada.R.Cuerpo.GetProperty("aplicaciones").GetProperty("total").GetInt32());
        Assert.Equal(50, pesada.R.Cuerpo.GetProperty("aplicaciones").GetProperty("datos").GetArrayLength());
        salida.WriteLine($"Alternativas: ligera {ligera.R.Cuerpo.GetProperty("alternativas").GetArrayLength()}, pesada {pesada.R.Cuerpo.GetProperty("alternativas").GetArrayLength()}");
        Assert.True(ligera.R.Cuerpo.GetProperty("alternativas").GetArrayLength() > 0, "La ficha no ejercitó las referencias cruzadas.");
        Assert.True(pesada.Consultas <= ligera.Consultas + 2, $"N+1: la ficha pesada hizo {pesada.Consultas} consultas y la ligera {ligera.Consultas}.");
        Assert.True(pesada.Consultas < 40, $"La ficha hizo {pesada.Consultas} consultas.");
        Assert.True(ligera.Filas < 3_000, $"La ficha ligera leyó {ligera.Filas} filas (¿recorrido completo?).");
        Assert.True(pesada.Filas < 25_000, $"La ficha pesada leyó {pesada.Filas} filas (¿recorrido completo?).");

        var tope = await e.ObtenerAsync($"/api/v1/aut/partes/{d.ConceptoPesado}/ficha?aplicacionesTamano=1000", d.Admin);
        Assert.Equal(200, tope.Cuerpo.GetProperty("aplicaciones").GetProperty("datos").GetArrayLength());
    }
}
