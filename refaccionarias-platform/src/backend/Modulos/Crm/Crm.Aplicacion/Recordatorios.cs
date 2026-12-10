using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>
/// Recordatorios por la bandeja (SPEC-CRM-002 §6 punto 7, AC-CRM-08): un aviso al responsable cuando una tarea abierta, o una oportunidad abierta con fecha esperada, está por
/// vencer (de hoy a hoy + <c>crm.recordatorio_dias</c>) y otro cuando ya venció. Se publica por <see cref="IAvisos"/> con una clave única por asunto, registro y fecha:
/// la fila guarda en una columna propia la fecha ya avisada, en la misma transacción que el aviso, así que repetir la vuelta no duplica aunque CORE purgue el aviso, y cambiar la fecha vuelve a avisar. El texto no lleva el asunto ni el título (NFR-PRO-01) ni montos (BR-CORE-003).
/// </summary>
public sealed partial class RevisarTareasDeCrm
{
    private sealed record Recordatorio(string Tipo, string Titulo, string Mensaje, string Severidad, string Enlace, string Marca)
    {
        public static readonly Recordatorio TareaPorVencer = new(
            AvisosDeCrm.TareaPorVencer, "Tarea por vencer", "Una tarea de seguimiento a su cargo vence el {0}.", SeveridadDeAviso.Info, AvisosDeCrm.EnlaceTarea, "por_vencer_avisada_para");

        public static readonly Recordatorio TareaVencida = new(
            AvisosDeCrm.TareaVencida, "Tarea vencida", "Una tarea de seguimiento a su cargo venció el {0}.", SeveridadDeAviso.Atencion, AvisosDeCrm.EnlaceTarea, "vencida_avisada_para");

        public static readonly Recordatorio OportunidadPorVencer = new(
            AvisosDeCrm.OportunidadPorVencer, "Oportunidad por vencer", "Una oportunidad a su cargo tiene fecha esperada el {0}.", SeveridadDeAviso.Info, AvisosDeCrm.EnlaceOportunidad, "por_vencer_avisada_para");

        public static readonly Recordatorio OportunidadVencida = new(
            AvisosDeCrm.OportunidadVencida, "Oportunidad vencida", "Una oportunidad a su cargo pasó su fecha esperada, el {0}.", SeveridadDeAviso.Atencion, AvisosDeCrm.EnlaceOportunidad, "vencida_avisada_para");
    }

    /// <summary>Corre en la transacción del que llama. Un rechazo de la bandeja es un error de este módulo: se lanza para que no quede nada a medias.</summary>
    private async Task PublicarAvisoAsync(Recordatorio r, Guid id, Guid responsableId, DateOnly fecha, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var resultado = await avisos.PublicarAsync(
            new PublicarAviso(
                empresaId, sucursalId, r.Tipo, r.Titulo, string.Format(CultureInfo.InvariantCulture, r.Mensaje, fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
                responsableId, null, r.Severidad, r.Enlace, id, $"{r.Tipo}:{id}:{fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"),
            cancelacion);
        if (!resultado.EsCorrecto)
        {
            throw new InvalidOperationException($"La bandeja rechazó el aviso {r.Tipo}.");
        }
    }

    private async Task<int> AvisarRecordatoriosAsync(Guid empresaId, Guid sucursalId, DateOnly hoy, CancellationToken cancelacion)
    {
        var dias = await parametros.ObtenerAsync(ParametrosDeCrm.RecordatorioDias, sucursalId, cancelacion);
        var limite = hoy.AddDays((int)(dias.EsCorrecto ? dias.Valor.Entero : 1));
        var fallos = await RecordarAsync(Recordatorio.TareaPorVencer, "crm_tarea", "fecha_compromiso", hoy, limite, empresaId, sucursalId, cancelacion);
        fallos += await RecordarAsync(Recordatorio.OportunidadPorVencer, "crm_oportunidad", "fecha_esperada", hoy, limite, empresaId, sucursalId, cancelacion);
        fallos += await RecordarAsync(Recordatorio.OportunidadVencida, "crm_oportunidad", "fecha_esperada", null, hoy.AddDays(-1), empresaId, sucursalId, cancelacion);
        return fallos;
    }

    /// <summary>
    /// Recorre por llave, en lotes, las filas abiertas con fecha entre <paramref name="desde"/> (nulo: sin límite) y <paramref name="hasta"/> que aún no tienen la marca de esa
    /// fecha (las ya avisadas no se recorren ni se bloquean), cada una en su transacción: bloquea la fila, vuelve a comprobar, publica y marca. <paramref name="tabla"/>,
    /// <paramref name="columna"/> y la marca son constantes de este archivo, nunca datos de fuera. No sube la versión.
    /// </summary>
    private async Task<int> RecordarAsync(
        Recordatorio r, string tabla, string columna, DateOnly? desde, DateOnly hasta, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var condicion = $"empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND {columna} <= @hasta AND ({r.Marca} IS NULL OR {r.Marca} <> {columna})" + (desde is null ? string.Empty : $" AND {columna} >= @desde");
        (string, object?)[] p =
        [
            ("@e", empresaId), ("@s", sucursalId), ("@hasta", Utiles.Dia(hasta)), ("@desde", desde is { } d ? Utiles.Dia(d) : null),
        ];
        var fallos = 0;
        var despues = Guid.Empty;
        while (true)
        {
            var anterior = despues;
            var lote = await LeerAsync(
                ct => sql.ListarAsync(
                    $"SELECT id FROM {tabla} WHERE {condicion} AND id > @despues ORDER BY id LIMIT {Lote}", l => l.GetGuid(0), ct, [.. p, ("@despues", anterior)]),
                cancelacion);
            foreach (var id in lote)
            {
#pragma warning disable CA1031 // Un fallo de un aviso no detiene a los demás: se reintenta en la siguiente vuelta.
                try
                {
                    _ = await operacion.EjecutarAsync(
                        async ct =>
                        {
                            var fila = await sql.ListarAsync(
                                $"SELECT responsable_id, {columna} FROM {tabla} WHERE id = @i AND {condicion} FOR UPDATE",
                                l => (Responsable: l.GetGuid(0), Fecha: DateOnly.FromDateTime(l.GetDateTime(1))), ct, [.. p, ("@i", id)]);
                            if (fila.Count > 0)
                            {
                                await PublicarAvisoAsync(r, id, fila[0].Responsable, fila[0].Fecha, empresaId, sucursalId, ct);
                                _ = await sql.EjecutarAsync($"UPDATE {tabla} SET {r.Marca} = {columna} WHERE id = @i", ct, ("@i", id));
                            }

                            return Resultado.Correcto(true);
                        },
                        cancelacion);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    fallos++;
                }
#pragma warning restore CA1031
            }

            if (lote.Count < Lote)
            {
                return fallos;
            }

            despues = lote[^1];
        }
    }
}
