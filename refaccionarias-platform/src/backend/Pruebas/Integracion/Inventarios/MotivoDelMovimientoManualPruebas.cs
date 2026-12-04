using System.Net;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>IT-129 (BR-CORE-004, BR-INV-005): el autorizador de un movimiento manual ve el motivo, así que lo aprobado para un motivo no sirve para otro.</summary>
public sealed class MotivoDelMovimientoManualPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_la_autorizacion_de_un_movimiento_manual_no_sirve_para_otro_motivo()
    {
        using var e = await EscenarioAsync();
        var p = await PrepararAsync(e);
        var otro = await e.MotivoAsync(p.Admin, "OTRO");
        var solicitud = await PedirYAprobarAsync(e, p);

        var conOtro = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Merma(p, otro, solicitud));
        Assert.Equal("core.autorizacion.no_valida", conOtro.Codigo);

        // Sin identificador tampoco toma la aprobada: pide otra solicitud, la del motivo nuevo.
        var sinId = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Merma(p, otro, null));
        Assert.Equal(HttpStatusCode.PreconditionRequired, sinId.Estado);
        Assert.NotEqual(solicitud, sinId.Propiedad("solicitudId"));
        Assert.Equal(10m, await e.ExistenciaAsync(p.Producto, p.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));

        var ok = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Merma(p, p.Motivo, solicitud));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal(7m, await e.ExistenciaAsync(p.Producto, p.Almacen));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_una_autorizacion_aprobada_sin_motivo_en_su_documento_ya_no_sirve_y_se_pide_de_nuevo()
    {
        using var e = await EscenarioAsync();
        var p = await PrepararAsync(e);
        var solicitud = await PedirYAprobarAsync(e, p);

        // Como la habría dejado la versión anterior: el documento se calculaba sin el motivo.
        var texto = $"inv.movimiento_manual|salida_merma|{Guid.Parse(p.Producto)}|{Guid.Parse(p.Almacen)}|-";
        var anterior = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(texto))[..16]);
        await e.EjecutarAsync($"UPDATE core_autorizacion SET documento_id = UUID_TO_BIN('{anterior}') WHERE id = UUID_TO_BIN('{solicitud}')");

        Assert.Equal("core.autorizacion.no_valida", (await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Merma(p, p.Motivo, solicitud))).Codigo);
        var nueva = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Merma(p, p.Motivo, null));
        Assert.Equal(HttpStatusCode.PreconditionRequired, nueva.Estado);
        Assert.NotEqual(solicitud, nueva.Propiedad("solicitudId"));
        Assert.Equal(10m, await e.ExistenciaAsync(p.Producto, p.Almacen));
    }

    private sealed record Preparado(string Admin, string Bodega, string Supervisor, string Almacen, string Producto, string Motivo);

    private static async Task<Preparado> PrepararAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "MOT-1");
        var motivo = await e.MotivoAsync(admin);
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 5m)).EsCorrecto);
        var bodega = await e.UsuarioConLimiteAsync("bodega", [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        var supervisor = await e.UsuarioConLimiteAsync("sup", [PermisosDeInventarios.AjusteAutorizar], null);
        return new Preparado(admin, bodega, supervisor, almacen, producto, motivo);
    }

    private static object Merma(Preparado p, string motivo, string? autorizacion) =>
        new { tipo = "salida_merma", conceptoId = p.Producto, almacenId = p.Almacen, cantidad = 3, motivoId = motivo, autorizacionId = autorizacion };

    private static async Task<string> PedirYAprobarAsync(EscenarioDeSesion e, Preparado p)
    {
        var pide = await e.PublicarAsync("/api/v1/inv/movimientos", p.Bodega, Merma(p, p.Motivo, null));
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", p.Supervisor, new { motivo = "prueba" })).Estado);
        return solicitud;
    }
}
