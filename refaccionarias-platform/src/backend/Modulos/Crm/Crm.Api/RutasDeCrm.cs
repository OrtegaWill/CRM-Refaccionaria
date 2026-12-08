using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Aplicacion;
using Plataforma.Crm.Contratos;

namespace Plataforma.Crm.Api;

/// <summary>
/// Rutas de CRM (SPEC-CRM-001 §6.1 punto 5). Escribir exige <c>crm.actividad.registrar</c>; leer, uno de los dos permisos (el caso de uso lo comprueba). Toda escritura es idempotente, ninguna
/// ruta acepta empresa ni sucursal, no existe <c>DELETE</c> y todas responden <c>Cache-Control: no-store</c> (los textos son datos personales).
/// </summary>
internal static class RutasDeCrm
{
    public static void Mapear(IEndpointRouteBuilder raiz)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var grupo = raiz.MapGroup(string.Empty).AddEndpointFilter(async (contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return await siguiente(contexto);
        });
        const string Registrar = PermisosDeCrm.ActividadRegistrar;

        grupo.MapPost("/interacciones", async (HttpContext http, IContextoOperacion c, AdministrarInteracciones caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeInteraccion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.RegistrarAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/crm/interacciones/{r.Valor.Interaccion.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Registrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/interacciones", async (HttpContext http, IContextoOperacion c, AdministrarInteracciones caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero) || tercero is null
                || !ParametrosDeConsulta.TryGuid(http, "relacionadoId", out var relacionado) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde)
                || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeInteracciones(tercero.Value, ParametrosDeConsulta.Texto(http, "tipo"), relacionado, desde, hasta), pagina, ct));
        }).ConSesion().LecturaHistorica();

        grupo.MapGet("/interacciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarInteracciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();

        grupo.MapPost("/tareas", async (HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeTarea>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/crm/tareas/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Registrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/tareas", async (HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "responsableId", out var responsable)
                || !ParametrosDeConsulta.TryBooleano(http, "sinResponsable", out var sin) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var filtro = new FiltroDeTareas(ParametrosDeConsulta.Texto(http, "alcance"), responsable, sin, ParametrosDeConsulta.Texto(http, "estado"), ParametrosDeConsulta.Texto(http, "vencimiento"), tercero);
            return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, filtro, pagina, ct));
        }).ConSesion().LecturaHistorica();

        grupo.MapGet("/tareas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();

        grupo.MapPut("/tareas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
        {
            var (p, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeCorreccion>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CorregirAsync(c.SesionRequerida, id, p with { Presentes = campos }, ct));
        }).ConPermiso(Registrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/tareas/{id:guid}/reasignar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeReasignacion>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ReasignarAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Registrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/tareas/{id:guid}/cerrar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeCierre>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CerrarAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Registrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/responsables", async (HttpContext http, IContextoOperacion c, AdministrarTareas caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var pagina)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ListarResponsablesAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "q"), pagina, ct))).ConPermiso(Registrar);

        grupo.MapGet("/pendientes", async (HttpContext http, IContextoOperacion c, ConsultarPendientes caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, ct))).ConSesion();

        grupo.MapGet("/seguimiento", async (HttpContext http, IContextoOperacion c, ConsultarSeguimiento caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "responsableId", out var responsable) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var filtro = new FiltroDeSeguimientoCrm(ParametrosDeConsulta.Texto(http, "tipo"), ParametrosDeConsulta.Texto(http, "vista"), responsable, tercero);
            return RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, filtro, pagina, ct));
        }).ConSesion().LecturaHistorica();

        grupo.MapGet("/indicadores", async (HttpContext http, IContextoOperacion c, ConsultarIndicadores caso, CancellationToken ct) =>
        {
            if (!TryLeerDia(http, "desde", out var desde) || !TryLeerDia(http, "hasta", out var hasta))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            if (!ParametrosDeConsulta.TryEntero(http, "diasSinCompra", out var dias) || !RespuestasApi.TryLeerPagina(http, out var pagina))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, desde, hasta, dias, pagina, ct));
        }).ConPermiso(PermisosDeCrm.ActividadConsultarTodas);

        grupo.MapGet("/embudo", async (HttpContext http, IContextoOperacion c, ConsultarEmbudo caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, ct))).ConSesion();

        MapearEtapas(grupo, limite);
        MapearOportunidades(grupo, limite);
        MapearProspectos(grupo, limite);
        MapearSegmentos(grupo, limite);
    }

    private static void MapearSegmentos(RouteGroupBuilder grupo, RequestSizeLimitAttribute limite)
    {
        const string administrar = PermisosDeCrm.OportunidadAdministrar;
        grupo.MapGet("/segmentos", async (HttpContext http, IContextoOperacion c, AdministrarSegmentos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, pagina, ct)))
            .ConPermiso(administrar);

        grupo.MapGet("/segmentos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarSegmentos caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(administrar);

        grupo.MapPost("/segmentos", async (HttpContext http, IContextoOperacion c, AdministrarSegmentos caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeSegmento>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/crm/segmentos/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(administrar).Idempotente().WithMetadata(limite);

        grupo.MapPut("/segmentos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarSegmentos caso, CancellationToken ct) =>
        {
            var (p, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeCambioDeSegmento>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CambiarAsync(c.SesionRequerida, id, p with { Presentes = campos }, ct));
        }).ConPermiso(administrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/segmentos/{id:guid}/terceros", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarTercerosDeSegmento caso, CancellationToken ct) =>
        {
            if (!ParametrosDeConsulta.TryEntero(http, "diasSinCompra", out var dias) || !RespuestasApi.TryLeerPagina(http, out var pagina))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, id, dias, pagina, ct));
        }).ConPermiso(administrar);
    }

    private static void MapearEtapas(RouteGroupBuilder grupo, RequestSizeLimitAttribute limite)
    {
        grupo.MapGet("/etapas", async (HttpContext http, IContextoOperacion c, AdministrarEtapas caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeEtapas(activa, ParametrosDeConsulta.Texto(http, "tipo")), pagina, ct));
        }).ConSesion();

        grupo.MapPost("/etapas", async (HttpContext http, IContextoOperacion c, AdministrarEtapas caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeEtapa>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/crm/etapas/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(PermisosDeCrm.EtapaAdministrar).Idempotente().WithMetadata(limite);

        grupo.MapPut("/etapas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarEtapas caso, CancellationToken ct) =>
        {
            var (p, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeCambioDeEtapa>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CambiarAsync(c.SesionRequerida, id, p with { Presentes = campos }, ct));
        }).ConPermiso(PermisosDeCrm.EtapaAdministrar).Idempotente().WithMetadata(limite);
    }

    private static void MapearOportunidades(RouteGroupBuilder grupo, RequestSizeLimitAttribute limite)
    {
        const string Administrar = PermisosDeCrm.OportunidadAdministrar;

        grupo.MapPost("/oportunidades", async (HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeOportunidad>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/crm/oportunidades/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/oportunidades", async (HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "etapaId", out var etapa) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeOportunidades(ParametrosDeConsulta.Texto(http, "estado"), etapa, tercero), pagina, ct));
        }).ConSesion().LecturaHistorica();

        grupo.MapGet("/oportunidades/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();

        grupo.MapPut("/oportunidades/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
        {
            var (p, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeCorreccionDeOportunidad>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CorregirAsync(c.SesionRequerida, id, p with { Presentes = campos }, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/oportunidades/{id:guid}/avanzar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeAvance>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.AvanzarAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/oportunidades/{id:guid}/ganar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeGanar>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GanarAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/oportunidades/{id:guid}/perder", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarOportunidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDePerdida>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.PerderAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
    }

    private static void MapearProspectos(RouteGroupBuilder grupo, RequestSizeLimitAttribute limite)
    {
        const string Administrar = PermisosDeCrm.OportunidadAdministrar;

        grupo.MapPost("/prospectos", async (HttpContext http, IContextoOperacion c, AdministrarProspectos caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeProspecto>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/crm/prospectos/{r.Valor.Tercero.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/prospectos", async (HttpContext http, IContextoOperacion c, AdministrarProspectos caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "convertido", out var convertido))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeProspectos(convertido), pagina, ct));
        }).ConSesion();

        grupo.MapGet("/prospectos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarProspectos caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();

        grupo.MapPut("/prospectos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarProspectos caso, CancellationToken ct) =>
        {
            var (p, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeCorreccionDeProspecto>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CorregirAsync(c.SesionRequerida, id, p with { Presentes = campos }, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/prospectos/{id:guid}/convertir", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarProspectos caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ConvertirAsync(c.SesionRequerida, id, ct))).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
    }

    /// <summary>Una fecha de calendario <c>AAAA-MM-DD</c>; ausente es válido (la regla de obligatoria la aplica el caso de uso con un 422), ilegible no.</summary>
    private static bool TryLeerDia(HttpContext http, string nombre, out DateOnly? valor)
    {
        valor = null;
        var texto = ParametrosDeConsulta.Texto(http, nombre);
        if (texto is null)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d))
        {
            return false;
        }

        valor = d;
        return true;
    }
}
