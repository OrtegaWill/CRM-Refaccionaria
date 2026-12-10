using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Api;

/// <summary>
/// Rutas de cotizaciones (SPEC-VEN-002 §5.1). Leen, llaman al caso de uso y responden; sin reglas. Una cotización no se borra: <c>DELETE</c> responde 405 desde el canal.
/// Convertir es una preparación sin efecto y no pide idempotencia; la cotización cambia cuando la venta se confirma.
/// </summary>
internal static class RutasDeCotizaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapPost("/cotizaciones", CrearAsync).ConPermiso(PermisosDeVentas.CotizacionCrear).Idempotente().WithMetadata(limite);
        grupo.MapGet("/cotizaciones", ListarAsync).ConPermiso(PermisosDeVentas.CotizacionCrear).LecturaHistorica();
        grupo.MapGet("/cotizaciones/{id:guid}", ObtenerAsync).ConPermiso(PermisosDeVentas.CotizacionCrear).LecturaHistorica();
        grupo.MapGet("/cotizaciones/{id:guid}/pdf", ImprimirAsync).ConPermiso(PermisosDeVentas.CotizacionCrear).LecturaHistorica();
        grupo.MapPut("/cotizaciones/{id:guid}", EditarAsync).ConPermiso(PermisosDeVentas.CotizacionCrear).Idempotente().WithMetadata(limite);
        grupo.MapPost("/cotizaciones/{id:guid}/convertir", ConvertirAsync).ConPermiso(PermisosDeVentas.VentaCrear).WithMetadata(limite);
        grupo.MapPost("/cotizaciones/{id:guid}/perder", PerderAsync).ConPermiso(PermisosDeVentas.CotizacionCrear).Idempotente().WithMetadata(limite);
    }

    private static IResult Falla(HttpContext http, ErrorRegla error) =>
        error.Codigo is ErroresVentas.CotizacionYaCreada or ErroresVentas.CotizacionConConversiones
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error)
            : RespuestasApi.ErrorDeRegla(http, error);

    /// <summary>La ruta es dueña de la transacción y repite entera, una sola vez, ante un interbloqueo o si otra petición con el mismo identificador ganó; con Idempotency-Key la abre el filtro y esto solo participa.</summary>
    private static Task<Resultado<T>> EnOperacionAsync<T>(IConexionOperacion operacion, string nombre, Func<CancellationToken, Task<Resultado<T>>> trabajo, CancellationToken ct)
        where T : notnull =>
        ReintentoDeOperacion.EjecutarAsync(operacion, nombre, (_, c) => operacion.EjecutarAsync(trabajo, c), null, ct);

    private static async Task<IResult> CrearAsync(HttpContext http, IConexionOperacion operacion, AdministrarCotizaciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CrearCotizacionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await EnOperacionAsync(operacion, "ven.cotizacion.crear", c => caso.CrearAsync(peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ven/cotizaciones/{resultado.Valor.Id}", resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(Guid id, HttpContext http, IConexionOperacion operacion, AdministrarCotizaciones caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<EditarCotizacionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var cambio = peticion with { Presentes = campos };
        var resultado = await EnOperacionAsync(operacion, "ven.cotizacion.editar", c => caso.EditarAsync(id, cambio, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> PerderAsync(Guid id, HttpContext http, IConexionOperacion operacion, AdministrarCotizaciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PerderCotizacionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await EnOperacionAsync(operacion, "ven.cotizacion.perder", c => caso.PerderAsync(id, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    /// <summary>El cuerpo es opcional: sin él (o sin <c>lineas</c>) convierte todo lo pendiente.</summary>
    private static async Task<IResult> ConvertirAsync(Guid id, HttpContext http, AdministrarCotizaciones caso, CancellationToken ct)
    {
        ConvertirCotizacionPeticion? peticion = null;
        if (http.Request.ContentLength is > 0 || http.Request.HasJsonContentType())
        {
            peticion = await RespuestasApi.LeerAsync<ConvertirCotizacionPeticion>(http, ct);
            if (peticion is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }
        }

        return RespuestasApi.Respuesta(http, await caso.PrepararConversionAsync(id, peticion, ct));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, ConsultarCotizaciones consulta, CancellationToken ct)
    {
        var detalle = await consulta.ObtenerAsync(id, ct);
        return detalle is null ? RespuestasApi.ErrorDeRegla(http, ErroresVentas.NoExiste("La cotización")) : RespuestasApi.Json(detalle);
    }

    private static async Task<IResult> ImprimirAsync(Guid id, HttpContext http, ImprimirCotizacion caso, CancellationToken ct)
    {
        var r = await caso.GenerarAsync(id, ct);
        if (!r.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, r.Error!);
        }

        http.Response.Headers.ContentDisposition = $"inline; filename=\"{r.Valor.NombreDeArchivo}\"";
        return Results.Bytes(r.Valor.Contenido, "application/pdf");
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, IPermisos permisos, ConsultarCotizaciones consulta, CancellationToken ct)
    {
        var estado = ParametrosDeConsulta.Texto(http, "estado");
        var orden = ParametrosDeConsulta.Texto(http, "orden") ?? "-creadoEn";
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente) || !ParametrosDeConsulta.TryGuid(http, "creadaPor", out var creadaPor)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta) || !ParametrosDeConsulta.TryBooleano(http, "porVencer", out var porVencer)
            || estado is not (null or "abierta" or "convertida" or "vencida" or "perdida") || orden is not ("creadoEn" or "-creadoEn"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // Quien solo cotiza ve las suyas; con consultar_todas, todas las de la sucursal (SPEC-VEN-002 §9, duda T4).
        var todas = await permisos.TieneAsync(PermisosDeVentas.CotizacionConsultarTodas, ct);
        // Una fecha sin hora es el día completo en la zona de la sucursal; con hora, el instante tal cual.
        var diaDesde = RutasDeCorrecciones.SoloDia(ParametrosDeConsulta.Texto(http, "desde"));
        var diaHasta = RutasDeCorrecciones.SoloDia(ParametrosDeConsulta.Texto(http, "hasta"));
        var filtro = new FiltroDeCotizaciones(
            ParametrosDeConsulta.Texto(http, "folio"), cliente, estado, porVencer == true, diaDesde is null ? desde : null, diaHasta is null ? hasta : null, creadaPor, orden == "creadoEn",
            todas ? null : contexto.SesionRequerida.UsuarioId, diaDesde, diaHasta);
        return RespuestasApi.Json(await consulta.ListarAsync(filtro, pagina, ct));
    }
}
