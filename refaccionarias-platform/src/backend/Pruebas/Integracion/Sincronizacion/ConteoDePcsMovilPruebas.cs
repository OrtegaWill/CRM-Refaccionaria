using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1119, DEC-336(b): los teléfonos y tabletas cuentan en el tope <c>pcs</c> mientras estén <c>pendiente</c> o <c>activa</c>.
/// Prueba de característica sobre <see cref="IConteoDePcs"/>; no cambia el conteo. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ConteoDePcsMovilPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string DePc(string id) => $"id = UUID_TO_BIN('{id}')";

    private static async Task<string> NuevoAsync(EscenarioDeSesion e, string admin, string nombre, string tipo)
    {
        var r = await e.RegistrarAsync(admin, nombre, tipo);
        Assert.Equal(System.Net.HttpStatusCode.Created, r.Estado);
        return r.Propiedad("id")!;
    }

    private static Task<int> ContarAsync(EscenarioDeSesion e, params Guid[] sucursales) =>
        e.EnOperacionAsync(s => s.GetRequiredService<IConteoDePcs>().ContarAsync(sucursales, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task DEC_336_un_movil_o_tableta_pendiente_o_activo_cuenta_y_uno_suspendido_o_revocado_no()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var s1 = EscenarioDeSesion.SucursalId;
        Assert.Equal(0, await ContarAsync(e, s1));

        var pendiente = await NuevoAsync(e, admin, "Telefono pendiente", "movil");
        Assert.Equal(1, await ContarAsync(e, s1));

        var activo = await NuevoAsync(e, admin, "Tableta activa", "tableta");
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'activa', clave_publica = 'k-ficticia', activada_en = UTC_TIMESTAMP(3) WHERE {DePc(activo)}");
        Assert.Equal(2, await ContarAsync(e, s1));

        var suspendido = await NuevoAsync(e, admin, "Telefono suspendido", "movil");
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'suspendida', clave_publica = 'k-ficticia', activada_en = UTC_TIMESTAMP(3) WHERE {DePc(suspendido)}");
        var revocado = await NuevoAsync(e, admin, "Telefono revocado", "movil");
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE {DePc(revocado)}");
        Assert.Equal(2, await ContarAsync(e, s1));

        // Una PC de otra sucursal no suma a esta, y sí a la suya.
        var deOtra = await NuevoAsync(e, admin, "Telefono de otra sucursal", "movil");
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE {DePc(deOtra)}");
        Assert.Equal(2, await ContarAsync(e, s1));
        Assert.Equal(1, await ContarAsync(e, EscenarioDeSesion.OtraSucursalId));
        Assert.Equal(3, await ContarAsync(e, s1, EscenarioDeSesion.OtraSucursalId));

        // La pendiente sigue en su sitio (control de que no se movió nada por accidente).
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(pendiente)} AND estado = 'pendiente' AND tipo = 'movil'"));
    }
}
