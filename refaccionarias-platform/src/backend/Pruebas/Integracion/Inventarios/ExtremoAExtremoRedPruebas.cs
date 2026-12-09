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
/// IT-461, AC-INV-12 y AC-INV-13 extremo a extremo con el arnés de dos sucursales (SPEC-INV-003 §6, §10; D-T02): solicitud de S2, traspaso de S1, envío, recepción parcial con daño, cierre con diferencia
/// y cierre aplicado en S2. En cada etapa lo que tiene S1, lo que está en tránsito para S2, lo que tiene S2, lo dañado y lo perdido suman lo que había. Los sobres se entregan a mano (sin SYN, D-T01).
/// Los literales son propios. Datos ficticios.
/// </summary>
public sealed class ExtremoAExtremoRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/traspasos";
    private const string RutaEntrantes = "/api/v1/inv/traspasos-entrantes";
    private const string RutaSolicitudes = "/api/v1/inv/solicitudes-red";
    private const decimal Inicial = 10m;

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen1, string Almacen2, string Producto);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        await e.SerieAsync(admin1, "inv.traspaso");
        await e.SerieAsync(admin1, "inv.ajuste");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "E2E-1");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, Inicial, 12.5m)).EsCorrecto);
        return new Marco(e, admin1, admin2, almacen1, almacen2.Propiedad("id")!, producto);
    }

    private static async Task<List<string>> EventosAsync(EscenarioDeSesion e, string condicion)
    {
        var textos = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE {condicion} ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            textos.Add(lector.GetString(0));
        }

        return textos;
    }

    /// <summary>Los hechos de la red que publicó una sucursal, en el orden de su bandeja (cada sucursal lleva su propia secuencia).</summary>
    private static async Task<List<string>> TiposDeLaRedAsync(EscenarioDeSesion e, Guid sucursal)
    {
        var tipos = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT tipo FROM syn_bandeja_salida WHERE sucursal_id = UUID_TO_BIN('{sucursal}') AND (tipo LIKE 'inv.solicitud_red.%' OR tipo LIKE 'inv.traspaso.%' OR tipo LIKE 'inv.ajuste.%') ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tipos.Add(lector.GetString(0));
        }

        return tipos;
    }

    private static async Task<ResultadoDeAplicacion> EntregarAsync(Marco m, string cuerpo, Guid emisor, Guid receptora, string tipo) =>
        (await m.E.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sobre = Sobre(cuerpo, null, emisor, tipo);
                var resultado = tipo switch
                {
                    EventosDeInventarios.SolicitudRedRegistrada => await s.GetRequiredService<AplicarSolicitudRed>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoEnviado => await s.GetRequiredService<AplicarTraspasoEntrante>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoRecibido => await s.GetRequiredService<ReflejarRecepcion>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    EventosDeInventarios.TraspasoCerrado => await s.GetRequiredService<AplicarTraspasoCerrado>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
                    _ => throw new InvalidOperationException("Tipo sin aplicador: " + tipo),
                };
                return Resultado.Correcto(resultado);
            }, CancellationToken.None))).Valor;

    private static async Task EntregarUltimoAsync(Marco m, string tipo, Guid emisor, Guid receptora) =>
        Assert.Equal(TipoDeAplicacion.Aplicado, (await EntregarAsync(m, (await EventosAsync(m.E, $"tipo = '{tipo}'")).Last(), emisor, receptora, tipo)).Tipo);

    /// <summary>AC-INV-13: S1 + tránsito derivado de S2 + S2 + dañado + perdido = lo que había. <c>inv_saldo.en_transito</c> nunca se escribe.</summary>
    private static async Task AssertConservaAsync(Marco m, decimal danado, decimal perdido, string etapa)
    {
        var entrantes = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, RutaEntrantes, m.Admin2);
        var transito = entrantes.Cuerpo.GetProperty("datos").EnumerateArray().SelectMany(t => t.GetProperty("lineas").EnumerateArray()).Sum(l => l.GetProperty("enTransito").GetDecimal());
        var s1 = await m.E.ExistenciaAsync(m.Producto, m.Almacen1);
        var s2 = await m.E.ExistenciaAsync(m.Producto, m.Almacen2);
        Assert.True(Inicial == s1 + transito + s2 + danado + perdido, $"{etapa}: S1 {s1} + tránsito {transito} + S2 {s2} + dañado {danado} + perdido {perdido} no suma {Inicial}.");
        Assert.Equal(0m, await m.E.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo"));
    }

    private static Task<string> HuellaDeMovimientosAsync(Marco m) =>
        m.E.ConsultarEscalarAsync<string>("SELECT COALESCE(MD5(GROUP_CONCAT(CONCAT(BIN_TO_UUID(id), '|', BIN_TO_UUID(sucursal_id), '|', tipo, '|', cantidad, '|', costo_unitario) ORDER BY id SEPARATOR ';')), 'vacio') FROM inv_movimiento");

    private static Task<RespuestaHttp> RecibirAsync(Marco m, string id, string linea, decimal recibida, decimal danada, int version) =>
        m.E.DesdeLaSegundaAsync(HttpMethod.Post, $"{RutaEntrantes}/{id}/recibir", m.Admin2, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = recibida, cantidadDanada = danada } }, version });

    /// <summary>Solicitud de S2 por 5, traspaso de S1 desde ella, autorizado y enviado, entregado a S2. Devuelve el id del traspaso y la línea del entrante.</summary>
    private static async Task<(string Id, string Linea)> HastaElEnvioAsync(Marco m)
    {
        var solicitud = await m.E.DesdeLaSegundaAsync(
            HttpMethod.Post, RutaSolicitudes, m.Admin2, new { sucursalOrigenId = S1, almacenDestinoId = m.Almacen2, motivo = "El cliente espera la pieza", lineas = new[] { new { conceptoId = m.Producto, cantidad = 5m } } });
        Assert.Equal(HttpStatusCode.Created, solicitud.Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.SolicitudRedRegistrada, S2, S1);

        var alta = await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, solicitudId = solicitud.Propiedad("id") });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal("TR-00001", alta.Propiedad("folio"));
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        await AssertConservaAsync(m, 0m, 0m, "autorizado: autorizar no aparta ni saca");
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version = 2 })).Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoEnviado, S1, S2);
        await AssertConservaAsync(m, 0m, 0m, "enviado");

        var entrante = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        Assert.Equal("enviado", entrante.Propiedad("estado"));
        Assert.Equal(m.Almacen2, entrante.Propiedad("almacenDestinoId"));
        Assert.Equal(5m, entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal("atendida", (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, RutaSolicitudes + "?direccion=enviadas", m.Admin2)).Cuerpo.GetProperty("datos")[0].GetProperty("estado").GetString());
        Assert.Equal("atendida", (await m.E.ObtenerAsync(RutaSolicitudes + "?direccion=recibidas", m.Admin1)).Cuerpo.GetProperty("datos")[0].GetProperty("estado").GetString());
        return (id, entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!);
    }

    [Fact(Timeout = 270_000)]
    public async Task AC_INV_12_y_13_el_ciclo_completo_con_recepcion_parcial_dano_y_cierre_con_diferencia_conserva_las_existencias()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await HastaElEnvioAsync(m);
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen1));

        // S2 cuenta 3 buenas: S1 lo refleja como recibidoParcial.
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 3m, 0m, 1)).Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoRecibido, S2, S1);
        await AssertConservaAsync(m, 0m, 0m, "recibido parcial");
        Assert.Equal("recibidoParcial", (await m.E.ObtenerAsync($"{Ruta}/{id}", m.Admin1)).Propiedad("estado"));

        // S2 cuenta 1 dañada: sigue parcial (falta 1 por llegar).
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 0m, 1m, 2)).Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoRecibido, S2, S1);
        await AssertConservaAsync(m, 1m, 0m, "con un dañado");
        var parcial = await m.E.ObtenerAsync($"{Ruta}/{id}", m.Admin1);
        Assert.Equal("recibidoParcial", parcial.Propiedad("estado"));
        Assert.Equal(3m, parcial.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(1m, parcial.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadDanada").GetDecimal());
        var movimientos = await HuellaDeMovimientosAsync(m);

        // S1 cierra: diferencia 5 - 3 = 2 (una dañada y una que no llegó). Sin motivo no se puede.
        var version = parcial.Cuerpo.GetProperty("version").GetInt32();
        Assert.Equal("inv.traspaso.motivo_requerido", (await m.E.PublicarAsync($"{Ruta}/{id}/cerrar", m.Admin1, new { version })).Codigo);
        var cierre = await m.E.PublicarAsync($"{Ruta}/{id}/cerrar", m.Admin1, new { motivo = "Una llegó golpeada y otra no llegó", version });
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        Assert.Equal(2m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        var ajuste = cierre.Propiedad("ajusteId")!;
        Assert.Equal("solicitado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_ajuste WHERE id = UUID_TO_BIN('{ajuste}')"));
        Assert.Equal(2m, await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(cantidad) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{ajuste}')"));

        // S2 aplica el cierre: su copia se cierra y el tránsito baja a cero; lo perdido es 1 (lo que ni llegó ni se dañó).
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoCerrado, S1, S2);
        await AssertConservaAsync(m, 1m, 1m, "cerrado");
        var entrante = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        Assert.Equal("cerrado", entrante.Propiedad("estado"));
        Assert.Equal(0m, entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(3m, await e.ExistenciaAsync(m.Producto, m.Almacen2));
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen1));
        Assert.Equal(HttpStatusCode.Conflict, (await RecibirAsync(m, id, linea, 1m, 0m, entrante.Cuerpo.GetProperty("version").GetInt32())).Estado);

        // Los libros: una salida de 5 en S1, una entrada de 3 al costo de envío en S2, nada compensado ni editado por el cierre, y las verificaciones sin diferencias.
        Assert.Equal(movimientos, await HuellaDeMovimientosAsync(m));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'salida_traspaso' AND cantidad = 5 AND sucursal_id = UUID_TO_BIN('{S1}')"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'entrada_traspaso' AND cantidad = 3 AND costo_unitario = 12.5 AND sucursal_id = UUID_TO_BIN('{S2}')"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo LIKE 'compensacion%'"));
        var verifica1 = await e.UsuarioAsync("verifica1", [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        var v1 = await e.PublicarAsync("/api/v1/inv/verificaciones", verifica1, new { });
        Assert.Equal(0, v1.Cuerpo.GetProperty("verificacion").GetProperty("diferencias").GetInt32());
        var v2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/verificaciones", m.Admin2, new { });
        Assert.Equal(0, v2.Cuerpo.GetProperty("verificacion").GetProperty("diferencias").GetInt32());
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Los hechos salieron en su orden, cada uno una vez.
        Assert.Equal(["inv.traspaso.solicitado", "inv.traspaso.autorizado", "inv.traspaso.enviado", "inv.ajuste.solicitado", "inv.traspaso.cerrado"], await TiposDeLaRedAsync(e, S1));
        Assert.Equal(["inv.solicitud_red.registrada", "inv.traspaso.recibido", "inv.traspaso.recibido"], await TiposDeLaRedAsync(e, S2));
    }

    [Fact(Timeout = 270_000)]
    public async Task AC_INV_12_y_13_el_ciclo_completo_recibido_por_entero_cierra_sin_motivo_ni_ajuste()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await HastaElEnvioAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 5m, 0m, 1)).Estado);
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoRecibido, S2, S1);
        await AssertConservaAsync(m, 0m, 0m, "recibido por entero");
        var recibido = await m.E.ObtenerAsync($"{Ruta}/{id}", m.Admin1);
        Assert.Equal("recibido", recibido.Propiedad("estado"));

        var cierre = await m.E.PublicarAsync($"{Ruta}/{id}/cerrar", m.Admin1, new { version = recibido.Cuerpo.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal(0, await e.ContarAsync("inv_ajuste", "traspaso_id IS NOT NULL"));
        await EntregarUltimoAsync(m, EventosDeInventarios.TraspasoCerrado, S1, S2);
        await AssertConservaAsync(m, 0m, 0m, "cerrado sin diferencia");
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen2));
        Assert.Equal("cerrado", (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Propiedad("estado"));
        Assert.Equal(["inv.traspaso.solicitado", "inv.traspaso.autorizado", "inv.traspaso.enviado", "inv.traspaso.cerrado"], await TiposDeLaRedAsync(e, S1));
        Assert.Equal(["inv.solicitud_red.registrada", "inv.traspaso.recibido"], await TiposDeLaRedAsync(e, S2));
    }
}
