using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Api;

/// <summary>Navegación por vehículo, tipos de parte y partes de referencia: solo lectura (SPEC-AUT-001 §5.1; FR-AUT-009). Usan el permiso de consulta de CAT.</summary>
internal static class RutasDeNavegacion
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Consultar = PermisosDeCatalogo.ProductoConsultar;

        grupo.MapGet("/vehiculos/marcas", async (HttpContext http, IContextoOperacion c, ConsultarVehiculos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.MarcasAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "q"), p, ct))).ConPermiso(Consultar);

        grupo.MapGet("/vehiculos/modelos", async (HttpContext http, IContextoOperacion c, ConsultarVehiculos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "marcaId", out var marca)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ModelosAsync(c.SesionRequerida, marca, ParametrosDeConsulta.Texto(http, "q"), p, ct))).ConPermiso(Consultar);

        grupo.MapGet("/vehiculos/configuraciones", async (HttpContext http, IContextoOperacion c, ConsultarVehiculos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "modeloId", out var modelo) || !ParametrosDeConsulta.TryEntero(http, "anio", out var anio)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ConfiguracionesAsync(c.SesionRequerida, modelo, anio, ParametrosDeConsulta.Texto(http, "region"), p, ct))).ConPermiso(Consultar);

        grupo.MapGet("/tipos-parte", async (HttpContext http, IContextoOperacion c, ConsultarVehiculos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "padreId", out var padre) || !ParametrosDeConsulta.TryGuid(http, "configuracionId", out var cfg)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.TiposDeParteAsync(c.SesionRequerida, padre, cfg, p, ct))).ConPermiso(Consultar);

        grupo.MapGet("/partes-referencia", async (HttpContext http, IContextoOperacion c, ConsultarVehiculos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "tipoParteId", out var tipo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.PartesAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "q"), tipo, p, ct))).ConPermiso(Consultar);
    }
}
