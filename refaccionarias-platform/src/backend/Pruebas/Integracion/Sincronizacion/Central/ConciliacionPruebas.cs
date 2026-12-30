using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>IT-1319 (SC-039): la alerta se apaga sola. IT-430 (SYN-04): conciliación diaria (SPEC-SYN-002 §8.10; NFR-SIN-02). Totales por módulo del día local cerrado; datos ficticios.</summary>
public sealed class ConciliacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateOnly Dia = new(2026, 11, 29);

    private async Task<SucursalEnlazada> EnlazadaConVentasAsync(int ventas, EstadoDeExportadorDePrueba? central = null)
    {
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, serviciosCentral: ModuloDeVentasDePrueba.Servicios(central ?? new()), serviciosSucursal: ModuloDeVentasDePrueba.Servicios(new()));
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

    private const string Marca = "SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta = 'alerta_conciliacion' AND alerta_en IS NOT NULL";
    private const string SinMarca = "SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta IS NULL AND alerta_en IS NULL";
    private const string RenglonesDeAlerta = "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_conciliacion'";
    private const string RenglonesDeResuelta = "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_conciliacion_resuelta'";

    private static void Avanzar(SucursalEnlazada e, int horas)
    {
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromHours(horas));
        e.Central.Reloj.Avanzar(TimeSpan.FromHours(horas));
    }

    /// <summary>La vuelta diaria de la sucursal: los días que envió y cómo terminó cada uno.</summary>
    private static async Task<List<(DateOnly?, VueltaDeConciliacion)>> VueltaDiariaAsync(SucursalEnlazada e) =>
        [.. (await e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarDelDiaCerradoAsync(CancellationToken.None))).Select(r => (r.Dia, r.Vuelta))];

    [Fact(Timeout = 240_000)]
    public async Task AC_1319_1_corregida_la_causa_el_dia_en_alerta_se_repite_a_las_24_horas_y_la_alerta_se_apaga()
    {
        var central = new EstadoDeExportadorDePrueba { DiferenciaEnLosTotales = 1m };
        await using var e = await EnlazadaConVentasAsync(2, central);
        Assert.Equal([(Dia, VueltaDeConciliacion.Alerta)], await VueltaDiariaAsync(e));
        Assert.Equal(1, await e.EnCentralAsync(Marca));

        central.DiferenciaEnLosTotales = 0m;
        Avanzar(e, 24);

        Assert.Equal([(Dia, VueltaDeConciliacion.Cuadra), (Dia.AddDays(1), VueltaDeConciliacion.Cuadra)], await VueltaDiariaAsync(e));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado <> 'cuadra'"));
        Assert.Equal(1, await e.EnCentralAsync(SinMarca));
        Assert.Equal(1, await e.EnCentralAsync(RenglonesDeResuelta));
        Assert.Equal(1, await e.EnCentralAsync(RenglonesDeAlerta));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1319_2_que_cuadre_el_dia_siguiente_no_apaga_la_alerta_del_dia_que_fallo()
    {
        await using var e = await EnlazadaConVentasAsync(2);
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM prueba_venta ORDER BY importe LIMIT 1");
        Assert.Equal(VueltaDeConciliacion.Alerta, (await ConciliarAsync(e, Dia)).Vuelta);

        Assert.Equal(VueltaDeConciliacion.Cuadra, (await ConciliarAsync(e, Dia.AddDays(1))).Vuelta);

        Assert.Equal(1, await e.EnCentralAsync(Marca));
        Assert.Equal(0, await e.EnCentralAsync(RenglonesDeResuelta));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("alerta_identidad")]
    [InlineData("alerta_secuencia")]
    [InlineData("alerta_identidad_ajena")]
    public async Task AC_1319_3_una_conciliacion_limpia_no_apaga_las_otras_alertas(string alerta)
    {
        await using var e = await EnlazadaConVentasAsync(1);
        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET alerta = '{alerta}', alerta_en = '2026-11-28 10:00:00.000'");

        Assert.Equal(VueltaDeConciliacion.Cuadra, (await ConciliarAsync(e, Dia)).Vuelta);

        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta = '{alerta}' AND alerta_en = '2026-11-28 10:00:00.000'"));
        Assert.Equal(0, await e.EnCentralAsync(RenglonesDeResuelta));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1319_4_una_diferencia_no_tapa_la_alerta_de_identidad_y_corregirla_no_la_apaga()
    {
        const string Identidad = "SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta = 'alerta_identidad' AND alerta_en = '2026-11-28 10:00:00.000'";
        var central = new EstadoDeExportadorDePrueba { DiferenciaEnLosTotales = 1m };
        await using var e = await EnlazadaConVentasAsync(1, central);
        _ = await e.Central.EjecutarSqlAsync("UPDATE syn_estado_sucursal SET alerta = 'alerta_identidad', alerta_en = '2026-11-28 10:00:00.000'");

        Assert.Equal(VueltaDeConciliacion.Alerta, (await ConciliarAsync(e, Dia)).Vuelta);
        Assert.Equal(1, await e.EnCentralAsync(Identidad));
        Assert.Equal(1, await e.EnCentralAsync(RenglonesDeAlerta));

        central.DiferenciaEnLosTotales = 0m;
        Assert.Equal(VueltaDeConciliacion.Cuadra, (await ConciliarAsync(e, Dia)).Vuelta);
        Assert.Equal(1, await e.EnCentralAsync(Identidad));
        Assert.Equal(0, await e.EnCentralAsync(RenglonesDeResuelta));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1319_5_el_dia_en_alerta_se_repite_cada_24_horas_y_no_antes_sin_otro_renglon_de_bitacora()
    {
        await using var e = await EnlazadaConVentasAsync(2);
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM prueba_venta ORDER BY importe LIMIT 1");
        Assert.Equal([(Dia, VueltaDeConciliacion.Alerta)], await VueltaDiariaAsync(e));
        _ = await e.Central.EjecutarSqlAsync("UPDATE syn_estado_sucursal SET alerta_en = '2026-11-30 01:00:00.000'");

        // La fila de un módulo que ya no existe se queda en alerta con su fecha vieja: no debe adelantar la repetición.
        await e.Sucursal.EjecutarAsync(
            "INSERT INTO syn_conciliacion (id, empresa_id, sucursal_id, dia, modulo, totales_sucursal, estado, creado_en, actualizado_en) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, dia, 'retirado', '{}', 'alerta', '2026-11-01', '2026-11-01' FROM syn_conciliacion WHERE modulo = 'pruebad'");

        Avanzar(e, 23);
        Assert.Equal([(Dia.AddDays(1), VueltaDeConciliacion.Cuadra)], await VueltaDiariaAsync(e));

        Avanzar(e, 1);
        Assert.Equal([(Dia, VueltaDeConciliacion.Alerta)], await VueltaDiariaAsync(e));
        Assert.Empty(await VueltaDiariaAsync(e));
        Assert.Equal(1, await e.EnCentralAsync(RenglonesDeAlerta));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_estado_sucursal WHERE alerta = 'alerta_conciliacion' AND alerta_en = '2026-11-30 01:00:00.000'"));

        // Con la marca en nulo, el mismo día la vuelve a encender, también sin otro renglón.
        _ = await e.Central.EjecutarSqlAsync("UPDATE syn_estado_sucursal SET alerta = NULL, alerta_en = NULL");
        Assert.Equal(VueltaDeConciliacion.Alerta, (await ConciliarAsync(e, Dia)).Vuelta);
        Assert.Equal(1, await e.EnCentralAsync(Marca));
        Assert.Equal(1, await e.EnCentralAsync(RenglonesDeAlerta));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1319_6_una_peticion_sin_modulos_o_con_otro_dia_por_repetir_no_apaga_la_alerta()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: ModuloDeVentasDePrueba.Servicios(new()));
        _ = await c.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        using (servidor)
        {
            async Task<string> EnviarAsync(string dia, string modulos)
            {
                var r = await c.ConTokenAsync("conciliaciones", token, $"{{\"dia\":\"{dia}\",\"modulos\":[{modulos}]}}");
                Assert.True(r.Estado == System.Net.HttpStatusCode.OK, r.Texto);
                return r.Cuerpo.GetProperty("estado").GetString()!;
            }

            const string Cuadran = "{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":0,\"importe\":0}}";

            // Sin módulos: marca encendida y ninguna fila sin cuadrar, para que solo la detenga la condición de los módulos.
            Assert.Equal("cuadra", await EnviarAsync("2026-11-27", Cuadran));
            _ = await c.EjecutarSqlAsync("UPDATE syn_estado_sucursal SET alerta = 'alerta_conciliacion', alerta_en = '2026-11-28 10:00:00.000'");
            Assert.Equal("cuadra", await EnviarAsync("2026-11-29", string.Empty));
            Assert.Equal(1L, Convert.ToInt64(await c.EscalarAsync(Marca), System.Globalization.CultureInfo.InvariantCulture));

            // Otro día por repetir: el que cuadra no apaga.
            _ = await c.EjecutarSqlAsync("UPDATE syn_conciliacion SET estado = 'repetir' WHERE dia = '2026-11-27'");
            Assert.Equal("cuadra", await EnviarAsync("2026-11-28", Cuadran));
            Assert.Equal(1L, Convert.ToInt64(await c.EscalarAsync(Marca), System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(0L, Convert.ToInt64(await c.EscalarAsync(RenglonesDeResuelta), System.Globalization.CultureInfo.InvariantCulture));

            // Al cuadrar ese día, se apaga.
            Assert.Equal("cuadra", await EnviarAsync("2026-11-27", Cuadran));
            Assert.Equal(1L, Convert.ToInt64(await c.EscalarAsync(SinMarca), System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
