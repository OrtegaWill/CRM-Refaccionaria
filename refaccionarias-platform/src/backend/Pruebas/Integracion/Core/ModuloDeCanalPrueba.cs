using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Módulo que solo existe en pruebas, con una ruta de cada tipo de acceso: con permiso de lectura, con permiso de escritura, solo
/// con sesión y sin sesión, y dos de lectura histórica. Sirve para probar el canal sin depender de las rutas de administración de CORE. Los permisos se
/// siembran en la base de la prueba (el catálogo de permisos de los demás módulos llega con sus migraciones).
/// </summary>
internal sealed class ModuloDeCanalPrueba : IModulo
{
    public const string Leer = "prueba.cosa.leer";
    public const string Escribir = "prueba.cosa.escribir";

    public ModuloDeclaracion Declaracion { get; } = new("prueba", [], [Leer, Escribir]);

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/cosa", (IContextoOperacion contexto) => Results.Ok(new { sucursal = contexto.SesionRequerida.SucursalId })).ConPermiso(Leer);
        grupo.MapPost("/cosa", () => Results.Ok("hecho")).ConPermiso(Escribir);
        grupo.MapGet("/solo-sesion", () => Results.Ok("sesion")).ConSesion();
        grupo.MapGet("/libre", () => Results.Ok("libre")).SinSesion();
        // Lectura histórica (D-12; DEC-212): el GET marcado sigue con el módulo apagado; la escritura con el mismo permiso, no (H1).
        grupo.MapGet("/historial", (IContextoOperacion contexto) => Results.Ok(new { sucursal = contexto.SesionRequerida.SucursalId })).ConPermiso(Leer).LecturaHistorica();
        grupo.MapPost("/historial", () => Results.Ok("hecho")).ConPermiso(Leer);
        grupo.MapGet("/historial-sesion", () => Results.Ok("sesion")).ConSesion().LecturaHistorica();
    }
}

/// <summary>Un paso «módulo habilitado» que niega los módulos que se le indiquen: prueba que el canal lo consulta.</summary>
internal sealed class ModulosDeshabilitadosDePrueba(params string[] deshabilitados) : IModulosHabilitados
{
    public Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion) =>
        Task.FromResult(!deshabilitados.Contains(codigoModulo));
}
