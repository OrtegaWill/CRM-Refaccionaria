using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

public sealed record DocumentoPendienteDto(string Tipo, string Titulo, int PorVencer);

public sealed record EquipoPendienteDto(int Vencidas, int SinResponsable);

/// <summary>«Mis pendientes» (SPEC-CRM-001 §6.1 punto 5, ruta 11). Todo es propio; <c>equipo</c> viaja solo con <c>consultar_todas</c>.</summary>
public sealed record PendientesDto(
    DateOnly Fecha, int Vencidas, int ParaHoy, int PorVencer, IReadOnlyList<TareaDto> Primeras, IReadOnlyList<DocumentoPendienteDto> Documentos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EquipoPendienteDto? Equipo);

public sealed class ConsultarPendientes(ComandosSql sql, IUsuarios usuarios, ITerceros terceros, IUsuariosConPermiso responsables, ApoyoDeSeguimiento apoyo)
{
    public async Task<Resultado<PendientesDto>> EjecutarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<PendientesDto>(sinPermiso);
        }

        var hoy = await apoyo.HoyAsync(cancelacion);
        var dias = await apoyo.DiasPorVencerAsync(cancelacion);
        var limite = hoy.AddDays(dias);
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId), ("@hoy", Utiles.Dia(hoy)), ("@limite", Utiles.Dia(limite)) };
        var cuentas = (await sql.ListarAsync(
            "SELECT COALESCE(SUM(fecha_compromiso < @hoy), 0), COALESCE(SUM(fecha_compromiso = @hoy), 0), COALESCE(SUM(fecha_compromiso > @hoy AND fecha_compromiso <= @limite), 0) "
            + "FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND responsable_id = @u AND estado = 'abierta' AND fecha_compromiso <= @limite",
            l => (Vencidas: Convert.ToInt32(l.GetValue(0)), Hoy: Convert.ToInt32(l.GetValue(1)), PorVencer: Convert.ToInt32(l.GetValue(2))), cancelacion, p))[0];
        var filas = await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeTarea} FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND responsable_id = @u AND estado = 'abierta' AND fecha_compromiso <= @limite ORDER BY fecha_compromiso, id LIMIT 5",
            Utiles.LeerTarea, cancelacion, p);
        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, filas.SelectMany(f => new Guid?[] { f.ResponsableId, f.CerradaPor, f.CreadoPor }), filas.Select(f => f.TerceroId), cancelacion);

        EquipoPendienteDto? equipo = null;
        if (await apoyo.PuedeVerTodasAsync(cancelacion))
        {
            var vencidas = (int)await sql.ContarAsync(
                "SELECT COUNT(*) FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND fecha_compromiso < @hoy", cancelacion, p);
            var porResponsable = await sql.ListarAsync(
                "SELECT responsable_id, COUNT(*) FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' GROUP BY responsable_id", l => (Id: l.GetGuid(0), Cuantas: Convert.ToInt32(l.GetValue(1))),
                cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
            var capaces = await responsables.FiltrarAsync(sesion.EmpresaId, sesion.SucursalId, PermisosDeCrm.ActividadRegistrar, [.. porResponsable.Select(r => r.Id)], cancelacion);
            equipo = new EquipoPendienteDto(vencidas, porResponsable.Where(r => !capaces.Contains(r.Id)).Sum(r => r.Cuantas));
        }

        return Resultado.Correcto(new PendientesDto(hoy, cuentas.Vencidas, cuentas.Hoy, cuentas.PorVencer, [.. filas.Select(f => nombres.Tarea(f, hoy, dias))], [], equipo));
    }
}
