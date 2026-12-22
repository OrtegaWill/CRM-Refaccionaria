using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-796 (SPEC-SYN-002 §8.3, BR-SYN-004): el central lee los eventos de una operación en el orden (época, secuencia) sin ordenar filas con el cuerpo JSON,
/// que agotaba la memoria de ordenación de MySQL (<c>Out of sort memory</c>, hallazgo de IT-780). Eventos escritos directo en la bandeja de entrada;
/// <c>LeerEventosAsync</c> es interno y se invoca por reflexión (el proyecto de pruebas no lo ve). Identificadores ficticios con literales propios (L4).
/// </summary>
public sealed class OrdenDeEventosDeLaOperacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Operacion = G(796, 0xa01);

    /// <summary>Un evento recibido (o en el estado dado) en la bandeja de entrada; el identificador crece con el orden de inserción, no con la secuencia.</summary>
    private static Task<int> InsertarAsync(EscenarioCentral c, long id, Guid sucursal, int epoca, long secuencia, string estado, string cuerpo) =>
        c.EjecutarSqlAsync(
            "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, operacion_id, tipo, version_tipo, cuerpo, resumen, "
            + "ocurrio_en, usuario_id, dispositivo_id, recibido_en, estado) VALUES ("
            + $"UUID_TO_BIN('{G(id, 0xe96)}'), UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{sucursal}'), "
            + $"{epoca.ToString(CultureInfo.InvariantCulture)}, {secuencia.ToString(CultureInfo.InvariantCulture)}, UUID_TO_BIN('{Operacion}'), 'pruebar.evento.ficticio', 1, "
            + $"'{cuerpo}', UNHEX(SHA2('{G(id, 0xe96)}', 256)), '2026-11-30 11:00:00.000', NULL, NULL, '2026-11-30 11:00:01.000', '{estado}')");

    /// <summary>
    /// Relleno: 3,000 eventos recibidos de otras operaciones de la misma sucursal. Con la tabla casi vacía MySQL recorre el índice único y devuelve en orden sin ordenar,
    /// y la prueba no distinguiría una consulta sin <c>ORDER BY</c> ni una que ordena el cuerpo; con volumen elige el índice de la operación y sí ordena (IT-796, mutaciones M1 y M2).
    /// </summary>
    private static async Task RellenarAsync(EscenarioCentral c)
    {
        for (var lote = 0; lote < 6; lote++)
        {
            var filas = Enumerable.Range(0, 500).Select(i =>
            {
                var n = 10_000L + (lote * 500) + i;
                return $"(UUID_TO_BIN('{G(n, 0xe96)}'), UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{S1}'), 1, {n.ToString(CultureInfo.InvariantCulture)}, "
                    + $"UUID_TO_BIN('{G(n, 0xa02)}'), 'pruebar.evento.ficticio', 1, '{{\"n\":0}}', UNHEX(SHA2('{G(n, 0xe96)}', 256)), '2026-11-30 11:00:00.000', NULL, NULL, '2026-11-30 11:00:01.000', 'recibido')";
            });
            _ = await c.EjecutarSqlAsync(
                "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, operacion_id, tipo, version_tipo, cuerpo, resumen, "
                + "ocurrio_en, usuario_id, dispositivo_id, recibido_en, estado) VALUES " + string.Join(",", filas));
        }

        _ = await c.EjecutarSqlAsync("ANALYZE TABLE syn_bandeja_entrada");
    }

    /// <summary>Invoca <c>AplicarPendientes.LeerEventosAsync</c> dentro de una operación (transacción), con el ajuste previo de la conexión que pida la prueba.</summary>
    private static async Task<IReadOnlyList<SobreDeEvento>> LeerAsync(EscenarioCentral c, Guid sucursal, bool bloquear, string? antes = null)
    {
        var metodo = typeof(AplicarPendientes).GetMethod("LeerEventosAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        await using var alcance = c.Servicios.CreateAsyncScope();
        var conexion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        IReadOnlyList<SobreDeEvento>? leidos = null;
        var resultado = await conexion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(conexion);
                if (antes is not null)
                {
                    _ = await sql.EjecutarAsync(antes, ct);
                }

                leidos = await (Task<IReadOnlyList<SobreDeEvento>>)metodo.Invoke(null, [sql, sucursal, Operacion, new[] { "recibido" }, bloquear, ct])!;
                return Resultado.Correcto();
            },
            CancellationToken.None);
        Assert.True(resultado.EsCorrecto);
        return leidos!;
    }

    [Fact(Timeout = 900_000)]
    public async Task SPEC_SYN_002_los_eventos_de_una_operacion_se_leen_por_epoca_y_secuencia_aunque_se_insertaron_al_reves()
    {
        var (c, _, _, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        // Orden de inserción (e identificador): (2,1), (1,5), (1,3). El orden pedido es (1,3), (1,5), (2,1).
        _ = await InsertarAsync(c, 1, S1, 2, 1, "recibido", "{\"n\":1}");
        _ = await InsertarAsync(c, 2, S1, 1, 5, "recibido", "{\"n\":2}");
        _ = await InsertarAsync(c, 3, S1, 1, 3, "recibido", "{\"n\":3}");
        await RellenarAsync(c);

        foreach (var bloquear in new[] { false, true })
        {
            var eventos = await LeerAsync(c, S1, bloquear);
            Assert.Equal([(1, 3L), (1, 5L), (2, 1L)], eventos.Select(e => (e.Epoca, e.Secuencia)));
            Assert.Equal(["{\"n\": 3}", "{\"n\": 2}", "{\"n\": 1}"], eventos.Select(e => e.Datos));
            Assert.All(eventos, e => Assert.Equal(Operacion, e.OperacionId));
        }
    }

    [Fact(Timeout = 900_000)]
    public async Task IT_796_un_evento_de_800_KB_se_lee_con_el_buffer_de_ordenacion_por_omision()
    {
        var (c, _, _, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        const int Bytes = 800_000;
        _ = await InsertarAsync(c, 1, S1, 1, 2, "recibido", "{\"relleno\":\"" + new string('a', Bytes) + "\"}");
        _ = await InsertarAsync(c, 2, S1, 1, 1, "recibido", "{\"n\":2}");
        await RellenarAsync(c);

        // Memoria de ordenación mínima (32 KB) solo en la conexión de la prueba: la consulta vieja, que ordenaba el cuerpo, fallaba con este valor.
        var eventos = await LeerAsync(c, S1, true, "SET SESSION sort_buffer_size = 32768");

        Assert.Equal([(1, 1L), (1, 2L)], eventos.Select(e => (e.Epoca, e.Secuencia)));
        Assert.Equal(Bytes + "{\"relleno\": \"\"}".Length, eventos[1].Datos.Length);
    }

    [Fact(Timeout = 900_000)]
    public async Task IT_796_filtra_por_sucursal_y_estado()
    {
        var (c, _, _, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        _ = await InsertarAsync(c, 1, S1, 1, 1, "recibido", "{\"n\":1}");
        _ = await InsertarAsync(c, 2, S2, 1, 1, "recibido", "{\"n\":2}");
        _ = await InsertarAsync(c, 3, S1, 1, 2, "aplicado", "{\"n\":3}");
        _ = await InsertarAsync(c, 4, S1, 1, 3, "recibido", "{\"n\":4}");

        var de1 = await LeerAsync(c, S1, true);
        var de2 = await LeerAsync(c, S2, false);

        Assert.Equal([(1, 1L), (1, 3L)], de1.Select(e => (e.Epoca, e.Secuencia)));
        Assert.All(de1, e => Assert.Equal(S1, e.SucursalId));
        Assert.Equal([(1, 1L)], de2.Select(e => (e.Epoca, e.Secuencia)));
        Assert.Equal(S2, de2.Single().SucursalId);
    }
}
