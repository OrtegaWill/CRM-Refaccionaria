using System.Diagnostics;
using System.Net;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-452, AC-INV-14.12 (SPEC-INV-003 §10, volumen): 200,000 conceptos por 5 sucursales en <c>inv_existencia_red</c>; la consulta por concepto y por código responde por debajo de
/// 1 segundo en el percentil 95 (NFR-REN-01, el umbral de búsqueda de SPEC-AUT-001 §rendimiento). Se mide una vez en local: solo corre con <c>PLATAFORMA_VOLUMEN_INV=1</c>. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ExistenciaRedVolumenPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Conceptos = 200_000;
    private const int Repeticiones = 20;

    [Fact(Timeout = 900_000)]
    public async Task AC_INV_14_12_la_consulta_de_existencia_en_red_responde_en_menos_de_un_segundo_con_200000_conceptos_por_5_sucursales()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_INV") != "1")
        {
            return;
        }

        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var unidad = await e.UnidadAsync(admin);
        var mostrador = await e.UsuarioDeS2Async("mostrador", true, PermisosDeInventarios.ExistenciaConsultar);
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 2000000; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'producto', CONCAT('RED-', LPAD(n.i, 6, '0')), CONCAT('Producto de red ', n.i), UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) "
            + $"FROM (WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {Conceptos}) SELECT i FROM n) n");
        for (var i = 1; i <= 4; i++)
        {
            await e.EjecutarAsync(
                "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-0000000052{i:00}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'V{i}', 'Sucursal de volumen {i}', UTC_TIMESTAMP(3))");
        }

        var guardia = Stopwatch.StartNew();
        await e.EjecutarAsync(
            "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO inv_existencia_red (id, empresa_id, sucursal_id, sucursal_origen_id, concepto_id, disponible, fecha_corte, recibido_en, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), o.id, c.id, 5, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) "
            + $"FROM cat_concepto c CROSS JOIN (SELECT UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AS id UNION ALL SELECT id FROM core_sucursal WHERE codigo LIKE 'V_') o WHERE c.codigo LIKE 'RED-%'");
        salida.WriteLine($"1,000,000 de filas en inv_existencia_red: {guardia.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(1_000_000L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM inv_existencia_red"));

        var conceptos = await e.ConsultarEscalarAsync<string>("SELECT LOWER(INSERT(INSERT(INSERT(INSERT(HEX(id), 9, 0, '-'), 14, 0, '-'), 19, 0, '-'), 24, 0, '-')) FROM cat_concepto WHERE codigo = 'RED-100000'");
        var porConcepto = new List<double>();
        var porCodigo = new List<double>();
        for (var i = 0; i < Repeticiones; i++)
        {
            var reloj = Stopwatch.StartNew();
            var r = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/inv/existencia-red?conceptoId={conceptos}", mostrador);
            porConcepto.Add(reloj.Elapsed.TotalMilliseconds);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.Equal(5, r.Cuerpo.GetProperty("sucursales").GetArrayLength());

            reloj.Restart();
            var c = await e.DesdeLaSegundaAsync(HttpMethod.Get, "/api/v1/inv/existencia-red?q=RED-100000", mostrador);
            porCodigo.Add(reloj.Elapsed.TotalMilliseconds);
            Assert.Equal(HttpStatusCode.OK, c.Estado);
        }

        var p95Concepto = porConcepto.Order().ElementAt((int)(Repeticiones * 0.95) - 1);
        var p95Codigo = porCodigo.Order().ElementAt((int)(Repeticiones * 0.95) - 1);
        salida.WriteLine($"p95 por concepto: {p95Concepto:0} ms; por código: {p95Codigo:0} ms");
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var explicar = new MySqlCommand(
                $"EXPLAIN SELECT concepto_id, sucursal_origen_id, disponible, fecha_corte FROM inv_existencia_red WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') "
                + $"AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') AND sucursal_origen_id <> sucursal_id AND concepto_id IN (UUID_TO_BIN('{conceptos}'))", conexion);
            await using var lector = await explicar.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                salida.WriteLine($"EXPLAIN: type={lector["type"]} key={lector["key"]} rows={lector["rows"]}");
            }
        }

        Assert.True(p95Concepto < 1000, $"p95 por concepto {p95Concepto} ms");
        Assert.True(p95Codigo < 1000, $"p95 por código {p95Codigo} ms");
    }
}
