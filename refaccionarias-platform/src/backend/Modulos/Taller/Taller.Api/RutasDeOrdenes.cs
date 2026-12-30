using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Api;

/// <summary>
/// Rutas de la orden de servicio y su recepción (SPEC-TAL-001 §6.1 punto 4). Leen, llaman al caso de uso y responden; sin reglas. Una orden no se borra: <c>DELETE</c> responde 405 desde el canal.
/// Cancelar, tablero y expediente los construyen otras iteraciones.
/// </summary>
internal static class RutasDeOrdenes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        // IT-1235: abrir y editar la recepción admiten 100 respuestas y 100 pertenencias con texto; su mayor cuerpo válido sin escapar ronda 428 KB.
        var limiteDeRecepcion = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 8);
        grupo.MapPost("/ordenes", AbrirAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).Idempotente().WithMetadata(limiteDeRecepcion);
        grupo.MapGet("/ordenes", ListarAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapGet("/ordenes/{id:guid}", ObtenerAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapGet("/ordenes/{id:guid}/bitacora", BitacoraAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPut("/ordenes/{id:guid}", EditarAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).Idempotente().WithMetadata(limite);
        grupo.MapGet("/ordenes/{id:guid}/recepcion", RecepcionAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPut("/ordenes/{id:guid}/recepcion", EditarRecepcionAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).Idempotente().WithMetadata(limiteDeRecepcion);
        grupo.MapPost("/ordenes/{id:guid}/recepcion/aceptacion", AceptarAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).Idempotente().WithMetadata(limite);
        grupo.MapGet("/ordenes/{id:guid}/recepcion/pdf", ComprobanteAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
    }

    /// <summary>Los códigos de conflicto de TAL que el canal no reconoce por su sufijo responden 409; lo demás, como siempre.</summary>
    internal static IResult Falla(HttpContext http, ErrorRegla error) =>
        ErroresTaller.EsConflicto(error.Codigo) ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error) : RespuestasApi.ErrorDeRegla(http, error);

    /// <summary>La ruta es dueña de la transacción y repite entera, una sola vez, ante un interbloqueo o si otra petición con el mismo identificador ganó; con Idempotency-Key la abre el filtro y esto solo participa.</summary>
    internal static Task<Resultado<T>> EnOperacionAsync<T>(IConexionOperacion operacion, string nombre, Func<CancellationToken, Task<Resultado<T>>> trabajo, CancellationToken ct)
        where T : notnull =>
        ReintentoDeOperacion.EjecutarAsync(operacion, nombre, (_, c) => operacion.EjecutarAsync(trabajo, c), null, ct);

    private static async Task<IResult> AbrirAsync(HttpContext http, IConexionOperacion operacion, AbrirOrden caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AbrirOrdenPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await EnOperacionAsync(operacion, "tal.orden.abrir", c => caso.EjecutarAsync(peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{resultado.Valor.Id}", resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(Guid id, HttpContext http, IConexionOperacion operacion, EditarOrden caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<EditarOrdenPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var cambio = peticion with { Presentes = campos };
        var resultado = await EnOperacionAsync(operacion, "tal.orden.editar", c => caso.EditarEncabezadoAsync(id, cambio, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarRecepcionAsync(Guid id, HttpContext http, IConexionOperacion operacion, EditarOrden caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<EditarRecepcionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await EnOperacionAsync(operacion, "tal.orden.editar_recepcion", c => caso.EditarRecepcionAsync(id, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor.Recepcion!) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> AceptarAsync(Guid id, HttpContext http, IConexionOperacion operacion, EditarOrden caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AceptarPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await EnOperacionAsync(operacion, "tal.orden.aceptar", c => caso.AceptarAsync(id, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, ConsultarOrdenes consulta, CancellationToken ct)
    {
        var detalle = await consulta.ObtenerAsync(id, ct);
        return detalle is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(detalle);
    }

    private static async Task<IResult> RecepcionAsync(Guid id, HttpContext http, ConsultarOrdenes consulta, CancellationToken ct)
    {
        var orden = await consulta.CargarAsync(id, bloquear: false, ct);
        var recepcion = orden is null ? null : await consulta.ObtenerRecepcionAsync(orden, ct);
        return recepcion is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La recepción")) : RespuestasApi.Json(recepcion);
    }

    private static async Task<IResult> BitacoraAsync(Guid id, HttpContext http, ConsultarOrdenes consulta, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var renglones = await consulta.BitacoraAsync(id, pagina, ct);
        return renglones is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(renglones);
    }

    private static async Task<IResult> ComprobanteAsync(Guid id, HttpContext http, ComprobanteDeRecepcion caso, CancellationToken ct)
    {
        var r = await caso.GenerarAsync(id, ct);
        if (!r.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, r.Error!);
        }

        http.Response.Headers.ContentDisposition = $"inline; filename=\"{r.Valor.NombreDeArchivo}\"";
        return Results.Bytes(r.Valor.Contenido, "application/pdf");
    }

    private static async Task<IResult> ListarAsync(HttpContext http, ConsultarOrdenes consulta, CancellationToken ct)
    {
        var estado = ParametrosDeConsulta.Texto(http, "estado");
        var orden = ParametrosDeConsulta.Texto(http, "orden") ?? "-creadoEn";
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente) || !ParametrosDeConsulta.TryGuid(http, "unidadId", out var unidad) || !ParametrosDeConsulta.TryGuid(http, "tecnicoId", out var tecnico)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta) || !ParametrosDeConsulta.TryBooleano(http, "abiertas", out var abiertas)
            || orden is not ("creadoEn" or "-creadoEn"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // Los enumerados viajan en camelCase (enDiagnostico) y se guardan como en la tabla B (en_diagnostico).
        var guardado = estado is null ? null : EstadosDeOrden.Todos.FirstOrDefault(e => e == estado || EstadosDeOrden.ACamelCase(e) == estado);
        if (estado is not null && guardado is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeOrdenes(ParametrosDeConsulta.Texto(http, "q"), guardado, abiertas, cliente, unidad, desde, hasta, orden == "creadoEn", tecnico);
        return RespuestasApi.Json(await consulta.ListarAsync(filtro, pagina, ct));
    }
}
