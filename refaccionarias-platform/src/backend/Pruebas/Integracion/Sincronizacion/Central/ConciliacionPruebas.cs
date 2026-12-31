using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>IT-1351: la repetición se ordena por último intento. IT-1347: tope y corte al repetir la conciliación. IT-1319 (SC-039): la alerta se apaga sola. IT-430 (SYN-04): conciliación diaria (SPEC-SYN-002 §8.10; NFR-SIN-02). Totales por módulo del día local cerrado; datos ficticios.</summary>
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

    /// <summary>Deja días antiguos marcados <c>repetir</c> en la sucursal: son elegibles en la siguiente vuelta sin esperar 24 horas.</summary>
    private static Task PorRepetirAsync(SucursalEnlazada e, params DateOnly[] dias) => SembrarAsync(e, "repetir", "2026-11-30", dias);

    /// <summary>Deja días antiguos en <c>alerta</c> desde hace más de 24 horas, todos con la misma fecha de guardado.</summary>
    private static Task EnAlertaAsync(SucursalEnlazada e, params DateOnly[] dias) => SembrarAsync(e, "alerta", "2026-11-28", dias);

    private static async Task SembrarAsync(SucursalEnlazada e, string estado, string actualizadoEn, DateOnly[] dias)
    {
        foreach (var dia in dias)
        {
            await e.Sucursal.EjecutarAsync(
                "INSERT INTO syn_conciliacion (id, empresa_id, sucursal_id, dia, modulo, totales_sucursal, estado, creado_en, actualizado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), "
                + $"'{dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}', 'pruebad', '{{}}', '{estado}', '{actualizadoEn}', '{actualizadoEn}')");
        }
    }

    private static bool EsDeConciliacion(HttpRequestMessage peticion) => peticion.RequestUri!.AbsolutePath.EndsWith("/conciliaciones", StringComparison.Ordinal);

    /// <summary>
    /// Anota, en orden de envío, el día de cada petición a <c>/conciliaciones</c> y la deja llegar al central, salvo que <paramref name="responder"/> dé otra respuesta.
    /// </summary>
    private static List<DateOnly> DiasEnviados(SucursalEnlazada e, Func<DateOnly, HttpResponseMessage?>? responder = null)
    {
        var enviados = new List<DateOnly>();
        e.Red.InterceptarOtras = peticion =>
        {
            if (EsDeConciliacion(peticion))
            {
                using var gzip = new GZipStream(peticion.Content!.ReadAsStream(), CompressionMode.Decompress);
                using var lector = new StreamReader(gzip);
                var dia = DateOnly.ParseExact(JsonElement.Parse(lector.ReadToEnd()).GetProperty("dia").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                enviados.Add(dia);
                return responder?.Invoke(dia);
            }

            return null;
        };
        return enviados;
    }

    private const string FallosSeguidos = "SELECT fallos_seguidos FROM syn_enlace WHERE vigente = 1";

    [Fact(Timeout = 240_000)]
    public async Task AC_1347_1_y_2_con_la_red_cortada_hay_un_solo_intento_y_al_volver_se_envian_los_tres_dias()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await PorRepetirAsync(e, Dia.AddDays(-2), Dia.AddDays(-1));
        var antes = await e.Sucursal.ConsultarEscalarAsync<int>(FallosSeguidos);
        e.Red.Cortada = true;

        Assert.Equal([(Dia, VueltaDeConciliacion.Falla)], await VueltaDiariaAsync(e));
        Assert.Equal(1, e.Red.LlamadasA("/conciliaciones"));
        Assert.Equal(antes + 1, await e.Sucursal.ConsultarEscalarAsync<int>(FallosSeguidos));

        e.Red.Cortada = false;
        Assert.Equal(
            [(Dia.AddDays(-2), VueltaDeConciliacion.Cuadra), (Dia.AddDays(-1), VueltaDeConciliacion.Cuadra), (Dia, VueltaDeConciliacion.Cuadra)],
            await VueltaDiariaAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1347_3_van_siete_dias_por_vuelta_con_ayer_primero_y_el_resto_en_la_siguiente()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await PorRepetirAsync(e, [.. Enumerable.Range(1, 9).Reverse().Select(n => Dia.AddDays(-n))]);
        var enviados = DiasEnviados(e);

        Assert.Equal(7, (await VueltaDiariaAsync(e)).Count);
        Assert.Equal([Dia, .. Enumerable.Range(0, 6).Select(n => Dia.AddDays(n - 9))], enviados);

        enviados.Clear();
        Assert.Equal(3, (await VueltaDiariaAsync(e)).Count);
        Assert.Equal([Dia.AddDays(-3), Dia.AddDays(-2), Dia.AddDays(-1)], enviados);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1347_4_con_la_red_cortada_el_unico_intento_es_el_de_ayer_aunque_este_por_repetir()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await PorRepetirAsync(e, Dia.AddDays(-2), Dia.AddDays(-1), Dia);
        e.Red.Cortada = true;

        Assert.Equal([(Dia, VueltaDeConciliacion.Falla)], await VueltaDiariaAsync(e));
        Assert.Equal(1, e.Red.LlamadasA("/conciliaciones"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1347_5_la_falla_propia_de_un_dia_no_detiene_a_los_demas()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await PorRepetirAsync(e, Dia.AddDays(-2), Dia.AddDays(-1));

        // El primer día recibe un 500; el segundo, un 200 que no se puede leer; el tercero llega al central.
        var respuestas = new Queue<HttpResponseMessage>(
            [new HttpResponseMessage(HttpStatusCode.InternalServerError), new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("no es json") }]);
        e.Red.InterceptarOtras = peticion => EsDeConciliacion(peticion) && respuestas.TryDequeue(out var simulada) ? simulada : null;

        Assert.Equal(
            [(Dia.AddDays(-2), VueltaDeConciliacion.Falla), (Dia.AddDays(-1), VueltaDeConciliacion.Cuadra), (Dia, VueltaDeConciliacion.Falla)],
            await VueltaDiariaAsync(e));
        Assert.Equal(3, e.Red.LlamadasA("/conciliaciones"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1347_6_con_el_central_no_disponible_no_se_intenta_ningun_dia_mas_en_la_vuelta()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await PorRepetirAsync(e, Dia.AddDays(-2), Dia.AddDays(-1));

        // 0: tiempo agotado. Ningún intento guarda el día, así que cada vuelta parte de los mismos tres.
        var intentos = 0;
        foreach (var estado in new[] { 429, 502, 503, 504, 0 })
        {
            e.Red.InterceptarOtras = peticion => !EsDeConciliacion(peticion)
                ? null
                : estado == 0 ? throw new TaskCanceledException("Tiempo agotado (simulado).") : new HttpResponseMessage((HttpStatusCode)estado);

            Assert.Equal([(Dia, VueltaDeConciliacion.Falla)], await VueltaDiariaAsync(e));
            Assert.Equal(++intentos, e.Red.LlamadasA("/conciliaciones"));
        }
    }

    [Theory(Timeout = 240_000)]
    [InlineData(502)]
    [InlineData(504)]
    [InlineData(0)] // Tiempo agotado.
    public async Task AC_1351_1_el_dia_que_corta_la_vuelta_pasa_detras_de_los_demas_en_la_siguiente(int estado)
    {
        await using var e = await EnlazadaConVentasAsync(1);
        var (falla, segundo, tercero) = (Dia.AddDays(-3), Dia.AddDays(-2), Dia.AddDays(-1));
        await EnAlertaAsync(e, falla, segundo, tercero);
        var enviados = DiasEnviados(e, dia => dia != falla
            ? null
            : estado == 0 ? throw new TaskCanceledException("Tiempo agotado (simulado).") : new HttpResponseMessage((HttpStatusCode)estado));

        Assert.Equal([(falla, VueltaDeConciliacion.Falla), (Dia, VueltaDeConciliacion.Cuadra)], await VueltaDiariaAsync(e));
        Assert.Equal([Dia, falla], enviados);

        enviados.Clear();
        _ = await VueltaDiariaAsync(e);

        Assert.Equal([segundo, tercero, falla], enviados);

        // Los intentos fallidos no cambian la fecha que marca la espera de 24 horas del día en alerta.
        Assert.Equal(1, await e.EnSucursalAsync(
            $"SELECT COUNT(*) FROM syn_conciliacion WHERE dia = '{falla.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}' AND estado = 'alerta' AND actualizado_en = '2026-11-28'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1351_2_ayer_sigue_primero_aunque_haya_fallado_en_la_vuelta_anterior()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        await PorRepetirAsync(e, Dia.AddDays(-2), Dia.AddDays(-1));
        var fallaAyer = true;
        var enviados = DiasEnviados(e, dia => fallaAyer && dia == Dia ? new HttpResponseMessage(HttpStatusCode.BadGateway) : null);
        Assert.Equal([(Dia, VueltaDeConciliacion.Falla)], await VueltaDiariaAsync(e));

        fallaAyer = false;
        enviados.Clear();
        _ = await VueltaDiariaAsync(e);

        Assert.Equal([Dia, Dia.AddDays(-2), Dia.AddDays(-1)], enviados);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1351_3_siete_dias_que_siempre_fallan_no_dejan_fuera_al_sano_mas_nuevo()
    {
        await using var e = await EnlazadaConVentasAsync(1);
        DateOnly[] rotos = [.. Enumerable.Range(0, 7).Select(n => Dia.AddDays(n - 9))];
        var sano = Dia.AddDays(-1);
        await PorRepetirAsync(e, [.. rotos, sano]);
        var enviados = DiasEnviados(e, dia => rotos.Contains(dia) ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : null);

        _ = await VueltaDiariaAsync(e);
        Assert.Equal([Dia, .. rotos[..6]], enviados);

        enviados.Clear();
        var segunda = await VueltaDiariaAsync(e);

        Assert.Equal([rotos[6], sano, .. rotos[..5]], enviados);
        Assert.Contains(((DateOnly?)sano, VueltaDeConciliacion.Cuadra), segunda);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_1351_5_con_mas_de_siete_dias_en_alerta_la_marca_se_apaga_solo_cuando_cuadran_todos()
    {
        var central = new EstadoDeExportadorDePrueba { DiferenciaEnLosTotales = 1m };
        await using var e = await EnlazadaConVentasAsync(1, central);
        for (var n = 0; n < 9; n++)
        {
            Assert.Equal(VueltaDeConciliacion.Alerta, (await ConciliarAsync(e, Dia.AddDays(-n))).Vuelta);
        }

        central.DiferenciaEnLosTotales = 0m;
        Avanzar(e, 24);

        Assert.Equal(7, (await VueltaDiariaAsync(e)).Count);
        Assert.Equal(1, await e.EnCentralAsync(Marca));
        Assert.Equal(0, await e.EnCentralAsync(RenglonesDeResuelta));

        Assert.Equal(3, (await VueltaDiariaAsync(e)).Count);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_conciliacion WHERE estado <> 'cuadra'"));
        Assert.Equal(1, await e.EnCentralAsync(SinMarca));
        Assert.Equal(1, await e.EnCentralAsync(RenglonesDeResuelta));
    }
}
