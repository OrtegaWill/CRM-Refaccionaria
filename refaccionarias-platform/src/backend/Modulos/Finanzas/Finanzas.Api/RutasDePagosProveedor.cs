using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Pagos a proveedores (SPEC-FIN-002 §5.2, US-FIN-011b). Todo exige <c>fin.cxp.administrar</c>; la reversa ademas una autorizacion de otra persona (428 sin ella). Ninguna ruta acepta
/// saldo; lo confirmado no se edita ni se borra (405). Un pago no mueve caja ni banco.
/// </summary>
internal static class RutasDePagosProveedor
{
    private const string Base = "/api/v1/fin/pagos-proveedor";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapPost("/pagos-proveedor", RegistrarAsync).ConPermiso(PermisosDeFinanzas.CxpAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/pagos-proveedor", ListarAsync).ConPermiso(PermisosDeFinanzas.CxpAdministrar);
        grupo.MapGet("/pagos-proveedor/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, PagosProveedor caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeFinanzas.CxpAdministrar);
        grupo.MapPost("/pagos-proveedor/{id:guid}/revertir", RevertirAsync).ConPermiso(PermisosDeFinanzas.CxpAdministrar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> RegistrarAsync(HttpContext http, IContextoOperacion c, PagosProveedor caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDePago>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.RegistrarAsync(c.SesionRequerida, peticion, campos, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"{Base}/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> RevertirAsync(Guid id, HttpContext http, IContextoOperacion c, PagosProveedor caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeReversaDePago>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RevertirAsync(c.SesionRequerida, id, peticion, campos, ct));
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, PagosProveedor caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde)
            || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDePagos(proveedor, Dia(desde), Dia(hasta), ParametrosDeConsulta.Texto(http, "folio")), pagina, ct));
    }

    private static DateOnly? Dia(DateTimeOffset? f) => f is null ? null : DateOnly.FromDateTime(f.Value.UtcDateTime);
}
