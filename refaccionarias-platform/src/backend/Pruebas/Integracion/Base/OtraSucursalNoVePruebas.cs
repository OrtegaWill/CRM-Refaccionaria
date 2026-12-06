using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>Uso de <see cref="OtraSucursalNoVe"/> (P-21) con los almacenes, que son de sucursal. Datos ficticios.</summary>
public sealed class OtraSucursalNoVePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_001_P_21_el_almacen_de_una_sucursal_no_se_ve_ni_se_cambia_desde_otra()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var centro = await e.AdminAsync("centro");
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", EscenarioInventarios.Todos);
        var id = await e.AlmacenAsync(centro);

        await e.ExigirOtraSucursalNoVeAsync(
            centro, norte, id,
            [
                new("consultar almacén", HttpMethod.Get, i => "/api/v1/inv/almacenes/" + i),
                new("editar almacén", HttpMethod.Put, i => "/api/v1/inv/almacenes/" + i, _ => new { nombre = "Nombre cambiado", version = 1 }),
            ],
            ["/api/v1/inv/almacenes?tamano=100"],
            "inv_almacen");
    }
}
