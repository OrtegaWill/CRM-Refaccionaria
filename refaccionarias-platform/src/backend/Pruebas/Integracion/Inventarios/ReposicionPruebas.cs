using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Mínimos, máximos, resurtido y productos sin movimiento (SPEC-INV-002 §5.1, FR-INV-010 y 014, US-INV-009): los umbrales son del negocio y nacen vacíos; INV no consulta a compras.</summary>
public sealed class ReposicionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_010_los_minimos_nacen_vacios_se_crean_sin_version_se_actualizan_con_ella_y_un_null_los_borra()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var p = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "MIN-1");
        var lector = await e.UsuarioConLimiteAsync("lector", [PermisosDeInventarios.ExistenciaConsultar], null);

        var vacio = await e.ObtenerAsync($"/api/v1/inv/productos-almacen?conceptoId={p}&almacenId={almacen}", admin);
        Assert.Equal(1, vacio.Cuerpo.GetProperty("total").GetInt32());
        var sin = vacio.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sin.GetProperty("minimo").ValueKind);
        Assert.Equal("MIN-1", sin.GetProperty("codigo").GetString());
        Assert.Equal(0, await e.ContarAsync("inv_producto_almacen"));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/inv/productos-almacen", lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", lector, new { conceptoId = p, almacenId = almacen, minimo = 1 })).Estado);

        var crea = await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, minimo = 2, maximo = 20, puntoReorden = 5 });
        Assert.Equal(HttpStatusCode.OK, crea.Estado);
        Assert.Equal(1, crea.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(20m, crea.Cuerpo.GetProperty("maximo").GetDecimal());

        // Un producto que ya tiene registro exige su versión; ausente no cambia; null borra.
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, minimo = 3 })).Codigo);
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, minimo = 3, version = 7 })).Codigo);
        var cambia = await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, minimo = 3, maximo = (decimal?)null, version = 1 });
        Assert.Equal(3m, cambia.Cuerpo.GetProperty("minimo").GetDecimal());
        Assert.Equal(5m, cambia.Cuerpo.GetProperty("puntoReorden").GetDecimal());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambia.Cuerpo.GetProperty("maximo").ValueKind);
        Assert.Equal(2, cambia.Cuerpo.GetProperty("version").GetInt32());

        // RP-1: el alta y el cambio quedan en la bitácora bajo la misma entidad, la fila de umbrales (no el producto).
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'inv_producto_almacen' AND accion = 'fijar_umbrales' AND entidad_id = (SELECT id FROM inv_producto_almacen)"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "accion = 'fijar_umbrales'"));

        Assert.Equal("inv.producto_almacen.rango_invalido", (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, minimo = 9, version = 2 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, minimo = -1, version = 2 })).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = Guid.NewGuid(), minimo = 1 })).Estado);
        var servicio = await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin, "SRV"), "SERV-1", tipo: "servicio");
        Assert.Equal("BR-CAT-005", (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = servicio, almacenId = almacen, minimo = 1 })).Codigo);
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'inv_producto_almacen'"));
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/inv/productos-almacen?q=MIN", admin)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_014_el_resurtido_sugiere_maximo_menos_disponible_menos_transito_y_el_evento_avisa_al_cruzar_el_minimo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "RES-A");
        var b = await e.ProductoAsync(admin, unidad, "RES-B");
        var c = await e.ProductoAsync(admin, unidad, "RES-C");
        var d = await e.ProductoAsync(admin, unidad, "RES-D");
        foreach (var (p, existencia) in new[] { (a, 3m), (b, 20m), (c, 1m), (d, 4m) })
        {
            Assert.True((await e.EntradaAsync(admin, p, almacen, existencia, 5m)).EsCorrecto);
        }

        // A: punto 5, máximo 20 → sugiere 20 − 3 = 17. B: arriba del punto. C: sin máximo. D: sin punto de reorden (no entra).
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = a, almacenId = almacen, minimo = 2, maximo = 20, puntoReorden = 5 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = b, almacenId = almacen, minimo = 2, maximo = 40, puntoReorden = 5 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = c, almacenId = almacen, puntoReorden = 2 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = d, almacenId = almacen, minimo = 1 })).Estado);

        var lista = await e.ObtenerAsync("/api/v1/inv/resurtido", admin);
        var datos = lista.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        var sugerenciaA = datos.Single(x => x.GetProperty("codigo").GetString() == "RES-A");
        Assert.Equal(17m, sugerenciaA.GetProperty("cantidadSugerida").GetDecimal());
        Assert.Equal(3m, sugerenciaA.GetProperty("disponible").GetDecimal());
        var sugerenciaC = datos.Single(x => x.GetProperty("codigo").GetString() == "RES-C");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sugerenciaC.GetProperty("cantidadSugerida").ValueKind);
        Assert.True(sugerenciaC.GetProperty("sinMaximo").GetBoolean());

        // Lo reservado no es disponible y el resurtido lo cuenta; lo que viene en tránsito se descuenta de la sugerencia.
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(EscenarioInventarios.Linea("ven.pedido_linea"), Guid.Parse(b), Guid.Parse(almacen), 17m, null, false, CancellationToken.None))).EsCorrecto);
        var conReserva = await e.ObtenerAsync("/api/v1/inv/resurtido", admin);
        Assert.Equal(37m, conReserva.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == "RES-B").GetProperty("cantidadSugerida").GetDecimal());
        Assert.Equal(3, conReserva.Cuerpo.GetProperty("total").GetInt32());

        // COM la toma por contrato, sin paginar y de solo lectura.
        var porContrato = await e.ComoAsync(admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IResurtido>().SugerirAsync(Guid.Parse(almacen), null, CancellationToken.None)));
        Assert.Equal(3, porContrato.Valor.Count);

        // Bajar de minimo publica el aviso una sola vez al cruzarlo.
        var antes = await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.saldo.bajo_minimo'");
        Assert.True((await e.SalidaAsync(admin, a, almacen, 1m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, a, almacen, 1m)).EsCorrecto);
        Assert.Equal(antes + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.saldo.bajo_minimo'"));
        Assert.True((await e.SalidaAsync(admin, a, almacen, 1m)).EsCorrecto);
        Assert.Equal(antes + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.saldo.bajo_minimo'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_014_N_10_el_resurtido_no_incluye_almacenes_inactivos_ni_en_la_lista_ni_en_el_contrato()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var activo = await e.AlmacenAsync(admin, "ACTIVO");
        var apagado = await e.AlmacenAsync(admin, "APAGADO");
        var p = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "RES-N10");
        foreach (var almacen in new[] { activo, apagado })
        {
            Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = p, almacenId = almacen, maximo = 20, puntoReorden = 5 })).Estado);
        }

        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/inv/resurtido", admin)).Cuerpo.GetProperty("total").GetInt32());

        var baja = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{apagado}", admin, new { activo = false, version = 1 });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);

        // El total y la página salen ya sin el inactivo; pedirlo por su identificador tampoco lo trae.
        var lista = await e.ObtenerAsync("/api/v1/inv/resurtido?tamano=1", admin);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(activo, lista.Cuerpo.GetProperty("datos")[0].GetProperty("almacenId").GetString());
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/inv/resurtido?almacenId={apagado}", admin)).Cuerpo.GetProperty("total").GetInt32());

        async Task<IReadOnlyList<SugerenciaDeReposicion>> PorContratoAsync(Guid? almacenId) =>
            (await e.ComoAsync(admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IResurtido>().SugerirAsync(almacenId, null, CancellationToken.None)))).Valor;

        Assert.Equal([Guid.Parse(activo)], (await PorContratoAsync(null)).Select(x => x.AlmacenId));
        Assert.Empty(await PorContratoAsync(Guid.Parse(apagado)));

        // Los umbrales no se pierden: al reactivarlo vuelve a la lista.
        var alta = await e.ReemplazarAsync($"/api/v1/inv/almacenes/{apagado}", admin, new { activo = true, version = 2 });
        Assert.True(alta.Estado == HttpStatusCode.OK, alta.Texto);
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/inv/resurtido", admin)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_015_sin_movimiento_pide_los_dias_y_solo_trae_lo_que_tiene_existencia_y_no_se_movio()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var viejo = await e.ProductoAsync(admin, unidad, "VIEJO");
        var nuevo = await e.ProductoAsync(admin, unidad, "NUEVO");
        var vacio = await e.ProductoAsync(admin, unidad, "VACIO");
        Assert.True((await e.EntradaAsync(admin, viejo, almacen, 4m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, vacio, almacen, 1m, 10m)).EsCorrecto);
        e.Reloj.Avanzar(TimeSpan.FromDays(40));
        Assert.True((await e.EntradaAsync(admin, nuevo, almacen, 2m, 10m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, vacio, almacen, 1m)).EsCorrecto);
        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        var lector = await e.UsuarioConLimiteAsync("lector", [PermisosDeInventarios.ExistenciaConsultar], null);

        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync("/api/v1/inv/sin-movimiento", admin)).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync("/api/v1/inv/sin-movimiento?dias=0", admin)).Codigo);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/inv/sin-movimiento?dias=abc", admin)).Estado);

        var r = await e.ObtenerAsync("/api/v1/inv/sin-movimiento?dias=30", admin);
        Assert.Equal(1, r.Cuerpo.GetProperty("total").GetInt32());
        var fila = r.Cuerpo.GetProperty("datos")[0];
        Assert.Equal("VIEJO", fila.GetProperty("codigo").GetString());
        Assert.Equal(42, fila.GetProperty("diasSinMovimiento").GetInt32());
        Assert.Equal(40m, fila.GetProperty("valor").GetDecimal());
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/inv/sin-movimiento?dias=1", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.DoesNotContain("valor", (await e.ObtenerAsync("/api/v1/inv/sin-movimiento?dias=30", lector)).Texto, StringComparison.Ordinal);
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/inv/sin-movimiento?dias=30&almacenId={Guid.NewGuid()}", admin)).Cuerpo.GetProperty("total").GetInt32());
    }
}
