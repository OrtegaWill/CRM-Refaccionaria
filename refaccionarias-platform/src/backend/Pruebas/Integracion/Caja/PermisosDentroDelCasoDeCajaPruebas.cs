using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>BR-CORE-003, IT-125: las rutas de POS que solo piden sesión y comprueban el permiso dentro del caso de uso responden 403 sin él y no cambian nada. El verificador de arranque no las ve. Datos ficticios.</summary>
public sealed class PermisosDentroDelCasoDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);

    private static async Task<(long Bitacora, long Eventos)> RastroAsync(EscenarioDeSesion e) =>
        (await e.ContarAsync("core_bitacora", "entidad LIKE 'pos\\_%'"), await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'pos.%'"));

    private static void Denegado(RespuestaHttp r) => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo));

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_las_cajas_sin_permiso_son_403_y_no_cambian()
    {
        using var e = await EscenarioAsync();
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        // Abre turno (puede leer cajas) pero no administra la sucursal.
        var cajero = await e.ConPermisosAsync("cajero", EscenarioCaja.PermisosDeCajero);
        var sinNada = await e.ConPermisosAsync("sinnada", PermisosDeCaja.MovimientoRegistrar);
        var caja = await e.CajaAsync(admin);
        var antes = await RastroAsync(e);

        Denegado(await e.PublicarAsync("/api/v1/pos/cajas", cajero, new { clave = "NO", nombre = "No debe quedar" }));
        Denegado(await e.ReemplazarAsync($"/api/v1/pos/cajas/{caja}", cajero, new { nombre = "No debe quedar", activa = false, version = 1 }));
        Denegado(await e.ObtenerAsync("/api/v1/pos/cajas", sinNada));
        Denegado(await e.ObtenerAsync($"/api/v1/pos/cajas/{caja}", sinNada));

        Assert.Equal(1, await e.ContarAsync("pos_caja"));
        Assert.Equal(1, await e.ContarAsync("pos_caja", "nombre = 'Caja C1' AND activa = 1 AND version = 1"));
        Assert.Equal(antes, await RastroAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_las_ventas_en_espera_sin_permiso_son_403_y_no_cambian()
    {
        using var e = await EscenarioAsync();
        var cajero = await e.ConPermisosAsync("cajero", EscenarioCaja.PermisosDeCajero);
        var sinVenta = await e.ConPermisosAsync("sinventa", PermisosDeCaja.TurnoAbrir);
        var id = Guid.CreateVersion7();
        object Cuerpo(Guid venta) => new { id = venta, etiqueta = "Ficticia", lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = Guid.NewGuid(), cantidad = 1m } } };
        var creada = await e.PublicarAsync("/api/v1/pos/ventas-espera", cajero, Cuerpo(id));
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var antes = await RastroAsync(e);

        Denegado(await e.PublicarAsync("/api/v1/pos/ventas-espera", sinVenta, Cuerpo(Guid.CreateVersion7())));
        Denegado(await e.ObtenerAsync("/api/v1/pos/ventas-espera", sinVenta));
        Denegado(await e.ObtenerAsync($"/api/v1/pos/ventas-espera/{id}", sinVenta));
        Denegado(await e.EliminarAsync($"/api/v1/pos/ventas-espera/{id}", sinVenta));

        Assert.Equal(1, await e.ContarAsync("pos_venta_espera"));
        Assert.Equal(1, await e.ContarAsync("pos_venta_espera", $"id = UUID_TO_BIN('{id}')"));
        Assert.Equal(antes, await RastroAsync(e));
    }
}
