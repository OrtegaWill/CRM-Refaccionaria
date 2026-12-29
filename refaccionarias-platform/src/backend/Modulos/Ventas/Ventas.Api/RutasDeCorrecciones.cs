using System.Globalization;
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

/// <summary>Cuerpo de <c>POST /ven/documentos/{id}/cancelar</c> (SPEC-VEN-003 §5.1). No acepta empresa, sucursal, usuario ni turno: salen de la sesión.</summary>
public sealed record CancelarVentaPeticion(Guid CancelacionId, Guid? MotivoId, string? Observaciones, Guid? AutorizacionId, int? Version);

/// <summary>Una línea de <c>POST /ven/devoluciones</c>. <c>destino</c> viaja como texto: <c>vendible</c>, <c>noVendible</c> o <c>noReingresa</c>.</summary>
public sealed record LineaADevolverPeticion(Guid LineaId, decimal Cantidad, string? Destino, Guid? AlmacenId);

/// <summary>Cuerpo de <c>POST /ven/devoluciones/calcular</c>.</summary>
public sealed record CalcularDevolucionCuerpo(Guid DocumentoId, IReadOnlyList<LineaADevolverPeticion>? Lineas, string? Resolucion);

/// <summary>Cuerpo de <c>POST /ven/devoluciones</c>.</summary>
public sealed record RegistrarDevolucionPeticion(
    Guid DevolucionId, Guid DocumentoId, IReadOnlyList<LineaADevolverPeticion>? Lineas, string? Resolucion, Guid? MotivoId, string? Observaciones, IReadOnlyList<Guid>? AutorizacionIds, int? Version);

