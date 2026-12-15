using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-677, BR-CORE-003: las escrituras de reglas de descuento declaran en la ruta el mismo permiso que ya comprobaba el manejador
/// (<c>cat.precio.administrar</c>). Sin él, 403 <c>core.permiso.denegado</c> y nada cambia; con él, el comportamiento de siempre.
/// Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PermisoEnLaRutaDeVentasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/reglas-descuento";

    [Fact(Timeout = 120_000)]
    public async Task IT677_BR_CORE_003_las_reglas_de_descuento_declaran_cat_precio_administrar_en_la_ruta()
    {
        await Task.Yield();
        using var fabrica = new FabricaAnfitrion();
        using var cliente = fabrica.CreateClient();
        var rutas = fabrica.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        string? Permiso(string metodo, string plantilla) => rutas
            .Single(e => e.RoutePattern.RawText == plantilla && (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Contains(metodo))
            .Metadata.GetMetadata<MetadatoAcceso>()?.Acceso.Permiso;

        Assert.Equal("cat.precio.administrar", Permiso("POST", "/api/v1/ven/reglas-descuento"));
        Assert.Equal("cat.precio.administrar", Permiso("PUT", "/api/v1/ven/reglas-descuento/{id:guid}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT677_BR_CORE_003_reglas_de_descuento_sin_permiso_403_y_con_permiso_como_siempre()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.TiendaAsync();
        var sinPermiso = await e.UsuarioAsync("vendedor677", "ven.venta.crear", "ven.cotizacion.crear");
        var administrador = await e.UsuarioAsync("precios677", "cat.precio.administrar");
        object Cuerpo(decimal porcentaje) => new { tipo = "promocion", nombre = "Regla ficticia 677", porcentaje, vigenteDesde = "2026-11-01T00:00:00Z" };

        var denegada = await e.PublicarAsync(Ruta, sinPermiso, Cuerpo(9.5m));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (denegada.Estado, denegada.Codigo));
        Assert.Equal(0, await e.ContarAsync("ven_regla_descuento"));

        var creada = await e.PublicarAsync(Ruta, administrador, Cuerpo(9.5m));
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var id = creada.Propiedad("id");

        var cambioDenegado = await e.ReemplazarAsync($"{Ruta}/{id}", sinPermiso, new { porcentaje = 50m, version = 1 });
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (cambioDenegado.Estado, cambioDenegado.Codigo));
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento", "porcentaje = 9.5 AND version = 1"));

        var cambio = await e.ReemplazarAsync($"{Ruta}/{id}", administrador, new { porcentaje = 11.25m, version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento", "porcentaje = 11.25 AND version = 2"));
    }
}
