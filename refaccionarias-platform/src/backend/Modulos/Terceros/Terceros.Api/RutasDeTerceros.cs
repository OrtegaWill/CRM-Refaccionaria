using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Aplicacion;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Api;

/// <summary>
/// Terceros, roles, duplicados, contactos, direcciones, condiciones y vista única (SPEC-TER-001 §5.1). La empresa sale de la sesión. No existe
/// <c>DELETE</c> de tercero (BR-TER-002): sobre esa ruta, 405.
/// </summary>
internal static class RutasDeTerceros
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeTerceros.TerceroConsultar;
        const string Crear = PermisosDeTerceros.TerceroCrear;
        const string Editar = PermisosDeTerceros.TerceroEditar;

        grupo.MapGet("/terceros", ListarAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/terceros/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarTerceros caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/terceros", CrearAsync).ConPermiso(Crear).Idempotente().WithMetadata(limite);
        grupo.MapPut("/terceros/{id:guid}", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTerceros caso, CancellationToken ct) =>
            CuerpoConCampos(http, (PeticionDeTercero p, IReadOnlySet<string> campos) => caso.EditarAsync(c.SesionRequerida, id, p with { Presentes = campos }, ct), ct)).ConPermiso(Editar).Idempotente().WithMetadata(limite);
        // El permiso depende del rol pedido (DEC-219 H-28 A): lo comprueba el caso de uso.
        grupo.MapPost("/terceros/{id:guid}/roles", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTerceros caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeRol p) => caso.AgregarRolAsync(c.SesionRequerida, id, p, ct)), ct)).ConSesion().Idempotente().WithMetadata(limite);
        grupo.MapDelete("/terceros/{id:guid}/roles/{rol}", async (Guid id, string rol, HttpContext http, IContextoOperacion c, AdministrarTerceros caso, CancellationToken ct) =>
            !ParametrosDeConsulta.TryEntero(http, "version", out var version)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.QuitarRolAsync(c.SesionRequerida, id, rol, version, ct))).ConPermiso(Editar).Idempotente();
        grupo.MapPost("/terceros/{id:guid}/inactivar", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTerceros caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeEstadoDeTercero p) => caso.InactivarAsync(c.SesionRequerida, id, p, ct)), ct)).ConPermiso(PermisosDeTerceros.TerceroInactivar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/terceros/{id:guid}/reactivar", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTerceros caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeEstadoDeTercero p) => caso.ReactivarAsync(c.SesionRequerida, id, p, ct)), ct)).ConPermiso(PermisosDeTerceros.TerceroInactivar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/terceros/{id:guid}/bloquear", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTerceros caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeBloqueo p) => caso.BloquearAsync(c.SesionRequerida, id, p, ct)), ct)).ConPermiso(PermisosDeTerceros.TerceroBloquear).Idempotente().WithMetadata(limite);

        // Duplicados: consulta con POST; no exige Idempotency-Key.
        grupo.MapPost("/terceros/buscar-duplicados", (HttpContext http, IContextoOperacion c, ConsultarTerceros caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeDuplicados p) => caso.BuscarDuplicadosAsync(c.SesionRequerida, p, ct)), ct)).ConPermiso(Crear).WithMetadata(limite);
        grupo.MapGet("/terceros/{id:guid}/duplicados", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarTerceros caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.DuplicadosDeAsync(c.SesionRequerida, id, ct))).ConPermiso(Crear);

        MapearContactosYDirecciones(grupo, limite);

        grupo.MapGet("/terceros/{id:guid}/condiciones", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarCondiciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeTerceros.TerceroCondiciones).LecturaHistorica();
        grupo.MapPut("/terceros/{id:guid}/condiciones", (Guid id, HttpContext http, IContextoOperacion c, AdministrarCondiciones caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeCondiciones p) => caso.ReemplazarAsync(c.SesionRequerida, id, p, ct)), ct)).ConPermiso(PermisosDeTerceros.TerceroCondiciones).Idempotente().WithMetadata(limite);

        grupo.MapGet("/terceros/{id:guid}/historial", HistorialAsync).ConPermiso(Consultar).LecturaHistorica();

        grupo.MapGet("/clasificaciones", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarClasificacionesAsync(c.SesionRequerida, activa, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/clasificaciones", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeClasificacion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearClasificacionAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ter/clasificaciones/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Editar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/clasificaciones/{id:guid}", (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            Cuerpo(http, ((PeticionDeClasificacion p) => caso.EditarClasificacionAsync(c.SesionRequerida, id, p, ct)), ct)).ConPermiso(Editar).Idempotente().WithMetadata(limite);
    }

    private static void MapearContactosYDirecciones(IEndpointRouteBuilder grupo, RequestSizeLimitAttribute limite)
    {
        const string Consultar = PermisosDeTerceros.TerceroConsultar;
        const string Editar = PermisosDeTerceros.TerceroEditar;

        grupo.MapGet("/terceros/{id:guid}/contactos", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ListarContactosAsync(c.SesionRequerida, id, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/terceros/{id:guid}/contactos", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeContacto>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearContactoAsync(c.SesionRequerida, id, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ter/terceros/{id}/contactos", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Editar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/terceros/{id:guid}/contactos/{contactoId:guid}", (Guid id, Guid contactoId, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
            CuerpoConCampos(http, (PeticionDeContacto p, IReadOnlySet<string> campos) => caso.EditarContactoAsync(c.SesionRequerida, id, contactoId, p with { Presentes = campos }, ct), ct)).ConPermiso(Editar).Idempotente().WithMetadata(limite);
        grupo.MapDelete("/terceros/{id:guid}/contactos/{contactoId:guid}", async (Guid id, Guid contactoId, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
        {
            if (!ParametrosDeConsulta.TryEntero(http, "version", out var version))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.EliminarContactoAsync(c.SesionRequerida, id, contactoId, version, ct);
            return r.EsCorrecto ? RespuestasApi.SinContenido() : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Editar).Idempotente();

        grupo.MapGet("/terceros/{id:guid}/direcciones", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ListarDireccionesAsync(c.SesionRequerida, id, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/terceros/{id:guid}/direcciones", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeDireccion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearDireccionAsync(c.SesionRequerida, id, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ter/terceros/{id}/direcciones", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Editar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/terceros/{id:guid}/direcciones/{direccionId:guid}", (Guid id, Guid direccionId, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
            CuerpoConCampos(http, (PeticionDeDireccion p, IReadOnlySet<string> campos) => caso.EditarDireccionAsync(c.SesionRequerida, id, direccionId, p with { Presentes = campos }, ct), ct)).ConPermiso(Editar).Idempotente().WithMetadata(limite);
        grupo.MapDelete("/terceros/{id:guid}/direcciones/{direccionId:guid}", async (Guid id, Guid direccionId, HttpContext http, IContextoOperacion c, AdministrarContactosYDirecciones caso, CancellationToken ct) =>
        {
            if (!ParametrosDeConsulta.TryEntero(http, "version", out var version))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.EliminarDireccionAsync(c.SesionRequerida, id, direccionId, version, ct);
            return r.EsCorrecto ? RespuestasApi.SinContenido() : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Editar).Idempotente();
    }

    /// <summary>Lee el cuerpo, ejecuta el caso de uso y responde 200 con su resultado o el error de regla.</summary>
    private static async Task<IResult> Cuerpo<T, TResultado>(HttpContext http, Func<T, Task<Resultado<TResultado>>> caso, CancellationToken ct)
        where T : class
        where TResultado : notnull
    {
        var peticion = await RespuestasApi.LeerAsync<T>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso(peticion));
    }

    /// <summary>Como <see cref="Cuerpo{T, TResultado}"/>, pero también entrega los campos que trajo el cuerpo (un <c>null</c> explícito borra el dato).</summary>
    private static async Task<IResult> CuerpoConCampos<T, TResultado>(HttpContext http, Func<T, IReadOnlySet<string>, Task<Resultado<TResultado>>> caso, CancellationToken ct)
        where T : class
        where TResultado : notnull
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<T>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso(peticion, campos));
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, ConsultarTerceros caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clasificacionId", out var clasificacion)
            || !ParametrosDeConsulta.TryBooleano(http, "incompleto", out var incompleto) || !ParametrosDeConsulta.TryBooleano(http, "bloqueado", out var bloqueado))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeTerceros(ParametrosDeConsulta.Texto(http, "q"), ParametrosDeConsulta.Texto(http, "rol"), ParametrosDeConsulta.Texto(http, "estado"), clasificacion, incompleto, bloqueado);
        return RespuestasApi.Respuesta(http, await caso.ListarAsync(contexto.SesionRequerida, filtro, pagina, ct));
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, AdministrarTerceros caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeTercero>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(contexto.SesionRequerida, peticion, ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ter/terceros/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> HistorialAsync(Guid id, HttpContext http, IContextoOperacion contexto, ConsultarHistorialDeTercero caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.EjecutarAsync(contexto.SesionRequerida, id, ParametrosDeConsulta.Texto(http, "modulo"), desde, hasta, pagina, ct));
    }
}
