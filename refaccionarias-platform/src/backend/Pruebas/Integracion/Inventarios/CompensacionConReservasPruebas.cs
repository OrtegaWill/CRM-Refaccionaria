using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Una salida compensatoria respeta lo reservado (enmienda de SPEC-INV-001, R26; CP-INV-55 a 61). Datos ficticios.</summary>
public sealed class CompensacionConReservasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private async Task<(EscenarioDeSesion E, string Admin, string Producto, string Almacen, Guid Entrada)> PrepararAsync(decimal reservado)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var unidad = await e.UnidadAsync(admin, "PZA");
        var producto = await e.ProductoAsync(admin, unidad, "P-R26");
        var almacen = await e.AlmacenAsync(admin);
        var entrada = await e.EntradaAsync(admin, producto, almacen, 10m, 100m);
        Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);
        if (reservado > 0)
        {
            Assert.True((await ReservarAsync(e, admin, producto, almacen, reservado)).EsCorrecto);
        }

        return (e, admin, producto, almacen, entrada.Valor[0].MovimientoId);
    }

    private static Task<Compartido.Resultado<ResultadoReserva>> ReservarAsync(EscenarioDeSesion e, string token, string producto, string almacen, decimal cantidad) =>
        e.ComoAsync(token, s => s.GetRequiredService<IReservas>().ReservarAsync(
            EscenarioInventarios.Linea("ven.documento_linea"), Guid.Parse(producto), Guid.Parse(almacen), cantidad, null, false, CancellationToken.None));

    private static Task<Compartido.Resultado<ResultadoMovimiento>> CompensarAsync(EscenarioDeSesion e, string token, Guid movimiento, decimal cantidad, string tipo = "salida_devolucion_proveedor") =>
        e.ComoAsync(token, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(movimiento, EscenarioInventarios.Linea("com.correccion"), tipo, cantidad, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_55_56_compensar_por_debajo_de_lo_reservado_se_rechaza_sin_escribir_y_hasta_el_disponible_pasa()
    {
        var (e, admin, producto, almacen, entrada) = await PrepararAsync(8m);
        using var cierre = e;

        var rechazo = await CompensarAsync(e, admin, entrada, 5m);
        Assert.Equal("inv.compensacion.afecta_reservas", rechazo.Error?.Codigo);
        var datos = rechazo.Error!.Datos!;
        Assert.Equal((10m, 8m, 2m, 3m), ((decimal)datos["existencia"]!, (decimal)datos["reservado"]!, (decimal)datos["disponible"]!, (decimal)datos["faltante"]!));
        Assert.Single((System.Collections.IEnumerable)datos["reservas"]!);
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));

        var pasa = await CompensarAsync(e, admin, entrada, 2m);
        Assert.True(pasa.EsCorrecto, pasa.Error?.Mensaje);
        Assert.Equal(8m, await e.ExistenciaAsync(producto, almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_59_la_compensacion_espera_el_saldo_y_ve_la_reserva_confirmada_mientras_tanto()
    {
        var (e, admin, producto, almacen, entrada) = await PrepararAsync(0m);
        using var cierre = e;
        Task<Compartido.Resultado<ResultadoMovimiento>> compensacion;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"UPDATE inv_saldo SET reservado = 8 WHERE concepto_id = UUID_TO_BIN('{producto}')", conexion, tx))
            {
                _ = await cmd.ExecuteNonQueryAsync();
            }

            compensacion = CompensarAsync(e, admin, entrada, 5m);
            await Task.Delay(800);
            Assert.False(compensacion.IsCompleted, "La compensación debe esperar el bloqueo del saldo.");
            await tx.CommitAsync();
        }

        Assert.Equal("inv.compensacion.afecta_reservas", (await compensacion).Error?.Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_61_compensar_una_salida_con_una_entrada_no_mira_las_reservas()
    {
        var (e, admin, producto, almacen, _) = await PrepararAsync(0m);
        using var cierre = e;
        var salida = await e.SalidaAsync(admin, producto, almacen, 4m);
        Assert.True((await ReservarAsync(e, admin, producto, almacen, 6m)).EsCorrecto);

        var regreso = await CompensarAsync(e, admin, salida.Valor[0].MovimientoId, 1m, "entrada_devolucion_cliente");
        Assert.True(regreso.EsCorrecto, regreso.Error?.Mensaje);
        Assert.Equal(7m, await e.ExistenciaAsync(producto, almacen));
    }
}
