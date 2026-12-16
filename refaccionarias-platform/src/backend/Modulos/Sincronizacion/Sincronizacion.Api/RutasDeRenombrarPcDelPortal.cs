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

internal sealed record PeticionDeRenombrarPc(string? Nombre);

/// <summary>
/// <c>POST /pcs/{id}/renombrar {nombre}</c> en el portal central (SPEC-SYN-003 §6; IT-692): con <c>syn.dispositivo.administrar</c>, sin segundo factor,
/// cuerpo de hasta 1 KB. Responde 202 con la orden; un renombre sin entregar se reemplaza por el nuevo (<see cref="PoliticaDeOrden.Reemplazar"/>).
/// </summary>
public static class RutasDeRenombrarPcDelPortal
{
    private const int LimiteDeCuerpo = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapPost("/pcs/{id:guid}/renombrar", RenombrarAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
    }

    private static async Task<IResult> RenombrarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, EmitirOrden emitir,
        NombresDePc nombres, CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "PC", PermisosDeSincronizacion.DispositivoAdministrar, http, actual, permisos, s => consulta.SucursalDePcAsync(s, id, ct), ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeRenombrarPc>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var nombre = PreviaDeRenombrarPc.Validar(peticion.Nombre);
        if (!nombre.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, nombre.Error!);
        }

        var previa = new PreviaDeRenombrarPc(nombres, sesion!.EmpresaId);
        var pedido = new PeticionDeOrdenSobrePc(
            id, TiposDeOrden.RenombrarPc, PoliticaDeOrden.Reemplazar, new { dispositivoId = id, nombre = nombre.Valor },
            async (pc, token) => await previa.ComprobarAsync(pc, nombre.Valor, token));
        var resultado = await new OrdenarSobrePc(operacion, emitir, reloj).EjecutarAsync(sesion, sucursalId, pedido, ct);
        return AlcanceDePcsDelPortal.Respuesta(http, resultado, StatusCodes.Status202Accepted);
    }
}
