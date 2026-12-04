using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-040, SPEC-VEN-001 §6.1 paso 2 y BR-VEN-008: dos confirmaciones del mismo documentoId a la vez. La perdedora aborta la operación entera y se repite desde su dueño
/// (<see cref="OperacionGanadaPorOtraException"/>); nada de lo suyo, eventos de INV y FIN incluidos, llega a la bandeja. Datos ficticios.
/// </summary>
public sealed class ConfirmacionSimultaneaDeVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Documentos = 10;

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_diez_documentos_enviados_dos_veces_a_la_vez_de_contado_dejan_una_salida_un_folio_una_bitacora_y_un_evento_de_cada_tipo_por_venta() =>
        await IgualesAsync(aCredito: false);

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_diez_documentos_enviados_dos_veces_a_la_vez_a_credito_dejan_una_salida_un_folio_una_bitacora_y_un_evento_de_cada_tipo_por_venta() =>
        await IgualesAsync(aCredito: true);

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_con_contenido_distinto_una_pasa_y_la_otra_da_409_sin_eventos_de_la_perdedora_de_contado() =>
        await DistintasAsync(aCredito: false);

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_con_contenido_distinto_una_pasa_y_la_otra_da_409_sin_eventos_de_la_perdedora_a_credito() =>
        await DistintasAsync(aCredito: true);

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_si_caja_es_la_duena_de_la_transaccion_y_publico_un_evento_propio_antes_la_perdedora_no_deja_nada_y_el_evento_sale_una_sola_vez()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "CAJ-1", 100m, existencia: 500m);
        await AsegurarPublicoAsync(e, t);
        var antes = await e.ConsultarEscalarAsync<long>("SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida");
        var comandos = Enumerable.Range(0, Documentos)
            .Select(_ => new ConfirmarVentaComando(
                Guid.CreateVersion7(), null, null, [new LineaDeVenta(Guid.CreateVersion7(), Guid.Parse(producto), 1m, null, null, null, null, null)], 100m, false, null, null, null, 0m, 0m, null))
            .ToList();

        // Caja: abre la transacción, publica su evento si el documento aún no existe y confirma la venta, con el único reintento de la plataforma.
        Task<Resultado<VentaConfirmada>> Caja(ConfirmarVentaComando comando) =>
            e.EnOperacionAsync(async s =>
            {
                var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(t.Admin, CancellationToken.None);
                Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
                var operacion = s.GetRequiredService<IConexionOperacion>();
                var actual = s.GetRequiredService<IContextoOperacion>().SesionRequerida;
                return await ReintentoDeOperacion.EjecutarAsync(
                    operacion, "pos.venta",
                    (_, c) => operacion.EjecutarAsync(
                        async ct =>
                        {
                            if (await s.GetRequiredService<IConsultaDeDocumentos>().ObtenerAsync(comando.DocumentoId, ct) is null)
                            {
                                await s.GetRequiredService<IEventos>().PublicarAsync(
                                    new EventoNuevo(actual.EmpresaId, actual.SucursalId, "caja.prueba.registrada", 1, $"{{\"documentoId\":\"{comando.DocumentoId}\"}}", DateTimeOffset.UtcNow), ct);
                            }

                            return await s.GetRequiredService<IConfirmacionVentas>().ConfirmarAsync(comando, ct);
                        },
                        c),
                    null, CancellationToken.None);
            });

        var resultados = await Task.WhenAll(comandos.SelectMany(c => new[] { c, c }).Select(Caja));
        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Mensaje));
        for (var i = 0; i < Documentos; i++)
        {
            Assert.Equal(resultados[2 * i].Valor.Folio, resultados[(2 * i) + 1].Valor.Folio);
        }

        Assert.Equal(Documentos, await e.ContarAsync("ven_documento"));
        Assert.Equal(Documentos, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(Documentos, await e.ContarAsync("syn_bandeja_salida", $"secuencia > {antes} AND tipo = 'caja.prueba.registrada'"));
        await AssertUnoDeCadaTipoAsync(e, antes);
    }

    private async Task IgualesAsync(bool aCredito)
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, conFinanzas: aCredito);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "SIM-1", 100m, existencia: 500m);
        var cliente = aCredito ? await PrepararCreditoAsync(e, t) : null;
        await AsegurarPublicoAsync(e, t);
        var antes = await e.ConsultarEscalarAsync<long>("SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida");
        var docs = Enumerable.Range(0, Documentos).Select(_ => (Id: EscenarioVentas.NuevoId(), Lineas: new LineaDePrueba[] { new(producto, 1m) })).ToList();

        var respuestas = await Task.WhenAll(docs.SelectMany(d => new[] { d, d }).Select(d => e.VenderAsync(t.Admin, d.Id, d.Lineas, 100m, cliente, aCredito: aCredito)));

        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.Created, r.Texto));
        for (var i = 0; i < Documentos; i++)
        {
            Assert.Equal(respuestas[2 * i].Propiedad("id"), respuestas[(2 * i) + 1].Propiedad("id"));
            Assert.Equal(respuestas[2 * i].Propiedad("folio"), respuestas[(2 * i) + 1].Propiedad("folio"));
        }

        await AssertUnaPorVentaAsync(e, antes, Documentos);
        Assert.Equal(500m - Documentos, await e.ExistenciaAsync(producto, t.Almacen));
        if (aCredito)
        {
            Assert.Equal(Documentos * 100m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM prueba_fin_linea"));
            Assert.Equal(Documentos, await e.ContarAsync("prueba_fin_documento"));
        }

        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    private async Task DistintasAsync(bool aCredito)
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, conFinanzas: aCredito);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "SIM-2", 100m, existencia: 500m);
        var cliente = aCredito ? await PrepararCreditoAsync(e, t) : null;
        await AsegurarPublicoAsync(e, t);
        var antes = await e.ConsultarEscalarAsync<long>("SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida");
        var ids = Enumerable.Range(0, Documentos).Select(_ => EscenarioVentas.NuevoId()).ToList();

        var respuestas = await Task.WhenAll(ids.SelectMany(id => new[] { (Id: id, Cantidad: 1m), (Id: id, Cantidad: 2m) }).Select(d => e.VenderAsync(t.Admin, d.Id, [new(producto, d.Cantidad)], d.Cantidad * 100m, cliente, aCredito: aCredito)));

        Assert.Equal(Documentos, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado"), (r.Estado, r.Codigo)));
        await AssertUnaPorVentaAsync(e, antes, Documentos);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    /// <summary>El público en general publica <c>ter.tercero.creado</c> al nacer (BR-CORE-007): se crea en la preparación, antes de tomar la foto de la bandeja.</summary>
    private static async Task AsegurarPublicoAsync(EscenarioDeSesion e, Tienda t)
    {
        var publico = await e.EnProcesoAsync(t.Admin, async s => Resultado.Correcto((await s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None)).Id));
        Assert.True(publico.EsCorrecto, publico.Error?.Mensaje);
    }

    private static async Task<string> PrepararCreditoAsync(EscenarioDeSesion e, Tienda t)
    {
        var cliente = await e.ClienteAsync(t, "Flotilla Ficticia del Norte");
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{cliente}'), 1000000, 0)");
        return cliente;
    }

    private static async Task AssertUnaPorVentaAsync(EscenarioDeSesion e, long antes, int ventas)
    {
        Assert.Equal(ventas, await e.ContarAsync("ven_documento"));
        Assert.Equal(ventas, await e.ContarAsync("ven_documento_linea"));
        Assert.Equal(ventas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(ventas, await e.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT folio_numero) FROM ven_documento"));
        Assert.Equal(ventas + 1L, await e.FolioSiguienteAsync());
        Assert.Equal(ventas, await e.ContarAsync("core_bitacora", "entidad = 'ven_documento' AND accion = 'confirmar'"));
        Assert.Equal(ventas, await e.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT entidad_id) FROM core_bitacora WHERE entidad = 'ven_documento' AND accion = 'confirmar'"));
        await AssertUnoDeCadaTipoAsync(e, antes);
    }

    /// <summary>Toda la bandeja de salida posterior al arranque (VEN, INV y FIN incluidos): cada tipo de evento aparece exactamente una vez por venta.</summary>
    private static async Task AssertUnoDeCadaTipoAsync(EscenarioDeSesion e, long antes)
    {
        Assert.Equal(0L, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM (SELECT tipo FROM syn_bandeja_salida WHERE secuencia > {antes} GROUP BY tipo HAVING COUNT(*) <> {Documentos}) x"));
        Assert.Equal(Documentos, await e.ContarAsync("syn_bandeja_salida", $"secuencia > {antes} AND tipo = 'ven.documento.confirmado'"));
        Assert.Equal(Documentos, await e.ContarAsync("syn_bandeja_salida", $"secuencia > {antes} AND tipo = 'inv.movimiento.registrado'"));
    }
}
