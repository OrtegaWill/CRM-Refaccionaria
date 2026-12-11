using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api;

internal sealed record PeticionDeConcesion(string? Permiso, decimal? Limite);

internal sealed record PeticionDeRol(string? Nombre, IReadOnlyList<PeticionDeConcesion>? Permisos, int? Version);

internal sealed record PeticionDeCopia(string? Nombre);

/// <summary>
/// Rutas de roles y del catálogo de permisos (catalogo-api: /core/roles, /core/permisos), con el permiso
/// <c>core.rol.administrar</c>. Los roles son los de la empresa de la sesión más los roles semilla, que son plantillas de la
/// plataforma: un rol de otra empresa responde 404 y un rol semilla no se edita, se copia (SPEC-CORE-001 §7).
/// </summary>
internal static class RutasDeRoles
{
    private const string Permiso = PermisosDeCore.RolAdministrar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo);

        grupo.MapGet("/roles", ListarAsync).ConPermiso(Permiso);
        grupo.MapGet("/roles/{id:guid}", ObtenerAsync).ConPermiso(Permiso);
        grupo.MapPost("/roles", CrearAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPut("/roles/{id:guid}", EditarAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPost("/roles/{id:guid}/copiar", CopiarAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapGet("/permisos", ListarPermisosAsync).ConPermiso(Permiso);
    }

    private static DatosDeRol Datos(PeticionDeRol p) =>
        new(p.Nombre, p.Permisos?.Select(c => new ConcesionSolicitada(c.Permiso, c.Limite)).ToList());

    private static async Task<IResult> ListarAsync(
        HttpContext http, IContextoOperacion contexto, ConsultasDeRoles consultas, CancellationToken cancelacion) =>
        RutasComunes.TryLeerPagina(http, out var pagina)
            ? RutasComunes.Json(await consultas.ListarAsync(contexto.SesionRequerida.EmpresaId, pagina, cancelacion))
            : RutasComunes.PeticionMalFormada(http);

    private static async Task<IResult> ObtenerAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ConsultasDeRoles consultas, CancellationToken cancelacion) =>
        RutasComunes.Respuesta(http, await consultas.ObtenerAsync(contexto.SesionRequerida.EmpresaId, id, cancelacion));

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, IPermisos permisos, CrearRol caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeRol>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, sesion.EmpresaId, Datos(peticion), await permisos.DeLaSesionAsync(cancelacion), RutasComunes.Origen(sesion), cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/roles/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, IPermisos permisos, EditarRol caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeRol>(http, cancelacion);
        if (peticion?.Version is not { } version)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(
            http, await caso.EjecutarAsync(sesion.EmpresaId, id, version, Datos(peticion), await permisos.DeLaSesionAsync(cancelacion), RutasComunes.Origen(sesion), cancelacion));
    }

    private static async Task<IResult> CopiarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, IPermisos permisos, CopiarRol caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeCopia>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.EmpresaId, id, peticion.Nombre, await permisos.DeLaSesionAsync(cancelacion), RutasComunes.Origen(sesion), cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/roles/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> ListarPermisosAsync(ConsultasDeRoles consultas, CancellationToken cancelacion) =>
        RutasComunes.Json(await consultas.ListarPermisosAsync(cancelacion));
}
