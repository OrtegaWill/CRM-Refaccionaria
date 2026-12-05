using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Traspasos entre almacenes de la sucursal (SPEC-INV-002 §5.1 y §10, BR-INV-007, DEC-122 punto 3): completo, parcial y con diferencia; lo que está en tránsito no es disponible; el costo viaja con la mercancía.</summary>
public sealed class TraspasosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private sealed record Marco(EscenarioDeSesion E, string Admin, string Solicita, string Autoriza, string Recibe, string Origen, string Destino, string P, string Q);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var solicita = await e.UsuarioConLimiteAsync("solicita", [PermisosDeInventarios.TraspasoSolicitar], null);
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("recibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        await e.SerieAsync(admin, "inv.traspaso");
        await e.SerieAsync(admin, "inv.ajuste");
        var origen = await e.AlmacenAsync(admin, "BODEGA");
        var destino = await e.AlmacenAsync(admin, "MOSTRADOR");
        var unidad = await e.UnidadAsync(admin);
        var p = await e.ProductoAsync(admin, unidad, "TRA-P");
        var q = await e.ProductoAsync(admin, unidad, "TRA-Q");
        Assert.True((await e.EntradaAsync(admin, p, origen, 10m, 8m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, p, destino, 10m, 14m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, q, origen, 5m, 3m)).EsCorrecto);
        return new Marco(e, admin, solicita, autoriza, recibe, origen, destino, p, q);
    }

    private static async Task<(string Id, System.Text.Json.JsonElement Lineas)> AutorizadoAsync(Marco m, decimal cantidadP, decimal? cantidadQ = null)
    {
        var lineas = cantidadQ is null
            ? new[] { new { conceptoId = m.P, cantidad = cantidadP } }
            : [new { conceptoId = m.P, cantidad = cantidadP }, new { conceptoId = m.Q, cantidad = cantidadQ.Value }];
        var alta = await m.E.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, new { almacenOrigenId = m.Origen, almacenDestinoId = m.Destino, motivo = "Reponer mostrador", lineas });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        var autorizado = await m.E.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", m.Autoriza, new { version = 1 });
        Assert.Equal("autorizado", autorizado.Propiedad("estado"));
        return (id, autorizado.Cuerpo.GetProperty("lineas").Clone());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_007_el_traspaso_completo_envia_recibe_y_cierra_con_el_transito_fuera_del_disponible_del_destino()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var alta = await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, new { almacenOrigenId = m.Origen, almacenDestinoId = m.Destino, lineas = new[] { new { conceptoId = m.P, cantidad = 4 } } });
        Assert.Equal("TR-00001", alta.Propiedad("folio"));
        Assert.Equal("solicitado", alta.Propiedad("estado"));
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", m.Solicita, new { version = 1 })).Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", m.Solicita, new { version = 1 })).Codigo);
        Assert.Equal("autorizado", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", m.Autoriza, new { version = 1 })).Propiedad("estado"));

        // Autorizar no mueve ni reserva (DEC-122 punto 7).
        Assert.Equal(10m, await e.ExistenciaAsync(m.P, m.Origen));
        Assert.Equal(0m, await e.ReservadoAsync(m.P, m.Origen));

        var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", m.Solicita, new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, envia.Estado);
        Assert.Equal("enviado", envia.Propiedad("estado"));
        Assert.Equal(4m, envia.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadEnviada").GetDecimal());
        Assert.Equal(6m, await e.ExistenciaAsync(m.P, m.Origen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso' AND origen_tipo = 'inv.traspaso_linea' AND costo_unitario = 11"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.traspaso.enviado'"));

        // En tránsito: se ve aparte y no entra en la existencia ni en el disponible del destino.
        var saldos = await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={m.Destino}&conceptoId={m.P}", m.Recibe);
        var fila = saldos.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(4m, fila.GetProperty("enTransito").GetDecimal());
        Assert.Equal(10m, fila.GetProperty("existencia").GetDecimal());
        Assert.Equal(10m, fila.GetProperty("disponible").GetDecimal());
        var lineaId = envia.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();

        // Se recibe en dos veces; cada recepción es incremental y lo dañado queda como diferencia.
        var primera = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", m.Recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 2, cantidadDanada = 0 } }, version = 3 });
        Assert.Equal("recibidoParcial", primera.Propiedad("estado"));
        Assert.Equal(12m, await e.ExistenciaAsync(m.P, m.Destino));
        Assert.Equal(2m, (await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={m.Destino}&conceptoId={m.P}", m.Recibe)).Cuerpo.GetProperty("datos")[0].GetProperty("enTransito").GetDecimal());
        var exceso = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", m.Recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 2, cantidadDanada = 1 } }, version = 4 });
        Assert.Equal("inv.traspaso.recibido_mayor_enviado", exceso.Codigo);
        var segunda = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", m.Recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 1, cantidadDanada = 1 } }, version = 4 });
        Assert.Equal("recibido", segunda.Propiedad("estado"));
        var linea = segunda.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(3m, linea.GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(1m, linea.GetProperty("cantidadDanada").GetDecimal());
        Assert.Equal(1m, linea.GetProperty("diferencia").GetDecimal());
        Assert.Equal(13m, await e.ExistenciaAsync(m.P, m.Destino));
        Assert.Equal(0m, (await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={m.Destino}&conceptoId={m.P}", m.Recibe)).Cuerpo.GetProperty("datos")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_traspaso' AND costo_unitario = 11"));

        // Cerrar con diferencia exige motivo y deja un ajuste por autorizar; el costo de la sucursal se pondera con lo que entró.
        Assert.Equal("inv.traspaso.motivo_requerido", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", m.Recibe, new { version = 5 })).Codigo);
        var cierre = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", m.Recibe, new { motivo = "Una pieza llegó golpeada", version = 5 });
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        var ajusteId = cierre.Propiedad("ajusteId")!;
        var ajuste = await e.ObtenerAsync($"/api/v1/inv/ajustes/{ajusteId}", m.Admin);
        Assert.Equal("solicitado", ajuste.Propiedad("estado"));
        Assert.Equal("merma", ajuste.Propiedad("clase"));
        Assert.Equal(id, ajuste.Propiedad("traspasoId"));
        Assert.Equal(1m, ajuste.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidad").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.traspaso.cerrado'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.traspaso.recibido' AND cuerpo LIKE '%recibidoParcial%'"));
        Assert.Equal("inv.traspaso.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", m.Recibe, new { motivo = "x", version = 6 })).Codigo);

        // Autorizar la merma documenta la pérdida y no vuelve a mover inventario.
        var existenciaAntes = await e.ExistenciaAsync(m.P, m.Destino);
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar], null);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{ajusteId}/autorizar", jefe, new { version = 1 })).Estado);
        Assert.Equal(existenciaAntes, await e.ExistenciaAsync(m.P, m.Destino));

        // El costo se verificó contra el libro y la verificación diaria no encuentra nada raro, tampoco en el tránsito.
        var verificacion = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().VerificarSaldosAsync(CancellationToken.None));
        Assert.All(verificacion, v => Assert.Equal(0, v.Diferencias));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_02_Cerrar_traspaso_recibido_completo_sin_motivo_cierra_sin_ajuste()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await AutorizadoAsync(m, 5m);
        var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", m.Solicita, new { version = 2 });
        var lineaId = envia.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var recibe = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", m.Recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 5, cantidadDanada = 0 } }, version = 3 });
        Assert.Equal("recibido", recibe.Propiedad("estado"));

        var cierre = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", m.Recibe, new { version = 4 });

        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cierre.Cuerpo.GetProperty("ajusteId").ValueKind);
        Assert.Equal(0, await e.ContarAsync("inv_ajuste"));
        Assert.Equal(0m, (await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={m.Destino}&conceptoId={m.P}", m.Recibe)).Cuerpo.GetProperty("datos")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.traspaso.cerrado'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_007_el_costo_promedio_de_la_sucursal_cuadra_con_el_calculo_independiente_a_traves_de_un_traspaso()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, lineas) = await AutorizadoAsync(m, 4m);
        var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", m.Solicita, new { version = 2 });
        var lineaId = envia.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", m.Recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 4, cantidadDanada = 0 } }, version = 3 })).Estado);
        Assert.True((await e.EntradaAsync(m.Admin, m.P, m.Origen, 3m, 9.1234m)).EsCorrecto);
        _ = lineas;

        var pasos = await LibroDeMovimientosPruebas.LeerLibroAsync(e, m.P);
        var esperado = CalculoIndependiente.Reproducir(pasos.Select(x => new CalculoIndependiente.Paso(x.Almacen, x.Sentido, x.Cantidad, x.Costo, x.Promedio)));
        Assert.Equal(esperado, pasos.Select(x => x.Promedio).ToList());

        // El traspaso no cambia el costo de la sucursal (promedio de los dos almacenes: 11): sale y entra al mismo promedio.
        Assert.Equal(11m, pasos[1].Promedio);
        Assert.Equal(11m, pasos[2].Promedio);
        Assert.Equal(11m, pasos[3].Promedio);
        Assert.Equal(11m, pasos[3].Costo);
        Assert.Equal(esperado[^1], await e.CostoAsync(m.P));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_007_el_traspaso_valida_origen_destino_cantidades_estados_y_permisos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var cuerpo = (string o, string d, object[] lineas) => new { almacenOrigenId = o, almacenDestinoId = d, lineas };

        Assert.Equal("inv.traspaso.origen_igual_destino", (await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, m.Origen, [new { conceptoId = m.P, cantidad = 1 }]))).Codigo);
        Assert.Equal("inv.traspaso.sin_lineas", (await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, m.Destino, []))).Codigo);
        Assert.Equal("inv.traspaso.concepto_repetido", (await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, m.Destino, [new { conceptoId = m.P, cantidad = 1 }, new { conceptoId = m.P, cantidad = 2 }]))).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, m.Destino, [new { conceptoId = m.P, cantidad = 0 }]))).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, Guid.NewGuid().ToString(), [new { conceptoId = m.P, cantidad = 1 }]))).Estado);
        var servicio = await e.ConceptoOkAsync(m.Admin, await e.UnidadAsync(m.Admin, "SRV"), "SERV-1", tipo: "servicio");
        Assert.Equal("BR-CAT-005", (await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, m.Destino, [new { conceptoId = servicio, cantidad = 1 }]))).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/inv/traspasos", m.Autoriza, cuerpo(m.Origen, m.Destino, [new { conceptoId = m.P, cantidad = 1 }]))).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/inv/traspasos", await e.UsuarioConLimiteAsync("nadie", [PermisosDeCatalogo.ProductoConsultar], null))).Estado);

        // Más que el disponible del origen: 422 con el disponible, y nada se mueve; con lo reservado de por medio también.
        var (grande, _) = await AutorizadoAsync(m, 11m);
        var excede = await e.PublicarAsync($"/api/v1/inv/traspasos/{grande}/enviar", m.Solicita, new { version = 2 });
        Assert.Equal("inv.traspaso.cantidad_mayor_disponible", excede.Codigo);
        Assert.Equal(10m, excede.Cuerpo.GetProperty("disponible").GetDecimal());
        await e.NegativoPermitidoAsync(m.Admin, true);
        Assert.Equal("inv.traspaso.cantidad_mayor_disponible", (await e.PublicarAsync($"/api/v1/inv/traspasos/{grande}/enviar", m.Solicita, new { version = 2 })).Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(m.P, m.Origen));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_traspaso'"));

        // Enviar parcial: solo una de dos líneas y menos de lo solicitado; más de lo solicitado no se puede.
        var (dos, lineas) = await AutorizadoAsync(m, 3m, 2m);
        var primera = lineas.EnumerateArray().First(l => l.GetProperty("codigo").GetString() == "TRA-P").GetProperty("id").GetString();
        Assert.Equal("inv.traspaso.cantidad_mayor_solicitada", (await e.PublicarAsync($"/api/v1/inv/traspasos/{dos}/enviar", m.Solicita, new { lineas = new[] { new { lineaId = primera, cantidad = 4 } }, version = 2 })).Codigo);
        var parcial = await e.PublicarAsync($"/api/v1/inv/traspasos/{dos}/enviar", m.Solicita, new { lineas = new[] { new { lineaId = primera, cantidad = 2 } }, version = 2 });
        Assert.Equal(HttpStatusCode.OK, parcial.Estado);
        Assert.Equal(8m, await e.ExistenciaAsync(m.P, m.Origen));
        Assert.Equal(5m, await e.ExistenciaAsync(m.Q, m.Origen));
        Assert.Equal("inv.traspaso.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/traspasos/{dos}/enviar", m.Solicita, new { version = 3 })).Codigo);
        Assert.Equal("inv.traspaso.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/traspasos/{dos}/autorizar", m.Autoriza, new { version = 3 })).Codigo);

        // Rechazar pide motivo y deja el traspaso sin efecto.
        var otro = await e.PublicarAsync("/api/v1/inv/traspasos", m.Solicita, cuerpo(m.Origen, m.Destino, [new { conceptoId = m.Q, cantidad = 1 }]));
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync($"/api/v1/inv/traspasos/{otro.Propiedad("id")}/rechazar", m.Autoriza, new { version = 1 })).Codigo);
        Assert.Equal("rechazado", (await e.PublicarAsync($"/api/v1/inv/traspasos/{otro.Propiedad("id")}/rechazar", m.Autoriza, new { motivo = "No hace falta", version = 1 })).Propiedad("estado"));
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/traspasos?estado=enviado", m.Recibe)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/traspasos?estado=rechazado", m.Recibe)).Cuerpo.GetProperty("total").GetInt32());
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_007_cerrar_con_faltante_libera_el_transito_que_no_llego()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await AutorizadoAsync(m, 5m);
        var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", m.Solicita, new { version = 2 });
        var lineaId = envia.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var recibe = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", m.Recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 3, cantidadDanada = 0 } }, version = 3 });
        Assert.Equal("recibidoParcial", recibe.Propiedad("estado"));
        Assert.Equal(2m, (await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={m.Destino}&conceptoId={m.P}", m.Recibe)).Cuerpo.GetProperty("datos")[0].GetProperty("enTransito").GetDecimal());

        var cierre = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", m.Recibe, new { motivo = "Se extravió en el camino", version = 4 });

        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        Assert.Equal(0m, (await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={m.Destino}&conceptoId={m.P}", m.Recibe)).Cuerpo.GetProperty("datos")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(2m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        var verificacion = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().VerificarSaldosAsync(CancellationToken.None));
        Assert.All(verificacion, v => Assert.Equal(0, v.Diferencias));
    }
}
