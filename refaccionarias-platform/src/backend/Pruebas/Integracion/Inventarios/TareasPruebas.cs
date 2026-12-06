using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Tareas programadas (SPEC-INV-001 §9, BR-INV-012): las reservas vencidas se liberan solas y la verificación detecta un saldo que no suma sus movimientos sin tocar ningún movimiento.</summary>
public sealed class TareasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?>(EscenarioInventarios.Ajustes) { ["Plataforma:Inventarios:TareasProgramadas"] = "false" });

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_012_la_tarea_libera_las_reservas_vencidas_con_su_motivo_y_su_evento_y_repetirla_no_duplica()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "TAR-1");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 5m)).EsCorrecto);
        var ahora = e.Reloj.Ahora;
        async Task Reservar(decimal cantidad, DateTimeOffset? vigencia) =>
            Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(EscenarioInventarios.Linea("ven.pedido_linea"), Guid.Parse(producto), Guid.Parse(almacen), cantidad, vigencia, false, CancellationToken.None))).EsCorrecto);
        await Reservar(2m, ahora.AddHours(1));
        await Reservar(3m, ahora.AddDays(3));
        await Reservar(1m, null);
        Assert.Equal(6m, await e.ReservadoAsync(producto, almacen));

        Assert.Equal(0, await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().LiberarReservasVencidasAsync(CancellationToken.None)));

        e.Reloj.Avanzar(TimeSpan.FromHours(2));
        var vencidas = await e.ObtenerAsync("/api/v1/inv/reservas?vencidas=true", admin);
        Assert.Equal(1, vencidas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().LiberarReservasVencidasAsync(CancellationToken.None)));
        Assert.Equal(0, await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().LiberarReservasVencidasAsync(CancellationToken.None)));

        Assert.Equal(4m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "estado = 'liberada' AND liberada_motivo = 'vencida'"));
        Assert.Equal(2, await e.ContarAsync("inv_reserva", "estado = 'activa'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.liberada' AND cuerpo LIKE '%vencida%'"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_002_la_verificacion_detecta_un_saldo_que_no_suma_sus_movimientos_y_no_edita_ningun_movimiento()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "VER-1");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 5m)).EsCorrecto);

        var limpia = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().VerificarSaldosAsync(CancellationToken.None));
        Assert.Equal(0, limpia.Sum(v => v.Diferencias));
        Assert.Equal(1, limpia.Sum(v => v.SaldosRevisados));

        // Un saldo alterado por fuera: la verificación lo registra con su detalle y deja los movimientos como estaban.
        await e.EjecutarAsync($"UPDATE inv_saldo SET existencia = existencia + 3 WHERE concepto_id = UUID_TO_BIN('{producto}')");
        var sucia = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().VerificarSaldosAsync(CancellationToken.None));
        Assert.Equal(1, sucia.Sum(v => v.Diferencias));
        Assert.Equal(2, await e.ContarAsync("inv_verificacion"));
        Assert.Equal(1, await e.ContarAsync("inv_verificacion", "diferencias = 1 AND detalle IS NOT NULL"));
        Assert.Equal(10m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(sentido * cantidad) FROM inv_movimiento"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_81_la_tarea_diaria_recorre_una_sucursal_con_movimientos_y_sin_ningun_saldo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "VER-2");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 4m, 5m)).EsCorrecto);
        await e.EjecutarAsync("DELETE FROM inv_saldo");

        var resultado = Assert.Single(await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().VerificarSaldosAsync(CancellationToken.None)));

        Assert.Equal((0, 1), (resultado.SaldosRevisados, resultado.Diferencias));
        Assert.Equal(1, await e.ContarAsync("inv_verificacion", "diferencias = 1 AND detalle IS NOT NULL"));
        Assert.Equal(0, await e.ContarAsync("inv_saldo"));
    }
}
