using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §5.1, «Línea de crédito», «Cuándo hay bloqueo» y «Crédito disponible» (IT-043, criterios 1, 2, 7 y 8): ICredito con una sesión real, contra MySQL.</summary>
public sealed class CreditoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 120_000)]
    public async Task CP_FIN_01_AC_FIN_01_dos_ventas_a_la_vez_sobre_el_mismo_limite_no_lo_rebasan()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente uno"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(admin, cliente, 9_500m, 1);

        // Seis cajas venden 400.00 al mismo tiempo: disponible 500.00, solo una cabe.
        var tareas = Enumerable.Range(0, 6).Select(_ => e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(cliente), Guid.CreateVersion7(), 400m, DateTimeOffset.UtcNow, null, CancellationToken.None))).ToList();
        var resultados = await Task.WhenAll(tareas);

        Assert.Equal(1, resultados.Count(r => r.Resultado is { EsCorrecto: true }));
        Assert.Equal(5, resultados.Count(r => r.Solicitud is not null));
        var pedida = resultados.First(r => r.Solicitud is not null).Solicitud!;
        Assert.Equal("fin.credito.autorizar_excedente", pedida.Accion);
        Assert.Equal(400m, pedida.ValorSolicitado);
        Assert.Equal(100m, pedida.LimiteUsuario);
        Assert.Equal(UnidadDeValor.Importe, pedida.Unidad);
        Assert.True(pedida.MotivoRequerido);
        Assert.Equal(9_900m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_01_la_segunda_venta_espera_el_bloqueo_de_la_primera_y_ve_el_saldo_ya_confirmado()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente en fila"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(admin, cliente, 9_500m, 1);
        var primeraDentro = new TaskCompletionSource();

        // La primera venta toma el bloqueo, crea su documento y tarda en confirmar. La segunda llega con la primera todavía abierta: debe esperar y ver 9,900.00.
        var primera = e.ComoAsync(admin, async s =>
        {
            var r = await s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), Guid.CreateVersion7(), 400m, DateTimeOffset.UtcNow, null, CancellationToken.None);
            primeraDentro.SetResult();
            await Task.Delay(1_500);
            return r;
        });
        await primeraDentro.Task;
        var segunda = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), Guid.CreateVersion7(), 400m, DateTimeOffset.UtcNow, null, CancellationToken.None));

        Assert.True((await primera).EsCorrecto);
        Assert.NotNull(segunda.Solicitud);
        Assert.Equal(100m, segunda.Solicitud!.LimiteUsuario);
        Assert.Equal(9_900m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_02_sin_linea_o_con_la_linea_cancelada_no_hay_credito_ni_se_ofrece_autorizacion()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var sinLinea = await e.ClienteAsync(admin, "Sin línea");

        var a = await e.VenderACreditoAsync(admin, sinLinea, 10m);
        Assert.Equal("fin.credito.sin_linea", a.Error!.Codigo);

        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cancelado"), 1_000m, 10);
        var cancelar = await e.LineaAsync(admin, cliente, 1_000m, 10, version: 1, estado: "cancelada", motivo: "Ya no se le da crédito");
        Assert.Equal(HttpStatusCode.OK, cancelar.Estado);
        var b = await e.VenderACreditoAsync(admin, cliente, 10m);
        Assert.Equal("fin.credito.cancelada", b.Error!.Codigo);

        var publico = await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        var c = await e.VenderACreditoAsync(admin, publico.Id.ToString(), 10m);
        Assert.Equal("fin.credito.cliente_no_valido", c.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("fin_documento_cobrar"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_FIN_01_AC_FIN_01_excederla_pide_autorizacion_ligada_al_documento_y_al_importe_de_un_solo_uso()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.CreditoAutorizarExcedente);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente dos"), 1_000m, 15);
        var documento = Guid.CreateVersion7();

        var pide = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), documento, 1_500m, DateTimeOffset.UtcNow, null, CancellationToken.None));
        Assert.NotNull(pide.Solicitud);
        Assert.Equal(1_000m, pide.Solicitud!.LimiteUsuario);
        await e.AprobarAsync(supervisor, pide.Solicitud.SolicitudId);

        // Otro documento o otro importe no la usan.
        var otroDocumento = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), Guid.CreateVersion7(), 1_500m, DateTimeOffset.UtcNow, pide.Solicitud.SolicitudId, CancellationToken.None));
        Assert.Equal("core.autorizacion.no_valida", otroDocumento.Resultado!.Error!.Codigo);
        var otroImporte = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), documento, 1_400m, DateTimeOffset.UtcNow, pide.Solicitud.SolicitudId, CancellationToken.None));
        Assert.Equal("core.autorizacion.no_valida", otroImporte.Resultado!.Error!.Codigo);

        var pasa = await e.VenderACreditoAsync(admin, cliente, 1_500m, documento, autorizacion: pide.Solicitud.SolicitudId);
        Assert.True(pasa.EsCorrecto, pasa.Error?.Mensaje);
        Assert.Equal(0m, pasa.Valor.DisponibleDespues);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.credito.bloqueado'"));

        // Un solo uso: otra venta con la misma autorización vuelve a pedir una nueva.
        var reuso = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), Guid.CreateVersion7(), 1_500m, DateTimeOffset.UtcNow, pide.Solicitud.SolicitudId, CancellationToken.None));
        Assert.True(reuso.Solicitud is not null || reuso.Resultado is { EsCorrecto: false });
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BR_CORE_004_IT_353_la_autorizacion_aprobada_para_un_cliente_no_se_consume_para_otro(bool conIdentificador)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", "fin.credito.autorizar_excedente");
        var clienteA = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente Ficticio A"), 1_000m, 15);
        var clienteB = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente Ficticio B"), 1_000m, 15);
        var documento = Guid.CreateVersion7();

        var pide = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(clienteA), documento, 1_500m, DateTimeOffset.UtcNow, null, CancellationToken.None));
        Assert.NotNull(pide.Solicitud);
        await e.AprobarAsync(supervisor, pide.Solicitud!.SolicitudId);

        // Mismo documento de venta e importe, otro cliente (la venta quedó sin guardar y se le cambió el cliente).
        var otro = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(clienteB), documento, 1_500m, DateTimeOffset.UtcNow, conIdentificador ? pide.Solicitud.SolicitudId : null, CancellationToken.None));

        if (conIdentificador)
        {
            Assert.Equal("core.autorizacion.no_valida", otro.Resultado?.Error?.Codigo);
        }
        else
        {
            Assert.NotNull(otro.Solicitud);
            Assert.NotEqual(pide.Solicitud.SolicitudId, otro.Solicitud!.SolicitudId);
        }

        Assert.Equal(0, await e.ContarAsync("fin_documento_cobrar"));

        // El intento con el otro cliente no la gastó: sigue sirviendo para el cliente al que se aprobó.
        var suya = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(clienteA), documento, 1_500m, DateTimeOffset.UtcNow, conIdentificador ? pide.Solicitud.SolicitudId : null, CancellationToken.None));
        Assert.True(suya.Resultado is { EsCorrecto: true });
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"tercero_id = UUID_TO_BIN('{clienteA}')"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{pide.Solicitud.SolicitudId}') AND estado = 'usada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_07_repetir_el_mismo_documento_devuelve_lo_mismo_y_con_otros_datos_es_conflicto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente tres"), 5_000m, 30);
        var documento = Guid.CreateVersion7();

        var primera = await e.VenderACreditoAsync(admin, cliente, 700m, documento);
        var segunda = await e.VenderACreditoAsync(admin, cliente, 700m, documento);
        var distinta = await e.VenderACreditoAsync(admin, cliente, 701m, documento);

        Assert.True(primera.EsCorrecto && segunda.EsCorrecto);
        Assert.Equal(primera.Valor.DocumentoPorCobrarId, segunda.Valor.DocumentoPorCobrarId);
        Assert.Equal(primera.Valor.Vence, segunda.Valor.Vence);
        Assert.Equal("fin.documento_cobrar.ya_registrado", distinta.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(4_300m, primera.Valor.DisponibleDespues);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_08_el_vencimiento_usa_la_fecha_local_y_los_dias_de_gracia_retrasan_el_bloqueo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.CreditoAutorizarExcedente);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente cuatro"), 100_000m, 30);

        // 2026-03-02 02:00 UTC es todavía el 1 de marzo en México: el documento nace el día local y vence 30 días después.
        var fecha = new DateTimeOffset(2026, 3, 2, 2, 0, 0, TimeSpan.Zero);
        var zona = (await e.ComoAsync(admin, async s =>
        {
            var z = s.GetRequiredService<IZonaDeLaSucursal>();
            return Plataforma.Compartido.Resultado.Correcto((Dia: await z.FechaLocalAsync(fecha, CancellationToken.None), Zona: await z.ZonaHorariaAsync(CancellationToken.None)));
        })).Valor;
        var creado = await e.VentaConFolioAsync(admin, cliente, 1_000m, 1, fecha: fecha);
        var esperado = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(fecha, Plataforma.Compartido.ZonasHorarias.Buscar(zona.Zona)!).DateTime).AddDays(30);
        Assert.Equal(esperado, creado.Vence);
        Assert.Equal(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(fecha, Plataforma.Compartido.ZonasHorarias.Buscar(zona.Zona)!).DateTime), zona.Dia);

        // Ya venció (hoy es después de esa fecha): sin días de gracia hay bloqueo aun con disponible.
        var consulta = await e.ComoAsync(admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<ICredito>().ConsultarDisponibleAsync(Guid.Parse(cliente), CancellationToken.None)));
        Assert.True(consulta.Valor!.Vencido.Bloqueado);
        Assert.Equal(1_000m, consulta.Valor.Vencido.Importe);
        Assert.True(consulta.Valor.Vencido.DiasMaximo > 0);
        var bloqueada = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(Guid.Parse(cliente), Guid.CreateVersion7(), 50m, DateTimeOffset.UtcNow, null, CancellationToken.None));
        Assert.NotNull(bloqueada.Solicitud);
        Assert.Equal(0m, bloqueada.Solicitud!.LimiteUsuario);
        _ = supervisor;

        // Con muchos días de gracia el documento deja de contar como vencido.
        var gracia = await e.ReemplazarAsync("/api/v1/core/parametros/fin.dias_gracia", admin, new { nivel = "empresa", valor = 300 });
        Assert.Equal(HttpStatusCode.OK, gracia.Estado);
        var libre = await e.VenderACreditoAsync(admin, cliente, 50m);
        Assert.True(libre.EsCorrecto, libre.Error?.Mensaje);
    }
}
