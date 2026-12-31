using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api.Portal;

internal sealed record PeticionDeSucursalDelPortal(Guid? EmpresaId, string? Codigo, string? Nombre, int? Version, string? ZonaHoraria = null);

/// <summary>
/// Empresas y sucursales del portal (SPEC-SYN-003 §6 y §7.1; IT-614), con <c>core.sucursal.administrar</c> y los casos de uso de siempre. La organización
/// sale de la sesión; <c>empresaId</c> y el identificador de la ruta son filtros que se cruzan con el alcance (<see cref="IPermisosDelPortal"/>): ajeno o
/// inexistente responde 404 <c>core.no_existe</c>; visible sin el permiso, 403. Crear una empresa es de la organización entera: solo su administrador.
/// </summary>
internal static class RutasDeEmpresasDelPortal
{
    private const string Permiso = PermisosDeCore.SucursalAdministrar;
    private const int LimiteDeCuerpo = 8 * 1024;

    public static ErrorRegla PermisoDenegado { get; } = new(ErroresDeCanal.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal.");

    public static void Mapear(RouteGroupBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapGet("/empresas", ListarEmpresasAsync);
        grupo.MapPost("/empresas", CrearEmpresaAsync).WithMetadata(limite);
        grupo.MapPut("/empresas/{id:guid}", EditarEmpresaAsync).WithMetadata(limite);
        grupo.MapGet("/sucursales", ListarSucursalesAsync);
        grupo.MapPost("/sucursales", CrearSucursalAsync).WithMetadata(limite);
        grupo.MapPut("/sucursales/{id:guid}", EditarSucursalAsync).WithMetadata(limite);
        RutasDeAdopcionDelPortal.Mapear(grupo); // IT-727c.
    }

    /// <summary>Traduce el alcance a su respuesta, o nulo si está permitido.</summary>
    public static IResult? Rechazo(HttpContext http, AlcanceResuelto alcance, string entidad) => alcance.Acceso switch
    {
        AccesoDelPortal.Permitido => null,
        AccesoDelPortal.SinPermiso => RutasComunes.ErrorDeRegla(http, PermisoDenegado),
        _ => RutasComunes.ErrorDeRegla(http, ErroresCore.NoExiste(entidad)),
    };

    private static OrigenDelCambio Origen(SesionDePortal sesion) => new(sesion.UsuarioId, null);

    private static async Task<IResult> ListarEmpresasAsync(
        HttpContext http, IPermisosDelPortal permisos, ConsultasDeOrganizacion consultas, Adopciones adopciones, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        var visibles = new List<EmpresaDto>();
        foreach (var empresa in sesion.EsOperador ? [] : await consultas.ListarEmpresasAsync(sesion.OrganizacionId, cancelacion))
        {
            if ((await permisos.EnEmpresaAsync(sesion, empresa.Id, Permiso, cancelacion)).Acceso == AccesoDelPortal.Permitido)
            {
                visibles.Add(empresa);
            }
        }

        var pendiente = await adopciones.DeLaOrganizacionAsync(sesion.OrganizacionId, cancelacion);
        return RutasComunes.Json(new { elementos = visibles.Select(e => RutasDeAdopcionDelPortal.ConLineaBase(e, pendiente?.EmpresaId == e.Id)) });
    }

    private static async Task<IResult> CrearEmpresaAsync(HttpContext http, IPermisosDelPortal permisos, CrearEmpresa caso, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        if (!permisos.EnOrganizacion(sesion, Permiso))
        {
            return RutasComunes.ErrorDeRegla(http, PermisoDenegado);
        }

        var peticion = await RutasComunes.LeerAsync<PeticionDeEmpresa>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, Datos(peticion), Origen(sesion), cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/portal/empresas/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarEmpresaAsync(Guid id, HttpContext http, IPermisosDelPortal permisos, EditarEmpresa caso, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        if (Rechazo(http, await permisos.EnEmpresaAsync(sesion, id, Permiso, cancelacion), "Empresa") is { } rechazo)
        {
            return rechazo;
        }

        var peticion = await RutasComunes.LeerAsync<PeticionDeEmpresa>(http, cancelacion);
        return peticion?.Version is not { } version
            ? RutasComunes.PeticionMalFormada(http)
            : RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.OrganizacionId, id, version, Datos(peticion), Origen(sesion), cancelacion));
    }

    private static DatosDeEmpresa Datos(PeticionDeEmpresa p) => new(p.RazonSocial, p.IdentificadorFiscal, p.Moneda, p.ZonaHoraria, p.PreciosConImpuesto ?? false);

    /// <summary>Las sucursales del alcance con el permiso; <c>empresaId</c> solo filtra (una empresa ajena: 404).</summary>
    private static async Task<IResult> ListarSucursalesAsync(
        HttpContext http, Guid? empresaId, IPermisosDelPortal permisos, ConsultasDeOrganizacion consultas, Adopciones adopciones, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        if (empresaId is { } filtro && (await permisos.EnEmpresaAsync(sesion, filtro, Permiso, cancelacion)).Acceso == AccesoDelPortal.NoExiste)
        {
            return RutasComunes.ErrorDeRegla(http, ErroresCore.NoExiste("Empresa"));
        }

        var visibles = new List<SucursalDto>();
        foreach (var sucursalId in sesion.SucursalesPermitidas)
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, cancelacion);
            if (alcance.Acceso == AccesoDelPortal.Permitido && (empresaId is null || alcance.EmpresaId == empresaId)
                && await consultas.ObtenerSucursalAsync(alcance.EmpresaId, sucursalId, cancelacion) is { EsCorrecto: true } sucursal)
            {
                visibles.Add(sucursal.Valor);
            }
        }

        var pendiente = await adopciones.DeLaOrganizacionAsync(sesion.OrganizacionId, cancelacion);
        return RutasComunes.Json(new { elementos = visibles.Select(s => RutasDeAdopcionDelPortal.ConLineaBase(s, pendiente?.SucursalId == s.Id)) });
    }

    private static async Task<IResult> CrearSucursalAsync(HttpContext http, IPermisosDelPortal permisos, CrearSucursal caso, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        var peticion = await RutasComunes.LeerAsync<PeticionDeSucursalDelPortal>(http, cancelacion);
        if (peticion?.EmpresaId is not { } empresaId)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        if (Rechazo(http, await permisos.EnEmpresaAsync(sesion, empresaId, Permiso, cancelacion), "Empresa") is { } rechazo)
        {
            return rechazo;
        }

        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, empresaId, peticion.Codigo, peticion.Nombre, Origen(sesion), cancelacion, peticion.ZonaHoraria);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/portal/sucursales/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarSucursalAsync(Guid id, HttpContext http, IPermisosDelPortal permisos, EditarSucursal caso, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        var alcance = await permisos.EnSucursalAsync(sesion, id, Permiso, cancelacion);
        if (Rechazo(http, alcance, "Sucursal") is { } rechazo)
        {
            return rechazo;
        }

        var peticion = await RutasComunes.LeerAsync<PeticionDeSucursalDelPortal>(http, cancelacion);
        return peticion?.Version is not { } version
            ? RutasComunes.PeticionMalFormada(http)
            : RutasComunes.Respuesta(http, await caso.EjecutarAsync(alcance.EmpresaId, id, version, peticion.Nombre, Origen(sesion), cancelacion, peticion.ZonaHoraria));
    }
}
