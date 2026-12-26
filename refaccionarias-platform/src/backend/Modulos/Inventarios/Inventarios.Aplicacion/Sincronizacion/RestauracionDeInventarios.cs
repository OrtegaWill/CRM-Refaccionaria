using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>
/// Lo que el central puede entregar para rehacer INV de una sucursal (IT-876b; SPEC-SYN-002 §7.3, DEC-318): los conteos y los ajustes completos con todas sus líneas y, aparte, los que
/// viajaron en lotes y todavía no están completos, que se dejan pendientes y se reportan. Un documento incompleto nunca se entrega: restaurarlo daría un conteo o un ajuste sin parte de sus líneas.
/// </summary>
public static class RestauracionDeInventarios
{
    /// <summary>Los conteos y ajustes de la sucursal, separados en los que se pueden restaurar y los que esperan lotes.</summary>
    public sealed record PlanDeRestauracion(IReadOnlyList<LotesDeInventarios.EstadoDeDocumento> Completos, IReadOnlyList<LotesDeInventarios.EstadoDeDocumento> Pendientes);

    public static async Task<PlanDeRestauracion> PlanAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var completos = new List<LotesDeInventarios.EstadoDeDocumento>();
        var pendientes = new List<LotesDeInventarios.EstadoDeDocumento>();
        foreach (var documento in new[] { "conteo", "ajuste" })
        {
            var (cabecera, _, _, _) = LotesDeInventarios.TablasDe($"inv.{documento}.x");
            var ids = await sql.ListarAsync($"SELECT id FROM {cabecera.Nombre} WHERE empresa_id = @e AND sucursal_id = @s ORDER BY id", l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalId));
            foreach (var id in ids)
            {
                var estado = await LotesDeInventarios.EstadoVisibleAsync(sql, empresaId, sucursalId, documento, id, ct);
                if (estado is null)
                {
                    continue;
                }

                (estado.Completo ? completos : pendientes).Add(estado);
            }
        }

        return new PlanDeRestauracion(completos, pendientes);
    }

    /// <summary>
    /// Las filas (cabecera y todas las líneas) de un documento que se puede restaurar, por tabla, como las publica la sucursal. Si el documento no existe o está incompleto devuelve nulo y
    /// no lee nada más: queda pendiente.
    /// </summary>
    public static async Task<JsonObject?> RestaurarAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, string documento, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (await LotesDeInventarios.EstadoVisibleAsync(sql, empresaId, sucursalId, documento, id, ct) is not { Completo: true })
        {
            return null;
        }

        var (tipo, propiedad) = documento == "conteo" ? (EventosDeInventarios.ConteoAutorizado, "conteoId") : (EventosDeInventarios.AjusteAutorizado, "ajusteId");
        using var cuerpo = JsonDocument.Parse($"{{\"{propiedad}\":\"{id}\"}}");
        return (await TablasDeInventariosConFilas.LeerAsync(sql, empresaId, sucursalId, tipo, cuerpo.RootElement, ct)).Filas;
    }
}
