using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

/// <summary>
/// Rutas de SPEC-CORE-002 §5.1: autorizaciones, bitácora, parámetros, catálogos, series, módulos, archivos y respaldo. Las rutas de
/// autorizaciones y archivos exigen solo sesión: el permiso depende de la acción o de la entidad y lo evalúa el caso de uso. La bitácora
/// solo tiene lectura: cualquier otro método responde 405.
/// </summary>
internal static class RutasTransversales
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo);

        // Autorizaciones (§6.1): el permiso es el de la acción de cada solicitud.
        grupo.MapGet("/autorizaciones", ListarAutorizacionesAsync).ConSesion();
        grupo.MapGet("/autorizaciones/{id:guid}", async (Guid id, HttpContext http, ConsultarAutorizaciones caso, CancellationToken ct) =>
            RutasComunes.Respuesta(http, await caso.ObtenerAsync(id, ct))).ConSesion();
        grupo.MapPost("/autorizaciones/{id:guid}/aprobar", (Guid id, HttpContext http, ResolverAutorizacion caso, IConexionOperacion operacion, CancellationToken ct) => ResolverAsync(id, true, http, caso, operacion, ct))
            .ConSesion().WithMetadata(limite);
        grupo.MapPost("/autorizaciones/{id:guid}/rechazar", (Guid id, HttpContext http, ResolverAutorizacion caso, IConexionOperacion operacion, CancellationToken ct) => ResolverAsync(id, false, http, caso, operacion, ct))
            .ConSesion().WithMetadata(limite);

        // Bitácora: solo lectura (BR-CORE-012).
        grupo.MapGet("/bitacora", ConsultarBitacoraAsync).ConPermiso(PermisosDeCore.BitacoraConsultar);

        // Parámetros y catálogos.
        grupo.MapGet("/parametros", ListarParametrosAsync).ConPermiso(PermisosDeCore.ParametroEditar);
        grupo.MapPut("/parametros/{codigo}", EditarParametroAsync).ConPermiso(PermisosDeCore.ParametroEditar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/parametros/{codigo}/opciones", async (string codigo, HttpContext http, ServicioDeParametros caso, CancellationToken ct) =>
        {
            var opciones = await caso.OpcionesDeReferenciaAsync(codigo, http.Request.Query["nivel"].ToString(), ct);
            return opciones.EsCorrecto ? RutasComunes.Json(new { datos = opciones.Valor }) : RutasComunes.ErrorDeRegla(http, opciones.Error!);
        }).ConPermiso(PermisosDeCore.ParametroEditar);
        grupo.MapGet("/tipos-de-motivo", (AdministrarCatalogos caso) => RutasComunes.Json(new { datos = caso.TiposDeMotivo() })).ConSesion();
        grupo.MapGet("/catalogos/{nombre}", ListarCatalogoAsync).ConSesion();
        grupo.MapPost("/catalogos/{nombre}", CrearEnCatalogoAsync).ConPermiso(PermisosDeCore.ParametroEditar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/catalogos/{nombre}/{id:guid}", EditarEnCatalogoAsync).ConPermiso(PermisosDeCore.ParametroEditar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        // Series de folios.
        grupo.MapGet("/series", ListarSeriesAsync).ConPermiso(PermisosDeCore.FolioAdministrar);
        grupo.MapPost("/series", CrearSerieAsync).ConPermiso(PermisosDeCore.FolioAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/series/{id:guid}", EditarSerieAsync).ConPermiso(PermisosDeCore.FolioAdministrar).Idempotente().WithMetadata(limite);

        // Módulos.
        grupo.MapGet("/modulos", async (AdministrarModulos caso, CancellationToken ct) => RutasComunes.Json(await caso.ListarAsync(ct))).ConPermiso(PermisosDeCore.ModuloHabilitar);
        grupo.MapPost("/modulos/{codigo}/habilitar", async (string codigo, HttpContext http, AdministrarModulos caso, CancellationToken ct) =>
            RutasComunes.Respuesta(http, await caso.HabilitarAsync(codigo, ct))).ConPermiso(PermisosDeCore.ModuloHabilitar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/modulos/{codigo}/deshabilitar", async (string codigo, HttpContext http, AdministrarModulos caso, CancellationToken ct) =>
            RutasComunes.Respuesta(http, await caso.DeshabilitarAsync(codigo, ct))).ConPermiso(PermisosDeCore.ModuloHabilitar).Idempotente().WithMetadata(limite);

        // Archivos: el permiso es el de la entidad vinculada.
        grupo.MapPost("/archivos", GuardarArchivoAsync).ConSesion().DisableAntiforgery().WithMetadata(new RequestSizeLimitAttribute(LimiteDeCargaEnBytes));
        grupo.MapGet("/archivos/{id:guid}", LeerArchivoAsync).ConSesion();
        grupo.MapGet("/archivos", ListarArchivosAsync).ConSesion();

        // Respaldo.
        grupo.MapGet("/respaldos/estado", async (ConsultarEstadoDeRespaldo caso, CancellationToken ct) => RutasComunes.Json(await caso.EjecutarAsync(ct)))
            .ConPermiso(PermisosDeCore.RespaldoConsultar);
    }

    /// <summary>Tope de la petición de carga: el tamaño máximo configurable (hasta 100 MB, el máximo del parámetro) más el multiparte.</summary>
    private const long LimiteDeCargaEnBytes = (100L * 1024 * 1024) + (1024 * 1024);

    private static async Task<IResult> ListarAutorizacionesAsync(HttpContext http, ConsultarAutorizaciones caso, CancellationToken ct)
    {
        var estado = http.Request.Query.TryGetValue("estado", out var e) ? e.ToString() : null;
        if (estado is not null and not ("pendiente" or "aprobada" or "rechazada" or "vencida" or "usada") || !RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        return RutasComunes.Json(await caso.ListarAsync(estado, pagina, ct));
    }

    private static async Task<IResult> ResolverAsync(Guid id, bool aprobar, HttpContext http, ResolverAutorizacion caso, IConexionOperacion operacion, CancellationToken ct)
    {
        var cuerpo = new CuerpoDeResolucion(null, null);
        if (http.Request.ContentLength is not (null or 0))
        {
            cuerpo = await RutasComunes.LeerAsync<CuerpoDeResolucion>(http, ct);
            if (cuerpo is null)
            {
                return RutasComunes.PeticionMalFormada(http);
            }
        }

        // Red ante un bloqueo mutuo (IT-1238): el intento revertido no deja nada, tampoco el fallo de credenciales contado. Una solicitud ya resuelta sigue respondiendo 409 (DEC-137).
        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "core.autorizacion.resolver", (_, c) => caso.EjecutarAsync(id, aprobar, cuerpo, c), null, ct);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }

        // Las credenciales del autorizador no valieron: 401 uniforme, sin decir por qué (DEC-085).
        return resultado.Valor.CredencialesNoValidas
            ? RutasComunes.Error(http, StatusCodes.Status401Unauthorized, RutasComunes.TipoAutenticacion, ErroresCore.CredencialesOAccesoNoValidos())
            : RutasComunes.Json(resultado.Valor.Autorizacion!);
    }

    private static async Task<IResult> ConsultarBitacoraAsync(HttpContext http, ConsultarBitacora caso, CancellationToken ct)
    {
        var q = http.Request.Query;
        if (!TryFecha(q, "desde", out var desde) || !TryFecha(q, "hasta", out var hasta) || !TryGuid(q, "usuarioId", out var usuario) || !TryGuid(q, "entidadId", out var entidadId)
            || !RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var consulta = new ConsultaDeBitacora(desde, hasta, usuario, q["entidad"].ToString(), entidadId, q["accion"].ToString(), pagina);
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(consulta, ct));
    }

    private static bool TryFecha(IQueryCollection q, string nombre, out DateTimeOffset? valor)
    {
        valor = null;
        if (!q.TryGetValue(nombre, out var texto) || string.IsNullOrEmpty(texto))
        {
            return true;
        }

        // Un «+» sin codificar llega como espacio; la zona de una fecha ISO nunca lleva espacios.
        var limpio = texto.ToString().Replace(' ', '+');
        if (!DateTimeOffset.TryParse(limpio, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha) || !limpio.Contains('T', StringComparison.Ordinal))
        {
            return false;
        }

        valor = fecha;
        return true;
    }

    private static bool TryGuid(IQueryCollection q, string nombre, out Guid? valor)
    {
        valor = null;
        if (!q.TryGetValue(nombre, out var texto) || string.IsNullOrEmpty(texto))
        {
            return true;
        }

        if (!Guid.TryParse(texto, out var id))
        {
            return false;
        }

        valor = id;
        return true;
    }

    private static async Task<IResult> ListarParametrosAsync(HttpContext http, ServicioDeParametros caso, CancellationToken ct) =>
        RutasComunes.TryLeerPagina(http, out var pagina)
            ? RutasComunes.Json(await caso.ListarAsync(http.Request.Query["modulo"].ToString(), pagina, ct))
            : RutasComunes.PeticionMalFormada(http);

    private static async Task<IResult> EditarParametroAsync(string codigo, HttpContext http, ServicioDeParametros caso, CancellationToken ct)
    {
        var cuerpo = await RutasComunes.LeerAsync<CuerpoDeParametro>(http, ct);
        if (cuerpo is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        // Escritura cerrada (SPEC-SYN-002 §5, IT-511): los parámetros de empresa y de organización son del central; los de sucursal, no.
        if (cuerpo.Nivel?.Trim() is "organizacion" or "empresa" && await DatosDelCentral.CerradaAsync(http, ct))
        {
            return DatosDelCentral.Respuesta(http);
        }

        return RutasComunes.Respuesta(http, await caso.EditarAsync(codigo, cuerpo, ct));
    }

    private static async Task<IResult> ListarCatalogoAsync(string nombre, HttpContext http, AdministrarCatalogos caso, CancellationToken ct)
    {
        bool? activo = null;
        if (http.Request.Query.TryGetValue("activo", out var texto))
        {
            if (!bool.TryParse(texto, out var valor))
            {
                return RutasComunes.PeticionMalFormada(http);
            }

            activo = valor;
        }

        return RutasComunes.TryLeerPagina(http, out var pagina)
            ? RutasComunes.Respuesta(http, await caso.ListarAsync(nombre, activo, pagina, ct))
            : RutasComunes.PeticionMalFormada(http);
    }

    private static async Task<IResult> CrearEnCatalogoAsync(string nombre, HttpContext http, AdministrarCatalogos caso, CancellationToken ct)
    {
        var cuerpo = await RutasComunes.LeerAsync<CuerpoDeCatalogo>(http, ct);
        if (cuerpo is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(nombre, cuerpo, ct);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/catalogos/{nombre}/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarEnCatalogoAsync(string nombre, Guid id, HttpContext http, AdministrarCatalogos caso, CancellationToken ct)
    {
        var cuerpo = await RutasComunes.LeerAsync<CuerpoDeCatalogo>(http, ct);
        return cuerpo?.Version is null ? RutasComunes.PeticionMalFormada(http) : RutasComunes.Respuesta(http, await caso.EditarAsync(nombre, id, cuerpo, ct));
    }

    private static async Task<IResult> ListarSeriesAsync(HttpContext http, AdministrarSeries caso, CancellationToken ct) =>
        RutasComunes.TryLeerPagina(http, out var pagina)
            ? RutasComunes.Json(await caso.ListarAsync(http.Request.Query["tipoDocumento"].ToString(), pagina, ct))
            : RutasComunes.PeticionMalFormada(http);

    private static async Task<IResult> CrearSerieAsync(HttpContext http, AdministrarSeries caso, CancellationToken ct)
    {
        var cuerpo = await RutasComunes.LeerAsync<DatosDeSerieNueva>(http, ct);
        if (cuerpo is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(cuerpo, ct);
        return resultado.EsCorrecto ? RutasComunes.Creado($"/api/v1/core/series/{resultado.Valor.Id}", resultado.Valor) : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarSerieAsync(Guid id, HttpContext http, AdministrarSeries caso, CancellationToken ct)
    {
        var cuerpo = await RutasComunes.LeerAsync<CambioDeSerie>(http, ct);
        return cuerpo?.Version is null ? RutasComunes.PeticionMalFormada(http) : RutasComunes.Respuesta(http, await caso.EditarAsync(id, cuerpo, ct));
    }

    private static async Task<IResult> GuardarArchivoAsync(HttpContext http, AdministrarArchivos caso, CancellationToken ct)
    {
        if (!http.Request.HasFormContentType)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        IFormCollection formulario;
        try
        {
            formulario = await http.Request.ReadFormAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException or IOException)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var archivo = formulario.Files.GetFile("archivo");
        if (archivo is null || !Guid.TryParse(formulario["entidadId"], out var entidadId))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        await using var contenido = archivo.OpenReadStream();
        var resultado = await caso.GuardarAsync(archivo.FileName, archivo.ContentType, contenido, formulario["entidad"].ToString(), entidadId, ct);
        return resultado.EsCorrecto ? RutasComunes.Creado($"/api/v1/core/archivos/{resultado.Valor.Id}", resultado.Valor) : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> LeerArchivoAsync(Guid id, HttpContext http, AdministrarArchivos caso, CancellationToken ct)
    {
        var resultado = await caso.ObtenerAsync(id, ct);
        // El navegador no adivina otro tipo: lo que se descarga es lo que se subió (imagen o PDF) y se baja como adjunto.
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return resultado.EsCorrecto
            ? Results.File(resultado.Valor.RutaFisica, resultado.Valor.Tipo, resultado.Valor.Nombre)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> ListarArchivosAsync(HttpContext http, AdministrarArchivos caso, CancellationToken ct)
    {
        var q = http.Request.Query;
        Guid? entidadId = Guid.TryParse(q["entidadId"], out var g) ? g : null;
        return RutasComunes.Respuesta(http, await caso.ListarAsync(q["entidad"].ToString(), entidadId, ct));
    }
}
