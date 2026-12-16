using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDePublicar(string? Ambito, string? Nota, string? HuellaDelBorrador);

internal sealed record PeticionDeRestaurar(string? Nota);

/// <summary>
/// Versiones en el portal central, solo lectura (enmienda de la política de precios E3, E4, E5 «Otras rutas» y E9, DEC-282 y DEC-284; IT-688), bajo
/// <c>/api/v1/portal</c> y con la sesión completa. La organización sale de la sesión y <c>empresaId</c> es un filtro que se cruza con el alcance (nunca lo
/// amplía): de otra organización o inexistente, 404 <c>core.no_existe</c>; visible sin el permiso, 403.
/// <list type="bullet">
/// <item><c>GET /versiones/borrador/diferencias?ambito&amp;empresaId[&amp;pagina&amp;tamano]</c>: <c>syn.version.publicar</c> con alcance de empresa (una
/// asignación de sucursal no basta). El costo solo sale si además se tiene el permiso de costo de la sección, con alcance de empresa.</item>
/// <item><c>GET /versiones?ambito&amp;empresaId</c> y <c>GET /versiones/{numero}/sucursales?ambito&amp;empresaId</c>: <c>syn.version.publicar</c> o
/// <c>syn.estado.consultar</c>; las sucursales listadas son solo las visibles con alguno de los dos (D2).</item>
/// </list>
/// Publicar y restaurar (F2, E5; IT-701), con <c>syn.version.publicar</c> con alcance de empresa y el segundo factor reciente
/// (<see cref="ConfirmacionRecienteDelPortal"/>):
/// <list type="bullet">
/// <item><c>POST /versiones?empresaId</c> <c>{ ambito, nota, huellaDelBorrador }</c>: 201 con la forma de un elemento de <c>GET /versiones</c>; la repetición,
/// 200 con la última; el borrador que cambió, 409 <c>syn.version.borrador_cambio</c>; con faltantes, 422 <c>syn.version.no_publicable</c>.</item>
/// <item><c>POST /versiones/{numero}/restaurar?empresaId&amp;ambito</c> <c>{ nota }</c>: 201, mismo cuerpo (200 si la última ya tiene ese contenido). Un
/// número que no es de la empresa, 404 <c>core.no_existe</c>.</item>
/// </list>
/// </summary>
public static class RutasDeVersionesDelPortal
{
    private const string Publicar = PermisosDeSincronizacion.VersionPublicar;
    private const string Consultar = PermisosDeSincronizacion.EstadoConsultar;
    private const int LimiteDeCuerpo = 8192;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/versiones", ListarAsync);
        grupo.MapGet("/versiones/borrador/diferencias", DiferenciasAsync);
        grupo.MapGet("/versiones/{numero:long}/sucursales", SucursalesAsync);
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/versiones", PublicarAsync).WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapPost("/versiones/{numero:long}/restaurar", RestaurarAsync).WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
    }

    private static Aplicacion.ParametrosDePagina DeSyn(Compartido.Rutas.ParametrosDePagina p) => Aplicacion.ParametrosDePagina.Normalizar(p.Pagina, p.Tamano);

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>La empresa pedida: <c>empresaId</c> o, si falta, la única que alcanza la sesión. Mal formada, 400; sin ninguna, 422.</summary>
    private static IResult? Empresa(HttpContext http, SesionDePortal sesion, out Guid empresaId)
    {
        empresaId = Guid.Empty;
        if (!ParametrosDeConsulta.TryGuid(http, "empresaId", out var pedida))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if ((pedida ?? sesion.EmpresaId) is not { } empresa)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.DatosInvalidos([new DetalleError("empresaId", "Obligatorio: la sesión alcanza varias empresas.")]));
        }

        empresaId = empresa;
        return null;
    }

    private static async Task<IResult> DiferenciasAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarBorradorDeVersion caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        if (Empresa(http, sesion, out var empresaId) is { } invalida)
        {
            return invalida;
        }

        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var alcance = await permisos.EnEmpresaAsync(sesion, empresaId, Publicar, ct);
        switch (alcance.Acceso)
        {
            case AccesoDelPortal.SinPermiso:
                return SinPermiso(http);
            case AccesoDelPortal.NoExiste:
                return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Empresa"));
            default:
                break;
        }

        var ambito = ParametrosDeConsulta.Texto(http, "ambito");
        var costos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permiso in caso.PermisosDeCosto(ambito ?? string.Empty))
        {
            if ((await permisos.EnEmpresaAsync(sesion, alcance.EmpresaId, permiso, ct)).Acceso == AccesoDelPortal.Permitido)
            {
                _ = costos.Add(permiso);
            }
        }

        var resultado = await caso.DiferenciasAsync(alcance.EmpresaId, ambito, costos, DeSyn(pagina), ct);
        if (!resultado.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        var d = resultado.Valor;
        var cuerpo = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ambito"] = d.Ambito,
            ["empresaId"] = alcance.EmpresaId,
            ["huellaDelBorrador"] = d.HuellaDelBorrador,
            ["base"] = d.Base is { } b ? new { numero = b.Numero, publicadaEn = b.PublicadaEn } : null,
            ["secciones"] = d.Secciones.Select(s => new { seccion = s.Seccion, resumen = new { altas = s.Resumen.Altas, cambios = s.Resumen.Cambios, bajas = s.Resumen.Bajas } }).ToList(),
            ["faltantes"] = d.Faltantes,
        };

        // El detalle de cada sección que lo da, bajo su nombre (cat). Nunca pisa un campo del cuerpo.
        foreach (var seccion in d.Secciones.Where(s => s.Detalle is not null))
        {
            _ = cuerpo.TryAdd(seccion.Seccion, seccion.Detalle);
        }

        return RespuestasApi.Json(cuerpo);
    }

    /// <summary>
    /// Quién puede consultar las versiones de la empresa y qué sucursales ve: con alcance de empresa en alguno de los dos permisos, o con alguna sucursal de
    /// esa empresa visible con alguno de ellos. Si no, 403 si la empresa es visible y 404 si no lo es.
    /// </summary>
    private static async Task<(Guid EmpresaId, List<(Guid Id, string Nombre)> Visibles, IResult? Rechazo)> AlcanceDeConsultaAsync(
        HttpContext http, SesionDePortal sesion, Guid empresaId, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var deEmpresa = new[] { await permisos.EnEmpresaAsync(sesion, empresaId, Publicar, ct), await permisos.EnEmpresaAsync(sesion, empresaId, Consultar, ct) };
        var visibles = new List<(Guid Id, string Nombre)>();
        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct().Order())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Consultar, ct);
            if (alcance.Acceso != AccesoDelPortal.Permitido)
            {
                alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Publicar, ct);
            }

            if (alcance.Acceso == AccesoDelPortal.Permitido && alcance.EmpresaId == empresaId)
            {
                visibles.Add((sucursalId, alcance.NombreDeSucursal!));
            }
        }

        if (deEmpresa.Any(a => a.Acceso == AccesoDelPortal.Permitido) || visibles.Count > 0)
        {
            return (empresaId, visibles, null);
        }

        return (empresaId, visibles, deEmpresa.Any(a => a.Acceso == AccesoDelPortal.SinPermiso)
            ? SinPermiso(http)
            : RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Empresa")));
    }

    private static async Task<IResult> ListarAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarBorradorDeVersion caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        if (Empresa(http, sesion, out var empresaId) is { } invalida)
        {
            return invalida;
        }

        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var (empresa, _, rechazo) = await AlcanceDeConsultaAsync(http, sesion, empresaId, permisos, ct);
        return rechazo ?? RespuestasApi.Respuesta(http, await caso.VersionesAsync(empresa, ParametrosDeConsulta.Texto(http, "ambito"), DeSyn(pagina), ct));
    }

    private static async Task<IResult> SucursalesAsync(
        long numero, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarBorradorDeVersion caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        if (Empresa(http, sesion, out var empresaId) is { } invalida)
        {
            return invalida;
        }

        var (empresa, visibles, rechazo) = await AlcanceDeConsultaAsync(http, sesion, empresaId, permisos, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var ambito = ParametrosDeConsulta.Texto(http, "ambito");
        var resultado = await caso.SucursalesAsync(empresa, ambito, numero, [.. visibles.Select(v => v.Id)], ct);
        if (!resultado.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        var nombres = visibles.ToDictionary(v => v.Id, v => v.Nombre);
        return RespuestasApi.Json(new
        {
            ambito,
            numero,
            elementos = resultado.Valor.Select(v => new
            {
                sucursalId = v.SucursalId,
                nombre = nombres[v.SucursalId],
                estado = v.Estado,
                motivo = v.Motivo,
                actualizadoEn = v.ActualizadoEn,
            }),
        });
    }

    /// <summary>La empresa pedida con <c>syn.version.publicar</c> y alcance de empresa (una asignación de sucursal no basta): la sesión del caso de uso, o el rechazo.</summary>
    private static async Task<(SesionDelPortal? Sesion, IResult? Rechazo)> AlcanceDePublicarAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        if (Empresa(http, sesion, out var empresaId) is { } invalida)
        {
            return (null, invalida);
        }

        var alcance = await permisos.EnEmpresaAsync(sesion, empresaId, Publicar, ct);
        return alcance.Acceso switch
        {
            AccesoDelPortal.Permitido => (new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), null),
            AccesoDelPortal.SinPermiso => (null, SinPermiso(http)),
            _ => (null, RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Empresa"))),
        };
    }

    /// <summary>
    /// 201 si se creó un número, 200 si ya estaba; el borrador que cambió, 409 explícito (<c>RespuestasApi</c> lo daría como 422); una versión que no es de
    /// la empresa, 404 <c>core.no_existe</c>, como todo lo ajeno en el portal.
    /// </summary>
    private static IResult Responder(HttpContext http, Resultado<PublicacionDelPortal> resultado)
    {
        if (resultado.EsCorrecto)
        {
            return RespuestasApi.Json(resultado.Valor.Version, resultado.Valor.Creada ? StatusCodes.Status201Created : StatusCodes.Status200OK);
        }

        return resultado.Error!.Codigo switch
        {
            PublicarVersion.CodigoBorradorCambio => RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, resultado.Error),
            ErroresSincronizacion.CodigoVersionNoExiste => RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Versión")),
            _ => RespuestasApi.ErrorDeRegla(http, resultado.Error),
        };
    }

    private static async Task<IResult> PublicarAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, PublicarVersion caso, CancellationToken ct)
    {
        var (sesion, rechazo) = await AlcanceDePublicarAsync(http, actual, permisos, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDePublicar>(http, ct);
        return peticion is null
            ? RespuestasApi.PeticionMalFormada(http)
            : Responder(http, await caso.EjecutarAsync(sesion!, peticion.Ambito, peticion.Nota, peticion.HuellaDelBorrador, ct));
    }

    private static async Task<IResult> RestaurarAsync(
        long numero, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, PublicarVersion caso, CancellationToken ct)
    {
        var (sesion, rechazo) = await AlcanceDePublicarAsync(http, actual, permisos, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeRestaurar>(http, ct);
        return peticion is null
            ? RespuestasApi.PeticionMalFormada(http)
            : Responder(http, await caso.RestaurarDesdeElPortalAsync(sesion!, ParametrosDeConsulta.Texto(http, "ambito"), numero, peticion.Nota, ct));
    }
}
