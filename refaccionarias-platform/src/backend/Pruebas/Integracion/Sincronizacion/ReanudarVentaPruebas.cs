using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-683 (SPEC-SYN-005 §8; ADR-015 puntos 1 y 9.5; DEC-278): la orden <c>reanudarVenta</c> en la sucursal. Las órdenes se ejecutan como lo hace
/// <see cref="EjecutarOrdenesDelCentral"/> (en su transacción, con el contexto del enlace); el flujo desde el central está en
/// <c>Central/ConciliacionDeEmergenciaPruebas</c>. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ReanudarVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid EmergenciaA = Guid.Parse("00000000-0000-7000-8000-0000000e6831");
    private static readonly Guid EmergenciaB = Guid.Parse("00000000-0000-7000-8000-0000000e6832");
    private static readonly Guid Gerente = Guid.Parse("00000000-0000-7000-8000-0000000e6839");

    private static async Task<ResultadoDeOrden> OrdenAsync(EscenarioDeSesion e, string tipo, Guid emergenciaId, string? cuerpo = null)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var contexto = p.GetRequiredService<ContextoDeOrdenDelCentral>();
        contexto.EmpresaId = EscenarioDeSesion.EmpresaId;
        contexto.SucursalId = EscenarioDeSesion.SucursalId;
        var orden = p.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == tipo);
        var texto = cuerpo ?? $"{{\"emergenciaId\":\"{emergenciaId}\",\"epoca\":1}}";
        return (await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await orden.EjecutarAsync(new OrdenDelCentral(Guid.CreateVersion7(), tipo, texto, Gerente), ct)),
            CancellationToken.None)).Valor;
    }

    private static async Task<bool> SuspendidaAsync(EscenarioDeSesion e)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<IEmergenciaDeLaSucursal>()
            .SuspendidaAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None);
    }

    private static (string, string?) Par(ResultadoDeOrden r) => (r.Estado, r.Detalle);

    [Fact(Timeout = 180_000)]
    public async Task IT683_R1_reanudar_venta_reabre_la_venta_409_antes_y_201_despues_con_una_sola_bitacora()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        Assert.Equal(("ejecutada", (string?)null), Par(await OrdenAsync(e, "suspenderVenta", EmergenciaA)));
        var antes = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "reanudar-683-a");
        Assert.True(antes.Estado == HttpStatusCode.Conflict && antes.Codigo == "syn.emergencia.activa", antes.Texto);

        Assert.Equal(("rechazada", "cuerpo_no_valido"), Par(await OrdenAsync(e, "reanudarVenta", EmergenciaA, "{\"emergenciaId\":\"" + EmergenciaA + "\"}")));
        Assert.True(await SuspendidaAsync(e));

        Assert.Equal(("ejecutada", (string?)null), Par(await OrdenAsync(e, "reanudarVenta", EmergenciaA)));
        Assert.Equal(("ejecutada", "ya_reanudada"), Par(await OrdenAsync(e, "reanudarVenta", EmergenciaA)));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local", $"emergencia_id = UUID_TO_BIN('{EmergenciaA}') AND estado = 'aplicada'"));
        Assert.Equal(1, await e.ContarAsync(
            "core_bitacora", $"entidad = 'emergencia_local' AND accion = 'reanudar_venta' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.solicitadaPor')) = '{Gerente}' "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_anteriores, '$.estado')) = 'ventaSuspendida'"));

        var despues = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "reanudar-683-b");
        Assert.True(despues.Estado == HttpStatusCode.Created, despues.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_R2_mutacion_4_reanudar_antes_que_suspender_inserta_la_fila_aplicada_y_el_suspender_tardio_no_suspende()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        Assert.Equal(("ejecutada", (string?)null), Par(await OrdenAsync(e, "reanudarVenta", EmergenciaA)));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local", $"emergencia_id = UUID_TO_BIN('{EmergenciaA}') AND estado = 'aplicada' AND solicitada_por = UUID_TO_BIN('{Gerente}')"));

        Assert.Equal(("ejecutada", "ya_reanudada"), Par(await OrdenAsync(e, "suspenderVenta", EmergenciaA)));
        Assert.False(await SuspendidaAsync(e));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'emergencia_local' AND accion = 'suspender_venta'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_R3_mutacion_5_con_otra_emergencia_activa_reanudar_no_reabre_la_venta()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        Assert.Equal(("ejecutada", (string?)null), Par(await OrdenAsync(e, "suspenderVenta", EmergenciaA)));

        Assert.Equal(("ejecutada", "sigue_suspendida_por_otra"), Par(await OrdenAsync(e, "reanudarVenta", EmergenciaB)));
        Assert.True(await SuspendidaAsync(e));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local", $"emergencia_id = UUID_TO_BIN('{EmergenciaA}') AND estado = 'ventaSuspendida'"));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local", $"emergencia_id = UUID_TO_BIN('{EmergenciaB}') AND estado = 'aplicada'"));

        // La suya sí la reabre.
        Assert.Equal(("ejecutada", (string?)null), Par(await OrdenAsync(e, "reanudarVenta", EmergenciaA)));
        Assert.False(await SuspendidaAsync(e));
    }
}
