using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-858 (SPEC-SYN-001, enmienda DEC-314 §6.6; ADR-018): el puerto de CORE con el que SYN pregunta, sin leer POS, si un equipo tiene turno abierto antes de
/// reasignarlo a otra sucursal. Cuenta el turno de la caja asignada al equipo y el que se abrió desde él, solo en la empresa y sucursal dadas. Datos ficticios.
/// </summary>
public sealed class TurnoAbiertoDelEquipoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<bool> TieneAsync(EscenarioDeSesion e, Guid pc, Guid? empresa = null, Guid? sucursal = null) =>
        e.EnOperacionAsync(s => s.GetRequiredService<ITurnoAbiertoDelEquipo>().TieneTurnoAbiertoAsync(
            empresa ?? EscenarioDeSesion.EmpresaId, sucursal ?? EscenarioDeSesion.SucursalId, pc, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task IT_858_turno_abierto_del_equipo_por_su_caja_o_por_quien_lo_abrio_solo_en_su_empresa_y_sucursal()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var pc1 = await e.PcAsync();
        var pc2 = await e.PcAsync();
        var caja = await e.CajaAsync(admin, "C1", pc1);
        Assert.False(await TieneAsync(e, pc1));
        Assert.False(await TieneAsync(e, pc2));

        // Turno en la caja asignada a PC1; la terminal que lo abrió se fija a mano para separar las dos condiciones.
        var turno = await e.TurnoAsync(admin, caja, 100m);
        await e.EjecutarAsync($"UPDATE pos_turno SET dispositivo_id = NULL WHERE id = UUID_TO_BIN('{turno}')");
        Assert.True(await TieneAsync(e, pc1));
        Assert.False(await TieneAsync(e, pc2));

        // Aislamiento (BR-CORE-001, BR-CORE-002): el mismo equipo preguntado en otra empresa u otra sucursal no ve el turno.
        Assert.False(await TieneAsync(e, pc1, empresa: EscenarioDeSesion.OtraEmpresaId));
        Assert.False(await TieneAsync(e, pc1, sucursal: EscenarioDeSesion.OtraSucursalId));

        // Turno abierto desde PC2 en una caja que no es suya: también impide reasignarla.
        await e.EjecutarAsync($"UPDATE pos_turno SET dispositivo_id = UUID_TO_BIN('{pc2}') WHERE id = UUID_TO_BIN('{turno}')");
        Assert.True(await TieneAsync(e, pc2));
        Assert.False(await TieneAsync(e, pc2, sucursal: EscenarioDeSesion.OtraSucursalId));

        // Cerrado el turno, ninguno de los dos lo tiene.
        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", admin)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(admin, turno, version, 100m);
        Assert.True(corte.Estado == HttpStatusCode.Created || corte.Estado == HttpStatusCode.OK, corte.Texto);
        Assert.False(await TieneAsync(e, pc1));
        Assert.False(await TieneAsync(e, pc2));
    }
}
