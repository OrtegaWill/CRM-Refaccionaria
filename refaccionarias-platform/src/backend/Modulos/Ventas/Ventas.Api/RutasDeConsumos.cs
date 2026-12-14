using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Api;

/// <summary>
/// Consumos por unidad del cliente (SPEC-VEN-004 §5; IT-608). Lee, llama al caso de uso y responde; sin reglas. Pide <c>rep.ventas.consultar</c> (IT-608 D2: el
/// <c>ven.documento.consultar</c> de la especificación no existe y con «solo lo propio» los totales por unidad engañarían).
/// </summary>
internal static class RutasDeConsumos
{
    private const string ConsultarVentas = "rep.ventas.consultar";

    public static void Mapear(IEndpointRouteBuilder grupo) =>
        grupo.MapGet("/consumos-por-unidad", ListarAsync).ConSesion(); // el permiso es de REP: lo comprueba la ruta, como GET /ven/documentos. Sin lectura histórica: DEC-212 no la cubre

    private static async Task<IResult> ListarAsync(HttpContext http, IPermisos permisos, ConsultarConsumosPorUnidad consulta, CancellationToken ct)
    {
        if (!(await permisos.DeLaSesionAsync(ct)).Tiene(ConsultarVentas))
        {
            return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, ErroresVentas.PermisoDenegado(ConsultarVentas));
        }

        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente)
            || !ParametrosDeConsulta.TryGuid(http, "unidadId", out var unidad))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var desdeTexto = ParametrosDeConsulta.Texto(http, "desde");
        var hastaTexto = ParametrosDeConsulta.Texto(http, "hasta");
        var desde = RutasDeCorrecciones.SoloDia(desdeTexto);
        var hasta = RutasDeCorrecciones.SoloDia(hastaTexto);
        if ((desdeTexto is not null && desde is null) || (hastaTexto is not null && hasta is null))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await consulta.ListarAsync(new FiltroDeConsumosPorUnidad(cliente, unidad, desde, hasta), pagina, ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }
}
