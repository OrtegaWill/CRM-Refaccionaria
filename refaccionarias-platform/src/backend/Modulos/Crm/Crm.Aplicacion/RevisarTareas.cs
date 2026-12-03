using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>
/// La tarea programada <c>crm.tareas.revisar</c> (SPEC-CRM-001 §6.1 punto 7), sin sesión. Paso 1: publica <c>crm.tarea.vencida</c> una vez por tarea y fecha compromiso. Recorre las
/// sucursales activas con CRM habilitado, cada una con su fecha local, en lotes de 200 y cada tarea en su transacción: bloquea la fila, vuelve a comprobar, guarda la fecha avisada
/// y publica. No sube la versión: no debe causar un 409 a quien la está editando. Un fallo en una sucursal o una tarea no detiene a las demás; repetir la vuelta no cambia nada.
/// </summary>
public sealed class RevisarTareasDeCrm(ISucursales sucursales, IModulosDeEmpresa modulos, IZonaDeLaSucursal zona, IConexionOperacion operacion, ComandosSql sql, IEventos eventos, IReloj reloj)
{
    public const string Tarea = "crm.tareas.revisar";

    private const int Lote = 200;

    public async Task<string> EjecutarAsync(CancellationToken cancelacion)
    {
        var avisadas = 0;
        var revisadas = 0;
        var fallos = 0;
        foreach (var s in await sucursales.ListarTodasAsync(cancelacion))
        {
            if (!s.AceptaOperaciones)
            {
                continue;
            }

#pragma warning disable CA1031 // Un fallo de una sucursal no detiene a las demás: se cuenta en el detalle y se reintenta en la siguiente vuelta.
            try
            {
                if (!await modulos.EstaHabilitadoAsync(s.EmpresaId, DeclaracionCrm.Codigo, cancelacion))
                {
                    continue;
                }

                var hoy = await zona.FechaLocalDeSucursalAsync(s.EmpresaId, s.Id, reloj.Ahora, cancelacion);
                avisadas += await AvisarVencidasAsync(s.EmpresaId, s.Id, hoy, cancelacion);
                revisadas++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallos++;
            }
#pragma warning restore CA1031
        }

        return $"{avisadas} tareas vencidas avisadas en {revisadas} sucursales" + (fallos > 0 ? $"; {fallos} sucursales con fallo" : string.Empty);
    }

    private async Task<int> AvisarVencidasAsync(Guid empresaId, Guid sucursalId, DateOnly hoy, CancellationToken cancelacion)
    {
        var total = 0;
        var omitidas = new HashSet<Guid>();
        while (true)
        {
            var lote = (await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await sql.ListarAsync(
                    "SELECT id FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND fecha_compromiso < @hoy "
                    + "AND (vencida_avisada_para IS NULL OR vencida_avisada_para <> fecha_compromiso) ORDER BY fecha_compromiso, id LIMIT " + (Lote + omitidas.Count),
                    l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalId), ("@hoy", Utiles.Dia(hoy)))),
                cancelacion)).Valor.Where(id => !omitidas.Contains(id)).Take(Lote).ToList();
            var progreso = false;
            foreach (var id in lote)
            {
#pragma warning disable CA1031 // Un fallo de una tarea no detiene a las demás: se omite en esta vuelta.
                try
                {
                    var r = await operacion.EjecutarAsync(async ct => Resultado.Correcto(await AvisarUnaAsync(id, empresaId, sucursalId, hoy, ct)), cancelacion);
                    if (r.Valor)
                    {
                        total++;
                        progreso = true;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _ = omitidas.Add(id);
                }
#pragma warning restore CA1031
            }

            if (!progreso)
            {
                return total;
            }
        }
    }

    private async Task<bool> AvisarUnaAsync(Guid id, Guid empresaId, Guid sucursalId, DateOnly hoy, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeTarea} FROM crm_tarea WHERE id = @i AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", Utiles.LeerTarea, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)));
        if (fila is null || fila.Estado != "abierta" || fila.FechaCompromiso >= hoy || fila.VencidaAvisadaPara == fila.FechaCompromiso)
        {
            return false;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE crm_tarea SET vencida_avisada_para = fecha_compromiso WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        var avisada = fila with { VencidaAvisadaPara = fila.FechaCompromiso };
        _ = await eventos.PublicarAsync(
            new EventoNuevo(empresaId, sucursalId, EventosDeCrm.TareaVencida, RegistroDeCrm.VersionDeEvento, RegistroDeCrm.Cuerpo(avisada, null), reloj.Ahora), cancelacion);
        return true;
    }
}
