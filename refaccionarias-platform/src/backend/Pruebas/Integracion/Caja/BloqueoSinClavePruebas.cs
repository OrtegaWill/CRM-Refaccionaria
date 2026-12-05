using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-338 (H1 de la auditoría de interbloqueos): sin <c>Idempotency-Key</c>, un bloqueo mutuo (1213) o una espera agotada (1205) que nadie reintentó responde 409
/// <c>core.operacion.reintentable</c>, no 500, y no deja nada a medias. Códigos y tipos escritos como literales propios. Datos ficticios.
/// </summary>
public sealed class BloqueoSinClavePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Cajero, string Turno, string Motivo);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes, servicios: EsperaDeUnSegundoPorConexion);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var cajero = await e.ConPermisosAsync("cajero", EscenarioCaja.PermisosDeCajero);
        var caja = await e.CajaAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        return new Marco(e, cajero, await e.TurnoAsync(cajero, caja, 100m), motivo);
    }

    /// <summary>La espera por un bloqueo, de un segundo y solo en las conexiones de la operación: no se toca nada global del MySQL compartido.</summary>
    private static void EsperaDeUnSegundoPorConexion(IServiceCollection servicios)
    {
        var original = servicios.Last(d => d.ServiceType == typeof(IConexionOperacion));
        _ = servicios.Remove(original);
        servicios.AddScoped<IConexionOperacion>(proveedor =>
        {
            var operacion = (IConexionOperacion)original.ImplementationFactory!(proveedor);
            operacion.Conexion.StateChange += (remitente, cambio) =>
            {
                if (cambio.CurrentState == System.Data.ConnectionState.Open)
                {
                    using var comando = ((System.Data.Common.DbConnection)remitente!).CreateCommand();
                    comando.CommandText = "SET SESSION innodb_lock_wait_timeout = 1";
                    _ = comando.ExecuteNonQuery();
                }
            };
            return operacion;
        });
    }

    private static async Task<(long Movimientos, long Bitacora, long Eventos)> EfectosAsync(EscenarioDeSesion e) =>
        (await e.ContarAsync("pos_movimiento_caja"),
            await e.ContarAsync("core_bitacora", "entidad = 'pos_movimiento_caja'"),
            await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.movimiento.registrado'"));

    private static void AssertReintentable(RespuestaHttp respuesta)
    {
        Assert.True(respuesta.Estado == HttpStatusCode.Conflict, respuesta.Texto);
        Assert.Equal("core.operacion.reintentable", respuesta.Codigo);
        Assert.Equal("conflicto", respuesta.Propiedad("tipo"));
        Assert.False(string.IsNullOrEmpty(respuesta.Propiedad("correlacion")));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_un_retiro_sin_clave_con_el_turno_retenido_responde_409_reintentable_sin_efectos_y_se_puede_reenviar()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var movimiento = Guid.CreateVersion7();

        await using (var retenida = new MySqlConnection(e.Cadena))
        {
            await retenida.OpenAsync();
            _ = await new MySqlCommand("START TRANSACTION", retenida).ExecuteNonQueryAsync();
            _ = await new MySqlCommand($"SELECT id FROM pos_turno WHERE id = UUID_TO_BIN('{m.Turno}') FOR UPDATE", retenida).ExecuteScalarAsync();

            AssertReintentable(await e.MovimientoAsync(m.Cajero, m.Turno, "retiro", 10m, m.Motivo, movimiento));
            Assert.Equal((0L, 0L, 0L), await EfectosAsync(e));
            _ = await new MySqlCommand("ROLLBACK", retenida).ExecuteNonQueryAsync();
        }

        var reenviado = await e.MovimientoAsync(m.Cajero, m.Turno, "retiro", 10m, m.Motivo, movimiento);
        Assert.True(reenviado.Estado == HttpStatusCode.Created, reenviado.Texto);
        Assert.Equal((1L, 1L, 1L), await EfectosAsync(e));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("40001", 1213, HttpStatusCode.Conflict, "core.operacion.reintentable")]
    [InlineData("45000", 1644, HttpStatusCode.InternalServerError, "ERR-INTERNO")]
    public async Task BR_CORE_006_sin_clave_solo_el_bloqueo_es_reintentable_otra_falla_de_la_base_sigue_siendo_500(string estadoSql, int numero, HttpStatusCode estado, string codigo)
    {
        var m = await PrepararAsync();
        using var e = m.E;

        // La falla se inyecta en la bitácora, ya con el movimiento insertado: nada de la operación debe quedar.
        await e.EjecutarAsync(
            "CREATE TRIGGER prueba_falla_pos BEFORE INSERT ON core_bitacora FOR EACH ROW "
            + $"SIGNAL SQLSTATE '{estadoSql}' SET MYSQL_ERRNO = {numero}, MESSAGE_TEXT = 'falla inyectada'");
        var fallida = await e.MovimientoAsync(m.Cajero, m.Turno, "retiro", 10m, m.Motivo);
        await e.EjecutarAsync("DROP TRIGGER prueba_falla_pos");

        Assert.True(fallida.Estado == estado, fallida.Texto);
        Assert.Equal(codigo, fallida.Codigo);
        Assert.Equal((0L, 0L, 0L), await EfectosAsync(e));
    }
}
