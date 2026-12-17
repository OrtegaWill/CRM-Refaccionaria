using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeAltaDePc(string? Nombre, string? Tipo);

/// <summary>
/// Alta de PC y «otro código» en el portal central (IT-693; SPEC-SYN-003 §6 y §8.3; enmienda de PCs, Alta y fila C), con
/// <c>syn.dispositivo.administrar</c> y repitiendo el segundo factor (crean una credencial): <c>POST /sucursales/{id}/pcs</c> con
/// <c>Idempotency-Key</c> UUID obligatoria y <c>POST /pcs/{id}/codigo</c> → 202 <c>{ dispositivoId, codigo, venceEn, orden }</c>. Toda respuesta lleva
/// <c>Cache-Control: no-store</c>: el código se muestra una sola vez. NO usa el filtro de idempotencia general, que guardaría la respuesta con el código:
/// la clave repetida responde 409 <c>syn.pc.alta_repetida</c> con el <c>dispositivoId</c>.
/// </summary>
public static class RutasDeAltaDePcDelPortal
{
    private const string PermisoDePcs = PermisosDeSincronizacion.DispositivoAdministrar;
    private const string EncabezadoDeClave = "Idempotency-Key";
    private const int LimiteDeCuerpo = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/sucursales/{id:guid}/pcs", AltaAsync).WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapPost("/pcs/{id:guid}/codigo", OtroCodigoAsync).WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
    }

    private static AltaDePcDelPortal Caso(IConexionOperacion operacion, EmitirOrden emitir, NombresDePc nombres, IReloj reloj, IGeneradorIdentificador identificadores) =>
        new(operacion, emitir, nombres, reloj, identificadores);

    private static async Task<IResult> AltaAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, EmitirOrden emitir, NombresDePc nombres,
        IReloj reloj, IGeneradorIdentificador identificadores, CancellationToken ct)
    {
        SinCache(http);
        var sesion = AlcanceDePcsDelPortal.Sesion(actual);
        var alcance = await permisos.EnSucursalAsync(sesion, id, PermisoDePcs, ct);
        if (alcance.Acceso != AccesoDelPortal.Permitido)
        {
            return alcance.Acceso == AccesoDelPortal.SinPermiso
                ? AlcanceDePcsDelPortal.SinPermiso(http)
                : RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal"));
        }

        if (!Guid.TryParse(http.Request.Headers[EncabezadoDeClave].ToString(), out var clave) || clave == Guid.Empty)
        {
            return RespuestasApi.ErrorDeRegla(http, AltaDePcDelPortal.ClaveNoValida());
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeAltaDePc>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await Caso(operacion, emitir, nombres, reloj, identificadores)
            .AltaAsync(new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), id, clave, peticion.Nombre, peticion.Tipo, ct);
        return Respuesta(http, resultado);
    }

    private static async Task<IResult> OtroCodigoAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, EmitirOrden emitir, NombresDePc nombres,
        IReloj reloj, IGeneradorIdentificador identificadores, CancellationToken ct)
    {
        SinCache(http);
        var caso = Caso(operacion, emitir, nombres, reloj, identificadores);
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "PC", PermisoDePcs, http, actual, permisos,
            async s => await consulta.SucursalDePcAsync(s, id, ct) ?? await caso.SucursalDePcPorCrearAsync(s, id, ct), ct);
        return rechazo ?? Respuesta(http, await caso.OtroCodigoAsync(sesion!, sucursalId, id, ct));
    }

    private static void SinCache(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.Pragma = "no-cache";
    }

    /// <summary>202 con el código; la clave repetida es 409 (no termina en un sufijo de conflicto); lo demás, como el resto de las rutas de PCs.</summary>
    private static IResult Respuesta(HttpContext http, Resultado<AltaDePcDto> resultado)
    {
        if (resultado.EsCorrecto)
        {
            var alta = resultado.Valor;
            return RespuestasApi.Json(
                new
                {
                    dispositivoId = alta.DispositivoId,
                    codigo = alta.Codigo,
                    venceEn = alta.VenceEn,
                    orden = new { id = alta.Orden.Id, sucursalId = alta.Orden.SucursalId, tipo = alta.Orden.Tipo, estado = alta.Orden.Estado, venceEn = alta.Orden.VenceEn },
                },
                StatusCodes.Status202Accepted);
        }

        return resultado.Error!.Codigo == ErroresSincronizacion.CodigoAltaRepetida
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, resultado.Error)
            : AlcanceDePcsDelPortal.Error(http, resultado.Error);
    }
}
