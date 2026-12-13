using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Contratos;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-074: el índice de <c>ven/0011</c> para la consulta por fecha local de SPEC-FIS-001 §6.1, C1. La medida con volumen tarda minutos: solo corre con
/// <c>PLATAFORMA_VOLUMEN_VEN=1</c> (fuera de la CI). Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class IndiceDeDocumentosPorFechaPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Indice = "ix_ven_documento_empresa_id_sucursal_id_fecha_local_id";
    private const int Documentos = 200_000;
    private const int Repeticiones = 7;
    private const string RangoSinVentas = "Rango sin ventas";
    private const double ToleranciaDeRuidoMs = 5;

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid Sucursal = EscenarioDeSesion.SucursalId;

    [Fact(Timeout = 240_000)]
    public async Task C1_el_indice_por_fecha_local_cubre_empresa_sucursal_fecha_e_identificador_en_ese_orden()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = m.E;

        var columnas = await m.E.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics "
            + "WHERE table_schema = DATABASE() AND table_name = 'ven_documento' AND index_name = 'ix_ven_documento_empresa_id_sucursal_id_fecha_local_id'");

        Assert.Equal("empresa_id,sucursal_id,fecha_local,id", columnas);
    }

    [Fact(Timeout = 570_000)]
    public async Task NFR_REN_C1_con_doscientos_mil_documentos_la_consulta_por_fecha_local_mejora_con_el_indice()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VEN") != "1")
        {
            return;
        }

        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = m.E;
        var e = m.E;
        var producto = await e.ProductoAsync(m.T, "VOL-FECHA", 100m, existencia: 10m);
        var molde = await m.VenderAsync([new(producto, 1m)]);
        var guardia = Stopwatch.StartNew();

        // Se clona una venta real: unos 274 documentos por día durante dos años.
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL, linea BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i, id, linea) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + $"SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()) FROM n a CROSS JOIN n b WHERE b.i <= {Documentos / 1000}");
        const string Momento = "DATE_ADD('2024-01-01', INTERVAL n.i * 315 SECOND)";
        await ClonarAsync(e, "ven_documento", $"t.id = UUID_TO_BIN('{molde}')", new()
        {
            ["id"] = "n.id",
            ["folio_numero"] = "1000 + n.i",
            ["folio"] = "CONCAT('VOL-', LPAD(n.i, 7, '0'))",
            ["creado_en"] = Momento,
            ["fecha_local"] = $"DATE({Momento})",
        });
        await ClonarAsync(e, "ven_documento_linea", $"t.documento_id = UUID_TO_BIN('{molde}')", new() { ["id"] = "n.linea", ["documento_id"] = "n.id", ["creado_en"] = Momento });
        await ClonarAsync(e, "ven_documento_linea_impuesto", $"t.linea_id IN (SELECT id FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{molde}'))", new() { ["id"] = "UUID_TO_BIN(UUID())", ["linea_id"] = "n.linea" });
        await e.EjecutarAsync("ANALYZE TABLE ven_documento, ven_documento_linea, ven_documento_linea_impuesto");
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0} s; documentos: {await e.ContarAsync("ven_documento")}");

        // El cursor queda a la mitad de un mes de 2025.
        var cursor = Guid.Parse(await e.ConsultarEscalarAsync<string>(
            "SELECT LOWER(BIN_TO_UUID(id)) FROM ven_documento WHERE fecha_local = '2025-06-15' ORDER BY id LIMIT 1"));
        (string Nombre, DateOnly Desde, DateOnly Hasta, Guid? Cursor, int Tomar)[] casos =
        [
            ("Un día, página de 100", new(2025, 6, 15), new(2025, 6, 15), null, 100),
            ("Un mes, primera página de 100", new(2025, 6, 1), new(2025, 6, 30), null, 100),
            ("Un mes, página a la mitad", new(2025, 6, 1), new(2025, 6, 30), cursor, 100),
            ("Un mes, página de 1000", new(2025, 6, 1), new(2025, 6, 30), null, 1000),
            (RangoSinVentas, new(2030, 1, 1), new(2030, 1, 31), null, 100),
        ];

        var medianas = new Dictionary<(bool Con, string Caso), double>();
        foreach (var con in new[] { false, true, false, true })
        {
            await e.EjecutarAsync($"ALTER TABLE ven_documento ALTER INDEX {Indice} {(con ? "VISIBLE" : "INVISIBLE")}");
            salida.WriteLine(con ? "--- CON el índice ---" : "--- SIN el índice ---");
            salida.WriteLine(await PlanAsync(e,
                $"SELECT id FROM ven_documento WHERE empresa_id = UUID_TO_BIN('{Empresa}') AND sucursal_id = UUID_TO_BIN('{Sucursal}') AND fecha_local >= '2025-06-01' AND fecha_local <= '2025-06-30' ORDER BY fecha_local, id LIMIT 100"));
            foreach (var caso in casos)
            {
                var tiempos = new List<double>();
                var filas = 0;
                for (var i = 0; i <= Repeticiones; i++)
                {
                    var reloj = Stopwatch.StartNew();
                    filas = (await e.EnOperacionAsync(s => s.GetRequiredService<IDocumentosParaIntegracion>()
                        .PorFechaLocalAsync(Empresa, Sucursal, caso.Desde, caso.Hasta, caso.Cursor, caso.Tomar, CancellationToken.None))).Count;
                    if (i > 0)
                    {
                        tiempos.Add(reloj.Elapsed.TotalMilliseconds);
                    }
                }

                tiempos.Sort();
                medianas[(con, caso.Nombre)] = tiempos[Repeticiones / 2];
                salida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{caso.Nombre}: {filas} filas, mediana {tiempos[Repeticiones / 2]:0.0} ms, peor {tiempos[^1]:0.0} ms"));
            }
        }

        // El rango sin ventas dura muy poco en ambos casos: ahí no se exige mejora, solo que no empeore más allá del ruido.
        Assert.All(casos, c =>
        {
            var (sin, con) = (medianas[(false, c.Nombre)], medianas[(true, c.Nombre)]);
            Assert.True(c.Nombre == RangoSinVentas ? con < sin + ToleranciaDeRuidoMs : con < sin, c.Nombre);
        });
    }

    private static async Task ClonarAsync(EscenarioDeSesion e, string tabla, string molde, Dictionary<string, string> cambios)
    {
        var columnas = (await e.ConsultarEscalarAsync<string>(
            $"SELECT GROUP_CONCAT(column_name ORDER BY ordinal_position) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{tabla}' AND extra NOT LIKE '%GENERATED%'")).Split(',');
        await e.EjecutarAsync(
            $"INSERT INTO {tabla} ({string.Join(", ", columnas)}) SELECT {string.Join(", ", columnas.Select(c => cambios.GetValueOrDefault(c, "t." + c)))} "
            + $"FROM numeros_prueba n JOIN {tabla} t ON {molde}");
    }

    private static async Task<string> PlanAsync(EscenarioDeSesion e, string consulta)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand("EXPLAIN ANALYZE " + consulta, conexion);
        return (string)(await orden.ExecuteScalarAsync())!;
    }
}
