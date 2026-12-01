using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

internal sealed record PeticionDeUsuario(string? NombreAcceso, string? Nombre, string? Contrasena, int? Version);

internal sealed record PeticionDeAsignacion(Guid? RolId, TipoDeAlcance? TipoAlcance, Guid? AlcanceId);

/// <summary>
/// Rutas de usuarios y de sus asignaciones de rol (catalogo-api: /core/usuarios), con el permiso <c>core.usuario.administrar</c>.
/// Un administrador solo ve y administra a los usuarios con alguna asignación en la empresa de su sesión (DEC-091); uno de otra
/// empresa u organización responde 404, igual que uno inexistente. Ninguna respuesta lleva la
/// contraseña ni su resumen; la única que muestra una contraseña es la temporal del restablecimiento, una sola vez.
/// </summary>
internal static class RutasDeUsuarios
{
    private const string Permiso = PermisosDeCore.UsuarioAdministrar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo);

        grupo.MapGet("/usuarios", ListarAsync).ConPermiso(Permiso);
        grupo.MapGet("/usuarios/{id:guid}", ObtenerAsync).ConPermiso(Permiso);
        grupo.MapPost("/usuarios", CrearAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapPut("/usuarios/{id:guid}", EditarAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapPost("/usuarios/{id:guid}/bloquear", (Guid id, HttpContext http, IContextoOperacion c, BloquearUsuario caso, CancellationToken ct) => CambiarEstadoAsync(id, http, c, caso, ct)).ConPermiso(Permiso);
        grupo.MapPost("/usuarios/{id:guid}/desbloquear", (Guid id, HttpContext http, IContextoOperacion c, DesbloquearUsuario caso, CancellationToken ct) => CambiarEstadoAsync(id, http, c, caso, ct)).ConPermiso(Permiso);
        grupo.MapPost("/usuarios/{id:guid}/desactivar", (Guid id, HttpContext http, IContextoOperacion c, DesactivarUsuario caso, CancellationToken ct) => CambiarEstadoAsync(id, http, c, caso, ct)).ConPermiso(Permiso);
        grupo.MapPost("/usuarios/{id:guid}/restablecer-contrasena", RestablecerContrasenaAsync).ConPermiso(Permiso);
        grupo.MapPost("/usuarios/{id:guid}/reactivar", (Guid id, HttpContext http, IContextoOperacion c, ReactivarUsuario caso, CancellationToken ct) => CambiarEstadoAsync(id, http, c, caso, ct)).ConPermiso(Permiso);

        grupo.MapGet("/usuarios/{id:guid}/asignaciones", ListarAsignacionesAsync).ConPermiso(Permiso);
        grupo.MapPost("/usuarios/{id:guid}/asignaciones", AsignarAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapDelete("/usuarios/{id:guid}/asignaciones/{asignacionId:guid}", QuitarAsync).ConPermiso(Permiso);
    }

    private static async Task<IResult> ListarAsync(
        HttpContext http, IContextoOperacion contexto, ConsultasDeUsuarios consultas, CancellationToken cancelacion)
    {
        EstadoDeUsuario? estado = null;
        if (http.Request.Query.TryGetValue("estado", out var texto))
        {
            try
            {
                estado = Usuario.EstadoDeNombre(texto.ToString());
            }
            catch (ArgumentOutOfRangeException)
            {
                return RutasComunes.PeticionMalFormada(http);
            }
        }

        return RutasComunes.TryLeerPagina(http, out var pagina)
            ? RutasComunes.Json(await consultas.ListarAsync(contexto.SesionRequerida.OrganizacionId, contexto.SesionRequerida.EmpresaId, estado, pagina, cancelacion))
            : RutasComunes.PeticionMalFormada(http);
    }

    private static async Task<IResult> ObtenerAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ConsultasDeUsuarios consultas, CancellationToken cancelacion) =>
        RutasComunes.Respuesta(http, await consultas.ObtenerAsync(contexto.SesionRequerida.OrganizacionId, contexto.SesionRequerida.EmpresaId, id, cancelacion));

    private static async Task<IResult> CrearAsync(
        HttpContext http, IContextoOperacion contexto, CrearUsuario caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeUsuario>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(
            sesion.OrganizacionId, sesion.EmpresaId, peticion.NombreAcceso, peticion.Nombre, peticion.Contrasena, RutasComunes.Origen(sesion), cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/usuarios/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, EditarUsuario caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeUsuario>(http, cancelacion);
        if (peticion?.Version is not { } version)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.OrganizacionId, sesion.EmpresaId, id, version, peticion.Nombre, RutasComunes.Origen(sesion), cancelacion));
    }

    private static async Task<IResult> CambiarEstadoAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, CambiarEstadoDeUsuario caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.OrganizacionId, sesion.EmpresaId, id, RutasComunes.Origen(sesion), cancelacion));
    }

    /// <summary>La contraseña temporal sale una sola vez, en esta respuesta; no se guarda en claro y la respuesta no se almacena.</summary>
    private static async Task<IResult> RestablecerContrasenaAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, RestablecerContrasena caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, sesion.EmpresaId, id, RutasComunes.Origen(sesion), cancelacion);
        if (resultado.EsCorrecto)
        {
            http.Response.Headers.CacheControl = "no-store";
        }

        return RutasComunes.Respuesta(http, resultado);
    }

    private static async Task<IResult> ListarAsignacionesAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ConsultasDeUsuarios consultas, CancellationToken cancelacion) =>
        RutasComunes.Respuesta(http, await consultas.ListarAsignacionesAsync(contexto.SesionRequerida.OrganizacionId, contexto.SesionRequerida.EmpresaId, id, cancelacion));

    private static async Task<IResult> AsignarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, IPermisos permisos, AsignarRol caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeAsignacion>(http, cancelacion);
        if (peticion is not { RolId: { } rolId, TipoAlcance: { } tipo, AlcanceId: { } alcanceId })
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(
            sesion.OrganizacionId, sesion.EmpresaId, id, rolId, tipo, alcanceId, await permisos.DeLaSesionAsync(cancelacion),
            RutasComunes.Origen(sesion), cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/usuarios/{id}/asignaciones", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> QuitarAsync(
        Guid id, Guid asignacionId, HttpContext http, IContextoOperacion contexto, QuitarAsignacion caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, sesion.EmpresaId, id, asignacionId, cancelacion);
        return resultado.EsCorrecto ? Results.NoContent() : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }
}
