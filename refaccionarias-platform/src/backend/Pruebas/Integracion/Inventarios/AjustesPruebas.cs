using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Ajustes y mermas (SPEC-INV-002 §5.1, BR-INV-005, BR-CORE-004): motivo del catálogo, folio, autorización con límite por rol ligada a lo que autoriza, nunca negativo.</summary>
public sealed class AjustesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private sealed record Marco(EscenarioDeSesion E, string Admin, string Solicita, string Autoriza, string Almacen, string Producto, string Motivo);

    private async Task<Marco> PrepararAsync(decimal? limite = null)
    {
        var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var solicita = await e.UsuarioConLimiteAsync("solicita", [PermisosDeInventarios.AjusteSolicitar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], limite);
        await e.SerieAsync(admin, "inv.ajuste");
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "AJU-1");
        var motivo = await e.MotivoAsync(admin);
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 6m)).EsCorrecto);
        return new Marco(e, admin, solicita, autoriza, almacen, producto, motivo);
    }

    private static object Cuerpo(Marco m, string clase, int sentido, decimal cantidad, decimal? costo = null) =>
        new { clase, almacenId = m.Almacen, motivoId = m.Motivo, observaciones = "Prueba", lineas = new[] { new { conceptoId = m.Producto, sentido, cantidad, costoUnitario = costo } } };

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_005_un_ajuste_se_solicita_con_motivo_y_folio_y_su_autorizacion_genera_un_movimiento_por_linea()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var sinMotivo = await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, new { clase = "ajuste", almacenId = m.Almacen, lineas = new[] { new { conceptoId = m.Producto, sentido = 1, cantidad = 1 } } });
        Assert.Equal("BR-INV-003", sinMotivo.Codigo);
        Assert.Equal("inv.ajuste.sin_lineas", (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, new { clase = "ajuste", almacenId = m.Almacen, motivoId = m.Motivo, lineas = Array.Empty<object>() })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "merma", 1, 1m))).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "ajuste", 1, 0m))).Codigo);

        var solicitud = await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "ajuste", 1, 3m, 9m));
        Assert.Equal(HttpStatusCode.Created, solicitud.Estado);
        Assert.Equal("AJ-00001", solicitud.Propiedad("folio"));
        Assert.Equal("solicitado", solicitud.Propiedad("estado"));
        Assert.Equal("solicita", solicitud.Cuerpo.GetProperty("solicitadoPor").GetProperty("nombre").GetString()!.Replace("Persona ", string.Empty, StringComparison.Ordinal));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        var id = solicitud.Propiedad("id")!;

        // Quien solicita solo ve lo suyo; quien autoriza ve todo.
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/ajustes", m.Solicita)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/inv/ajustes/{id}", m.Autoriza)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/ajustes/{id}", await e.UsuarioConLimiteAsync("otro", [PermisosDeInventarios.AjusteSolicitar], null))).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Solicita, new { version = 1 })).Estado);
        Assert.Equal("core.version_obsoleta", (await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Autoriza, new { version = 9 })).Codigo);

        var autoriza = await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Autoriza, new { motivo = "Se encontró en la bodega", version = 1 });
        Assert.Equal(HttpStatusCode.OK, autoriza.Estado);
        Assert.Equal("autorizado", autoriza.Propiedad("estado"));
        Assert.False(autoriza.Cuerpo.GetProperty("autoautorizada").GetBoolean());
        Assert.NotNull(autoriza.Cuerpo.GetProperty("lineas")[0].GetProperty("movimientoId").GetString());
        Assert.Equal(13m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_ajuste' AND origen_tipo = 'inv.ajuste_linea' AND costo_unitario = 9"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.ajuste.autorizado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_ajuste' AND accion = 'autorizar'"));
        Assert.Equal("inv.ajuste.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Autoriza, new { version = 2 })).Codigo);

        // Una entrada sin costo toma el costo promedio vigente; una merma, sale al promedio.
        var promedio = await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "ajuste", 1, 1m));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{promedio.Propiedad("id")}/autorizar", m.Autoriza, new { version = 1 })).Estado);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_ajuste' AND cantidad = 1 AND costo_unitario = 6.6923"));
        var merma = await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "merma", -1, 2m));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{merma.Propiedad("id")}/autorizar", m.Autoriza, new { version = 1 })).Estado);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_merma' AND origen_tipo = 'inv.ajuste_linea' AND cantidad = 2"));
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_011_quien_solicito_el_ajuste_no_lo_autoriza_y_un_rechazo_no_mueve_nada()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var ambos = await e.UsuarioConLimiteAsync("ambos", [PermisosDeInventarios.AjusteSolicitar, PermisosDeInventarios.AjusteAutorizar], null);
        var id = (await e.PublicarAsync("/api/v1/inv/ajustes", ambos, Cuerpo(m, "merma", -1, 1m))).Propiedad("id")!;

        Assert.Equal("inv.ajuste.autoautorizacion_no_permitida", (await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", ambos, new { version = 1 })).Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal("inv.ajuste.motivo_requerido", (await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/rechazar", m.Autoriza, new { version = 1 })).Codigo);
        var rechazo = await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/rechazar", m.Autoriza, new { motivo = "No procede", version = 1 });
        Assert.Equal("rechazado", rechazo.Propiedad("estado"));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal("inv.ajuste.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Autoriza, new { version = 2 })).Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT034_1_la_solicitud_de_un_ajuste_fuera_del_limite_no_lleva_el_costo_ni_en_el_428_ni_en_los_detalles()
    {
        var m = await PrepararAsync(limite: 2m);
        using var e = m.E;
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar], null);
        var caro = await e.ProductoAsync(m.Admin, await e.UnidadAsync(m.Admin, "CARO"), "AJU-CARO");
        Assert.True((await e.EntradaAsync(m.Admin, caro, m.Almacen, 10m, 73.17m)).EsCorrecto);
        var cuerpo = new { clase = "merma", almacenId = m.Almacen, motivoId = m.Motivo, observaciones = "Prueba", lineas = new[] { new { conceptoId = caro, sentido = -1, cantidad = 5m, costoUnitario = (decimal?)null } } };
        var id = (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, cuerpo)).Propiedad("id")!;

        var pide = await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Autoriza, new { version = 1 });
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", jefe);
        var bandeja = await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", jefe);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.NotEmpty(pide.Cuerpo.GetProperty("detalles").EnumerateArray());
        foreach (var r in new[] { pide, detalle, bandeja })
        {
            EscenarioInventarios.AssertSinCosto(r.Texto, EscenarioInventarios.CostoDistintivo);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_004_la_autorizacion_fuera_del_limite_va_ligada_a_este_ajuste_y_se_usa_una_vez()
    {
        var m = await PrepararAsync(limite: 2m);
        using var e = m.E;
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar], null);
        var grande = (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "merma", -1, 5m))).Propiedad("id")!;
        var otro = (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "merma", -1, 5m))).Propiedad("id")!;

        var pide = await e.PublicarAsync($"/api/v1/inv/ajustes/{grande}/autorizar", m.Autoriza, new { version = 1 });
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("inv.ajuste.autorizar", pide.Propiedad("accion"));
        Assert.Equal(5m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(2m, pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        var solicitud = pide.Propiedad("solicitudId")!;
        // IT-034 (DEC-137): la solicitud dice en palabras qué se autoriza: almacén, motivo y el artículo con su cantidad.
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", jefe);
        Assert.Equal("Merma de inventario", detalle.Cuerpo.GetProperty("descripcion").GetString());
        var pares = detalle.Cuerpo.GetProperty("detalles").EnumerateArray().Select(d => (d.GetProperty("etiqueta").GetString()!, d.GetProperty("valor").GetString()!)).ToList();
        Assert.Contains(pares, p => p.Item1 == "Almacén" && p.Item2.StartsWith("Almacén ", StringComparison.Ordinal));
        Assert.Contains(pares, p => p.Item1.Contains(" · ", StringComparison.Ordinal) && p.Item2 == "-5");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", jefe, new { motivo = "prueba" })).Estado);

        // Es de ese ajuste: en otro ajuste, aunque pida lo mismo, no sirve.
        Assert.Equal("core.autorizacion.no_valida", (await e.PublicarAsync($"/api/v1/inv/ajustes/{otro}/autorizar", m.Autoriza, new { version = 1, autorizacionId = solicitud })).Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        var ok = await e.PublicarAsync($"/api/v1/inv/ajustes/{grande}/autorizar", m.Autoriza, new { version = 1, autorizacionId = solicitud });
        Assert.Equal(HttpStatusCode.OK, ok.Estado);
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'inv_ajuste' AND accion = 'autorizar' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal("core.autorizacion.no_valida", (await e.PublicarAsync($"/api/v1/inv/ajustes/{otro}/autorizar", m.Autoriza, new { version = 1, autorizacionId = solicitud })).Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_006_un_ajuste_nunca_deja_la_existencia_en_negativo_ni_con_el_parametro_encendido()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        await e.NegativoPermitidoAsync(m.Admin, true);
        var id = (await e.PublicarAsync("/api/v1/inv/ajustes", m.Solicita, Cuerpo(m, "merma", -1, 11m))).Propiedad("id")!;

        var r = await e.PublicarAsync($"/api/v1/inv/ajustes/{id}/autorizar", m.Autoriza, new { version = 1 });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("BR-INV-006", r.Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal("solicitado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_ajuste WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
    }
}
