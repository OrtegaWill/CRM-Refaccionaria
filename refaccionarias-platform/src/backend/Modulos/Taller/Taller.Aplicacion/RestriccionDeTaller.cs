using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// <see cref="IRestriccionesDeDocumento"/> de TAL (SPEC-TAL-004 §6.1 puntos 6 y 11; DEC-266 (3); IT-539). VEN la llama al cancelar, con su documento ya bloqueado; TAL lee la orden
/// <b>sin bloquearla</b> (VEN nunca espera a la orden, así que no hay interbloqueo: la entrega toma la orden y después el documento). Un documento que no es de un cierre de taller, permitido.
/// <list type="bullet">
/// <item>Orden <c>entregada</c>: no se cancela; corresponde una devolución.</item>
/// <item>Principal con un complementario vigente cuyo documento no está cancelado: primero se cancela el complementario.</item>
/// </list>
/// </summary>
public sealed class RestriccionDeTaller(IContextoOperacion contexto, ComandosSql sql, IConsultaDeDocumentos documentos) : IRestriccionesDeDocumento
{
    public const string UnidadEntregada = "La unidad ya se entregó; registra una devolución.";

    public async Task<RestriccionDeDocumento> PuedeCancelarAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var cierre = (await sql.ListarAsync(
            "SELECT c.clase, c.orden_id, o.estado FROM tal_cierre c INNER JOIN tal_orden o ON o.id = c.orden_id AND o.empresa_id = c.empresa_id AND o.sucursal_id = c.sucursal_id "
            + "WHERE c.documento_id = @d AND c.empresa_id = @e AND c.sucursal_id = @s",
            l => (Clase: l.GetString(0), Orden: l.GetGuid(1), Estado: l.GetString(2)), cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).ToList();
        if (cierre.Count == 0)
        {
            return new RestriccionDeDocumento(true, null);
        }

        var (clase, orden, estado) = cierre[0];
        if (estado == EstadosDeOrden.Entregada)
        {
            return new RestriccionDeDocumento(false, UnidadEntregada);
        }

        if (clase == Cierre.Principal)
        {
            var complementario = (await sql.ListarAsync(
                "SELECT documento_id, documento_folio FROM tal_cierre WHERE orden_id = @o AND clase = 'complementario' AND estado = 'vigente' AND empresa_id = @e AND sucursal_id = @s",
                l => (Documento: l.GetGuid(0), Folio: l.GetString(1)), cancelacion, ("@o", orden), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).ToList();
            if (complementario.Count > 0 && (await documentos.ObtenerAsync(complementario[0].Documento, cancelacion))?.Estado != "cancelado")
            {
                return new RestriccionDeDocumento(false, $"La orden tiene el cobro complementario {complementario[0].Folio} vigente: cancélalo antes que el documento principal.");
            }
        }

        return new RestriccionDeDocumento(true, null);
    }
}
