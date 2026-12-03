using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Api;

/// <summary>Búsqueda de mostrador, partes por vehículo y ficha de parte (SPEC-AUT-001 §5.1; FR-AUT-008 y 010). Todas con <c>cat.producto.consultar</c>; precio y existencia dependen de sus propios permisos.</summary>
internal static class RutasDeBusqueda
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Consultar = PermisosDeCatalogo.ProductoConsultar;

        grupo.MapGet("/busqueda", async (HttpContext http, IContextoOperacion c, BuscarPartes caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "configuracionId", out var cfg) || !ParametrosDeConsulta.TryGuid(http, "tipoParteId", out var tipo)
            || !ParametrosDeConsulta.TryGuid(http, "marcaId", out var marca) || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista) || !ParametrosDeConsulta.TryBooleano(http, "amplia", out var amplia)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.BuscarAsync(c.SesionRequerida, new FiltroDeBusqueda(ParametrosDeConsulta.Texto(http, "q"), cfg, tipo, lista, amplia == true, marca), p, ct))).ConPermiso(Consultar);

        grupo.MapGet("/configuraciones/{id:guid}/partes", async (Guid id, HttpContext http, IContextoOperacion c, BuscarPartes caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "tipoParteId", out var tipo) || !ParametrosDeConsulta.TryGuid(http, "marcaId", out var marca)
            || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.PartesDeConfiguracionAsync(c.SesionRequerida, id, tipo, lista, p, ct, marca))).ConPermiso(Consultar);

        grupo.MapGet("/partes/{conceptoId:guid}/ficha", async (Guid conceptoId, HttpContext http, IContextoOperacion c, ConsultarFicha caso, CancellationToken ct) =>
            !ParametrosDeConsulta.TryGuid(http, "configuracionId", out var cfg) || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista)
            || !ParametrosDeConsulta.TryEntero(http, "aplicacionesPagina", out var pagina) || !ParametrosDeConsulta.TryEntero(http, "aplicacionesTamano", out var tamano)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, conceptoId, new FiltroDeFicha(cfg, lista, pagina ?? 1, tamano ?? ParametrosDePagina.TamanoPorOmision), ct))).ConPermiso(Consultar);
    }
}
