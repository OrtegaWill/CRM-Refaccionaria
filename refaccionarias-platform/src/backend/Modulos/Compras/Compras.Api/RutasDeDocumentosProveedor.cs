using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Aplicacion;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Api;

/// <summary>
/// Documento del proveedor (SPEC-COM-002 §5.4): factura y nota de crédito ligadas a recepciones o devoluciones. Registrar y cancelar piden <c>com.documento_proveedor.registrar</c>; las lecturas valen también con
/// <c>fin.cxp.administrar</c>, y lo decide el caso de uso. Una diferencia fuera de tolerancia responde 428 (lo lanza CORE). <c>GET /recepciones?sinDocumento=true</c> lista lo que aún no tiene documento.
/// </summary>
internal static class RutasDeDocumentosProveedor
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);

        grupo.MapGet("/documentos-proveedor", ListarAsync).ConSesion();
        grupo.MapGet("/documentos-proveedor/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarDocumentosProveedor caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();
        grupo.MapPost("/documentos-proveedor", RegistrarAsync).ConPermiso(PermisosDeCompras.DocumentoProveedorRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/documentos-proveedor/{id:guid}/cancelar", CancelarAsync).ConPermiso(PermisosDeCompras.DocumentoProveedorRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/recepciones", ListarRecepcionesAsync).ConSesion();
    }

    private static IResult Respuesta<T>(HttpContext http, Resultado<T> r)
        where T : notnull =>
        r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarDocumentosProveedor caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeDocumentosProveedor(proveedor, ParametrosDeConsulta.Texto(http, "tipo"), ParametrosDeConsulta.Texto(http, "estado"), desde, hasta);
        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, filtro, pagina, ct));
    }

    private static async Task<IResult> ListarRecepcionesAsync(HttpContext http, IContextoOperacion c, AdministrarDocumentosProveedor caso, CancellationToken ct)
    {
        // Esta lista existe solo para ofrecer lo que falta de documentar: sin sinDocumento=true no hay otra lista de recepciones.
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryBooleano(http, "sinDocumento", out var sinDocumento)
            || sinDocumento != true)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarRecepcionesSinDocumentoAsync(c.SesionRequerida, proveedor, pagina, ct));
    }

    private static async Task<IResult> RegistrarAsync(HttpContext http, IContextoOperacion c, AdministrarDocumentosProveedor caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeDocumentoProveedor>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.RegistrarAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/com/documentos-proveedor/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarDocumentosProveedor caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CancelacionDeDocumentoProveedor>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CancelarAsync(c.SesionRequerida, id, peticion, ct));
    }
}
