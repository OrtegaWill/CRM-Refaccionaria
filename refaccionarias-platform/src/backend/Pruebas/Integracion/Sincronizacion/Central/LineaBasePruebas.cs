using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-430 (SYN-04): línea base «adoptar» (SPEC-SYN-002 §8.6 pasos 3 a 5; ADR-017; CP-SYN-71). La sucursal y el central son dos bases con el mismo esquema; el
/// módulo de ventas de prueba exporta, carga y totaliza <c>prueba_venta</c>. Identificadores y montos ficticios con literales propios (L4).
/// </summary>
public sealed class LineaBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Guid Id(int n) => Guid.Parse("00000000-0000-7000-8000-" + (0xd0000 + n).ToString("x12", CultureInfo.InvariantCulture));

    private async Task<SucursalEnlazada> EnlazadaAsync(EstadoDeExportadorDePrueba? sucursal = null, EstadoDeExportadorDePrueba? central = null)
    {
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, serviciosCentral: ModuloDeVentasDePrueba.Servicios(central ?? new()), serviciosSucursal: ModuloDeVentasDePrueba.Servicios(sucursal ?? new()));
        _ = await e.Central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        await e.Sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        return e;
    }

    /// <summary>Una venta de prueba: fila y evento en la misma operación, como lo hará VEN. <paramref name="retener"/> la detiene antes de confirmar.</summary>
    internal static async Task VenderAsync(IServiceProvider s, int n, string fecha = "2026-11-29", Func<Task>? retener = null)
    {
        var operacion = s.GetRequiredService<IConexionOperacion>();
        var importe = 100m + n;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var cuerpo = ModuloDeVentasDePrueba.Cuerpo(Id(n), EscenarioDeSesion.SucursalId, importe, fecha);
                _ = await new ComandosSql(operacion).EjecutarAsync(
                    "INSERT INTO prueba_venta (id, sucursal_id, importe, fecha_local) VALUES (@id, @s, @i, @f)", ct,
                    ("@id", Id(n)), ("@s", EscenarioDeSesion.SucursalId), ("@i", importe), ("@f", DateTime.ParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture)));
                _ = await s.GetRequiredService<IEventos>().PublicarAsync(
                    new EventoNuevo(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, ModuloDeVentasDePrueba.EventoDeVenta, 1, cuerpo, DateTimeOffset.UtcNow), ct);
                if (retener is not null)
                {
                    await retener();
                }

                return Resultado.Correcto();
            },
            CancellationToken.None);
        Assert.True(resultado.EsCorrecto);
    }

    private static Task<Resultado<LineaBaseTomada>> TomarAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));

    private static Task<ResultadoDeSubida> SubirAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));

    private static async Task VenderVariasAsync(SucursalEnlazada e, int desde, int hasta)
    {
        for (var n = desde; n <= hasta; n++)
        {
            await e.EnAlcanceAsync(async s =>
            {
                await VenderAsync(s, n);
                return 0;
            });
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_SYN_71_cada_venta_esta_en_la_linea_base_o_en_los_eventos_nunca_en_las_dos_ni_en_ninguna()
    {
        var estado = new EstadoDeExportadorDePrueba();
        await using var e = await EnlazadaAsync(estado);
        await VenderVariasAsync(e, 1, 5);

        // 20 ventas detenidas antes de confirmar: ya escribieron su fila, pero aún no el evento ni el contador.
        var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var todasDentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var dentro = 0;
        var ventas = Enumerable.Range(6, 20).Select(n => Task.Run(() => e.EnAlcanceAsync(async s =>
        {
            await VenderAsync(s, n, retener: async () =>
            {
                if (Interlocked.Increment(ref dentro) == 20)
                {
                    todasDentro.TrySetResult();
                }

                await liberar.Task;
            });
            return 0;
        }))).ToList();
        await todasDentro.Task.WaitAsync(TimeSpan.FromSeconds(60));

        // Se liberan DESPUÉS de anotar el corte y se espera a que confirmen, con la lectura consistente todavía abierta.
        long corteDelGancho = -1;
        estado.DespuesDelCorte = async corte =>
        {
            corteDelGancho = corte;
            liberar.SetResult();
            await Task.WhenAll(ventas);
        };

        var tomada = await TomarAsync(e);

        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        Assert.Equal(5, tomada.Valor.Corte);
        Assert.Equal(5, corteDelGancho);
        Assert.Equal(25, await e.EnSucursalAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.Equal(25, await e.EnSucursalAsync("SELECT MAX(ultima_secuencia) FROM syn_bandeja_contador"));
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await SubirAsync(e)).Vuelta);
        Assert.Equal(5, await e.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(20, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(6, await e.EnCentralAsync("SELECT MIN(secuencia) FROM syn_bandeja_entrada"));
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        // Aplicar con INSERT sin tolerar repetidos: una venta en las dos vías habría ido a revisión.
        Assert.Equal(20, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'aplicado'"));
        Assert.Equal(25, await e.EnCentralAsync("SELECT COUNT(DISTINCT id) FROM prueba_venta"));
        Assert.Equal(25, await e.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.Equal(await e.EnSucursalAsync("SELECT SUM(importe) FROM prueba_venta"), await e.EnCentralAsync("SELECT SUM(importe) FROM prueba_venta"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_2_una_subida_cortada_en_la_parte_3_de_5_reanuda_con_la_3_4_y_5()
    {
        await using var e = await EnlazadaAsync();
        await VenderVariasAsync(e, 1, 10);
        // 5 partes de ventas de prueba y 6 de CORE (IT-464): el módulo real también se exporta en el anfitrión completo.
        // IT-609: una parte más, la de SYN (las PCs de la sucursal).
        Assert.Equal(12, (await TomarAsync(e)).Valor.Partes);
        e.Red.CortarSi = r => r.Method == HttpMethod.Put && r.RequestUri!.AbsolutePath.EndsWith("/partes/3", StringComparison.Ordinal);

        Assert.Equal(VueltaDeLineaBase.Falla, (await SubirAsync(e)).Vuelta);

        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_linea_base_parte"));
        e.Red.CortarSi = null;
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await SubirAsync(e)).Vuelta);

        // La primera subida llegó a la 3 (cortada); la segunda solo repite desde la 3.
        var puestas = e.Red.Rutas.Where(r => r.Contains("/partes/", StringComparison.Ordinal)).Select(r => r[(r.LastIndexOf('/') + 1)..]).ToArray();
        Assert.Equal(["1", "2", "3", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12"], puestas);
        Assert.Equal(10, await e.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'aceptada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_2_una_parte_con_resumen_distinto_se_rechaza_y_no_se_guarda_ni_se_carga()
    {
        var estado = new EstadoDeExportadorDePrueba();
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: ModuloDeVentasDePrueba.Servicios(estado));
        _ = await c.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        using var _s = servidor;
        var linea = Guid.Parse("00000000-0000-7000-8000-0000000b0001");
        var apertura = "{\"id\":\"" + linea + "\",\"epoca\":1,\"corte\":0,\"partes\":2,\"totales\":[{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":2,\"importe\":203}}]}";
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("linea-base", token, apertura)).Estado);
        var contenido = "[" + ModuloDeVentasDePrueba.Cuerpo(Id(1), EscenarioDeSesion.SucursalId, 101m, "2026-11-29") + "]";
        static string Hex(string t) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(t)));
        string Parte(string texto, string resumen) => "{\"modulo\":\"pruebad\",\"numero\":1,\"resumen\":\"" + resumen + "\",\"contenido\":" + System.Text.Json.JsonSerializer.Serialize(texto) + "}";

        var distinto = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{linea}/partes/1", token, Parte(contenido, Hex(contenido + " ")));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, distinto.Estado);
        Assert.Equal("syn.linea_base.resumen_distinto", distinto.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(0, await c.EscalarAsync("SELECT COUNT(*) FROM syn_linea_base_parte") is { } cero ? Convert.ToInt64(cero, CultureInfo.InvariantCulture) : -1);

        // La parte válida se guarda; repetida igual se confirma sin duplicar; con otro contenido se rechaza.
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{linea}/partes/1", token, Parte(contenido, Hex(contenido)))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{linea}/partes/1", token, Parte(contenido, Hex(contenido)))).Estado);
        var otro = contenido.Replace("101", "999", StringComparison.Ordinal);
        var cambiada = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{linea}/partes/1", token, Parte(otro, Hex(otro)));
        Assert.Equal(HttpStatusCode.Conflict, cambiada.Estado);
        Assert.Equal("syn.linea_base.parte_distinta", cambiada.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(1, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM syn_linea_base_parte"), CultureInfo.InvariantCulture));

        // Cerrar con una parte que falta: no se carga nada.
        var incompleta = await c.ConTokenAsync($"linea-base/{linea}/cerrar", token, "{}");
        Assert.Equal(HttpStatusCode.Conflict, incompleta.Estado);
        Assert.Equal("syn.linea_base.incompleta", incompleta.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(0, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM prueba_venta"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_3_totales_distintos_rechazan_con_diferencias_sin_dejar_nada_y_repetir_con_totales_iguales_acepta()
    {
        var central = new EstadoDeExportadorDePrueba { DiferenciaEnLosTotales = 1m };
        await using var e = await EnlazadaAsync(central: central);
        await VenderVariasAsync(e, 1, 3);
        _ = await TomarAsync(e);

        var rechazada = await SubirAsync(e);

        Assert.Equal(VueltaDeLineaBase.Rechazada, rechazada.Vuelta);
        Assert.Contains("\"modulo\":\"pruebad\"", rechazada.Diferencias, StringComparison.Ordinal);
        Assert.Contains("\"total\":\"importe\"", rechazada.Diferencias, StringComparison.Ordinal);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'rechazada' AND diferencias IS NOT NULL"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT recibido_hasta FROM syn_estado_sucursal"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'rechazada'"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COALESCE(recibido_hasta, 0) FROM syn_enlace WHERE vigente = 1"));

        central.DiferenciaEnLosTotales = 0m;
        _ = await TomarAsync(e);
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await SubirAsync(e)).Vuelta);
        Assert.Equal(3, await e.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'aceptada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_4_abandonar_antes_de_aceptar_no_deja_efecto_en_la_sucursal_y_la_venta_sigue()
    {
        await using var e = await EnlazadaAsync();
        await VenderVariasAsync(e, 1, 3);
        _ = await TomarAsync(e);
        Assert.Equal(VueltaDelEnlace.EnEspera, await e.VueltaAsync());

        Assert.Equal(1, await e.EnAlcanceAsync(p => p.GetRequiredService<AbandonarLineaBase>().EjecutarAsync(CancellationToken.None)));

        Assert.Equal(3, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COALESCE(recibido_hasta, 0) FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(3, await e.EnSucursalAsync("SELECT MAX(ultima_secuencia) FROM syn_bandeja_contador"));
        await VenderVariasAsync(e, 4, 4);
        Assert.Equal(4, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'abandonada'"));

        // Sin línea base, el envío sigue desde el principio, como antes.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(1, await e.EnCentralAsync("SELECT MIN(secuencia) FROM syn_bandeja_entrada"));
        Assert.Equal(4, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_5_tras_aceptar_el_primer_lote_empieza_en_corte_mas_uno_y_antes_no_se_envia()
    {
        await using var e = await EnlazadaAsync();
        await VenderVariasAsync(e, 1, 3);
        var corte = (await TomarAsync(e)).Valor.Corte;
        await VenderVariasAsync(e, 4, 5);

        Assert.Equal(VueltaDelEnlace.EnEspera, await e.VueltaAsync());
        Assert.Equal(0, e.Red.LlamadasA("/eventos"));
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await SubirAsync(e)).Vuelta);

        Assert.Equal(3, corte);
        Assert.Equal(corte, await e.EnSucursalAsync("SELECT recibido_hasta FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(corte, await e.EnCentralAsync("SELECT aplicado_hasta FROM syn_estado_sucursal"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE secuencia <= 3 AND estado = 'pendiente'"));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.All(e.Red.Lotes, l => Assert.Equal(200, l.Estado));
        Assert.Equal(corte + 1, await e.EnCentralAsync("SELECT MIN(secuencia) FROM syn_bandeja_entrada"));
        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(5, await e.EnCentralAsync("SELECT recibido_hasta FROM syn_estado_sucursal"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT430_B2_si_el_central_ya_recibio_eventos_mientras_se_exportaba_la_base_se_abandona_y_el_envio_sigue()
    {
        await using var e = await EnlazadaAsync();
        await VenderVariasAsync(e, 1, 3);
        _ = await TomarAsync(e);
        Assert.Equal(VueltaDelEnlace.EnEspera, await e.VueltaAsync());

        // La carrera: el central ya tiene eventos de la sucursal (enviados mientras la base se exportaba, antes de que se viera la fila preparada).
        // Se reproduce con el envío real: la fila preparada aún no se veía (la lectura consistente no había confirmado), el envío salió y la fila apareció después.
        await e.Sucursal.EjecutarAsync("UPDATE syn_linea_base SET estado = 'abandonada'");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(3, await e.EnCentralAsync("SELECT recibido_hasta FROM syn_estado_sucursal"));
        await e.Sucursal.EjecutarAsync("UPDATE syn_linea_base SET estado = 'preparada'");

        var subida = await SubirAsync(e);
        Assert.Equal(VueltaDeLineaBase.Abandonada, subida.Vuelta);
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'abandonada'"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base_parte WHERE contenido <> ''"));
        Assert.Equal(3, await e.EnSucursalAsync("SELECT COALESCE(recibido_hasta, 0) FROM syn_enlace WHERE vigente = 1"));

        // Es un fin: no se reintenta y el envío ya no espera ninguna base.
        Assert.Equal(VueltaDeLineaBase.SinLineaBase, (await SubirAsync(e)).Vuelta);
        Assert.NotEqual(VueltaDelEnlace.EnEspera, await e.VueltaAsync());
    }
}
