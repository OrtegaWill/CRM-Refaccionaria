using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-846 (ADR-018 decisión 7; DEC-314; CA-314-06): revocar una PC cierra sus sesiones en la misma transacción, por la ruta local y por la orden
/// <c>revocarPc</c>; suspender no las cierra. Kestrel real con certificado efímero para el equipo con huella. Datos ficticios.
/// </summary>
public sealed class RevocarCierraSesionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";

    private static string DePc(Guid pc) => $"dispositivo_id = UUID_TO_BIN('{pc}')";

    private static async Task<(PcDePrueba Pc, string Acceso, string Renovacion)> PcConSesionAsync(EscenarioDeSesion e, string admin, string nombre, string usuario)
    {
        var pc = await e.NuevaPcActivaAsync(admin, nombre);
        await e.CrearUsuarioConRolAsync(usuario, []);
        var (acceso, renovacion) = await e.SesionConPcAsync(usuario, pc);
        return (pc, acceso, renovacion);
    }

    private static Task RegistrarHuellaAsync(EscenarioDeSesion e, Guid pc, X509Certificate2 certificado) =>
        e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{MontajeConCertificadoDeCliente.HuellaHexadecimal(certificado)}'), proteccion = 'software' WHERE id = UUID_TO_BIN('{pc}')");

    private static void AssertRevocada(RespuestaHttp r, string motivo)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{r.Numero}: {r.Texto}");
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal(motivo, r.Propiedad("motivo"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_06_revocar_local_cierra_las_sesiones_de_la_PC_con_huella_y_de_la_del_metodo_anterior_y_deja_las_de_otras_PC()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (acceso, _, desde) = await e.AdministradorDesdeUnaPcAsync();
        var admin = await e.AdministradorAsync("otro-admin");
        var (conHuella, accesoH, renovH) = await PcConSesionAsync(e, admin, "Caja 1", "cajera");
        var (anterior, accesoA, renovA) = await PcConSesionAsync(e, admin, "Caja 2", "cajero");
        var (testigo, accesoT, _) = await PcConSesionAsync(e, admin, "Caja 3", "testigo");
        using (desde)
        using (conHuella)
        using (anterior)
        using (testigo)
        {
            using var certificado = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var deTestigo = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, conHuella.Id, certificado);
            await RegistrarHuellaAsync(e, testigo.Id, deTestigo);
            // La sesión de la PC testigo pasa a ser del mismo usuario que la de la PC con huella: solo el filtro por PC la distingue.
            await e.EjecutarAsync(
                "UPDATE core_sesion SET usuario_id = (SELECT u FROM (SELECT usuario_id AS u FROM core_sesion WHERE " + DePc(conHuella.Id) + " AND estado = 'activa') x) "
                + "WHERE " + DePc(testigo.Id) + " AND estado = 'activa'");
            Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, accesoH)).Estado);
            Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, null, accesoA, anterior.Id.ToString())).Estado);

            foreach (var pc in new[] { conHuella, anterior })
            {
                var r = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/revocar", acceso, desde);
                Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");
            }

            foreach (var pc in new[] { conHuella, anterior })
            {
                Assert.Equal(0L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc.Id)}"));
                Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'cerrada' AND motivo = 'pc_revocada' AND cerrada_en IS NOT NULL AND token_acceso_resumen IS NULL AND token_renovacion_resumen IS NULL AND {DePc(pc.Id)}"));
            }

            AssertRevocada(await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, accesoH), "revocada");
            AssertRevocada(await m.EnviarAsync(HttpMethod.Get, Permisos, null, accesoA, anterior.Id.ToString()), "revocada");

            var renovacionH = await m.EnviarAsync(HttpMethod.Post, "/api/v1/core/sesiones/renovar", certificado, null, null, new { tokenRenovacion = renovH });
            Assert.NotEqual(HttpStatusCode.OK, renovacionH.Estado);
            var renovacionA = await e.RenovarConPcAsync(renovA, null, anterior.Id.ToString());
            Assert.NotEqual(HttpStatusCode.OK, renovacionA.Estado);

            // Las sesiones de otras PC (la testigo y la del administrador) siguen abiertas y funcionando.
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(testigo.Id)}"));
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(desde.Id)}"));
            Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, deTestigo, accesoT)).Estado);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_06_si_el_cierre_de_sesiones_falla_no_se_revoca_ni_se_publica_ni_se_bitacoriza()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddScoped<ICierreDeSesionesDePc, CierreQueLanza>());
        var (acceso, _, desde) = await e.AdministradorDesdeUnaPcAsync();
        var (pc, _, _) = await PcConSesionAsync(e, await e.AdministradorAsync("otro-admin"), "Caja 1", "cajera");
        using (desde)
        using (pc)
        {
            var bitacora = await e.ContarAsync("core_bitacora", "1 = 1");
            var bandeja = await e.ContarAsync("syn_bandeja_salida", "1 = 1");
            var version = await e.ConsultarEscalarAsync<long>($"SELECT version FROM syn_dispositivo WHERE id = UUID_TO_BIN('{pc.Id}')");

            var r = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/revocar", acceso, desde);

            Assert.NotEqual(HttpStatusCode.OK, r.Estado);
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{pc.Id}') AND estado = 'activa'"));
            Assert.Equal(version, await e.ConsultarEscalarAsync<long>($"SELECT version FROM syn_dispositivo WHERE id = UUID_TO_BIN('{pc.Id}')"));
            Assert.Equal(bitacora, await e.ContarAsync("core_bitacora", "1 = 1"));
            Assert.Equal(bandeja, await e.ContarAsync("syn_bandeja_salida", "1 = 1"));
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc.Id)}"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_06_la_orden_revocarPc_del_central_cierra_las_sesiones_de_la_PC_en_la_sucursal()
    {
        await using var p = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await p.Sucursal.AdministradorAsync();
        var (pc, acceso, _) = await PcConSesionAsync(p.Sucursal, admin, "Caja 1", "cajera");
        var (otra, accesoOtra, _) = await PcConSesionAsync(p.Sucursal, admin, "Caja 2", "cajero");
        using (pc)
        using (otra)
        {
            var orden = await p.Central.Servicios.CreateAsyncScope().ServiceProvider.GetRequiredService<EmitirOrden>()
                .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "revocarPc", pc.Id, CancellationToken.None);
            Assert.True(orden.EsCorrecto, orden.Error?.Codigo);
            Assert.Equal(VueltaDelEnlace.Enviada, await p.LatidoAsync());
            Assert.Equal(VueltaDeCambios.Aplicados, await p.EnAlcanceAsync(s => s.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None)));

            Assert.Equal(1L, await p.Sucursal.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{pc.Id}') AND estado = 'revocada'"));
            Assert.Equal(0L, await p.Sucursal.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc.Id)}"));
            Assert.Equal(1L, await p.Sucursal.ContarAsync("core_sesion", $"estado = 'cerrada' AND motivo = 'pc_revocada' AND {DePc(pc.Id)}"));
            Assert.Equal(1L, await p.Sucursal.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(otra.Id)}"));
            Assert.Equal(HttpStatusCode.OK, (await p.Sucursal.ConPcAsync(HttpMethod.Get, Permisos, accesoOtra, otra)).Estado);
            AssertRevocada(await p.Sucursal.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc), "revocada");
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_06_suspender_no_cierra_la_sesion_pero_la_siguiente_peticion_da_403_suspendida()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (acceso, _, desde) = await e.AdministradorDesdeUnaPcAsync();
        var (pc, accesoPc, _) = await PcConSesionAsync(e, await e.AdministradorAsync("otro-admin"), "Caja 1", "cajera");
        using (desde)
        using (pc)
        {
            var r = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/suspender", acceso, desde);
            Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");

            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc.Id)}"));
            Assert.Equal(0L, await e.ContarAsync("core_sesion", "motivo = 'pc_revocada'"));
            AssertRevocada(await e.ConPcAsync(HttpMethod.Get, Permisos, accesoPc, pc), "suspendida");
        }
    }

    private sealed class CierreQueLanza : ICierreDeSesionesDePc
    {
        public Task<int> CerrarAsync(Guid dispositivoId, DateTimeOffset ahora, CancellationToken cancelacion) =>
            throw new InvalidOperationException("Falla ficticia del cierre.");
    }
}
