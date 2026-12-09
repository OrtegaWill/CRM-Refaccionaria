using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>IT-430 (SYN-04): conciliación diaria (SPEC-SYN-002 §8.10; NFR-SIN-02). Totales por módulo del día local cerrado; datos ficticios.</summary>
public sealed class ConciliacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateOnly Dia = new(2026, 11, 29);

    private async Task<SucursalEnlazada> EnlazadaConVentasAsync(int ventas)
    {
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, serviciosCentral: ModuloDeVentasDePrueba.Servicios(new()), serviciosSucursal: ModuloDeVentasDePrueba.Servicios(new()));
        _ = await e.Central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        await e.Sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        for (var n = 1; n <= ventas; n++)
        {
            _ = await e.EnAlcanceAsync(async s =>
            {
                await LineaBasePruebas.VenderAsync(s, n);
                return 0;
            });
        }

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        return e;
    }

    private static Task<ResultadoDeConciliacion> ConciliarAsync(SucursalEnlazada e, DateOnly dia) =>
        e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarAsync(dia, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task IT430_6_con_todo_aplicado_no_hay_diferencias_y_el_dia_cerrado_es_el_de_ayer_en_UTC()
    {
        await using var e = await EnlazadaConVentasAsync(3);

        var resultados = await e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarDelDiaCerradoAsync(CancellationToken.None));

        var unico = Assert.Single(resultados);
        Assert.Equal((VueltaDeConciliacion.Cuadra, 0, Dia), (unico.Vuelta, unico.Diferencias, unico.Dia!.Value));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado = 'cuadra' AND dia = '2026-11-29' AND modulo = 'pruebad'"));
        // IT-464: CORE también se exporta en el anfitrión completo y concilia su propia fila (una por módulo).
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado = 'cuadra' AND dia = '2026-11-29' AND modulo = 'core'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta IS NOT NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_6_una_diferencia_sin_eventos_pendientes_es_alerta()
    {
        await using var e = await EnlazadaConVentasAsync(3);
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM prueba_venta ORDER BY importe LIMIT 1");

        var r = await ConciliarAsync(e, Dia);

        Assert.Equal(VueltaDeConciliacion.Alerta, r.Vuelta);
        Assert.True(r.Diferencias > 0);
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado = 'alerta' AND modulo = 'pruebad'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta = 'alerta_conciliacion'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_conciliacion'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_6_con_eventos_pendientes_de_aplicar_no_hay_alerta_se_marca_y_se_repite()
    {
        await using var e = await EnlazadaConVentasAsync(3);
        _ = await e.EnAlcanceAsync(async s =>
        {
            await LineaBasePruebas.VenderAsync(s, 4);
            return 0;
        });
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        var r = await ConciliarAsync(e, Dia);

        Assert.Equal(VueltaDeConciliacion.Repetir, r.Vuelta);
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado = 'repetir' AND modulo = 'pruebad'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta IS NOT NULL"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_conciliacion'"));

        // Al aplicarse lo pendiente, la repetición cuadra.
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        var repetida = Assert.Single(await e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarDelDiaCerradoAsync(CancellationToken.None)));
        Assert.Equal(VueltaDeConciliacion.Cuadra, repetida.Vuelta);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado <> 'cuadra'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_7_el_dia_local_usa_la_zona_de_la_empresa_distinta_de_UTC()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await e.Sucursal.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'Pacific/Kiritimati'");

        // 2026-11-30 12:00 UTC es 2026-12-01 02:00 en Kiritimati (+14): el día local cerrado es el 30 de noviembre, no el 29.
        var resultados = await e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarDelDiaCerradoAsync(CancellationToken.None));

        Assert.Equal(new DateOnly(2026, 11, 30), Assert.Single(resultados).Dia);
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE dia = '2026-11-30' AND modulo = 'pruebad'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE dia = '2026-11-29' AND modulo = 'pruebad'"));
    }
}
