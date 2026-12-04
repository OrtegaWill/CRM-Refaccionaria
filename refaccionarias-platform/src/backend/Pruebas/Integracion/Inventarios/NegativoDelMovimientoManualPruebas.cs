using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>IT-131 (BR-INV-006, BR-CORE-004): la excepción de existencia negativa aprobada para un movimiento manual sirve al reenviarlo, y solo para ese movimiento.</summary>
public sealed class NegativoDelMovimientoManualPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_006_la_existencia_negativa_aprobada_de_un_movimiento_manual_sirve_al_reenviarlo_y_solo_para_ese_movimiento()
    {
        using var e = await EscenarioAsync();
        var p = await PrepararAsync(e, true);
        var solicitud = await PedirYAprobarAsync(e, p, Salida(p, null), "inv.negativo.autorizar");

        foreach (var distinto in new[]
        {
            Salida(p, solicitud) with { conceptoId = p.OtroProducto },
            Salida(p, solicitud) with { almacenId = p.OtroAlmacen },
            Salida(p, solicitud) with { motivoId = p.OtroMotivo },
            Salida(p, solicitud) with { tipo = "salida_merma" },
        })
        {
            Assert.Equal("core.autorizacion.no_valida", (await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, distinto)).Codigo);
        }

        // Otra cantidad con el mismo faltante (entró una pieza): tampoco sirve.
        Assert.True((await e.EntradaAsync(p.Admin, p.Producto, p.Almacen, 1m, 5m)).EsCorrecto);
        Assert.Equal("core.autorizacion.no_valida", (await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Salida(p, solicitud) with { cantidad = 6 })).Codigo);
        Assert.True((await e.SalidaAsync(p.Admin, p.Producto, p.Almacen, 1m)).EsCorrecto);
        Assert.Equal(2m, await e.ExistenciaAsync(p.Producto, p.Almacen));

        var ok = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Salida(p, solicitud));
        Assert.True(ok.Estado == HttpStatusCode.Created, ok.Texto);
        Assert.Equal(-3m, await e.ExistenciaAsync(p.Producto, p.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"autorizacion_id = UUID_TO_BIN('{solicitud}')"));

        // Se usa una sola vez.
        Assert.Equal("core.autorizacion.no_valida", (await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Salida(p, solicitud))).Codigo);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_006_un_movimiento_manual_que_necesita_ajuste_y_existencia_negativa_pasa_con_las_dos_aprobadas()
    {
        using var e = await EscenarioAsync();
        var p = await PrepararAsync(e, false);
        var ajuste = await PedirYAprobarAsync(e, p, Salida(p, null), "inv.ajuste.autorizar");
        var negativo = await PedirYAprobarAsync(e, p, Salida(p, ajuste), "inv.negativo.autorizar");

        var ok = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Salida(p, negativo));

        Assert.True(ok.Estado == HttpStatusCode.Created, ok.Texto);
        Assert.Equal(-3m, await e.ExistenciaAsync(p.Producto, p.Almacen));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion", "estado = 'aprobada'"));
    }

    private sealed record Preparado(string Admin, string Bodega, string Supervisor, string Almacen, string OtroAlmacen, string Producto, string OtroProducto, string Motivo, string OtroMotivo);

    private sealed record Cuerpo(string tipo, string conceptoId, string almacenId, int cantidad, string motivoId, string? autorizacionId);

    private static Cuerpo Salida(Preparado p, string? autorizacion) => new("salida_ajuste", p.Producto, p.Almacen, 5, p.Motivo, autorizacion);

    private static async Task<Preparado> PrepararAsync(EscenarioDeSesion e, bool conAjuste)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var otroAlmacen = await e.AlmacenAsync(admin, "SEGUNDO");
        var unidad = await e.UnidadAsync(admin);
        var producto = await e.ProductoAsync(admin, unidad, "NEG-1");
        var otroProducto = await e.ProductoAsync(admin, unidad, "NEG-2");
        var motivo = await e.MotivoAsync(admin);
        var otroMotivo = await e.MotivoAsync(admin, "OTRO");
        foreach (var (c, a) in new[] { (producto, almacen), (otroProducto, almacen), (producto, otroAlmacen) })
        {
            Assert.True((await e.EntradaAsync(admin, c, a, 2m, 5m)).EsCorrecto);
        }

        await e.NegativoPermitidoAsync(admin, true);
        // Con permiso de ajuste sin tope solo se pide la existencia negativa; sin él, las dos autorizaciones.
        string[] permisos = [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar];
        var bodega = await e.UsuarioConLimiteAsync("bodega", conAjuste ? [.. permisos, PermisosDeInventarios.AjusteAutorizar] : permisos, null);
        var supervisor = await e.UsuarioConLimiteAsync("sup", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.NegativoAutorizar], null);
        return new Preparado(admin, bodega, supervisor, almacen, otroAlmacen, producto, otroProducto, motivo, otroMotivo);
    }

    private static async Task<string> PedirYAprobarAsync(EscenarioDeSesion e, Preparado p, Cuerpo cuerpo, string accion)
    {
        var pide = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, cuerpo);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND accion = '{accion}'"));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", p.Supervisor, new { motivo = "prueba" })).Estado);
        return solicitud;
    }
}
