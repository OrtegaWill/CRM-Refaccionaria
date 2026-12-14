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
/// IT-597 (SPEC-SYN-005 §5 y §6 paso 4; ADR-015 punto 1; AC-V2-35): la orden <c>suspenderVenta</c> en la sucursal y la guardia de
/// <c>POST /pos/ventas</c> y <c>POST /ven/documentos</c>. La orden se ejecuta como lo hace <see cref="EjecutarOrdenesDelCentral"/> (en su transacción,
/// con el contexto del enlace); el flujo completo desde el central está en <c>Central/EmergenciaPruebas</c>. Reabrir la venta no tiene ruta en esta
/// ficha (D6): la prueba borra la fila. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaEnLaSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid EmergenciaA = Guid.Parse("00000000-0000-7000-8000-0000000e5971");
    private static readonly Guid EmergenciaB = Guid.Parse("00000000-0000-7000-8000-0000000e5972");
    private static readonly Guid Portal = Guid.Parse("00000000-0000-7000-8000-0000000e5979");

    private static async Task<ResultadoDeOrden> SuspenderAsync(EscenarioDeSesion e, Guid sucursalId, Guid emergenciaId, string? cuerpo = null)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var contexto = p.GetRequiredService<ContextoDeOrdenDelCentral>();
        contexto.EmpresaId = EscenarioDeSesion.EmpresaId;
        contexto.SucursalId = sucursalId;
        var orden = p.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == "suspenderVenta");
        var texto = cuerpo ?? $"{{\"emergenciaId\":\"{emergenciaId}\",\"epoca\":1}}";
        return (await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await orden.EjecutarAsync(new OrdenDelCentral(Guid.CreateVersion7(), "suspenderVenta", texto, Portal), ct)),
            CancellationToken.None)).Valor;
    }

    [Fact(Timeout = 180_000)]
    public async Task IT597_5_AC_V2_35_con_la_venta_suspendida_pos_y_ven_responden_409_sin_crear_nada_y_al_reabrir_la_misma_clave_vende()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);

        var suspendida = await SuspenderAsync(e, EscenarioDeSesion.SucursalId, EmergenciaA);
        Assert.Equal(("ejecutada", (string?)null), (suspendida.Estado, suspendida.Detalle));
        Assert.Equal(1, await e.ContarAsync(
            "core_bitacora", $"entidad = 'emergencia_local' AND accion = 'suspender_venta' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.solicitadaPor')) = '{Portal}'"));

        // Repetida: no cambia nada. Cuerpo no válido: se rechaza.
        Assert.Equal("ejecutada", (await SuspenderAsync(e, EscenarioDeSesion.SucursalId, EmergenciaA)).Estado);
        Assert.Equal(("rechazada", "cuerpo_no_valido"), Par(await SuspenderAsync(e, EscenarioDeSesion.SucursalId, EmergenciaB, "{\"epoca\":1}")));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'emergencia_local'"));

        // AC-V2-35: POS y VEN responden 409 syn.emergencia.activa y no crean documento, pago ni evento.
        var documento = EscenarioVentas.NuevoId();
        object[] pago = [MarcoDeCobro.Pago("efectivo", 100m, id: Guid.Parse("00000000-0000-7000-8000-0000000e597a"))];
        var venta = await m.VenderAsync(m.Cajero, documento, 100m, pago, "emergencia-597-a");
        Assert.True(venta.Estado == HttpStatusCode.Conflict && venta.Codigo == "syn.emergencia.activa", venta.Texto);
        var enVen = await e.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), [new(m.Producto, 1m)], 100m, clave: "emergencia-597-b");
        Assert.True(enVen.Estado == HttpStatusCode.Conflict && enVen.Codigo == "syn.emergencia.activa", enVen.Texto);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.%' OR tipo LIKE 'pos.pago.%'"));

        // Sin permiso sigue siendo 403: la guardia corre después del permiso.
        var sinCobro = await e.ConPermisosAsync("sincobro597", "ven.venta.crear");
        var prohibida = await m.VenderAsync(sinCobro, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "emergencia-597-c");
        Assert.Equal(HttpStatusCode.Forbidden, prohibida.Estado);

        // D6: se reabre borrando la fila. El 409 no quedó bajo la clave: el mismo reintento ahora vende.
        await e.EjecutarAsync("DELETE FROM syn_emergencia_local");
        var reintento = await m.VenderAsync(m.Cajero, documento, 100m, pago, "emergencia-597-a"); // la misma petición, byte a byte
        Assert.True(reintento.Estado == HttpStatusCode.Created, reintento.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}')"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT597_6_la_venta_suspendida_de_otra_sucursal_no_detiene_la_de_esta_y_solo_hay_una_activa_por_sucursal()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);

        Assert.Equal("ejecutada", (await SuspenderAsync(e, EscenarioDeSesion.OtraSucursalId, EmergenciaA)).Estado);
        Assert.Equal(("ejecutada", "ya_suspendida_por_otra"), Par(await SuspenderAsync(e, EscenarioDeSesion.OtraSucursalId, EmergenciaB)));
        Assert.Equal(1, await e.ContarAsync("syn_emergencia_local", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));

        var venta = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)], "emergencia-597-d");
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
    }

    private static (string, string?) Par(ResultadoDeOrden r) => (r.Estado, r.Detalle);
}
