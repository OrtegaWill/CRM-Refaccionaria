using System.Net;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>BR-CORE-003, IT-125: las escrituras de almacenes y ubicaciones comprueban el permiso dentro del caso de uso; sin él responden 403 y no cambian nada. Datos ficticios.</summary>
public sealed class PermisosDentroDelCasoDeAlmacenesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<(long Bitacora, long Eventos)> RastroAsync(EscenarioDeSesion e) =>
        (await e.ContarAsync("core_bitacora", "entidad IN ('inv_almacen', 'inv_ubicacion')"), await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'inv.%'"));

    private static void Denegado(RespuestaHttp r) => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo));

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_almacenes_y_ubicaciones_sin_permiso_son_403_y_no_cambian()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var lector = await e.UsuarioAsync("lector", PermisosDeInventarios.ExistenciaConsultar);
        var almacen = await e.AlmacenAsync(admin);
        var zona = await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, nivel = "zona", clave = "Z1", nombre = "Zona uno" });
        Assert.True(zona.Estado == HttpStatusCode.Created, zona.Texto);
        var antes = await RastroAsync(e);

        Denegado(await e.PublicarAsync("/api/v1/inv/almacenes", lector, new { clave = "NO", nombre = "No debe quedar", tipo = "vendible" }));
        Denegado(await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", lector, new { nombre = "No debe quedar", activo = false, version = 1 }));
        Denegado(await e.PublicarAsync("/api/v1/inv/ubicaciones", lector, new { almacenId = almacen, nivel = "zona", clave = "NO", nombre = "No debe quedar" }));
        Denegado(await e.ReemplazarAsync($"/api/v1/inv/ubicaciones/{zona.Propiedad("id")}", lector, new { nombre = "No debe quedar", activo = false, version = 1 }));

        Assert.Equal(1, await e.ContarAsync("inv_almacen"));
        Assert.Equal(1, await e.ContarAsync("inv_almacen", "nombre <> 'No debe quedar' AND activo = 1 AND version = 1"));
        Assert.Equal(1, await e.ContarAsync("inv_ubicacion"));
        Assert.Equal(1, await e.ContarAsync("inv_ubicacion", "nombre = 'Zona uno' AND activo = 1 AND version = 1"));
        Assert.Equal(antes, await RastroAsync(e));
    }
}
