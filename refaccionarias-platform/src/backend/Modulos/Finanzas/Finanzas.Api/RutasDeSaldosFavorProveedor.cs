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
/// Saldo a favor de proveedor (SPEC-FIN-002 §5.2, US-FIN-011c). Aplicar y revertir exigen <c>fin.cxp.administrar</c>; la reversa ademas una autorizacion de otra persona (428 sin ella). La consulta vale con administrar
/// o consultar y se comprueba en el caso de uso. Ninguna ruta acepta saldo; lo confirmado no se edita ni se borra (405). Con FIN apagado las cuatro nacen negadas.
/// </summary>
internal static class RutasDeSaldosFavorProveedor
{
    private const string Base = "/api/v1/fin/saldos-favor-proveedor";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/saldos-favor-proveedor", ListarAsync).ConSesion();
        grupo.MapGet("/saldos-favor-proveedor/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, SaldosFavorProveedor caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();
        grupo.MapPost("/saldos-favor-proveedor/aplicar", AplicarAsync).ConPermiso(PermisosDeFinanzas.CxpAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/saldos-favor-proveedor/aplicaciones/{id:guid}/revertir", RevertirAsync).ConPermiso(PermisosDeFinanzas.CxpAdministrar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, SaldosFavorProveedor caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryBooleano(http, "conSaldo", out var conSaldo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeSaldosFavorProveedor(proveedor, conSaldo), pagina, ct));
    }

    private static async Task<IResult> AplicarAsync(HttpContext http, IContextoOperacion c, SaldosFavorProveedor caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeAplicarSaldoFavor>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.AplicarAsync(c.SesionRequerida, peticion, campos, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"{Base}/{r.Valor.SaldoFavorId}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> RevertirAsync(Guid id, HttpContext http, IContextoOperacion c, SaldosFavorProveedor caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeReversaDeAplicacion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RevertirAsync(c.SesionRequerida, id, peticion, campos, ct));
    }
}
