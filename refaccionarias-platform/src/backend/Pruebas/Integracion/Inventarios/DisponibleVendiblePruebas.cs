using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// <c>IExistencias.DisponibleVendibleAsync</c> (DEC-130 punto 1; IT-048): lo disponible de la sucursal de la sesión suma existencia menos reservado solo en almacenes
/// vendibles y activos, de esa empresa y esa sucursal; sin saldo, cero. Datos inventados.
/// </summary>
public sealed class DisponibleVendiblePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<IReadOnlyDictionary<Guid, decimal>> DisponibleAsync(EscenarioDeSesion e, string token, params Guid[] ids) =>
        await e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IExistencias>().DisponibleVendibleAsync(ids, ct)), CancellationToken.None);
        }) is { Valor: { } v } ? v : throw new InvalidOperationException("Sin resultado.");

    [Fact(Timeout = 300_000)]
    public async Task DEC_130_el_disponible_vendible_resta_reservas_y_solo_cuenta_almacenes_vendibles_activos_de_la_sucursal_y_empresa_de_la_sesion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var unidad = await e.UnidadAsync(admin);
        var principal = await e.AlmacenAsync(admin, "PRINCIPAL");
        var segundo = await e.AlmacenAsync(admin, "SEGUNDO");
        var noVendible = await e.AlmacenAsync(admin, "RMA", "noVendible");
        var baja = await e.AlmacenAsync(admin, "BAJA");
        var conSaldo = await e.ProductoAsync(admin, unidad, "DSP-1");
        var soloNoVendible = await e.ProductoAsync(admin, unidad, "DSP-2");
        var sinSaldo = await e.ProductoAsync(admin, unidad, "DSP-3");
        var soloBaja = await e.ProductoAsync(admin, unidad, "DSP-4");
        var ajeno = await e.ProductoAsync(admin, unidad, "DSP-5");
        Assert.True((await e.EntradaAsync(admin, conSaldo, principal, 10m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, conSaldo, segundo, 3m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, conSaldo, noVendible, 50m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, conSaldo, baja, 20m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, soloNoVendible, noVendible, 8m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, soloBaja, baja, 6m, 10m)).EsCorrecto);
        Assert.True((await e.ComoAsync(admin, sp => sp.GetRequiredService<IReservas>().ReservarAsync(
            EscenarioInventarios.Linea("ven.documento_linea"), Guid.Parse(conSaldo), Guid.Parse(principal), 4m, null, false, CancellationToken.None))).EsCorrecto);
        (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{baja}", admin, new { activo = false, version = 1 })).Es(HttpStatusCode.OK);

        // Saldos de otra sucursal y de otra empresa, con el mismo producto: no cuentan.
        foreach (var (empresa, sucursal, clave) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, "AJENO1"), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, "AJENO2") })
        {
            var alm = Guid.CreateVersion7();
            await e.EjecutarAsync(
                "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) "
                + $"VALUES (UUID_TO_BIN('{alm}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), '{clave}', 'Almacén ajeno', 'vendible', 1, UTC_TIMESTAMP(3)); "
                + "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
                + $"VALUES (UUID_TO_BIN('{Guid.CreateVersion7()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{alm}'), 100, 0, 0, UTC_TIMESTAMP(3)); "
                + "SET FOREIGN_KEY_CHECKS = 1");
        }

        var r = await DisponibleAsync(e, admin, Guid.Parse(conSaldo), Guid.Parse(soloNoVendible), Guid.Parse(sinSaldo), Guid.Parse(soloBaja), Guid.Parse(ajeno));

        Assert.Equal(9m, r[Guid.Parse(conSaldo)]);
        Assert.Equal(0m, r[Guid.Parse(soloNoVendible)]);
        Assert.Equal(0m, r[Guid.Parse(sinSaldo)]);
        Assert.Equal(0m, r[Guid.Parse(soloBaja)]);
        Assert.Equal(0m, r[Guid.Parse(ajeno)]);
        Assert.Equal(5, r.Count);
    }
}
