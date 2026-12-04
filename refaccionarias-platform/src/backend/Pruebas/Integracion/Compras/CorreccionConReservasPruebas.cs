using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>La corrección de una recepción respeta lo reservado (enmienda de SPEC-INV-001, R26-3 y R26-4; CP-INV-55, 57, 58 y 60). Datos ficticios.</summary>
public sealed class CorreccionConReservasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task ReservarAsync(MarcoDeCompras m, decimal cantidad) =>
        Assert.True((await m.E.ComoAsync(m.Admin, s => s.GetRequiredService<IReservas>().ReservarAsync(
            EscenarioInventarios.Linea("ven.documento_linea"), Guid.Parse(m.Producto), Guid.Parse(m.Almacen), cantidad, null, false, CancellationToken.None))).EsCorrecto);

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_55_57_corregir_sobre_lo_reservado_es_422_sin_escribir_y_pasa_tras_liberar()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-R26");
        await ReservarAsync(m, 5m);
        await ReservarAsync(m, 3m);
        var movimientos = await e.ContarAsync("inv_movimiento");
        const string Bitacora = "entidad LIKE 'com\\_%' OR entidad LIKE 'inv\\_%'";
        const string Eventos = "tipo LIKE 'com.%' OR tipo LIKE 'inv.%'";
        var (bitacora, eventos) = (await e.ContarAsync("core_bitacora", Bitacora), await e.ContarAsync("syn_bandeja_salida", Eventos));

        var rechazo = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 5m, 0m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("com.recepcion.correccion_afecta_reservas", rechazo.Codigo);
        Assert.Equal(3m, rechazo.Cuerpo.GetProperty("faltante").GetDecimal());
        Assert.Equal(r.RecepcionLinea, rechazo.Cuerpo.GetProperty("recepcionLineaId").GetString());
        Assert.Equal(2, rechazo.Cuerpo.GetProperty("reservas").GetArrayLength());
        Assert.Equal("ven.documento_linea", rechazo.Cuerpo.GetProperty("reservas")[0].GetProperty("origen").GetProperty("tipo").GetString());
        Assert.Equal(3m, rechazo.Cuerpo.GetProperty("reservas")[0].GetProperty("pendiente").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("com_recepcion"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal((bitacora, eventos), (await e.ContarAsync("core_bitacora", Bitacora), await e.ContarAsync("syn_bandeja_salida", Eventos)));

        var reserva = rechazo.Cuerpo.GetProperty("reservas")[0].GetProperty("reservaId").GetString();
        var liberada = await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", m.Admin, new { motivo = "Se corrige la recepción", version = 1 });
        Assert.True(liberada.Estado == HttpStatusCode.OK, liberada.Texto);

        var pasa = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 5m, 0m);
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(5m, await e.ReservadoAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_recepcion' AND accion = 'corregir'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.liberada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.recepcion.corregida'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.liberada' AND secuencia < (SELECT x.secuencia FROM (SELECT secuencia FROM syn_bandeja_salida WHERE tipo = 'com.recepcion.corregida') x)"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_58_con_parte_ya_vendida_la_correccion_sigue_siendo_sin_existencia()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-R58");
        Assert.True((await e.SalidaAsync(m.Admin, m.Producto, m.Almacen, 7m)).EsCorrecto);

        var rechazo = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 5m, 0m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("com.recepcion.correccion_sin_existencia", rechazo.Codigo);
        Assert.Equal(3m, await e.ExistenciaAsync(m.Producto, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_60_corregir_lo_danado_de_un_almacen_no_vendible_con_reservado_sigue_la_misma_regla()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var danados = await e.AlmacenAsync(m.Admin, "DAN", "noVendible");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/com.danados_destino", m.Admin, new { nivel = "sucursal", valor = "noVendible" })).Estado);
        var (compra, linea) = await m.CompraAsync(10m, 100m, "FAC-R60");
        var (recepcion, recepcionLinea) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var recibida = await m.RecibirAsync(m.Admin, compra, new { recepcionId = recepcion, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = linea, cantidadRecibida = 5m, cantidadDanada = 5m, almacenDanadosId = danados } } });
        Assert.True(recibida.Estado == HttpStatusCode.Created, recibida.Texto);
        // El contrato no reserva en un almacén no vendible: lo reservado se siembra como dato previo.
        await e.EjecutarAsync($"UPDATE inv_saldo SET reservado = 4 WHERE concepto_id = UUID_TO_BIN('{m.Producto}') AND almacen_id = UUID_TO_BIN('{danados}')");
        var movimientos = await e.ContarAsync("inv_movimiento");

        var rechazo = await m.CorregirAutorizadaAsync(recepcion.ToString(), Guid.CreateVersion7(), recepcionLinea.ToString(), 5m, 0m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("com.recepcion.correccion_afecta_reservas", rechazo.Codigo);
        Assert.Equal(4m, rechazo.Cuerpo.GetProperty("faltante").GetDecimal());
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, danados));
    }
}
