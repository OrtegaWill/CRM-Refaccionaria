using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-474, SPEC-REP-002 §5.2 y §6.2 (BR-REP-001, BR-INV-001, BR-INV-002): las consultas de traspasos, en tránsito y diferencias de traspaso que INV publica para REP dan las cifras del libro y de los
/// documentos reales (flujo completo de dos sucursales con sobres entregados a mano), con alcance de la sesión y costo solo si el alcance lo trae. Literales propios. Datos ficticios.
/// </summary>
public sealed class ConsultasDeTraspasosParaReportesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/traspasos";
    private const string RutaEntrantes = "/api/v1/inv/traspasos-entrantes";

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen1, string AlmacenLocal, string Almacen2, string Producto, string Otro);

    private static AlcanceDeReporte Alcance(bool conCosto, params Guid[] sucursales) => new(EscenarioDeSesion.EmpresaId, sucursales, null, conCosto);

    private static PeriodoDeReporte Periodo(DateTimeOffset ini, DateTimeOffset fin) =>
        new(DateOnly.FromDateTime(ini.UtcDateTime), DateOnly.FromDateTime(fin.UtcDateTime), "UTC", [new DiaDelPeriodo(DateOnly.FromDateTime(ini.UtcDateTime), ini, fin)]);

    private static Task<T> ConsultarAsync<T>(Marco m, Func<IConsultasInventario, Task<T>> consulta) => m.E.EnOperacionAsync(s => consulta(s.GetRequiredService<IConsultasInventario>()));

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        await e.SerieAsync(admin1, "inv.traspaso");
        await e.SerieAsync(admin1, "inv.ajuste");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var local = await e.AlmacenAsync(admin1, "PISO");
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var unidad = await e.UnidadAsync(admin1);
        var producto = await e.ProductoAsync(admin1, unidad, "TRR-1");
        var otro = await e.ProductoAsync(admin1, unidad, "TRR-2");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, 20m, 12.5m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin1, otro, almacen1, 20m, 7m)).EsCorrecto);
        return new Marco(e, admin1, admin2, almacen1, local, almacen2.Propiedad("id")!, producto, otro);
    }

    private static async Task<string> UltimoEventoAsync(EscenarioDeSesion e, string tipo)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        return (string)(await new MySqlCommand($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia DESC LIMIT 1", conexion).ExecuteScalarAsync())!;
    }

    private static async Task<ResultadoDeAplicacion> EntregarAsync(Marco m, string tipo, Guid emisor, Guid receptora) =>
        (await m.E.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sobre = Sobre(await UltimoEventoAsync(m.E, tipo), null, emisor, tipo);
                return Resultado.Correcto(tipo switch
                {
                    EventosDeInventarios.TraspasoEnviado => await s.GetRequiredService<AplicarTraspasoEntrante>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoRecibido => await s.GetRequiredService<ReflejarRecepcion>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoCerrado => await s.GetRequiredService<AplicarTraspasoCerrado>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    _ => throw new InvalidOperationException(tipo),
                });
            }, CancellationToken.None))).Valor;

    /// <summary>S1 crea, autoriza y envía hacia S2 una línea por producto; el arnés entrega el sobre. Devuelve el id, el folio y las líneas del entrante por producto.</summary>
    private static async Task<(string Id, string Folio, Dictionary<string, string> Lineas)> EnviarAsync(Marco m, decimal cantidad, decimal cantidadOtro = 0m)
    {
        var lineas = cantidadOtro > 0
            ? new[] { new { conceptoId = m.Producto, cantidad }, new { conceptoId = m.Otro, cantidad = cantidadOtro } }
            : [new { conceptoId = m.Producto, cantidad }];
        var alta = await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, sucursalDestinoId = S2, motivo = "Reponer el mostrador de la otra sucursal", lineas });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version = 2 })).Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await EntregarAsync(m, EventosDeInventarios.TraspasoEnviado, S1, S2)).Tipo);
        var entrante = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        var porProducto = entrante.Cuerpo.GetProperty("lineas").EnumerateArray().ToDictionary(l => l.GetProperty("conceptoId").GetString()!, l => l.GetProperty("id").GetString()!);
        return (id, alta.Propiedad("folio")!, porProducto);
    }

    private static async Task RecibirYReflejarAsync(Marco m, string id, string linea, decimal recibida, decimal danada, int version)
    {
        Assert.Equal(HttpStatusCode.OK, (await m.E.DesdeLaSegundaAsync(
            HttpMethod.Post, $"{RutaEntrantes}/{id}/recibir", m.Admin2,
            new { almacenId = m.Almacen2, lineas = new[] { new { lineaId = linea, cantidadRecibida = recibida, cantidadDanada = danada } }, version })).Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await EntregarAsync(m, EventosDeInventarios.TraspasoRecibido, S2, S1)).Tipo);
    }

    [Fact(Timeout = 270_000)]
    public async Task AC_REP_002_BR_INV_002_traspasos_en_transito_y_diferencias_coinciden_con_el_libro_y_los_documentos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var inicio = e.Reloj.Ahora.AddHours(-1);

        // A: se envían 4 del producto y 2 del otro; S2 recibe 2 buenas y 1 dañada del primero (parcial) y el otro queda en camino.
        var a = await EnviarAsync(m, 4m, 2m);
        await RecibirYReflejarAsync(m, a.Id, a.Lineas[m.Producto], 2m, 1m, 1);
        // B: 3 enviados y sin recibir. L: traspaso entre almacenes de S1, enviado (tránsito local de 5 del producto).
        var b = await EnviarAsync(m, 3m);
        var local = await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, almacenDestinoId = m.AlmacenLocal, motivo = "Acomodo", lineas = new[] { new { conceptoId = m.Producto, cantidad = 5m } } });
        Assert.Equal(HttpStatusCode.Created, local.Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{local.Propiedad("id")}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{local.Propiedad("id")}/enviar", m.Admin1, new { version = 2 })).Estado);

        e.Reloj.Avanzar(TimeSpan.FromDays(3) + TimeSpan.FromHours(5));
        var ahora = e.Reloj.Ahora;
        var s1 = Alcance(true, S1);
        var s2 = Alcance(true, S2);
        var todo = new FiltroDeTraspasosParaReporte();

        // Traspasos (origen S1): solo los de red, A y B, con lo enviado, recibido y dañado de sus líneas y 3 días completos en tránsito.
        var traspasos = await ConsultarAsync(m, c => c.TraspasosAsync(s1, todo, null, ahora, CancellationToken.None));
        Assert.Equal([a.Folio, b.Folio], traspasos.Select(t => t.Folio));
        var ta = traspasos[0];
        Assert.Equal((6m, 2m, 1m, 4m, (int?)3), (ta.Enviado, ta.Recibido, ta.Danado, ta.Diferencia, ta.DiasEnTransito));
        Assert.Equal((S1, S2, "recibido_parcial"), (ta.SucursalOrigenId, ta.SucursalDestinoId, ta.Estado));
        Assert.Equal((3m, 0m, 0m, 3m, (int?)3), (traspasos[1].Enviado, traspasos[1].Recibido, traspasos[1].Danado, traspasos[1].Diferencia, traspasos[1].DiasEnTransito));
        Assert.Equal([b.Folio], (await ConsultarAsync(m, c => c.TraspasosAsync(s1, new FiltroDeTraspasosParaReporte(Estado: "enviado"), null, ahora, CancellationToken.None))).Select(t => t.Folio));
        Assert.Equal([a.Folio], (await ConsultarAsync(m, c => c.TraspasosAsync(s1, new FiltroDeTraspasosParaReporte(ConceptoId: Guid.Parse(m.Otro)), null, ahora, CancellationToken.None))).Select(t => t.Folio));
        Assert.Empty(await ConsultarAsync(m, c => c.TraspasosAsync(s1, todo, Periodo(inicio.AddDays(-9), inicio.AddDays(-8)), ahora, CancellationToken.None)));
        // La sucursal de destino no es origen de nada, y otra empresa no ve nada (alcance, nunca del cliente).
        Assert.Empty(await ConsultarAsync(m, c => c.TraspasosAsync(s2, todo, null, ahora, CancellationToken.None)));
        Assert.Empty(await ConsultarAsync(m, c => c.TraspasosAsync(new AlcanceDeReporte(Guid.NewGuid(), [S1], null, true), todo, null, ahora, CancellationToken.None)));

        // En tránsito hacia S2: A 4-2-1=1 del producto y 2 del otro, B 3 del producto = 4 y 2. Hacia S1: el local de 5. Con la existencia, lo dañado y S2 se conserva lo que había (BR-INV-002).
        var enS2 = (await ConsultarAsync(m, c => c.EnTransitoAsync(s2, todo, CancellationToken.None))).ToDictionary(f => f.ConceptoId, f => f.EnTransito);
        Assert.Equal(4m, enS2[Guid.Parse(m.Producto)]);
        Assert.Equal(2m, enS2[Guid.Parse(m.Otro)]);
        var enS1 = await ConsultarAsync(m, c => c.EnTransitoAsync(s1, todo, CancellationToken.None));
        Assert.Equal([(S1, Guid.Parse(m.Producto), 5m)], enS1.Select(f => (f.SucursalDestinoId, f.ConceptoId, f.EnTransito)));
        var existenciaS1 = await e.ExistenciaAsync(m.Producto, m.Almacen1) + await e.ExistenciaAsync(m.Producto, m.AlmacenLocal);
        Assert.Equal(20m, existenciaS1 + enS2[Guid.Parse(m.Producto)] + enS1[0].EnTransito + await e.ExistenciaAsync(m.Producto, m.Almacen2) + 1m);
        Assert.Equal(5m, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo"));
        Assert.Equal([Guid.Parse(m.Otro)], (await ConsultarAsync(m, c => c.EnTransitoAsync(s2, new FiltroDeTraspasosParaReporte(ConceptoId: Guid.Parse(m.Otro)), CancellationToken.None))).Select(f => f.ConceptoId));
        Assert.Empty(await ConsultarAsync(m, c => c.EnTransitoAsync(new AlcanceDeReporte(Guid.NewGuid(), [S2], null, true), todo, CancellationToken.None)));

        // Sin cerrar no hay diferencias de traspaso. S1 cierra A (motivo obligatorio): diferencia 6 - 2 = 4 en la cabecera, y por línea 4-2-1 = 1 faltante con 1 dañado y 2 del otro que no llegaron.
        Assert.Empty(await ConsultarAsync(m, c => c.DiferenciasDeTraspasoAsync(s1, todo, Periodo(inicio, ahora.AddDays(1)), CancellationToken.None)));
        var detalle = await m.E.ObtenerAsync($"{Ruta}/{a.Id}", m.Admin1);
        var cierre = await m.E.PublicarAsync($"{Ruta}/{a.Id}/cerrar", m.Admin1, new { motivo = "Una llegó golpeada, otra no llegó y falta el otro", version = detalle.Cuerpo.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await EntregarAsync(m, EventosDeInventarios.TraspasoCerrado, S1, S2)).Tipo);
        var ajuste = cierre.Propiedad("ajusteId")!;

        var periodo = Periodo(inicio, ahora.AddDays(1));
        var diferencias = await ConsultarAsync(m, c => c.DiferenciasDeTraspasoAsync(s1, todo, periodo, CancellationToken.None));
        Assert.Equal(2, diferencias.Count);
        var primera = diferencias.Single(d => d.ConceptoId == Guid.Parse(m.Producto));
        Assert.Equal((a.Folio, 4m, 2m, 1m, 1m, 12.5m), (primera.Folio, primera.Enviado, primera.Recibido, primera.Danado, primera.Faltante, primera.CostoEnvio));
        Assert.Equal((Guid.Parse(ajuste), "solicitado"), (primera.AjusteId, primera.AjusteEstado));
        Assert.False(string.IsNullOrEmpty(primera.AjusteFolio));
        var segunda = diferencias.Single(d => d.ConceptoId == Guid.Parse(m.Otro));
        Assert.Equal((2m, 0m, 0m, 2m, 7m), (segunda.Enviado, segunda.Recibido, segunda.Danado, segunda.Faltante, segunda.CostoEnvio));
        // Lo que dice el ajuste (a pagar como merma) es la suma de las diferencias de línea (enviado - recibido = faltante + dañado).
        Assert.Equal(diferencias.Sum(d => d.Faltante + d.Danado), await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(cantidad) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{ajuste}')"));
        // Sin permiso de costo, el costo no sale de INV; fuera del periodo, de otra sucursal u otro filtro, no hay filas.
        Assert.All(await ConsultarAsync(m, c => c.DiferenciasDeTraspasoAsync(Alcance(false, S1), todo, periodo, CancellationToken.None)), d => Assert.Null(d.CostoEnvio));
        Assert.Empty(await ConsultarAsync(m, c => c.DiferenciasDeTraspasoAsync(s1, todo, Periodo(inicio.AddDays(-9), inicio.AddDays(-8)), CancellationToken.None)));
        Assert.Empty(await ConsultarAsync(m, c => c.DiferenciasDeTraspasoAsync(s2, todo, periodo, CancellationToken.None)));
        Assert.Single(await ConsultarAsync(m, c => c.DiferenciasDeTraspasoAsync(s1, new FiltroDeTraspasosParaReporte(ConceptoId: Guid.Parse(m.Otro)), periodo, CancellationToken.None)));

        // Cerrado: deja de contar en tránsito (S2 conserva solo B) y de tener días; el cierre no movió saldos.
        var cerradoA = (await ConsultarAsync(m, c => c.TraspasosAsync(s1, new FiltroDeTraspasosParaReporte(Estado: "cerrado"), null, ahora, CancellationToken.None))).Single();
        Assert.Equal(a.Folio, cerradoA.Folio);
        Assert.Null(cerradoA.DiasEnTransito);
        var despues = (await ConsultarAsync(m, c => c.EnTransitoAsync(s2, todo, CancellationToken.None))).ToDictionary(f => f.ConceptoId, f => f.EnTransito);
        Assert.Equal([(Guid.Parse(m.Producto), 3m)], despues.Select(f => (f.Key, f.Value)));
        Assert.Equal(b.Id, (await ConsultarAsync(m, c => c.TraspasosAsync(s1, new FiltroDeTraspasosParaReporte(Estado: "enviado"), null, ahora, CancellationToken.None))).Single().Id.ToString());
    }
}