/// <summary>
/// Rutas de VEN de cancelaciones y devoluciones sin dinero de caja (SPEC-VEN-003 §5.1; IT-050 parte 1). Leen, llaman al caso de uso y responden; sin reglas. Lo que mueve dinero de caja
/// es de <c>POST /pos/reembolsos</c> (parte 2). Sin <c>PUT</c>, <c>PATCH</c> ni <c>DELETE</c> (BR-CORE-005).
/// </summary>
internal static class RutasDeCorrecciones
{
    private const string ConsultarVentas = "rep.ventas.consultar";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapPost("/documentos/{id:guid}/cancelar", CancelarAsync).ConPermiso(PermisosDeVentas.VentaCancelar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapPost("/documentos/{id:guid}/aplicar-saldo-favor", AplicarSaldoFavorAsync).ConPermiso(PermisosDeVentas.VentaCrear).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapPost("/devoluciones/calcular", CalcularAsync).ConPermiso(PermisosDeVentas.DevolucionRegistrar).WithMetadata(limite);
        grupo.MapPost("/devoluciones", RegistrarAsync).ConPermiso(PermisosDeVentas.DevolucionRegistrar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapGet("/devoluciones", ListarAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/devoluciones/{id:guid}", ObtenerAsync).ConSesion().LecturaHistorica();
    }

    private static IResult Falla(HttpContext http, ErrorRegla error) =>
        error.Codigo is ErroresVentas.CancelacionYaRegistrada or ErroresVentas.DevolucionYaRegistrada or ErroresVentas.AplicacionYaRegistrada
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error)
            : RespuestasApi.ErrorDeRegla(http, error);

    private static ResolucionDeDevolucion? Resolucion(string? texto) => texto switch
    {
        "reembolso" => ResolucionDeDevolucion.Reembolso,
        "saldoFavor" => ResolucionDeDevolucion.SaldoFavor,
        _ => null,
    };

    /// <summary>Verdadero si todos los destinos son válidos; el resultado trae las líneas del contrato.</summary>
    private static bool TryLineas(IReadOnlyList<LineaADevolverPeticion>? lineas, out List<LineaADevolver> resultado, out ErrorRegla? error)
    {
        resultado = [];
        error = null;
        var malos = new List<DetalleError>();
        for (var i = 0; i < (lineas?.Count ?? 0); i++)
        {
            var l = lineas![i];
            DestinoDeDevolucion? destino = l.Destino switch
            {
                null => null,
                "vendible" => DestinoDeDevolucion.Vendible,
                "noVendible" => DestinoDeDevolucion.NoVendible,
                "noReingresa" => DestinoDeDevolucion.NoReingresa,
                _ => null,
            };
            if (l.Destino is not null && destino is null)
            {
                malos.Add(new DetalleError($"lineas[{i}].destino", "Solo admite vendible, noVendible o noReingresa."));
            }

            resultado.Add(new LineaADevolver(l.LineaId, l.Cantidad, destino, l.AlmacenId));
        }

        if (malos.Count > 0)
        {
            error = ErroresVentas.DatosInvalidos(malos);
        }

        return error is null;
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IConexionOperacion operacion, ICancelacionDeVentas cancelacion, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CancelarVentaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.Version is not { } version)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("version", "Es obligatoria: la del documento que se consultó."));
        }

        var comando = new CancelarVentaComando(id, peticion.CancelacionId, peticion.MotivoId ?? Guid.Empty, peticion.Observaciones, peticion.AutorizacionId, version, 0m, null);
        // Esta ruta es la dueña de la transacción (o el filtro de idempotencia): ante un interbloqueo repite todo, sin SAVEPOINT.
        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "ven.documento.cancelar", (_, c) => operacion.EjecutarAsync(x => cancelacion.CancelarAsync(comando, x), c), null, ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> AplicarSaldoFavorAsync(Guid id, HttpContext http, IConexionOperacion operacion, AplicarSaldoFavor aplicacion, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AplicarSaldoFavorPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "ven.documento.aplicar_saldo_favor", (_, c) => operacion.EjecutarAsync(x => aplicacion.AplicarAsync(id, peticion, x), c), null, ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> CalcularAsync(HttpContext http, IDevolucionDeVentas devoluciones, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CalcularDevolucionCuerpo>(http, ct);
        if (peticion is null || Resolucion(peticion.Resolucion) is not { } resolucion)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (!TryLineas(peticion.Lineas, out var lineas, out var error))
        {
            return RespuestasApi.ErrorDeRegla(http, error!);
        }

        return RespuestasApi.Respuesta(http, await devoluciones.CalcularAsync(new CalcularDevolucionPeticion(peticion.DocumentoId, lineas, resolucion), ct));
    }

    private static async Task<IResult> RegistrarAsync(
        HttpContext http, IConexionOperacion operacion, IDevolucionDeVentas devoluciones, ConsultarDevoluciones consulta, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<RegistrarDevolucionPeticion>(http, ct);
        if (peticion is null || Resolucion(peticion.Resolucion) is not { } resolucion)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.Version is not { } version)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("version", "Es obligatoria: la del documento que se consultó."));
        }

        if (!TryLineas(peticion.Lineas, out var lineas, out var error))
        {
            return RespuestasApi.ErrorDeRegla(http, error!);
        }

        var comando = new RegistrarDevolucionComando(
            peticion.DevolucionId, peticion.DocumentoId, lineas, resolucion, peticion.MotivoId ?? Guid.Empty, peticion.Observaciones, peticion.AutorizacionIds, version, 0m, null);
        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "ven.devolucion.registrar", (_, c) => operacion.EjecutarAsync(x => devoluciones.RegistrarAsync(comando, x), c), null, ct);
        if (!resultado.EsCorrecto)
        {
            return Falla(http, resultado.Error!);
        }

        return RespuestasApi.Creado($"/api/v1/ven/devoluciones/{resultado.Valor.Id}", resultado.Valor);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IPermisos permisos, ConsultarDevoluciones consulta, CancellationToken ct)
    {
        var concedidos = await permisos.DeLaSesionAsync(ct);
        if (!concedidos.Tiene(PermisosDeVentas.DevolucionRegistrar) && !concedidos.Tiene(ConsultarVentas))
        {
            return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, ErroresVentas.PermisoDenegado(PermisosDeVentas.DevolucionRegistrar));
        }

        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "documentoId", out var documento) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // Una fecha sin hora es el día completo en la zona de la sucursal; con hora, el instante tal cual.
        var diaDesde = SoloDia(ParametrosDeConsulta.Texto(http, "desde"));
        var diaHasta = SoloDia(ParametrosDeConsulta.Texto(http, "hasta"));
        var filtro = new FiltroDeDevoluciones(
            documento, ParametrosDeConsulta.Texto(http, "folio"), cliente, diaDesde is null ? desde : null, diaHasta is null ? hasta : null, diaDesde, diaHasta);
        return RespuestasApi.Json(await consulta.ListarAsync(filtro, pagina, ct));
    }

    /// <summary>El día, si el parámetro viene como <c>yyyy-MM-dd</c> sin hora; nulo si trae hora o no viene.</summary>
    internal static DateOnly? SoloDia(string? texto) =>
        DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : null;

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, IPermisos permisos, ConsultarDevoluciones consulta, CancellationToken ct)
    {
        var concedidos = await permisos.DeLaSesionAsync(ct);
        if (!concedidos.Tiene(PermisosDeVentas.DevolucionRegistrar) && !concedidos.Tiene(ConsultarVentas))
        {
            return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, ErroresVentas.PermisoDenegado(PermisosDeVentas.DevolucionRegistrar));
        }

        var devolucion = await consulta.ObtenerAsync(id, ct);
        return devolucion is null ? RespuestasApi.ErrorDeRegla(http, ErroresVentas.NoExiste("La devolución")) : RespuestasApi.Json(devolucion);
    }
}
