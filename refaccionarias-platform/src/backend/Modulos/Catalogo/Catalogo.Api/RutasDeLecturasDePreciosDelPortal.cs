using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>
/// Lecturas del portal central: precios de sucursal conocidos por eventos (y los fuera de política), listas de precios y categorías (SPEC-CAT-002 §5 «Desde el
/// portal central» y §6, DV2-10 y DV2-12; SPEC-SYN-003 §6; enmienda E8; IT-703). Solo lectura, con <c>cat.precio.consultar</c>, nunca costo. La empresa y la
/// sucursal se cruzan con el alcance de la sesión del portal (<see cref="IPermisosDelPortal"/>): lo ajeno o inexistente responde 404 <c>core.no_existe</c>;
/// lo visible sin el permiso, 403. <c>empresaId</c> nunca acepta por sí sola una sucursal: solo filtra. El anfitrión central aplica el filtro de sesión completa.
/// </summary>
public static class RutasDeLecturasDePreciosDelPortal
{
    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/cat/precios-sucursal", PreciosAsync);
        grupo.MapGet("/cat/listas-precio", ListasAsync);
        grupo.MapGet("/cat/categorias", CategoriasAsync);
    }

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    private static async Task<IResult> PreciosAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ComandosSql sql, IReloj reloj, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "empresaId", out var empresaId)
            || !ParametrosDeConsulta.TryGuid(http, "sucursalId", out var sucursalId) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var conceptoId)
            || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var listaId) || !ParametrosDeConsulta.TryBooleano(http, "fueraDePolitica", out var fuera))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (sucursalId is not { } sucursal)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.DatoInvalido("sucursalId", "Es obligatoria."));
        }

        var alcance = await permisos.EnSucursalAsync(Sesion(actual), sucursal, PermisosDeCatalogo.PrecioConsultar, ct);
        if (alcance.Acceso == AccesoDelPortal.NoExiste || (empresaId is { } empresa && empresa != alcance.EmpresaId))
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.NoExiste("Sucursal"));
        }

        if (alcance.Acceso != AccesoDelPortal.Permitido)
        {
            return SinPermiso(http);
        }

        return fuera == true
            ? RespuestasApi.Json(await PreciosDeSucursalEnElCentral.FueraDePoliticaAsync(sql, reloj, alcance.EmpresaId, sucursal, pagina, ct))
            : RespuestasApi.Json(await PreciosDeSucursalEnElCentral.ListarAsync(sql, reloj, alcance.EmpresaId, sucursal, conceptoId, listaId, pagina, ct));
    }

    private static Task<IResult> ListasAsync(HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ComandosSql sql, CancellationToken ct) =>
        DeEmpresaAsync(http, actual, permisos, async e => RespuestasApi.Json(await PreciosDeSucursalEnElCentral.ListasAsync(sql, e, ct)), ct);

    private static Task<IResult> CategoriasAsync(HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ComandosSql sql, CancellationToken ct) =>
        DeEmpresaAsync(http, actual, permisos, async e => RespuestasApi.Json(await PreciosDeSucursalEnElCentral.CategoriasAsync(sql, e, ct)), ct);

    /// <summary>
    /// Nombres de una empresa: <c>empresaId</c> (o la única empresa de la sesión) cruzada con el alcance. Basta el permiso con alcance de empresa o en alguna de
    /// las sucursales visibles de esa empresa (el gerente de sucursal consulta los nombres de su empresa, N1).
    /// </summary>
    private static async Task<IResult> DeEmpresaAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, Func<Guid, Task<IResult>> responder, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "empresaId", out var empresaId))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var sesion = Sesion(actual);
        if ((empresaId ?? sesion.EmpresaId) is not { } empresa)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.DatoInvalido("empresaId", "Es obligatoria."));
        }

        var alcance = await permisos.EnEmpresaAsync(sesion, empresa, PermisosDeCatalogo.PrecioConsultar, ct);
        if (alcance.Acceso == AccesoDelPortal.NoExiste)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.NoExiste("Empresa"));
        }

        if (alcance.Acceso == AccesoDelPortal.Permitido)
        {
            return await responder(empresa);
        }

        foreach (var sucursal in sesion.SucursalesPermitidas.Distinct())
        {
            var deSucursal = await permisos.EnSucursalAsync(sesion, sucursal, PermisosDeCatalogo.PrecioConsultar, ct);
            if (deSucursal.Acceso == AccesoDelPortal.Permitido && deSucursal.EmpresaId == empresa)
            {
                return await responder(empresa);
            }
        }

        return SinPermiso(http);
    }
}
