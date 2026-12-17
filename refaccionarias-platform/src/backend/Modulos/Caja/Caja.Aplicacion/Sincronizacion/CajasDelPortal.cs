using System.Data.Common;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion.Sincronizacion;

/// <summary>Una caja leída para reasignar su PC: lo que deciden las reglas y lo que viaja en el evento <c>pos.caja.actualizada</c>.</summary>
internal sealed record CajaParaReasignar(Guid Id, string Clave, string Nombre, Guid? PcId, bool Activa, bool TurnoAbierto, int Version, DateTimeOffset CreadoEn);

/// <summary>
/// Reglas de <c>reasignarPc</c> (IT-694), las mismas en el central (comprobación previa sobre la copia) y en la sucursal (la orden, con las cajas bloqueadas).
/// Una PC en una sola caja (<c>uq_pos_caja_sucursal_id_pc_id</c>); nunca se intercambian PCs en silencio: la destino ocupada se rechaza.
/// </summary>
internal static class ReglasDeReasignacion
{
    /// <summary>Columnas de <see cref="Leer"/>, sobre <c>pos_caja c</c>.</summary>
    public const string Columnas = "c.id, c.clave, c.nombre, c.pc_id, c.activa, c.version, c.creado_en";

    /// <summary>Las cajas que intervienen: la que hoy tiene la PC y la destino. Sin turno (se completa aparte).</summary>
    public const string Filtro = "FROM pos_caja c WHERE c.empresa_id = @e AND c.sucursal_id = @s AND (c.pc_id = @pc OR c.id = @c) ORDER BY c.id";

    public static CajaParaReasignar Leer(DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.IsDBNull(3) ? null : l.GetGuid(3), l.GetBoolean(4), false, l.GetInt32(5), ComandosSql.Fecha(l, 6));

    /// <summary>Las cajas, de entre <paramref name="cajas"/>, con turno abierto. Lectura con bloqueo compartido si se pide (en la sucursal, tras bloquear las cajas).</summary>
    public static async Task<IReadOnlyList<CajaParaReasignar>> ConTurnoAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, IReadOnlyList<CajaParaReasignar> cajas, bool bloquear, CancellationToken ct)
    {
        if (cajas.Count == 0)
        {
            return cajas;
        }

        var abiertas = new HashSet<Guid>();
        foreach (var caja in cajas)
        {
            var hay = await sql.ContarAsync(
                "SELECT COUNT(*) FROM pos_turno WHERE caja_id = @c AND estado = 'abierto' AND empresa_id = @e AND sucursal_id = @s" + (bloquear ? " FOR SHARE" : string.Empty),
                ct, ("@c", caja.Id), ("@e", empresaId), ("@s", sucursalId));
            if (hay > 0)
            {
                _ = abiertas.Add(caja.Id);
            }
        }

        return [.. cajas.Select(c => c with { TurnoAbierto = abiertas.Contains(c.Id) })];
    }

    /// <summary>La caja actual de la PC, la destino y el error si no se puede; actual igual a destino (o ambas nulas) es correcto y no cambia nada.</summary>
    public static (CajaParaReasignar? Actual, CajaParaReasignar? Destino, ErrorRegla? Error) Evaluar(Guid pcId, Guid? cajaId, IReadOnlyList<CajaParaReasignar> cajas)
    {
        var destino = cajaId is { } id ? cajas.FirstOrDefault(c => c.Id == id) : null;
        var actual = cajas.FirstOrDefault(c => c.PcId == pcId);
        if (cajaId is not null && destino is null)
        {
            return (actual, null, ErroresCaja.NoExiste());
        }

        if (actual?.Id == destino?.Id)
        {
            return (actual, destino, null);
        }

        // BR-POS-005: quien cobra en una caja no se queda sin su PC ni la recibe a mitad del turno; vale para la caja de origen y la de destino.
        if (actual is { TurnoAbierto: true } || destino is { TurnoAbierto: true })
        {
            return (actual, destino, ErroresCaja.CajaConTurnoAbierto());
        }

        if (destino is { PcId: not null })
        {
            return (actual, destino, ErroresCaja.CajaDispositivoYaAsignado());
        }

        return destino is { Activa: false } ? (actual, destino, ErroresCaja.CajaInactiva()) : (actual, destino, null);
    }
}

/// <summary>
/// <see cref="ICajasDelPortal"/> en el central (IT-694): lee la copia de POS que dejan los eventos <c>pos.*</c> (<see cref="AplicadorDeCaja"/>). Sin sesión: la empresa
/// y la sucursal las da SYN, ya validadas contra el alcance del portal; toda consulta lleva las dos.
/// </summary>
public sealed class CajasDelPortal(ComandosSql sql) : ICajasDelPortal
{
    public async Task<IReadOnlyList<CajaDelPortalDto>> ListarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT c.id, c.clave, c.nombre, c.pc_id, c.activa, EXISTS (SELECT 1 FROM pos_turno t WHERE t.caja_id = c.id AND t.estado = 'abierto' AND t.empresa_id = c.empresa_id "
            + "AND t.sucursal_id = c.sucursal_id) FROM pos_caja c WHERE c.empresa_id = @e AND c.sucursal_id = @s ORDER BY c.clave, c.id",
            l => new CajaDelPortalDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.IsDBNull(3) ? null : l.GetGuid(3), l.GetBoolean(4), l.GetBoolean(5)),
            cancelacion, ("@e", empresaId), ("@s", sucursalId));

    public async Task<Resultado> ComprobarReasignacionAsync(Guid empresaId, Guid sucursalId, Guid pcId, Guid? cajaId, CancellationToken cancelacion)
    {
        var cajas = await sql.ListarAsync(
            "SELECT " + ReglasDeReasignacion.Columnas + " " + ReglasDeReasignacion.Filtro, ReglasDeReasignacion.Leer, cancelacion,
            ("@e", empresaId), ("@s", sucursalId), ("@pc", pcId), ("@c", cajaId));
        var conTurno = await ReglasDeReasignacion.ConTurnoAsync(sql, empresaId, sucursalId, cajas, false, cancelacion);
        var (_, _, error) = ReglasDeReasignacion.Evaluar(pcId, cajaId, conTurno);
        return error is null ? Resultado.Correcto() : Resultado.Fallo(error);
    }
}
