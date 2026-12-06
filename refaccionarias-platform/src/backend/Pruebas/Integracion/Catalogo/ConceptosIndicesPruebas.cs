using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-381 (P-12, consultas-pos C1), SPEC-CAT-001 §5.1: la lista de conceptos ordena por <c>nombre, id</c> con índice (<c>cat/0003</c>) y el filtro de texto de existencias
/// (<c>IConceptos.BuscarIdsAsync</c>) se mide y se deja igual (<c>LIKE '%…%'</c> no usa índice). «Antes» es la base sin el índice; «después», la migración y el producto. Mismas páginas, mismo total
/// y mismos identificadores en el mismo orden; el filtro de texto devuelve lo que devolvía su consulta. Volumen ficticio, supuesto técnico para medir: 30,000 conceptos activos (uno de cada 50 inactivo) con un código de barras cada uno en la empresa,
/// y 6,000 en otra. Con <c>PLATAFORMA_PLANES=archivo</c> escribe planes y tiempos.
/// </summary>
public sealed class ConceptosIndicesPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Conceptos = 30_000;
    private const string Indice = "ix_cat_concepto_empresa_id_nombre_id";

    // Texto de BuscarIdsAsync del producto, copiado para el contraste.
    private const string TextoAnterior =
        "SELECT id FROM cat_concepto WHERE empresa_id = @e AND (codigo LIKE @t OR nombre LIKE @t OR id IN (SELECT concepto_id FROM cat_codigo WHERE empresa_id = @e AND valor LIKE @t)) ORDER BY codigo, id LIMIT @n";

    private static readonly Guid Categoria = new("0c0c0c0c-0000-4000-8000-000000000381");

    [Fact(Timeout = 300_000)]
    public async Task SPEC_CAT_001_la_lista_de_conceptos_ordena_con_indice_y_el_filtro_de_texto_devuelve_lo_mismo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        await CargarAsync(e);
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var informe = new StringBuilder();

        // ANTES: sin el índice nuevo y con el texto anterior del filtro.
        await EjecutarAsync(e, $"ALTER TABLE cat_concepto DROP INDEX {Indice}");
        await EjecutarAsync(e, "ANALYZE TABLE cat_concepto, cat_codigo");
        var paginas = new[] { 1, 2, 500, 1400 };
        var antesLista = new List<(long Total, List<string> Ids)>();
        foreach (var pagina in paginas)
        {
            antesLista.Add(await ListaAsync(conexion, pagina, "ANTES", informe));
        }

        var terminos = new[] { "P-0123", "zzq-sin-resultados", "Pieza ficticia 1a", "7000", "100%", "_" };
        var antesTexto = new List<List<string>>();
        foreach (var t in terminos)
        {
            antesTexto.Add(await TextoAsync(conexion, TextoAnterior, t, "ANTES", informe));
        }

        // DESPUÉS: la migración real y la consulta del producto.
        var creacion = Stopwatch.StartNew();
        await EjecutarAsync(e, await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "cat", "0003_indice_de_orden_de_conceptos.sql")));
        informe.AppendLine(CultureInfo.InvariantCulture, $"Crear el indice: {creacion.Elapsed.TotalMilliseconds:F0} ms");
        await EjecutarAsync(e, "ANALYZE TABLE cat_concepto, cat_codigo");
        var fallas = new List<string>();
        for (var i = 0; i < paginas.Length; i++)
        {
            var plan = new StringBuilder();
            var nuevo = await ListaAsync(conexion, paginas[i], "DESPUES", plan);
            informe.Append(plan);
            Assert.Equal(antesLista[i].Total, nuevo.Total);
            Assert.Equal(antesLista[i].Ids, nuevo.Ids);
            Assert.NotEmpty(nuevo.Ids);

            // La ruta del producto devuelve esa misma página.
            var r = await e.ObtenerAsync($"/api/v1/cat/conceptos?tamano=20&pagina={paginas[i]}", admin);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.Equal(nuevo.Total, r.Cuerpo.GetProperty("total").GetInt64());
            Assert.Equal(nuevo.Ids, r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => Guid.Parse(d.GetProperty("id").GetString()!).ToString("N").ToUpperInvariant()).ToList());
            var pagina = plan.ToString().Split("PLAN pagina", 2)[1];
            if (!pagina.Contains(Indice, StringComparison.Ordinal) || pagina.Contains("Sort:", StringComparison.Ordinal))
            {
                fallas.Add($"lista pagina {paginas[i]}: se esperaba {Indice} sin ordenar\n{pagina}");
            }
        }

        await using var alcance = e.Servicios.CreateAsyncScope();
        var conceptos = alcance.ServiceProvider.GetRequiredService<IConceptos>();
        for (var i = 0; i < terminos.Length; i++)
        {
            var nuevo = (await conceptos.BuscarIdsAsync(EscenarioDeSesion.EmpresaId, terminos[i], null, 5000, default)).Select(g => g.ToString("N").ToUpperInvariant()).ToList();
            Assert.Equal(antesTexto[i], nuevo);
            var tiempoDelProducto = await MedianaAsync(async () => _ = await conceptos.BuscarIdsAsync(EscenarioDeSesion.EmpresaId, terminos[i], null, 5000, default));
            informe.AppendLine(CultureInfo.InvariantCulture, $"== DESPUES-PRODUCTO | texto '{terminos[i]}' | {nuevo.Count} ids | {tiempoDelProducto:F1} ms");
            await TextoAsync(conexion, TextoAnterior, terminos[i], "DESPUES-ANTERIOR", informe);
        }

        // Con categoría y sin texto: lo anterior era empresa y categoría ordenados por código.
        var conCategoria = (await conceptos.BuscarIdsAsync(EscenarioDeSesion.EmpresaId, "P-01", Categoria, 5000, default)).Select(g => g.ToString("N").ToUpperInvariant()).ToList();
        var esperada = await IdsAsync(
            conexion, "SELECT id FROM cat_concepto WHERE empresa_id = @e AND codigo LIKE '%P-01%' AND categoria_id = @c ORDER BY codigo, id LIMIT 5000",
            ("@e", EscenarioDeSesion.EmpresaId.ToByteArray(bigEndian: true)), ("@c", Categoria.ToByteArray(bigEndian: true)));
        Assert.NotEmpty(esperada);
        Assert.Equal(esperada, conCategoria);
        Assert.Empty(await conceptos.BuscarIdsAsync(EscenarioDeSesion.OtraEmpresaId, "Pieza ficticia", Categoria, 5000, default));
        var sinTexto = await conceptos.BuscarIdsAsync(EscenarioDeSesion.EmpresaId, null, Categoria, 100, default);
        Assert.Equal(100, sinTexto.Count);

        salida.WriteLine(informe.ToString());
        if (Environment.GetEnvironmentVariable("PLATAFORMA_PLANES") is { Length: > 0 } archivo)
        {
            await File.WriteAllTextAsync(archivo, informe.ToString());
        }

        Assert.True(fallas.Count == 0, string.Join('\n', fallas));
    }

    private static async Task<(long Total, List<string> Ids)> ListaAsync(MySqlConnection conexion, int pagina, string momento, StringBuilder informe)
    {
        const string Condicion = "c.empresa_id = @e AND c.estado <> 'inactivo'";
        (string, object?)[] p = [("@e", EscenarioDeSesion.EmpresaId.ToByteArray(bigEndian: true)), ("@n", 20), ("@o", (pagina - 1) * 20)];
        var lista = "SELECT c.id FROM cat_concepto c WHERE " + Condicion + " ORDER BY c.nombre, c.id LIMIT @n OFFSET @o";
        var total = Convert.ToInt64(await EscalarAsync(conexion, "SELECT COUNT(*) FROM cat_concepto c WHERE " + Condicion, p), CultureInfo.InvariantCulture);
        var ids = new List<string>();
        var tiempo = await MedianaAsync(async () => ids = await IdsAsync(conexion, lista, p));
        informe.AppendLine(CultureInfo.InvariantCulture, $"== {momento} | lista pagina {pagina} | total {total} | pagina {tiempo:F1} ms");
        informe.AppendLine("PLAN pagina").AppendLine(Convert.ToString(await EscalarAsync(conexion, "EXPLAIN ANALYZE " + lista, p), CultureInfo.InvariantCulture));
        return (total, ids);
    }

    private static async Task<List<string>> TextoAsync(MySqlConnection conexion, string sql, string texto, string momento, StringBuilder informe)
    {
        (string, object?)[] p = [("@e", EscenarioDeSesion.EmpresaId.ToByteArray(bigEndian: true)), ("@t", "%" + texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%"), ("@n", 5000)];
        var ids = new List<string>();
        var tiempo = await MedianaAsync(async () => ids = await IdsAsync(conexion, sql, p));
        informe.AppendLine(CultureInfo.InvariantCulture, $"== {momento} | texto '{texto}' | {ids.Count} ids | {tiempo:F1} ms");
        return ids;
    }

    private static async Task<double> MedianaAsync(Func<Task> accion)
    {
        var tiempos = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            await accion();
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        tiempos.Sort();
        return tiempos[2];
    }

    private static MySqlCommand Orden(MySqlConnection conexion, string sql, (string Nombre, object? Valor)[] p)
    {
        var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 120 };
        foreach (var (nombre, valor) in p)
        {
            _ = orden.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        }

        return orden;
    }

    private static async Task<object?> EscalarAsync(MySqlConnection conexion, string sql, (string, object?)[] p)
    {
        await using var orden = Orden(conexion, sql, p);
        return await orden.ExecuteScalarAsync();
    }

    private static async Task<List<string>> IdsAsync(MySqlConnection conexion, string sql, params (string, object?)[] p)
    {
        await using var orden = Orden(conexion, sql, p);
        await using var lector = await orden.ExecuteReaderAsync();
        var ids = new List<string>();
        while (await lector.ReadAsync())
        {
            ids.Add(lector.GetValue(0) is byte[] b ? Convert.ToHexString(b) : lector.GetGuid(0).ToString("N").ToUpperInvariant());
        }

        return ids;
    }

    private static async Task EjecutarAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 120 };
        _ = await orden.ExecuteNonQueryAsync();
    }

    /// <summary>Un concepto por n: código <c>P-000001</c>, nombre con el MD5 del número (orden sin relación con el código), una de cada cinco en la categoría de prueba y un código de barras por concepto.</summary>
    private static async Task CargarAsync(EscenarioDeSesion e)
    {
        await EjecutarAsync(e, "CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await EjecutarAsync(
            e, FormattableString.Invariant($"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= {Conceptos / 1000}"));
        var empresas = new (Guid Empresa, string Prefijo, string Nombre, int Divisor)[]
        {
            (EscenarioDeSesion.EmpresaId, "P-", "Pieza ficticia ", 1),
            (EscenarioDeSesion.OtraEmpresaId, "P-", "Otra pieza ", 5),
        };
        foreach (var x in empresas)
        {
            var tope = Conceptos / x.Divisor;
            await EjecutarAsync(
                e, "SET foreign_key_checks = 0; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, categoria_id, unidad_medida_id, maneja_existencias, estado, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{x.Empresa}'), 'producto', CONCAT('{x.Prefijo}', LPAD(n.i, 6, '0')), CONCAT('{x.Nombre}', MD5(n.i)), IF(n.i MOD 5 = 0, UUID_TO_BIN('{Categoria}'), NULL), "
                + $"UUID_TO_BIN(UUID()), 1, IF(n.i MOD 50 = 0, 'inactivo', 'activo'), TIMESTAMP('2026-01-01') FROM numeros_prueba n WHERE n.i <= {tope}");
            await EjecutarAsync(
                e, "SET foreign_key_checks = 0; INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), c.empresa_id, c.id, CONCAT('{(x.Divisor == 1 ? "7" : "8")}', LPAD(CAST(CONV(SUBSTR(HEX(c.id), 1, 10), 16, 10) AS CHAR), 14, '0')), 'barras', TIMESTAMP('2026-01-01') "
                + $"FROM cat_concepto c WHERE c.empresa_id = UUID_TO_BIN('{x.Empresa}')");
        }
    }
}
