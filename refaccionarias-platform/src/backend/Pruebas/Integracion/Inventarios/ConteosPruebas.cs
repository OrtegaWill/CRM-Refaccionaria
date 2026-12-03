using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Conteo físico ciego (SPEC-INV-002 §5.1 y §10, AC-INV-07, FR-INV-009): foto al abrir, captura que reemplaza, diferencia con los movimientos durante el conteo, autorización con folio por otra persona.</summary>
public sealed class ConteosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private sealed record Marco(EscenarioDeSesion E, string Admin, string Contador, string Supervisor, string Doble, string Almacen, string A, string B, string C);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var contador = await e.UsuarioConLimiteAsync("contador", [PermisosDeInventarios.ConteoEjecutar, PermisosDeInventarios.ExistenciaConsultar], null);
        var supervisor = await e.UsuarioConLimiteAsync("supervisor", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        var doble = await e.UsuarioConLimiteAsync("doble", [PermisosDeInventarios.ConteoEjecutar, PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        await e.SerieAsync(admin, "inv.conteo");
        await e.SerieAsync(admin, "inv.ajuste");
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "CNT-A");
        var b = await e.ProductoAsync(admin, unidad, "CNT-B");
        var c = await e.ProductoAsync(admin, unidad, "CNT-C");
        Assert.True((await e.EntradaAsync(admin, a, almacen, 10m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, almacen, 5m, 4m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, c, almacen, 3m, 2m)).EsCorrecto);
        return new Marco(e, admin, contador, supervisor, doble, almacen, a, b, c);
    }

    private static System.Text.Json.JsonElement Linea(RespuestaHttp r, string codigo) =>
        r.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("codigo").GetString() == codigo);

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_07_el_conteo_a_ciegas_se_cierra_con_los_movimientos_durante_y_la_autorizacion_de_otra_persona_genera_un_ajuste_con_folio()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var abre = await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "completo" });
        Assert.Equal(HttpStatusCode.Created, abre.Estado);
        Assert.StartsWith("/api/v1/inv/conteos/", abre.Original.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal("CO-00001", abre.Propiedad("folio"));
        Assert.Equal("abierto", abre.Propiedad("estado"));
        var id = abre.Propiedad("id")!;
        var detalle = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", m.Contador);
        Assert.Equal(3, detalle.Cuerpo.GetProperty("totalLineas").GetInt32());

        // A ciegas: la foto, los movimientos y la diferencia no se ven para nadie mientras está abierto.
        Assert.DoesNotContain("existenciaFoto", detalle.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("diferencia", detalle.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("movimientosDurante", detalle.Texto, StringComparison.Ordinal);
        Assert.False(Linea(detalle, "CNT-A").TryGetProperty("cantidadContada", out var vacia) && vacia.ValueKind == System.Text.Json.JsonValueKind.Number);

        // Se vende 1 de A durante el conteo; se cuenta A=8 y B=7; C no se cuenta.
        Assert.True((await e.SalidaAsync(m.Admin, m.A, m.Almacen, 1m)).EsCorrecto);
        var captura = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 8 }, new { conceptoId = m.B, cantidad = 7 } }, version = 1 });
        Assert.Equal(HttpStatusCode.OK, captura.Estado);
        Assert.Equal(8m, Linea(captura, "CNT-A").GetProperty("cantidadContada").GetDecimal());
        Assert.DoesNotContain("existenciaFoto", captura.Texto, StringComparison.Ordinal);

        // Recapturar reemplaza y la anterior queda en bitácora.
        var recaptura = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Doble, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 9 } }, version = 2 });
        Assert.Equal(9m, Linea(recaptura, "CNT-A").GetProperty("cantidadContada").GetDecimal());
        Assert.Equal("core.version_obsoleta", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 9 } }, version = 2 })).Codigo);
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'inv_conteo' AND accion = 'capturar'"));
        Assert.Contains("\"anterior\": 8", await e.ConsultarEscalarAsync<string>("SELECT valores_nuevos FROM core_bitacora WHERE entidad = 'inv_conteo' AND accion = 'capturar' ORDER BY creado_en DESC, id DESC LIMIT 1"), StringComparison.Ordinal);
        var cerrada = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 3 });
        Assert.Equal(HttpStatusCode.OK, cerrada.Estado);
        Assert.Equal("cerrado", cerrada.Propiedad("estado"));

        // Cerrado, ya se ve: A contó 9 contra foto 10 y un movimiento de −1: sin diferencia; B +2; C sin contar.
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", m.Supervisor);
        var a = Linea(cerrado, "CNT-A");
        Assert.Equal(10m, a.GetProperty("existenciaFoto").GetDecimal());
        Assert.Equal(-1m, a.GetProperty("movimientosDurante").GetDecimal());
        Assert.Equal(0m, a.GetProperty("diferencia").GetDecimal());
        Assert.Equal(2m, Linea(cerrado, "CNT-B").GetProperty("diferencia").GetDecimal());
        var c = Linea(cerrado, "CNT-C");
        Assert.True(c.GetProperty("noContado").GetBoolean());
        Assert.False(c.TryGetProperty("diferencia", out var sinDiferencia) && sinDiferencia.ValueKind == System.Text.Json.JsonValueKind.Number);

        // Quien cuenta no autoriza sus diferencias: aunque tenga el permiso de autorizar, si capturó alguna línea no puede.
        Assert.Equal("inv.conteo.autorizacion_del_contador", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", m.Doble, new { version = 4 })).Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo'"));

        var autoriza = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", m.Supervisor, new { version = 4 });
        Assert.Equal(HttpStatusCode.OK, autoriza.Estado);
        Assert.Equal("autorizado", autoriza.Propiedad("estado"));
        var ajuste = autoriza.Cuerpo.GetProperty("ajuste");
        Assert.Equal("AJ-00001", ajuste.GetProperty("folio").GetString());
        Assert.Equal(ajuste.GetProperty("id").GetString(), autoriza.Propiedad("ajusteId"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo'"));
        Assert.Equal(7m, await e.ExistenciaAsync(m.B, m.Almacen));
        Assert.Equal(9m, await e.ExistenciaAsync(m.A, m.Almacen));
        Assert.Equal(3m, await e.ExistenciaAsync(m.C, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo' AND sentido = 1 AND cantidad = 2 AND costo_unitario = 4"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.conteo.autorizado'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.conteo.cerrado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_conteo' AND accion = 'autorizar'"));

        var vistoAjuste = await e.ObtenerAsync($"/api/v1/inv/ajustes/{ajuste.GetProperty("id").GetString()}", m.Supervisor);
        Assert.Equal(id, vistoAjuste.Propiedad("conteoId"));
        Assert.Equal("autorizado", vistoAjuste.Propiedad("estado"));
        Assert.Equal("inv.conteo.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", m.Supervisor, new { version = 5 })).Codigo);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_005_un_conteo_con_diferencia_positiva_y_negativa_aplica_solo_lo_autorizado_y_lo_descartado_no_mueve_nada()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "completo" })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 7 }, new { conceptoId = m.B, cantidad = 6 }, new { conceptoId = m.C, cantidad = 3 } }, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 2 })).Estado);
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", m.Supervisor);
        var lineaA = Linea(cerrado, "CNT-A").GetProperty("id").GetString();

        // Solo se autoriza la diferencia de A (−3): la de B (+1) se descarta sin ajuste.
        var autoriza = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", m.Supervisor, new { lineaIds = new[] { lineaA }, motivo = "Merma por humedad", version = 3 });
        Assert.Equal(HttpStatusCode.OK, autoriza.Estado);
        Assert.Equal(7m, await e.ExistenciaAsync(m.A, m.Almacen));
        Assert.Equal(5m, await e.ExistenciaAsync(m.B, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo' AND sentido = -1 AND cantidad = 3"));
        Assert.Equal(1, await e.ContarAsync("inv_conteo_linea", "resolucion = 'descartada' AND diferencia = 1"));
        Assert.Equal(1, await e.ContarAsync("inv_conteo_linea", "resolucion = 'autorizada'"));
        Assert.Equal(2, await e.ContarAsync("inv_conteo_linea", "resolucion = 'descartada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT034_1_la_solicitud_de_un_conteo_no_lleva_el_costo_ni_en_el_428_ni_en_los_detalles()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var limitado = await e.UsuarioConLimiteAsync("limitado", [PermisosDeInventarios.AjusteAutorizar], 2m);
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar], null);
        var caro = await e.ProductoAsync(m.Admin, await e.UnidadAsync(m.Admin, "CARO"), "CNT-CARO");
        Assert.True((await e.EntradaAsync(m.Admin, caro, m.Almacen, 10m, 73.17m)).EsCorrecto);
        var id = (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "completo" })).Propiedad("id")!;
        await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = caro, cantidad = 6 } }, version = 1 });
        await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 2 });
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", jefe);
        var linea = Linea(cerrado, "CNT-CARO").GetProperty("id").GetString();

        var pide = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", limitado, new { lineaIds = new[] { linea }, version = 3 });
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", jefe);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.NotEmpty(pide.Cuerpo.GetProperty("detalles").EnumerateArray());
        foreach (var r in new[] { pide, detalle })
        {
            EscenarioInventarios.AssertSinCosto(r.Texto, EscenarioInventarios.CostoDistintivo);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_005_la_autorizacion_de_un_conteo_fuera_del_limite_va_ligada_a_las_lineas_y_a_las_diferencias()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var limitado = await e.UsuarioConLimiteAsync("limitado", [PermisosDeInventarios.AjusteAutorizar], 2m);
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar], null);
        var id = (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "completo" })).Propiedad("id")!;
        await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 7 }, new { conceptoId = m.B, cantidad = 6 } }, version = 1 });
        await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 2 });
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", jefe);
        var lineaB = Linea(cerrado, "CNT-B").GetProperty("id").GetString();

        var lineaA = Linea(cerrado, "CNT-A").GetProperty("id").GetString();

        // La diferencia de A (3) pasa del límite de 2 de quien autoriza: 428, ligado a esa línea y a esa cantidad.
        var pide = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", limitado, new { lineaIds = new[] { lineaA }, version = 3 });
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("inv.ajuste.autorizar", pide.Propiedad("accion"));
        Assert.Equal(3m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(2m, pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.Equal(10m, await e.ExistenciaAsync(m.A, m.Almacen));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", jefe, new { motivo = "prueba" })).Estado);

        // Lo aprobado era para la línea de A: con las dos líneas (otra cantidad) no sirve y no mueve nada.
        var todas = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", limitado, new { version = 3, autorizacionId = solicitud });
        Assert.Equal("core.autorizacion.no_valida", todas.Codigo);
        var soloB = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", limitado, new { lineaIds = new[] { Linea(cerrado, "CNT-B").GetProperty("id").GetString() }, version = 3, autorizacionId = solicitud });
        Assert.Equal(HttpStatusCode.OK, soloB.Estado);

        // B cabía en el límite: no consumió la autorización de A, que sigue sirviendo solo en su conteo ya cerrado: no hay nada más que autorizar.
        Assert.Equal(5m, await e.ExistenciaAsync(m.B, m.Almacen) - 1m);
        Assert.Equal(10m, await e.ExistenciaAsync(m.A, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "estado = 'aprobada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_005_un_producto_no_puede_estar_en_dos_conteos_abiertos_del_mismo_almacen_y_cancelar_no_mueve_nada()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var primero = await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.A, m.B } });
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        Assert.Equal(2, primero.Cuerpo.GetProperty("totalLineas").GetInt32());

        var choque = await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.B, m.C } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, choque.Estado);
        Assert.Equal("inv.conteo.producto_en_otro_conteo", choque.Codigo);
        Assert.Equal(primero.Propiedad("id"), choque.Propiedad("conteoId"));
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.C } })).Estado);

        // Dos aperturas a la vez del mismo producto: solo una pasa.
        var libre = await e.AlmacenAsync(m.Admin, "LIBRE");
        var p = await e.ProductoAsync(m.Admin, await e.UnidadAsync(m.Admin, "KG"), "CNT-D");
        Assert.True((await e.EntradaAsync(m.Admin, p, libre, 1m, 1m)).EsCorrecto);
        var carrera = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = libre, tipo = "completo" })));
        Assert.Equal(1, carrera.Count(r => r.Estado == HttpStatusCode.Created));

        var id = primero.Propiedad("id")!;
        Assert.Equal("inv.conteo.motivo_requerido", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cancelar", m.Contador, new { motivo = " ", version = 1 })).Codigo);
        var cancelado = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cancelar", m.Contador, new { motivo = "Se abrió por error", version = 1 });
        Assert.Equal("cancelado", cancelado.Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo'"));
        Assert.Equal("inv.conteo.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cancelar", m.Contador, new { motivo = "otra vez", version = 2 })).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.A } })).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_009_el_conteo_valida_alcance_estado_captura_y_permisos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var libre = await e.AlmacenAsync(m.Admin, "VACIO");
        Assert.Equal("inv.conteo.alcance_vacio", (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = libre, tipo = "completo" })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico" })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "raro" })).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/inv/conteos", m.Supervisor, new { almacenId = m.Almacen, tipo = "completo" })).Estado);
        var servicio = await e.ConceptoOkAsync(m.Admin, await e.UnidadAsync(m.Admin, "SRV"), "SERV-1", tipo: "servicio");
        Assert.Equal("BR-CAT-005", (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { servicio } })).Codigo);

        var id = (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "completo" })).Propiedad("id")!;
        Assert.Equal("inv.conteo.sin_capturas", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = -1 } }, version = 1 })).Codigo);

        // Lo no esperado se agrega con foto en cero; un cero se permite.
        var extra = await e.ProductoAsync(m.Admin, await e.UnidadAsync(m.Admin, "LT"), "CNT-X");
        var captura = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = extra, cantidad = 2 }, new { conceptoId = m.C, cantidad = 0 } }, version = 1 });
        Assert.Equal(HttpStatusCode.OK, captura.Estado);
        Assert.Equal(4, captura.Cuerpo.GetProperty("totalLineas").GetInt32());
        Assert.Equal(0m, Linea(captura, "CNT-C").GetProperty("cantidadContada").GetDecimal());
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 2 })).Estado);
        Assert.Equal("inv.conteo.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 1 } }, version = 3 })).Codigo);
        Assert.Equal("inv.conteo.transicion_invalida", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 3 })).Codigo);
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", m.Supervisor);
        Assert.Equal(2m, Linea(cerrado, "CNT-X").GetProperty("diferencia").GetDecimal());
        Assert.Equal(-3m, Linea(cerrado, "CNT-C").GetProperty("diferencia").GetDecimal());

        // q busca dentro del conteo por código, sin pedir el catálogo.
        var q = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}?q=CNT-X&pagina=1&tamano=10", m.Contador);
        Assert.Single(q.Cuerpo.GetProperty("lineas").EnumerateArray());
        Assert.Equal(1, q.Cuerpo.GetProperty("totalLineas").GetInt32());
        var lista = await e.ObtenerAsync($"/api/v1/inv/conteos?almacenId={m.Almacen}&estado=cerrado", m.Contador);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/inv/conteos", await e.UsuarioConLimiteAsync("nadie", [PermisosDeCatalogo.ProductoConsultar], null))).Estado);
        Assert.Equal("inv.conteo.motivo_requerido", (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cancelar", m.Contador, new { version = 3 })).Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_005_una_venta_entre_cerrar_y_autorizar_el_conteo_no_se_pierde_porque_el_ajuste_aplica_la_diferencia()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = (await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.A } })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new object[] { new { conceptoId = m.A, cantidad = 8 } }, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 2 })).Estado);

        // Foto 10, contó 8: diferencia −2. Después de cerrar se confirma una venta de 3.
        Assert.True((await e.SalidaAsync(m.Admin, m.A, m.Almacen, 3m)).EsCorrecto);
        var autoriza = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", m.Supervisor, new { version = 3 });

        // Lo que quedó es lo contado menos lo vendido después (5), no lo contado: la venta no se borra.
        Assert.Equal(HttpStatusCode.OK, autoriza.Estado);
        Assert.Equal(5m, await e.ExistenciaAsync(m.A, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo' AND sentido = -1 AND cantidad = 2"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta' AND cantidad = 3"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
