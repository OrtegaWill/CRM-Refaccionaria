using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>
/// Conceptos, historial y equivalencias (SPEC-CAT-001 §5.1). La empresa sale de la sesión: ninguna ruta ni cuerpo acepta <c>empresaId</c> ni
/// <c>sucursalId</c>. No hay <c>DELETE</c> de concepto (BR-CAT-004): una ruta que no existe para el método responde 405.
/// </summary>
internal static class RutasDeConceptos
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeCatalogo.ProductoConsultar;
        const string Administrar = PermisosDeCatalogo.ProductoAdministrar;

        grupo.MapGet("/conceptos", ListarAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/conceptos/{id:guid}", (Guid id, HttpContext http, IContextoOperacion contexto, ConsultarConceptos caso, CancellationToken ct) => Obtener(id, http, contexto, caso, ct)).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/conceptos", CrearAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        // SPEC-CAT-003: a propósito sin EscrituraDelCentral (crea y marca «por revisar»; no edita lo del central).
        grupo.MapPost("/conceptos/alta-urgente", AltaUrgenteAsync).ConPermiso(PermisosDeCatalogo.ProductoAltaUrgente).Idempotente().WithMetadata(limite);
        grupo.MapPut("/conceptos/{id:guid}", EditarAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPost("/conceptos/{id:guid}/desactivar", DesactivarAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPost("/conceptos/{id:guid}/reactivar", ReactivarAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapGet("/conceptos/{id:guid}/historial", HistorialAsync).ConPermiso(Consultar).LecturaHistorica();

        grupo.MapGet("/conceptos/{id:guid}/equivalencias", ListarEquivalenciasAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/conceptos/{id:guid}/equivalencias", CrearEquivalenciaAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/conceptos/{id:guid}/equivalencias/{equivalenciaId:guid}", EditarEquivalenciaAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        grupo.MapGet("/margenes-minimos", ListarMargenesAsync).ConPermiso(PermisosDeCatalogo.CostoConsultar);
        // Vale para toda la empresa (DEC-209, H2): además del costo, que comprueba el caso de uso, exige administrar precios con alcance de empresa.
        grupo.MapPut("/margenes-minimos", FijarMargenAsync).ConPermiso(PermisosDeCatalogo.PrecioAdministrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, ConsultarConceptos caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria) || !ParametrosDeConsulta.TryGuid(http, "marcaId", out var marca))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeConceptos(
            ParametrosDeConsulta.Texto(http, "q"), ParametrosDeConsulta.Texto(http, "tipo"), ParametrosDeConsulta.Texto(http, "estado"), categoria, marca, ParametrosDeConsulta.Texto(http, "codigo"), ParametrosDeConsulta.Texto(http, "revision"));
        return RespuestasApi.Respuesta(http, await caso.ListarAsync(contexto.SesionRequerida, filtro, pagina, ct));
    }

    private static async Task<IResult> Obtener(Guid id, HttpContext http, IContextoOperacion contexto, ConsultarConceptos caso, CancellationToken ct) =>
        RespuestasApi.Respuesta(http, await caso.ObtenerAsync(contexto.SesionRequerida, id, ct));

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, AdministrarConceptos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeConcepto>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(contexto.SesionRequerida, peticion, ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/cat/conceptos/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> AltaUrgenteAsync(HttpContext http, IContextoOperacion contexto, AltaUrgenteDeConceptos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeAltaUrgente>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(contexto.SesionRequerida, peticion, ct);
        if (resultado.EsCorrecto)
        {
            return RespuestasApi.Creado($"/api/v1/cat/conceptos/{resultado.Valor.Id}", resultado.Valor);
        }

        // SPEC-CAT-003 §5: en esta ruta, lo repetido y la falta de enlace son 409.
        var error = resultado.Error!;
        return error.Codigo is ErroresCatalogo.CodigoConceptoCodigoRepetido or ErroresCatalogo.CodigoCodigoRepetido or ErroresCatalogo.CodigoAltaUrgenteSinCentral
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error)
            : RespuestasApi.ErrorDeRegla(http, error);
    }

    private static async Task<IResult> EditarAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarConceptos caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeConcepto>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(contexto.SesionRequerida, id, peticion with { Presentes = campos }, ct));
    }

    private static async Task<IResult> DesactivarAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarConceptos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CambioDeEstadoDeConcepto>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.DesactivarAsync(contexto.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> ReactivarAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarConceptos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CambioDeEstadoDeConcepto>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ReactivarAsync(contexto.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> HistorialAsync(Guid id, HttpContext http, IContextoOperacion contexto, ConsultarConceptos caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.HistorialAsync(contexto.SesionRequerida, id, desde, hasta, ParametrosDeConsulta.Texto(http, "tipo"), pagina, ct));
    }

    private static async Task<IResult> ListarEquivalenciasAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarEquivalencias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(contexto.SesionRequerida, id, activa, pagina, ct));
    }

    private static async Task<IResult> CrearEquivalenciaAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarEquivalencias caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeEquivalencia>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(contexto.SesionRequerida, id, peticion, ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/cat/conceptos/{id}/equivalencias", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarEquivalenciaAsync(Guid id, Guid equivalenciaId, HttpContext http, IContextoOperacion contexto, AdministrarEquivalencias caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeEquivalencia>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(contexto.SesionRequerida, id, equivalenciaId, peticion, ct));
    }

    private static async Task<IResult> ListarMargenesAsync(HttpContext http, IContextoOperacion contexto, AdministrarMargenes caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarAsync(contexto.SesionRequerida, concepto, categoria, pagina, ct));
    }

    private static async Task<IResult> FijarMargenAsync(HttpContext http, IContextoOperacion contexto, AdministrarMargenes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeMargen>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.FijarAsync(contexto.SesionRequerida, peticion, ct));
    }
}
