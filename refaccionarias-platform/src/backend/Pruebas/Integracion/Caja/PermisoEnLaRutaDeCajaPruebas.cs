using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-677, BR-CORE-003: las escrituras de ventas en espera declaran en la ruta el mismo permiso que ya comprobaba el caso de uso
/// (<c>ven.venta.crear</c>, de VEN, del que POS depende). Sin él, 403 <c>core.permiso.denegado</c> y nada cambia; con él, el
/// comportamiento de siempre. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PermisoEnLaRutaDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task IT677_BR_CORE_003_las_ventas_en_espera_declaran_ven_venta_crear_en_la_ruta()
    {
        await Task.Yield();
        using var fabrica = new FabricaAnfitrion();
        using var cliente = fabrica.CreateClient();
        var rutas = fabrica.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        string? Permiso(string metodo, string plantilla) => rutas
            .Single(e => e.RoutePattern.RawText == plantilla && (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Contains(metodo))
            .Metadata.GetMetadata<MetadatoAcceso>()?.Acceso.Permiso;

        Assert.Equal("ven.venta.crear", Permiso("POST", "/api/v1/pos/ventas-espera"));
        Assert.Equal("ven.venta.crear", Permiso("DELETE", "/api/v1/pos/ventas-espera/{id:guid}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT677_BR_CORE_003_ventas_en_espera_sin_permiso_403_y_con_permiso_como_siempre()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var conPermiso = await e.ConPermisosAsync("vende677", "ven.venta.crear");
        var sinPermiso = await e.ConPermisosAsync("caja677", PermisosDeCaja.TurnoAbrir, PermisosDeCaja.MovimientoRegistrar);
        object Cuerpo(Guid venta) => new { id = venta, etiqueta = "Ficticia 677", lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = Guid.NewGuid(), cantidad = 2m } } };

        var denegada = await e.PublicarAsync("/api/v1/pos/ventas-espera", sinPermiso, Cuerpo(Guid.CreateVersion7()));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (denegada.Estado, denegada.Codigo));
        Assert.Equal(0, await e.ContarAsync("pos_venta_espera"));

        var id = Guid.CreateVersion7();
        var creada = await e.PublicarAsync("/api/v1/pos/ventas-espera", conPermiso, Cuerpo(id));
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);

        var recuperoDenegado = await e.EliminarAsync($"/api/v1/pos/ventas-espera/{id}", sinPermiso);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (recuperoDenegado.Estado, recuperoDenegado.Codigo));
        Assert.Equal(1, await e.ContarAsync("pos_venta_espera", $"id = UUID_TO_BIN('{id}')"));

        var recuperada = await e.EliminarAsync($"/api/v1/pos/ventas-espera/{id}", conPermiso);
        Assert.True(recuperada.Estado == HttpStatusCode.OK, recuperada.Texto);
        Assert.Equal(0, await e.ContarAsync("pos_venta_espera"));
    }
}
