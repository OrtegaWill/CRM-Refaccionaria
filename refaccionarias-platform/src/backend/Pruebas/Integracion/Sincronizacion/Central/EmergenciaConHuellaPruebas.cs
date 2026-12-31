using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-842 (SPEC-SYN-001 §5; ADR-018 decisión 5; CA-314-05) sobre IT-857: una PC cuya huella ya está en la réplica del central no abre sesión de emergencia
/// con su <c>clave_publica</c>, aunque la firma sea válida y la emergencia esté abierta. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaConHuellaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Huella = "A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 300_000)]
    public async Task CA_314_05_una_PC_con_huella_en_la_replica_no_abre_sesion_de_emergencia_con_su_clave_publica()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-842-emergencia");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var abierta = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>()
                .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "Servidor caído (prueba ficticia)", CancellationToken.None);
            Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
        }

        // Control: sin huella, la misma PC sí recibe desafío de emergencia y su firma pasa.
        var sinHuella = await DesafioAsync(e, pc.Id, "10.8.4.1");
        Assert.NotNull(sinHuella);
        var control = await VerificarAsync(e, new PruebaDePosesion(pc.Id.ToString(), sinHuella, pc.Firmar(sinHuella!)));
        Assert.NotNull(control.Pc);

        // Otro desafío firmado antes de que llegue la huella; la huella llega a la réplica con la clave pública intacta (P3).
        var vivo = await DesafioAsync(e, pc.Id, "10.8.4.2");
        Assert.NotNull(vivo);
        var firma = pc.Firmar(vivo!);
        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{Huella}') WHERE id = {Bin(pc.Id)}");
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pc.Id)} AND clave_publica IS NOT NULL AND huella IS NOT NULL"));

        var rechazada = await VerificarAsync(e, new PruebaDePosesion(pc.Id.ToString(), vivo, firma));
        Assert.Null(rechazada.Pc);
        Assert.NotEqual(VerificacionDePcEnEmergencia.SinEmergencia, rechazada.MotivoInterno);
        Assert.Equal(MotivosDeRechazoDePosesion.PosesionNoValida, rechazada.MotivoInterno);

        // Y ya no se le emite desafío de emergencia.
        Assert.Null(await DesafioAsync(e, pc.Id, "10.8.4.3"));
    }

    private static async Task<string?> DesafioAsync(SucursalEnlazada e, Guid pcId, string origen)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var r = await alcance.ServiceProvider.GetRequiredService<EmitirDesafioDeEmergencia>().EjecutarAsync(pcId, origen, CancellationToken.None);
        return r.Valor.Desafio?.Desafio;
    }

    private static async Task<VerificacionDePcEnEmergencia> VerificarAsync(SucursalEnlazada e, PruebaDePosesion prueba)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<IIdentidadDeEmergencia>().VerificarAsync(prueba, CancellationToken.None);
    }
}
