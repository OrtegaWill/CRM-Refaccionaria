using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>IT-232, CM-1 (SPEC-CORE-002 §6.4, BR-CORE-008; arquitectura-modular §6): POS no se deshabilita con turnos abiertos. Literales propios (L4). Datos ficticios.</summary>
public sealed class ProcesosAbiertosDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<IReadOnlyList<string>> AbiertosAsync(EscenarioDeSesion e, Guid? empresa = null) =>
        e.EnOperacionAsync(s => s.GetServices<IProcesosAbiertos>().Single(p => p.Modulo == "pos").DescribirAsync(empresa ?? EscenarioDeSesion.EmpresaId, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task CM_1_BR_CORE_008_POS_declara_los_turnos_abiertos_de_la_empresa_y_no_se_deshabilita_hasta_cortarlos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var modulos = await e.ConPermisosAsync("modulos", PermisosDeCore.ModuloHabilitar);
        var caja = await e.CajaAsync(admin);
        Assert.Empty(await AbiertosAsync(e));

        var turno = await e.TurnoAsync(admin, caja, 100m);
        Assert.Equal(["1 turno(s) de caja abierto(s)."], await AbiertosAsync(e));

        // Aislamiento (BR-CORE-001): con el turno abierto, otra empresa no lo ve.
        Assert.Empty(await AbiertosAsync(e, EscenarioDeSesion.OtraEmpresaId));

        // Deshabilitar es de la empresa: también cuenta el turno de una sucursal distinta de la de la sesión.
        await e.EjecutarAsync($"UPDATE pos_turno SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");
        Assert.Equal(["1 turno(s) de caja abierto(s)."], await AbiertosAsync(e));
        var rechazo = await e.PublicarAsync("/api/v1/core/modulos/pos/deshabilitar", modulos);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("core.modulo.procesos_abiertos", rechazo.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_modulo_habilitado", "modulo = 'pos' AND habilitado = 0"));
        await e.EjecutarAsync($"UPDATE pos_turno SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");

        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", admin)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(admin, turno, version, 100m);
        Assert.True(corte.Estado == HttpStatusCode.Created || corte.Estado == HttpStatusCode.OK, corte.Texto);
        Assert.Empty(await AbiertosAsync(e));
        var apagado = await e.PublicarAsync("/api/v1/core/modulos/pos/deshabilitar", modulos);
        Assert.True(apagado.Estado == HttpStatusCode.OK, apagado.Texto);
    }
}
