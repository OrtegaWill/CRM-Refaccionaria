using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>La PC de una caja existe, está activa y es de la sucursal (SPEC-POS-001 T8, DEC-164, IT-059 criterio 1). Datos ficticios.</summary>
public sealed class PcDeLaCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Rutas = "/api/v1/pos/cajas";

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_1_una_PC_inexistente_revocada_pendiente_suspendida_o_ajena_da_el_mismo_422_y_una_activa_de_la_sucursal_se_guarda()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var invalidas = new[]
        {
            Guid.NewGuid(),
            await e.PcAsync("revocada"),
            await e.PcAsync("pendiente"),
            await e.PcAsync("suspendida"),
            await e.PcAsync("activa", sucursal: EscenarioDeSesion.OtraSucursalId),
            await e.PcAsync("activa", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId),
        };

        var mensajes = new HashSet<string>();
        var n = 0;
        foreach (var pc in invalidas)
        {
            var r = await e.PublicarAsync(Rutas, admin, new { clave = "X" + n++, nombre = "Caja", dispositivoId = pc });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("pos.caja.dispositivo_invalido", r.Codigo);
            _ = mensajes.Add(r.Cuerpo.GetProperty("mensaje").GetString()! + r.Cuerpo.GetProperty("detalle").GetRawText());
        }

        Assert.Single(mensajes);
        Assert.Equal(0, await e.ContarAsync("pos_caja"));

        var valida = await e.PcAsync();
        var caja = await e.CajaAsync(admin, "OK", valida);
        Assert.Equal(1, await e.ContarAsync("pos_caja", "pc_id IS NOT NULL"));

        // También al cambiarle la PC.
        foreach (var pc in invalidas)
        {
            var r = await e.ReemplazarAsync($"{Rutas}/{caja}", admin, new { dispositivoId = pc, version = 1 });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("pos.caja.dispositivo_invalido", r.Codigo);
        }

        var otra = await e.PcAsync();
        var cambio = await e.ReemplazarAsync($"{Rutas}/{caja}", admin, new { dispositivoId = otra, version = 1 });
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal(otra.ToString(), cambio.Propiedad("dispositivoId"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_1_una_caja_cuya_PC_se_dio_de_baja_se_sigue_editando_sin_tocar_ese_campo_y_se_puede_liberar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var pc = await e.PcAsync();
        var caja = await e.CajaAsync(admin, "C1", pc);
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = UUID_TO_BIN('{pc}')");

        var renombra = await e.ReemplazarAsync($"{Rutas}/{caja}", admin, new { nombre = "Nuevo nombre", version = 1 });
        Assert.Equal(HttpStatusCode.OK, renombra.Estado);
        Assert.Equal(pc.ToString(), renombra.Propiedad("dispositivoId"));

        // Mandar la misma PC dada de baja tampoco la cambia: no hay nada que validar.
        var misma = await e.ReemplazarAsync($"{Rutas}/{caja}", admin, new { dispositivoId = pc, activa = true, version = 2 });
        Assert.Equal(HttpStatusCode.OK, misma.Estado);

        var libera = await e.ReemplazarAsync($"{Rutas}/{caja}", admin, new { dispositivoId = (Guid?)null, version = 3 });
        Assert.Equal(HttpStatusCode.OK, libera.Estado);
        Assert.Null(libera.Propiedad("dispositivoId"));
    }
}
