using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Las rutas de SPEC-INV-001 §5.1: almacenes, ubicaciones, saldos, kardex, movimiento manual y valuación; aislamiento por empresa y sucursal; costo solo con permiso.</summary>
public sealed class RutasDeInventariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    // ---- almacenes y ubicaciones ----

    [Fact(Timeout = 120_000)]
    public async Task FR_INV_001_los_almacenes_se_crean_se_editan_con_version_y_se_desactivan_sin_existencia()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();

        var alta = await e.PublicarAsync("/api/v1/inv/almacenes", admin, new { clave = "MOST", nombre = "Mostrador", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.StartsWith("/api/v1/inv/almacenes/", alta.Original.Headers.Location!.ToString(), StringComparison.Ordinal);
        var id = alta.Propiedad("id")!;
        Assert.Equal("vendible", alta.Propiedad("tipo"));
        Assert.Equal("inv.almacen.clave_repetida", (await e.PublicarAsync("/api/v1/inv/almacenes", admin, new { clave = "MOST", nombre = "Otro", tipo = "vendible" })).Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.PublicarAsync("/api/v1/inv/almacenes", admin, new { clave = "X", nombre = "X", tipo = "raro" })).Estado);

        var noVendible = await e.PublicarAsync("/api/v1/inv/almacenes", admin, new { clave = "DAN", nombre = "Dañados", tipo = "noVendible" });
        Assert.Equal("noVendible", noVendible.Propiedad("tipo"));
        Assert.Equal(1, await e.ContarAsync("inv_almacen", "tipo = 'no_vendible'"));

        var edita = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{id}", admin, new { nombre = "Mostrador principal", version = 1 });
        Assert.Equal(HttpStatusCode.OK, edita.Estado);
        Assert.Equal("Mostrador principal", edita.Propiedad("nombre"));
        Assert.Equal("MOST", edita.Propiedad("clave"));
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{id}", admin, new { nombre = "Otra", version = 1 })).Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{id}", admin, new { nombre = (string?)null, version = 2 })).Estado);

        // Con existencia no se desactiva.
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "ALM-1");
        Assert.True((await e.EntradaAsync(admin, producto, id, 1m, 5m)).EsCorrecto);
        Assert.Equal("inv.almacen.con_existencia", (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{id}", admin, new { activo = false, version = 2 })).Codigo);
        var vacio = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{noVendible.Propiedad("id")}", admin, new { activo = false, version = 1 });
        Assert.False(vacio.Cuerpo.GetProperty("activo").GetBoolean());

        // Un almacén inactivo no recibe movimientos.
        Assert.Equal("core.no_existe", (await e.EntradaAsync(admin, producto, noVendible.Propiedad("id")!, 1m, 5m)).Error!.Codigo);

        var lista = await e.ObtenerAsync("/api/v1/inv/almacenes?activo=true", admin);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ContarAsync("core_bitacora", "entidad = 'inv_almacen' AND accion = 'crear'")) - 1);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_escribir_almacenes_y_ubicaciones_pide_administrar_la_sucursal_y_leerlos_pide_consultar_existencias()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var lector = await e.UsuarioAsync("lector", PermisosDeInventarios.ExistenciaConsultar);
        var sinNada = await e.UsuarioAsync("sin-inv", PermisosDeCatalogo.ProductoConsultar);
        var almacen = await e.AlmacenAsync(admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/inv/almacenes", lector, new { clave = "Z", nombre = "Z", tipo = "vendible" })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", lector, new { nombre = "Z", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/inv/ubicaciones", lector, new { almacenId = almacen, nivel = "zona", clave = "Z", nombre = "Z" })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/inv/almacenes", lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/inv/almacenes", sinNada)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/inv/saldos", sinNada)).Estado);
        Assert.Equal(1, await e.ContarAsync("inv_almacen"));
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_INV_001_las_ubicaciones_forman_una_jerarquia_con_claves_unicas_dentro_del_padre()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var otro = await e.AlmacenAsync(admin, "OTRO");

        var zona = await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, nivel = "zona", clave = "Z1", nombre = "Zona 1" });
        Assert.Equal(HttpStatusCode.Created, zona.Estado);
        var zonaId = zona.Propiedad("id")!;
        Assert.Equal("inv.ubicacion.clave_repetida", (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, nivel = "zona", clave = "Z1", nombre = "Otra" })).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = otro, nivel = "zona", clave = "Z1", nombre = "Zona 1 de otro almacén" })).Estado);

        var pasillo = await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, padreId = zonaId, nivel = "pasillo", clave = "P1", nombre = "Pasillo 1" });
        Assert.Equal(HttpStatusCode.Created, pasillo.Estado);
        Assert.Equal("inv.ubicacion.nivel_no_valido", (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, padreId = zonaId, nivel = "nivel", clave = "N1", nombre = "Salto" })).Codigo);
        Assert.Equal("inv.ubicacion.nivel_no_valido", (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, nivel = "pasillo", clave = "P9", nombre = "Sin padre" })).Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = otro, padreId = zonaId, nivel = "pasillo", clave = "P1", nombre = "Padre de otro almacén" })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = Guid.NewGuid(), nivel = "zona", clave = "ZZ", nombre = "x" })).Estado);

        var lista = await e.ObtenerAsync($"/api/v1/inv/ubicaciones?almacenId={almacen}&padreId={zonaId}", admin);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        var edita = await e.ReemplazarAsync($"/api/v1/inv/ubicaciones/{pasillo.Propiedad("id")}", admin, new { nombre = "Pasillo principal", activo = false, version = 1 });
        Assert.Equal(HttpStatusCode.OK, edita.Estado);
        Assert.False(edita.Cuerpo.GetProperty("activo").GetBoolean());
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"/api/v1/inv/ubicaciones/{pasillo.Propiedad("id")}", admin, new { nombre = "x", version = 1 })).Codigo);
    }

    // ---- movimiento manual ----

    private static async Task<(string Admin, string Almacen, string Producto, string Motivo)> ConMotivoAsync(EscenarioDeSesion e, decimal existencia = 10m)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "MAN-1");
        var motivo = await e.MotivoAsync(admin);
        if (existencia > 0)
        {
            Assert.True((await e.EntradaAsync(admin, producto, almacen, existencia, 10m)).EsCorrecto);
        }

        return (admin, almacen, producto, motivo);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_003_el_movimiento_manual_lleva_motivo_del_catalogo_tipo_valido_y_su_propio_origen()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto, motivo) = await ConMotivoAsync(e);

        var sinMotivo = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 1 });
        var ajeno = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 1, motivoId = Guid.NewGuid() });
        var tipo = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_venta", conceptoId = producto, almacenId = almacen, cantidad = 1, motivoId = motivo });
        var cero = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 0, motivoId = motivo });
        var sinCosto = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 1, motivoId = motivo });
        var negativo = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 1, costoUnitario = -1, motivoId = motivo });

        Assert.Equal("BR-INV-003", sinMotivo.Codigo);
        Assert.Equal("BR-INV-003", ajeno.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tipo.Estado);
        Assert.Equal("core.datos_invalidos", tipo.Codigo);
        Assert.Equal("core.datos_invalidos", cero.Codigo);
        Assert.Equal("inv.movimiento.costo_requerido", sinCosto.Codigo);
        Assert.Equal("core.datos_invalidos", negativo.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));

        var servicio = await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin, "SRV"), "SERV-1", tipo: "servicio");
        Assert.Equal("BR-CAT-005", (await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = servicio, almacenId = almacen, cantidad = 1, motivoId = motivo })).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = producto, almacenId = Guid.NewGuid(), cantidad = 1, motivoId = motivo })).Estado);

        var ok = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 2, costoUnitario = 14, motivoId = motivo, observaciones = "Hallazgo" });
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.StartsWith("/api/v1/inv/movimientos/", ok.Original.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal("inv.manual", ok.Cuerpo.GetProperty("origen").GetProperty("tipo").GetString());
        Assert.Equal(12m, ok.Cuerpo.GetProperty("existenciaResultante").GetDecimal());
        Assert.Equal(14m, ok.Cuerpo.GetProperty("costoUnitario").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_movimiento' AND accion = 'registrar_manual'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.movimiento.registrado'"));
        Assert.Equal(10.6667m, await e.CostoAsync(producto) is { } c ? decimal.Round(c, 4) : 0m);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_el_movimiento_manual_de_quien_no_puede_autorizar_ajustes_responde_428_y_no_mueve_nada()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto, motivo) = await ConMotivoAsync(e);
        var bodega = await e.UsuarioConLimiteAsync("bodega", [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        var sup = await e.UsuarioConLimiteAsync("sup", [PermisosDeInventarios.AjusteAutorizar], 4m);
        var cuerpo = new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 3, motivoId = motivo };

        var pide = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, cuerpo);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("requiere-autorizacion", pide.Tipo);
        Assert.Equal("inv.ajuste.autorizar", pide.Propiedad("accion"));
        Assert.Equal(3m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal("cantidad", pide.Propiedad("unidad"));
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "accion = 'registrar_manual'"));
        var solicitud = pide.Propiedad("solicitudId")!;

        // Reenviarla con otra cantidad, aunque sea con la autorización pedida, no pasa: la autorización es de esta cantidad.
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "Se rompió" })).Estado);
        var otraCantidad = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 2, motivoId = motivo, autorizacionId = solicitud });
        Assert.Equal("core.autorizacion.no_valida", otraCantidad.Codigo);
        var otroProducto = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "salida_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 3, motivoId = motivo, autorizacionId = solicitud });
        Assert.Equal("core.autorizacion.no_valida", otroProducto.Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));

        var ok = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 3, motivoId = motivo, autorizacionId = solicitud });
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal(7m, ok.Cuerpo.GetProperty("existenciaResultante").GetDecimal());
        Assert.Equal(solicitud, ok.Cuerpo.GetProperty("autorizacionId").GetString());
        Assert.False(ok.Cuerpo.TryGetProperty("costoUnitario", out _) && !ok.Cuerpo.GetProperty("costoUnitario").ValueKind.Equals(System.Text.Json.JsonValueKind.Number));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"accion = 'registrar_manual' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));

        // Una autorización se usa una sola vez.
        var denuevo = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 3, motivoId = motivo, autorizacionId = solicitud });
        Assert.Equal("core.autorizacion.no_valida", denuevo.Codigo);
        Assert.Equal(7m, await e.ExistenciaAsync(producto, almacen));

        // Con límite suficiente no hace falta autorización: sup (límite 4) registra 2 sin pedirla.
        var supMov = await e.UsuarioConLimiteAsync("sup2", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar], 4m);
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/inv/movimientos", supMov, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 2, motivoId = motivo })).Estado);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await e.PublicarAsync("/api/v1/inv/movimientos", supMov, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 5, motivoId = motivo })).Estado);
        Assert.Equal(5m, await e.ExistenciaAsync(producto, almacen));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_1_la_solicitud_de_una_merma_y_la_de_una_entrada_manual_no_llevan_el_costo_ni_en_el_428_ni_en_los_detalles()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, _, motivo) = await ConMotivoAsync(e);
        var caro = await e.ProductoAsync(admin, await e.UnidadAsync(admin, "CARO"), "MAN-CARO");
        Assert.True((await e.EntradaAsync(admin, caro, almacen, 10m, 73.17m)).EsCorrecto);
        var bodega = await e.UsuarioConLimiteAsync("bodega", [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        var sup = await e.UsuarioConLimiteAsync("sup", [PermisosDeInventarios.AjusteAutorizar], 4m);

        var merma = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "salida_merma", conceptoId = caro, almacenId = almacen, cantidad = 3, motivoId = motivo });
        var entrada = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "entrada_ajuste", conceptoId = caro, almacenId = almacen, cantidad = 8, costoUnitario = 73.17m, motivoId = motivo });

        foreach (var pide in new[] { merma, entrada })
        {
            Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
            Assert.NotEmpty(pide.Cuerpo.GetProperty("detalles").EnumerateArray());
            var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", sup);
            EscenarioInventarios.AssertSinCosto(pide.Texto, EscenarioInventarios.CostoDistintivo);
            EscenarioInventarios.AssertSinCosto(detalle.Texto, EscenarioInventarios.CostoDistintivo);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_la_autorizacion_de_una_entrada_manual_va_ligada_tambien_al_costo()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto, motivo) = await ConMotivoAsync(e);
        var bodega = await e.UsuarioConLimiteAsync("bodega", [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        var sup = await e.UsuarioConLimiteAsync("sup", [PermisosDeInventarios.AjusteAutorizar], null);

        var pide = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 4, costoUnitario = 10, motivoId = motivo });
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "prueba" })).Estado);

        // Lo aprobado era a 10: a 99 no sirve.
        var otroCosto = await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 4, costoUnitario = 99, motivoId = motivo, autorizacionId = solicitud });
        Assert.Equal("core.autorizacion.no_valida", otroCosto.Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/inv/movimientos", bodega, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 4, costoUnitario = 10, motivoId = motivo, autorizacionId = solicitud })).Estado);
        Assert.Equal(14m, await e.ExistenciaAsync(producto, almacen));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_006_escribir_un_costo_pide_el_permiso_de_costo_y_la_misma_clave_de_idempotencia_devuelve_la_misma_respuesta()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto, motivo) = await ConMotivoAsync(e);
        var sinCosto = await e.UsuarioConLimiteAsync("sincosto", [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.AjusteAutorizar], null);

        var denegado = await e.PublicarAsync("/api/v1/inv/movimientos", sinCosto, new { tipo = "entrada_ajuste", conceptoId = producto, almacenId = almacen, cantidad = 1, costoUnitario = 5, motivoId = motivo });
        Assert.Equal(HttpStatusCode.Forbidden, denegado.Estado);
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));

        // Sí puede mover una salida (no escribe costo) y la repetición con la misma clave no mueve dos veces.
        var cuerpo = new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 1, motivoId = motivo };
        var uno = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/inv/movimientos", sinCosto, cuerpo, "clave-merma-1");
        var dos = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/inv/movimientos", sinCosto, cuerpo, "clave-merma-1");
        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal(uno.Propiedad("id"), dos.Propiedad("id"));
        Assert.Equal(9m, await e.ExistenciaAsync(producto, almacen));
        var distinto = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/inv/movimientos", sinCosto, new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 2, motivoId = motivo }, "clave-merma-1");
        Assert.Equal("core.idempotencia.cuerpo_distinto", distinto.Codigo);

        // El costo no sale sin su permiso: ni en el movimiento ni en el kardex ni en el saldo.
        Assert.DoesNotContain("costoUnitario", uno.Texto, StringComparison.Ordinal);
        var lector = await e.UsuarioConLimiteAsync("lector", [PermisosDeInventarios.ExistenciaConsultar], null);
        var kardex = await e.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={producto}&almacenId={almacen}", lector);
        Assert.Equal(HttpStatusCode.OK, kardex.Estado);
        Assert.DoesNotContain("costoUnitario", kardex.Texto, StringComparison.Ordinal);
        var saldos = await e.ObtenerAsync("/api/v1/inv/saldos", lector);
        Assert.DoesNotContain("costoPromedio", saldos.Texto, StringComparison.Ordinal);
        var conCosto = await e.ObtenerAsync("/api/v1/inv/saldos", admin);
        Assert.Equal(10m, conCosto.Cuerpo.GetProperty("datos")[0].GetProperty("costoPromedio").GetDecimal());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={e.Reloj.Ahora:yyyy-MM-dd}", lector)).Estado);
    }

    // ---- saldos y kardex ----

    [Fact(Timeout = 120_000)]
    public async Task FR_INV_005_el_saldo_y_el_kardex_traen_codigo_nombre_disponible_y_el_orden_del_libro()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "KAR-A");
        var b = await e.ProductoAsync(admin, unidad, "KAR-B");
        Assert.True((await e.EntradaAsync(admin, a, almacen, 10m, 8m)).EsCorrecto);
        var venta = (await e.SalidaAsync(admin, a, almacen, 4m)).Valor[0];
        Assert.True((await e.EntradaAsync(admin, b, almacen, 2m, 3m)).EsCorrecto);
        Assert.True((await e.ComoAsync(admin, s => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IMovimientosPorDocumento>(s).CompensarAsync(
            venta.MovimientoId, EscenarioInventarios.Linea("ven.devolucion_linea"), "entrada_devolucion_cliente", 1m, CancellationToken.None))).EsCorrecto);
        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        Assert.True((await e.ComoAsync(admin, s => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IReservas>(s).ReservarAsync(origen, Guid.Parse(a), Guid.Parse(almacen), 2m, null, false, CancellationToken.None))).EsCorrecto);

        var saldos = await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={almacen}", admin);
        Assert.Equal(2, saldos.Cuerpo.GetProperty("total").GetInt32());
        var fila = saldos.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == "KAR-A");
        Assert.Equal(7m, fila.GetProperty("existencia").GetDecimal());
        Assert.Equal(2m, fila.GetProperty("reservado").GetDecimal());
        Assert.Equal(5m, fila.GetProperty("disponible").GetDecimal());
        Assert.Equal(0m, fila.GetProperty("enTransito").GetDecimal());
        Assert.Equal("Concepto de prueba", fila.GetProperty("nombre").GetString());
        Assert.Single((await e.ObtenerAsync($"/api/v1/inv/saldos?q=KAR-B&almacenId={almacen}", admin)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Single((await e.ObtenerAsync($"/api/v1/inv/saldos?conceptoId={b}", admin)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Empty((await e.ObtenerAsync("/api/v1/inv/saldos?q=nada-de-nada", admin)).Cuerpo.GetProperty("datos").EnumerateArray());

        var kardex = await e.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={a}&almacenId={almacen}", admin);
        var datos = kardex.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(3, datos.Count);
        Assert.Equal(["entrada_compra", "salida_venta", "entrada_devolucion_cliente"], datos.Select(x => x.GetProperty("tipo").GetString()!).ToArray());
        Assert.Equal([10m, 6m, 7m], datos.Select(x => x.GetProperty("existenciaResultante").GetDecimal()).ToArray());
        Assert.Equal(-1, datos[1].GetProperty("sentido").GetInt32());
        Assert.Equal(datos[2].GetProperty("id").GetString(), datos[1].GetProperty("compensadoPorId").GetString());
        Assert.Equal(venta.MovimientoId.ToString(), datos[2].GetProperty("compensaAId").GetString());
        Assert.Equal("admin", datos[0].GetProperty("usuario").GetProperty("nombre").GetString()!.Replace("Persona ", string.Empty, StringComparison.Ordinal));
        Assert.Equal(8m, datos[1].GetProperty("costoUnitario").GetDecimal());

        var inverso = await e.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={a}&almacenId={almacen}&orden=-creadoEn", admin);
        Assert.Equal("entrada_devolucion_cliente", inverso.Cuerpo.GetProperty("datos")[0].GetProperty("tipo").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={a}", admin)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/inv/movimientos/{datos[1].GetProperty("id").GetString()}", admin)).Estado);
        Assert.Single((await e.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={a}&almacenId={almacen}&tipo=salida_venta", admin)).Cuerpo.GetProperty("datos").EnumerateArray());
    }

    // ---- valuación ----

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_008_la_valuacion_a_una_fecha_pasada_usa_los_movimientos_hasta_esa_fecha()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var a1 = await e.AlmacenAsync(admin, "A1");
        var a2 = await e.AlmacenAsync(admin, "A2");
        var p = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "VAL-1");
        var inicio = e.Reloj.Ahora;
        Assert.True((await e.EntradaAsync(admin, p, a1, 10m, 10m)).EsCorrecto);
        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        Assert.True((await e.EntradaAsync(admin, p, a2, 10m, 20m)).EsCorrecto);
        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        Assert.True((await e.SalidaAsync(admin, p, a1, 4m)).EsCorrecto);

        var hoy = await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={Uri.EscapeDataString(e.Reloj.Ahora.ToString("O"))}", admin);
        Assert.Equal(HttpStatusCode.OK, hoy.Estado);

        // Promedio 15: a1 queda con 6 y a2 con 10: (6 + 10) × 15 = 240.
        Assert.Equal(240m, hoy.Cuerpo.GetProperty("valorTotal").GetDecimal());
        Assert.Equal(2, hoy.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("USD", hoy.Propiedad("moneda"));

        // Un día después de la primera entrada: 10 piezas a 10.
        var pasada = await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={Uri.EscapeDataString(inicio.AddDays(1).ToString("O"))}", admin);
        Assert.Equal(100m, pasada.Cuerpo.GetProperty("valorTotal").GetDecimal());
        Assert.Equal(1, pasada.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(10m, pasada.Cuerpo.GetProperty("datos")[0].GetProperty("costoPromedio").GetDecimal());
        var soloA2 = await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={Uri.EscapeDataString(e.Reloj.Ahora.ToString("O"))}&almacenId={a2}", admin);
        Assert.Equal(150m, soloA2.Cuerpo.GetProperty("valorTotal").GetDecimal());

        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(3).ToString("O"))}", admin)).Codigo);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/inv/valuacion", admin)).Estado);
        Assert.Equal(0m, (await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={Uri.EscapeDataString(inicio.AddHours(-1).ToString("O"))}", admin)).Cuerpo.GetProperty("valorTotal").GetDecimal());
    }

    // ---- aislamiento ----

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_001_otra_sucursal_u_otra_empresa_responde_404_en_todas_las_rutas()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto, motivo) = await ConMotivoAsync(e);

        // Datos ajenos sembrados a mano: un almacén, un movimiento, una reserva, un conteo, un ajuste y un traspaso de la otra sucursal y de la otra empresa.
        var ajenos = new List<(string Almacen, string Movimiento, string Reserva, string Conteo, string Ajuste, string Traspaso, string Ubicacion)>();
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var ids = Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()).ToArray();
            string U(Guid g) => $"UUID_TO_BIN('{g}')";
            var comun = $"{U(empresa)}, {U(sucursal)}";
            var ahora = "UTC_TIMESTAMP(3)";
            await e.EjecutarAsync($"INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, creado_en) VALUES ({U(ids[0])}, {comun}, 'AJENO', 'Ajeno', 'vendible', {ahora})");
            await e.EjecutarAsync($"INSERT INTO inv_ubicacion (id, empresa_id, sucursal_id, almacen_id, nivel, clave, nombre, creado_en) VALUES ({U(ids[6])}, {comun}, {U(ids[0])}, 'zona', 'Z', 'Z', {ahora})");
            await e.EjecutarAsync(
                $"INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
                + $"VALUES ({U(ids[1])}, {comun}, {U(Guid.Parse(producto))}, {U(ids[0])}, 'entrada_compra', 1, 1, 1, 'x.y', {U(Guid.NewGuid())}, {U(Guid.NewGuid())}, 1, 1, {ahora})");
            await e.EjecutarAsync(
                $"INSERT INTO inv_reserva (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, estado, origen_tipo, origen_id, origen_linea_id, creado_en) "
                + $"VALUES ({U(ids[2])}, {comun}, {U(Guid.Parse(producto))}, {U(ids[0])}, 1, 'activa', 'x.y', {U(Guid.NewGuid())}, {U(Guid.NewGuid())}, {ahora})");
            await e.EjecutarAsync(
                $"INSERT INTO inv_conteo (id, empresa_id, sucursal_id, folio, almacen_id, tipo, estado, abierto_por, abierto_en, creado_en) SELECT {U(ids[3])}, {comun}, 'AJ-1', {U(ids[0])}, 'completo', 'abierto', id, {ahora}, {ahora} FROM core_usuario LIMIT 1");
            await e.EjecutarAsync(
                $"INSERT INTO inv_ajuste (id, empresa_id, sucursal_id, folio, clase, almacen_id, estado, solicitado_por, solicitado_en, creado_en) SELECT {U(ids[4])}, {comun}, 'AJ-1', 'ajuste', {U(ids[0])}, 'solicitado', id, {ahora}, {ahora} FROM core_usuario LIMIT 1");
            await e.EjecutarAsync(
                $"INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, estado, solicitado_por, solicitado_en, creado_en) SELECT {U(ids[5])}, {comun}, 'AJ-1', {U(ids[0])}, {U(almacen == string.Empty ? ids[0] : Guid.Parse(almacen))}, 'solicitado', id, {ahora}, {ahora} FROM core_usuario LIMIT 1");
            ajenos.Add((ids[0].ToString(), ids[1].ToString(), ids[2].ToString(), ids[3].ToString(), ids[4].ToString(), ids[5].ToString(), ids[6].ToString()));
        }

        foreach (var (alm, mov, res, con, aju, tra, ubi) in ajenos)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/almacenes/{alm}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{alm}", admin, new { nombre = "x", version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/inv/ubicaciones/{ubi}", admin, new { nombre = "x", version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={producto}&almacenId={alm}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/movimientos/{mov}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/inv/reservas/{res}/liberar", admin, new { motivo = "x", version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = producto, almacenId = alm, cantidad = 1, motivoId = motivo })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/conteos/{con}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/inv/conteos/{con}/cerrar", admin, new { version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/ajustes/{aju}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/inv/ajustes/{aju}/autorizar", admin, new { version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/inv/traspasos/{tra}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/inv/traspasos/{tra}/autorizar", admin, new { version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = alm, tipo = "completo" })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = almacen, almacenDestinoId = alm, lineas = new[] { new { conceptoId = producto, cantidad = 1 } } })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/ajustes", admin, new { clase = "merma", almacenId = alm, motivoId = motivo, lineas = new[] { new { conceptoId = producto, sentido = -1, cantidad = 1 } } })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = alm, nivel = "zona", clave = "N", nombre = "N" })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = producto, almacenId = alm, minimo = 1 })).Estado);
        }

        // Las listas no muestran nada ajeno.
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/almacenes", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/inv/reservas", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/inv/conteos", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/inv/ajustes", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/inv/traspasos", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/saldos", admin)).Cuerpo.GetProperty("total").GetInt32());
    }
}
