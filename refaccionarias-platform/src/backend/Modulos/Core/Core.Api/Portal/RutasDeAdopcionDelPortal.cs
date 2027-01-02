using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api.Portal;

internal sealed record PeticionDeAdopcion(JsonElement? Ficha);

/// <summary>
/// «Adoptar sucursal existente» del portal (SPEC-SYN-003 §6 y §7.1; IT-727c): <c>POST /sucursales/adoptar</c> <c>{ ficha }</c>, con
/// <c>core.sucursal.administrar</c> y alcance de organización, como crear una empresa. 201 <c>{ empresa, sucursal }</c>; 200 con lo mismo si la ficha
/// ya se había adoptado.
/// </summary>
internal static class RutasDeAdopcionDelPortal
{
    private const int LimiteDeCuerpo = 8 * 1024;

    public static void Mapear(RouteGroupBuilder grupo) =>
        grupo.MapPost("/sucursales/adoptar", AdoptarAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));

    /// <summary>El elemento de una lista con <c>lineaBasePendiente</c>: verdadero solo en la adoptada cuya línea base no se ha aceptado.</summary>
    public static JsonObject ConLineaBase<T>(T elemento, bool pendiente)
    {
        var objeto = (JsonObject)JsonSerializer.SerializeToNode(elemento, RutasComunes.OpcionesJson)!;
        objeto["lineaBasePendiente"] = pendiente;
        return objeto;
    }

    private static async Task<IResult> AdoptarAsync(
        HttpContext http, IPermisosDelPortal permisos, IConexionOperacion operacion, AdoptarSucursal caso, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        if (!permisos.EnOrganizacion(sesion, PermisosDeCore.SucursalAdministrar))
        {
            return RutasComunes.ErrorDeRegla(http, RutasDeEmpresasDelPortal.PermisoDenegado);
        }

        var peticion = await RutasComunes.LeerAsync<PeticionDeAdopcion>(http, cancelacion);
        if (peticion?.Ficha is not { } ficha)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        // Puede cruzarse con el alta de una empresa de la misma organización y MySQL cortar a una de las dos (1213): se repite completa.
        var resultado = await ReintentoDeOperacion.EjecutarAsync(
            operacion, "core.sucursal.adoptar", (_, c) => caso.EjecutarAsync(sesion.OrganizacionId, ficha, new(sesion.UsuarioId, null), c), null, cancelacion);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }

        var cuerpo = new { empresa = resultado.Valor.Empresa, sucursal = resultado.Valor.Sucursal };
        return resultado.Valor.Creada
            ? RutasComunes.Creado($"/api/v1/portal/sucursales/{resultado.Valor.Sucursal.Id}", cuerpo)
            : RutasComunes.Json(cuerpo);
    }
}
