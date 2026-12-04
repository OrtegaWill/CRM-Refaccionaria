using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>La corrección de una recepción respeta lo reservado (enmienda de SPEC-INV-001, R26-3 y R26-4; CP-INV-55, 57 y 58). Datos ficticios.</summary>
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

        var reserva = rechazo.Cuerpo.GetProperty("reservas")[0].GetProperty("reservaId").GetString();
        var liberada = await e.PublicarAsync($"/api/v1/inv/reservas/{reserva}/liberar", m.Admin, new { motivo = "Se corrige la recepción", version = 1 });
        Assert.True(liberada.Estado == HttpStatusCode.OK, liberada.Texto);

        var pasa = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 5m, 0m);
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(5m, await e.ReservadoAsync(m.Producto, m.Almacen));
    }
}
