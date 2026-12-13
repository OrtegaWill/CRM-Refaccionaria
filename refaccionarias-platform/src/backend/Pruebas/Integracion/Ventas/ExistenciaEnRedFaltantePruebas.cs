using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-460 (V1D-VE1b, FR-VEN-006, BR-VEN-003, SPEC-INV-003 §5.3): el 422 de faltante lleva el bloque <c>enRed</c> solo como información. Un INV de mentira (el real está probado en IT-452 e IT-457) deja
/// medir el tope de tiempo, las fallas y las llamadas. La existencia en red nunca cambia el código ni las líneas del 422, nunca retrasa más que el tope y no se consulta si la venta procede. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ExistenciaEnRedFaltantePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Otra = Guid.Parse("cccccccc-0000-0000-0000-000000000009");
    private static readonly DateTimeOffset Corte = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly string[] PalabrasProhibidas = ["costo", "precio", "prometid", "entrega", "tiempo"];

    private enum Modo { Hay, Lanza, Cuelga, CuelgaYCancela }

    private sealed class Control
    {
        public Modo Modo { get; set; } = Modo.Hay;

        public int Llamadas;

        public CancellationTokenSource? Cliente { get; set; }

        /// <summary>Lo que tardó el INV falso en ver su cancelación desde que el cliente canceló.</summary>
        public TimeSpan? TardoEnCancelar { get; set; }
    }

    private sealed class FalsoInv(Control control, IContextoOperacion contexto) : IExistenciaEnRed
    {
        public async Task<IReadOnlyList<ExistenciaEnRedDeConcepto>> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
        {
            _ = Interlocked.Increment(ref control.Llamadas);
            switch (control.Modo)
            {
                case Modo.Lanza:
                    throw new InvalidOperationException("INV caído");
                case Modo.Cuelga:
                    await Task.Delay(TimeSpan.FromSeconds(25), cancelacion); // acotado: sin tope la venta tarda 25 s y la prueba falla limpia (DEC-103)
                    break;
                case Modo.CuelgaYCancela:
                    var inicio = Stopwatch.StartNew();
                    control.Cliente!.CancelAfter(TimeSpan.FromMilliseconds(100));
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(25), cancelacion);
                    }
                    catch (OperationCanceledException)
                    {
                        control.TardoEnCancelar = inicio.Elapsed;
                        throw;
                    }

                    break;
            }

            var propia = contexto.SesionRequerida.SucursalId;
            SucursalConExistencia[] filas = [new(Otra, "Sucursal ficticia 2", true, 5m, Corte, 3, "vigente"), new(propia, "Propia", true, 9m, Corte, 3, "vigente")];
            return [.. conceptoIds.Select(id => new ExistenciaEnRedDeConcepto(id, "X", "X", true, filas))];
        }
    }

    private async Task<(EscenarioDeSesion E, Control C, Tienda T, string Producto)> PrepararAsync()
    {
        var control = new Control();
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes, servicios: s =>
        {
            s.AddSingleton(control);
            s.AddScoped<IExistenciaEnRed, FalsoInv>();
        });
        var t = await e.TiendaAsync();
        return (e, control, t, await e.ProductoAsync(t, "RED-1", 100m, existencia: 2m));
    }

    private static Task<Resultado<VentaConfirmada>> Confirmar(EscenarioDeSesion e, string token, string producto, decimal cantidad, CancellationToken cancelacion) =>
        e.EnProcesoAsync(token, s => s.GetRequiredService<IConfirmacionVentas>().ConfirmarAsync(
            new ConfirmarVentaComando(Guid.CreateVersion7(), null, null, [new LineaDeVenta(Guid.CreateVersion7(), Guid.Parse(producto), cantidad, null, null, null, null, null)], cantidad * 100m, false, null, null, null, 0m, 0m, null),
            cancelacion));

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_el_422_de_faltante_trae_enRed_sin_cambiar_codigo_ni_lineas_sin_precio_costo_ni_la_sucursal_propia()
    {
        var (e, c, t, p) = await PrepararAsync();
        using var _e = e;

        var r = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(p, 5m)], 500m);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (r.Estado, r.Codigo));
        Assert.Equal(p, Assert.Single(r.Cuerpo.GetProperty("lineas").EnumerateArray()).GetProperty("conceptoId").GetString());
        var red = r.Cuerpo.GetProperty("enRed");
        Assert.True(red.GetProperty("consultada").GetBoolean());
        var concepto = Assert.Single(red.GetProperty("conceptos").EnumerateArray());
        Assert.True(concepto.GetProperty("hayEnOtraSucursal").GetBoolean());
        var sucursal = Assert.Single(concepto.GetProperty("sucursales").EnumerateArray());
        Assert.Equal(Otra.ToString(), sucursal.GetProperty("sucursalId").GetString());
        Assert.Equal(5m, sucursal.GetProperty("cantidad").GetDecimal());
        Assert.Equal(Corte, sucursal.GetProperty("fechaCorte").GetDateTimeOffset());
        Assert.DoesNotContain("Propia", r.Texto, StringComparison.Ordinal);
        foreach (var palabra in PalabrasProhibidas)
        {
            Assert.DoesNotContain(palabra, red.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(1, c.Llamadas);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_si_INV_falla_el_422_sale_igual_con_consultada_falso()
    {
        var (e, c, t, p) = await PrepararAsync();
        using var _e = e;
        c.Modo = Modo.Lanza;

        var r = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(p, 5m)], 500m);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (r.Estado, r.Codigo));
        Assert.False(r.Cuerpo.GetProperty("enRed").GetProperty("consultada").GetBoolean());
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_VEN_07_FR_VEN_006_una_consulta_que_no_termina_se_corta_al_tope_y_el_422_sale_igual()
    {
        var (e, c, t, p) = await PrepararAsync();
        using var _e = e;
        c.Modo = Modo.Cuelga;

        var reloj = Stopwatch.StartNew();
        var r = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(p, 5m)], 500m);
        reloj.Stop();

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (r.Estado, r.Codigo));
        Assert.False(r.Cuerpo.GetProperty("enRed").GetProperty("consultada").GetBoolean());
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(3), $"La venta esperó {reloj.Elapsed}");
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_VEN_07_FR_VEN_006_la_cancelacion_del_cliente_se_propaga_y_no_se_confunde_con_el_tope()
    {
        var (e, c, t, p) = await PrepararAsync();
        using var _e = e;
        using var cliente = new CancellationTokenSource();
        c.Modo = Modo.CuelgaYCancela;
        c.Cliente = cliente;

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Confirmar(e, t.Admin, p, 5m, cliente.Token));

        // Con el token ligado al del cliente, INV ve la cancelación a los ~100 ms; sin ligarlo solo la vería el tope (500 ms).
        Assert.True(c.TardoEnCancelar < TimeSpan.FromMilliseconds(350), $"INV vio la cancelación del cliente tras {c.TardoEnCancelar}");
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_repetir_la_peticion_con_la_misma_Idempotency_Key_repite_el_mismo_422_con_el_mismo_enRed()
    {
        var (e, _, t, p) = await PrepararAsync();
        using var _e = e;
        var documento = EscenarioVentas.NuevoId();
        var clave = "clave-" + Guid.NewGuid();

        LineaDePrueba[] lineas = [new(p, 5m)];
        var primera = await e.VenderAsync(t.Admin, documento, lineas, 500m, clave: clave);
        var segunda = await e.VenderAsync(t.Admin, documento, lineas, 500m, clave: clave);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (primera.Estado, primera.Codigo));
        Assert.Equal((primera.Estado, primera.Codigo), (segunda.Estado, segunda.Codigo));
        Assert.Equal(primera.Cuerpo.GetProperty("enRed").GetRawText(), segunda.Cuerpo.GetProperty("enRed").GetRawText());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_la_venta_que_procede_y_el_BR_INV_006_no_consultan_la_red()
    {
        var (e, c, t, p) = await PrepararAsync();
        using var _e = e;

        var procede = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(p, 1m)], 100m);
        Assert.Equal(HttpStatusCode.Created, procede.Estado);
        Assert.Equal(0, c.Llamadas);

        var negativoNoPermitido = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(p, 5m, Faltante: "autorizarNegativo")], 500m);
        Assert.Equal("BR-INV-006", negativoNoPermitido.Codigo);
        Assert.False(negativoNoPermitido.Cuerpo.TryGetProperty("enRed", out _));
        Assert.Equal(0, c.Llamadas);
    }
}
