using System.Net;
using System.Text.Json;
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
/// IT-459, AC-INV-12 y AC-INV-13 (SPEC-INV-003 §5.1, §5.2, §6.5-6.6, §7 RP-INV-03, 05 y 06, §8; BR-INV-001, 002, 007, 008): S2 recibe lo que S1 envió, al costo de envío, en una o varias entregas y con daño;
/// el evento <c>inv.traspaso.recibido</c> lo refleja S1 sin duplicar. Los literales (cantidades, costos, cargas) son propios de la prueba. Datos ficticios.
/// </summary>
public sealed class RecepcionRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/traspasos";
    private const string RutaEntrantes = "/api/v1/inv/traspasos-entrantes";

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen1, string Almacen2, string Producto);

    private async Task<Marco> PrepararAsync(decimal existencia = 10m, decimal costo = 12.5m)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        await e.SerieAsync(admin1, "inv.traspaso");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "REC-1");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, existencia, costo)).EsCorrecto);
        return new Marco(e, admin1, admin2, almacen1, almacen2.Propiedad("id")!, producto);
    }

    /// <summary>S1 crea, autoriza y envía; el arnés entrega el sobre a S2. Devuelve el id del traspaso, el de la línea del entrante y el evento de envío.</summary>
    private static async Task<(string Id, string Linea)> EnviadoYEnS2Async(Marco m, decimal cantidad = 4m)
    {
        var alta = await m.E.PublicarAsync(Ruta, m.Admin1, new
        {
            almacenOrigenId = m.Almacen1,
            sucursalDestinoId = S2,
            motivo = "Reponer mostrador de la otra sucursal",
            lineas = new[] { new { conceptoId = m.Producto, cantidad } },
        });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version = 2 })).Estado);
        var evento = (await EventosAsync(m.E, "inv.traspaso.enviado")).Last();
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarEnvioAsync(m.E, Sobre(evento, null, S1, EventosDeInventarios.TraspasoEnviado), S2)).Tipo);
        var entrante = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        Assert.Equal(HttpStatusCode.OK, entrante.Estado);
        return (id, entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!);
    }

    private static Task<RespuestaHttp> RecibirAsync(Marco m, string id, object cuerpo, string? token = null) =>
        m.E.DesdeLaSegundaAsync(HttpMethod.Post, $"{RutaEntrantes}/{id}/recibir", token ?? m.Admin2, cuerpo);

    private static object Recepcion(string linea, decimal recibida, decimal danada = 0m, int version = 1, string? almacen = null, Guid? recepcionId = null) =>
        new { recepcionId, almacenId = almacen, lineas = new[] { new { lineaId = linea, cantidadRecibida = recibida, cantidadDanada = danada } }, version };

    private static async Task<List<string>> EventosAsync(EscenarioDeSesion e, string tipo)
    {
        var textos = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            textos.Add(lector.GetString(0));
        }

        return textos;
    }

    private static async Task<ResultadoDeAplicacion> AplicarEnvioAsync(EscenarioDeSesion e, SobreDeEvento sobre, Guid receptora) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await s.GetRequiredService<AplicarTraspasoEntrante>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct)), CancellationToken.None))).Valor;

    private static async Task<ResultadoDeAplicacion> ReflejarAsync(EscenarioDeSesion e, string cuerpo, Guid emisor, Guid receptora, Guid? empresa = null, int version = 1) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await s.GetRequiredService<ReflejarRecepcion>().AplicarAsync(
                EscenarioDeSesion.EmpresaId, receptora, Sobre(cuerpo, empresa, emisor, EventosDeInventarios.TraspasoRecibido, version), ct)), CancellationToken.None))).Valor;

    private static async Task<decimal> EnTransitoDeSaldosAsync(EscenarioDeSesion e) => await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo");

    private static Task<decimal> ExistenciaDeS2Async(Marco m) => m.E.ExistenciaAsync(m.Producto, m.Almacen2);

    private static async Task<JsonElement> DeS1Async(Marco m, string id) => (await m.E.ObtenerAsync($"{Ruta}/{id}", m.Admin1)).Cuerpo.Clone();

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_28_recibir_lo_que_aun_no_llega_es_409_sin_escribir_nada()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var alta = await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, sucursalDestinoId = S2, lineas = new[] { new { conceptoId = m.Producto, cantidad = 4m } } });
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version = 2 })).Estado);

        // El envío salió de S1 pero el sobre aún no llega a S2: no hay entrante ni se recibe a ciegas (DN-I-05).
        var r = await RecibirAsync(m, id, Recepcion(Guid.NewGuid().ToString(), 4m, almacen: m.Almacen2));
        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("inv.traspaso.aun_no_llega", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_recepcion_red"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
        Assert.Empty(await EventosAsync(e, "inv.traspaso.recibido"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_29_y_12_30_la_entrada_va_al_costo_de_envio_y_no_al_vigente_del_destino()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        // S2 ya tiene 5 a 20.00: su costo vigente no debe entrar en la valuación de la entrada, solo en el promedio.
        Assert.True((await e.EntradaAsync(m.Admin2, m.Producto, m.Almacen2, 5m, 20m)).EsCorrecto);
        var (id, linea) = await EnviadoYEnS2Async(m);

        var r = await RecibirAsync(m, id, Recepcion(linea, 4m, almacen: m.Almacen2));
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("recibido", r.Propiedad("estado"));
        Assert.Equal(m.Almacen2, r.Propiedad("almacenDestinoId"));
        Assert.Equal(0m, r.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(4m, r.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());

        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'entrada_traspaso' AND sucursal_id = UUID_TO_BIN('{S2}') AND cantidad = 4 AND costo_unitario = 12.5"));
        Assert.Equal(9m, await ExistenciaDeS2Async(m));
        Assert.Equal(16.6667m, await e.ConsultarEscalarAsync<decimal>($"SELECT costo_promedio FROM inv_costo WHERE sucursal_id = UUID_TO_BIN('{S2}') AND concepto_id = UUID_TO_BIN('{m.Producto}')"));
        // RP-INV-06 y D-T06: el tránsito no se guarda en el saldo, ni al enviar ni al recibir; el origen sigue con su salida de 4.
        Assert.Equal(0m, await EnTransitoDeSaldosAsync(e));
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal(1, await e.ContarAsync("inv_recepcion_red"));
        Assert.Equal(1, await e.ContarAsync("inv_recepcion_red_linea", "movimiento_id IS NOT NULL AND cantidad_recibida = 4 AND cantidad_danada = 0"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso_entrante' AND accion = 'recibir'"));

        var evento = Assert.Single(await EventosAsync(e, "inv.traspaso.recibido"));
        using var cuerpo = JsonDocument.Parse(evento);
        var c = cuerpo.RootElement;
        Assert.Equal(id, c.GetProperty("traspasoId").GetString());
        Assert.Equal(S1.ToString(), c.GetProperty("sucursalOrigenId").GetString());
        Assert.Equal("recibido", c.GetProperty("estado").GetString());
        Assert.NotEqual(Guid.Empty, c.GetProperty("recepcionId").GetGuid());
        var l = Assert.Single(c.GetProperty("lineas").EnumerateArray());
        Assert.Equal(linea, l.GetProperty("lineaId").GetString());
        Assert.Equal(m.Producto, l.GetProperty("conceptoId").GetString());
        Assert.Equal(4m, l.GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(0m, l.GetProperty("cantidadDanada").GetDecimal());
        Assert.Equal(4m, l.GetProperty("acumuladaRecibida").GetDecimal());
        Assert.Equal(0m, l.GetProperty("acumuladaDanada").GetDecimal());
        Assert.DoesNotContain("costo", evento, StringComparison.OrdinalIgnoreCase);

        // Ya recibido por completo: otra recepción es una transición inválida.
        var otra = await RecibirAsync(m, id, Recepcion(linea, 1m, version: 2));
        Assert.Equal(HttpStatusCode.Conflict, otra.Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", otra.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_30_el_costo_de_envio_de_cuatro_decimales_entra_exacto_y_el_promedio_del_destino_cuadra_en_dos_entregas()
    {
        var m = await PrepararAsync(costo: 12.3457m);
        using var e = m.E;
        // S2 ya tiene 5 a 20.1234. Literales propios: (5 x 20.1234 + 1 x 12.3457) / 6 = 18.8271 y (6 x 18.8271 + 3 x 12.3457) / 9 = 16.6666.
        Assert.True((await e.EntradaAsync(m.Admin2, m.Producto, m.Almacen2, 5m, 20.1234m)).EsCorrecto);
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(12.3457m, await e.ConsultarEscalarAsync<decimal>("SELECT costo_envio FROM inv_traspaso_entrante_linea"));
        string Costo() => $"SELECT costo_promedio FROM inv_costo WHERE sucursal_id = UUID_TO_BIN('{S2}') AND concepto_id = UUID_TO_BIN('{m.Producto}')";

        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: m.Almacen2))).Estado);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'entrada_traspaso' AND sucursal_id = UUID_TO_BIN('{S2}') AND cantidad = 1 AND costo_unitario = 12.3457"));
        Assert.Equal(18.8271m, await e.ConsultarEscalarAsync<decimal>(Costo()));

        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 3m, version: 2))).Estado);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'entrada_traspaso' AND sucursal_id = UUID_TO_BIN('{S2}') AND cantidad = 3 AND costo_unitario = 12.3457"));
        Assert.Equal(16.6666m, await e.ConsultarEscalarAsync<decimal>(Costo()));
        Assert.Equal(9m, await ExistenciaDeS2Async(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_31_y_12_34_varias_entregas_con_dano_y_el_origen_las_refleja_sin_duplicar_aunque_lleguen_repetidas_o_desordenadas()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);

        var primera = await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: m.Almacen2));
        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        Assert.Equal("recibidoParcial", primera.Propiedad("estado"));
        Assert.Equal(3m, primera.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        // La segunda lleva su versión nueva y no necesita repetir el almacén (ya está fijado).
        var segunda = await RecibirAsync(m, id, Recepcion(linea, 2m, 1m, version: 2));
        Assert.Equal(HttpStatusCode.OK, segunda.Estado);
        Assert.Equal("recibido", segunda.Propiedad("estado"));
        Assert.Equal(0m, segunda.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
        Assert.Equal(3m, await ExistenciaDeS2Async(m));
        Assert.Equal(2, await e.ContarAsync("inv_recepcion_red"));
        Assert.Equal(0m, await EnTransitoDeSaldosAsync(e));

        // El origen aún no sabe nada hasta aplicar los eventos: llegan en desorden y repetidos.
        var eventos = await EventosAsync(e, "inv.traspaso.recibido");
        Assert.Equal(2, eventos.Count);
        Assert.Equal("enviado", (await DeS1Async(m, id)).GetProperty("estado").GetString());
        Assert.Equal(TipoDeAplicacion.Aplicado, (await ReflejarAsync(e, eventos[1], S2, S1)).Tipo);
        var tras = await DeS1Async(m, id);
        Assert.Equal("recibido", tras.GetProperty("estado").GetString());
        Assert.Equal(3m, tras.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        var version = tras.GetProperty("version").GetInt32();
        foreach (var repetido in new[] { eventos[1], eventos[0], eventos[1], eventos[0] })
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await ReflejarAsync(e, repetido, S2, S1)).Tipo);
        }

        var final = await DeS1Async(m, id);
        Assert.Equal("recibido", final.GetProperty("estado").GetString());
        Assert.Equal(3m, final.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(1m, final.GetProperty("lineas")[0].GetProperty("cantidadDanada").GetDecimal());
        Assert.Equal(version, final.GetProperty("version").GetInt32());
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_34_el_origen_refleja_primero_la_parcial_y_valida_el_sobre_sin_escribir_documentos_ajenos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: m.Almacen2))).Estado);
        var evento = Assert.Single(await EventosAsync(e, "inv.traspaso.recibido"));

        Assert.Equal(TipoDeAplicacion.Aplicado, (await ReflejarAsync(e, evento, S2, S1)).Tipo);
        var parcial = await DeS1Async(m, id);
        Assert.Equal("recibidoParcial", parcial.GetProperty("estado").GetString());
        Assert.Equal(1m, parcial.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(3m, parcial.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        var version = parcial.GetProperty("version").GetInt32();

        // Sobre de otra empresa, versión distinta, cuerpo roto, destino que no es el emisor, receptora que no es el origen.
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await ReflejarAsync(e, evento, S2, S1, EscenarioDeSesion.OtraEmpresaId)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await ReflejarAsync(e, evento, S2, S1, version: 2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await ReflejarAsync(e, "{ no es json", S2, S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await ReflejarAsync(e, evento, Guid.NewGuid(), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await ReflejarAsync(e, evento, S2, Guid.NewGuid())).Tipo);
        // Acumulado mayor que lo enviado: Error y nada cambia.
        var excesivo = System.Text.RegularExpressions.Regex.Replace(evento, "\"acumuladaRecibida\": ?1(\\.0+)?", "\"acumuladaRecibida\": 5");
        Assert.NotEqual(evento, excesivo);
        Assert.Equal(TipoDeAplicacion.Error, (await ReflejarAsync(e, excesivo, S2, S1)).Tipo);
        // Un traspaso que S1 no tiene espera (Falta). El propio emisor no se refleja a sí mismo.
        Assert.Equal(TipoDeAplicacion.Falta, (await ReflejarAsync(e, evento.Replace(id, Guid.NewGuid().ToString(), StringComparison.Ordinal), S2, S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await ReflejarAsync(e, evento, S1, S1)).Tipo);
        var sin = await DeS1Async(m, id);
        Assert.Equal(version, sin.GetProperty("version").GetInt32());
        Assert.Equal(1m, sin.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(0, await e.ContarAsync("inv_traspaso", $"sucursal_id = UUID_TO_BIN('{S2}')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_32_recibir_mas_que_lo_enviado_solo_o_acumulado_es_422_sin_movimiento_ni_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);

        async Task AssertRechazadaAsync(object cuerpo)
        {
            var r = await RecibirAsync(m, id, cuerpo);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("inv.traspaso.recibido_mayor_enviado", r.Codigo);
            Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
            Assert.Equal(0, await e.ContarAsync("inv_recepcion_red"));
            Assert.Empty(await EventosAsync(e, "inv.traspaso.recibido"));
        }

        await AssertRechazadaAsync(Recepcion(linea, 5m, almacen: m.Almacen2));
        await AssertRechazadaAsync(Recepcion(linea, 3m, 2m, almacen: m.Almacen2));
        await AssertRechazadaAsync(Recepcion(linea, 0m, 4.0001m, almacen: m.Almacen2));
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 3m, almacen: m.Almacen2))).Estado);
        var acumulado = await RecibirAsync(m, id, Recepcion(linea, 1m, 1m, version: 2));
        Assert.Equal("inv.traspaso.recibido_mayor_enviado", acumulado.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
        Assert.Equal(3m, await ExistenciaDeS2Async(m));
        // El daño cuenta en el tope: 1 dañada completa lo enviado.
        Assert.Equal("recibido", (await RecibirAsync(m, id, Recepcion(linea, 0m, 1m, version: 2))).Propiedad("estado"));
        Assert.Equal(3m, await ExistenciaDeS2Async(m));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_33_la_recepcion_repetida_no_entra_dos_veces_con_otra_clave_ni_con_la_misma()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);
        var recepcionId = Guid.NewGuid();

        var clave = ("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var cuerpo = Recepcion(linea, 1m, almacen: m.Almacen2, recepcionId: recepcionId);
        var url = $"{RutaEntrantes}/{id}/recibir";
        var primera = await e.EnviarAsync(HttpMethod.Post, url, m.Admin2, cuerpo, SegundaSucursal.Terminal, clave);
        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        var misma = await e.EnviarAsync(HttpMethod.Post, url, m.Admin2, cuerpo, SegundaSucursal.Terminal, clave);
        Assert.Equal(primera.Texto, misma.Texto);
        Assert.True(misma.Original.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));

        // Otra clave con el mismo recepcionId: 409 sin efectos, aunque el entrante ya haya cambiado de versión.
        var otra = await e.EnviarAsync(HttpMethod.Post, url, m.Admin2, Recepcion(linea, 1m, version: 2, recepcionId: recepcionId), SegundaSucursal.Terminal, ("Idempotency-Key", Guid.NewGuid().ToString("N")));
        Assert.Equal(HttpStatusCode.Conflict, otra.Estado);
        Assert.Equal("inv.recepcion.ya_registrada", otra.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
        Assert.Equal(1, await e.ContarAsync("inv_recepcion_red"));
        Assert.Single(await EventosAsync(e, "inv.traspaso.recibido"));
        Assert.Equal(1m, await ExistenciaDeS2Async(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_35_permisos_aislamiento_y_almacen_de_la_primera_recepcion()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);

        // Sin permiso.
        var sinPermiso = await e.UsuarioDeS2Async("sinperm2", false, PermisosDeInventarios.ExistenciaConsultar);
        Assert.Equal(HttpStatusCode.Forbidden, (await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: m.Almacen2), sinPermiso)).Estado);
        // S1 no puede recibir lo que es de S2: ni el entrante ni el traspaso propio, que no es entrante de S1.
        var deS1 = await e.PublicarAsync($"{RutaEntrantes}/{id}/recibir", m.Admin1, Recepcion(linea, 1m, almacen: m.Almacen1));
        Assert.Equal("inv.traspaso.aun_no_llega", deS1.Codigo);
        // Sin almacén (el entrante no vino de una solicitud) y almacenes ajenos o inexistentes.
        var sinAlmacen = await RecibirAsync(m, id, Recepcion(linea, 1m));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinAlmacen.Estado);
        Assert.Equal("core.datos_invalidos", sinAlmacen.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: m.Almacen1))).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: Guid.NewGuid().ToString()))).Estado);
        // Línea ajena, cuerpo sin líneas, cantidades en cero, versión vieja y sin versión.
        Assert.Equal("core.datos_invalidos", (await RecibirAsync(m, id, Recepcion(Guid.NewGuid().ToString(), 1m, almacen: m.Almacen2))).Codigo);
        Assert.Equal("core.datos_invalidos", (await RecibirAsync(m, id, new { almacenId = m.Almacen2, lineas = Array.Empty<object>(), version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await RecibirAsync(m, id, Recepcion(linea, 0m, almacen: m.Almacen2))).Codigo);
        Assert.Equal("core.datos_invalidos", (await RecibirAsync(m, id, new { almacenId = m.Almacen2, lineas = new[] { new { lineaId = linea, cantidadRecibida = 1m } } })).Codigo);
        Assert.Equal("core.version_obsoleta", (await RecibirAsync(m, id, Recepcion(linea, 1m, version: 7, almacen: m.Almacen2))).Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
        Assert.Equal(0, await e.ContarAsync("inv_recepcion_red"));

        // La primera recepción fija el almacén; otro distinto después es inválido.
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 1m, almacen: m.Almacen2))).Estado);
        var otroAlmacen = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", m.Admin2, new { clave = "BODEGA2", nombre = "Bodega 2 de S2", tipo = "vendible" });
        var distinto = await RecibirAsync(m, id, Recepcion(linea, 1m, version: 2, almacen: otroAlmacen.Propiedad("id")));
        Assert.Equal("core.datos_invalidos", distinto.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_36_dos_recepciones_del_total_a_la_vez_dejan_una_sola_entrada()
    {
        var m = await PrepararAsync(existencia: 50m);
        using var e = m.E;
        for (var ronda = 1; ronda <= 3; ronda++)
        {
            var (id, linea) = await EnviadoYEnS2Async(m);
            using var barrera = new Barrier(2);
            Task<RespuestaHttp> Enviar() => Task.Run(() =>
            {
                barrera.SignalAndWait();
                return RecibirAsync(m, id, Recepcion(linea, 4m, almacen: m.Almacen2, recepcionId: Guid.NewGuid()));
            });
            var r = await Task.WhenAll(Enviar(), Enviar());
            Assert.Single(r, x => x.Estado == HttpStatusCode.OK);
            var perdedora = Assert.Single(r, x => x.Estado != HttpStatusCode.OK);
            Assert.Contains(perdedora.Codigo, new[] { "core.version_obsoleta", "inv.traspaso.transicion_invalida", "inv.traspaso.recibido_mayor_enviado" });
            Assert.Equal(4m * ronda, await ExistenciaDeS2Async(m));
            Assert.Equal(ronda, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso'"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_37_el_ciclo_completo_cuadra_en_las_dos_sucursales_y_no_edita_movimientos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 2m, almacen: m.Almacen2))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, Recepcion(linea, 1m, 1m, version: 2))).Estado);
        foreach (var evento in await EventosAsync(e, "inv.traspaso.recibido"))
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await ReflejarAsync(e, evento, S2, S1)).Tipo);
        }

        var verifica1 = await e.UsuarioAsync("verifica1", [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        var v1 = await e.PublicarAsync("/api/v1/inv/verificaciones", verifica1, new { });
        Assert.True(v1.Estado == HttpStatusCode.Created, v1.Texto);
        Assert.Equal(0, v1.Cuerpo.GetProperty("verificacion").GetProperty("diferencias").GetInt32());
        var v2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/verificaciones", m.Admin2, new { });
        Assert.True(v2.Estado == HttpStatusCode.Created, v2.Texto);
        Assert.Equal(0, v2.Cuerpo.GetProperty("verificacion").GetProperty("diferencias").GetInt32());
        await e.AssertSaldosIgualesALosMovimientosAsync();
        Assert.Equal(3m, await ExistenciaDeS2Async(m));
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo LIKE 'compensacion%'"));
        Assert.Equal(0m, await EnTransitoDeSaldosAsync(e));
    }
}
