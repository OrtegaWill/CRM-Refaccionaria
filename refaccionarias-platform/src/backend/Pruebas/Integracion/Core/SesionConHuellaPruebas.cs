using System.Net;
using System.Security.Cryptography.X509Certificates;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-843 (ADR-018, decisión 3; DEC-314; DEC-315 P1 y P2; enmienda de SPEC-SYN-001 §5, fila «Sesión»): abrir y renovar la sesión con el
/// certificado de la conexión TLS, sin desafío, contra Kestrel real y certificados efímeros (<see cref="MontajeConCertificadoDeCliente"/>).
/// Las PCs se activan por el método anterior y después se les registra la huella, como lo hará la activación nueva (IT-844). Datos ficticios.
/// </summary>
public sealed class SesionConHuellaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Iniciar = "/api/v1/core/sesiones";
    private const string Renovar = "/api/v1/core/sesiones/renovar";

    private static Task RegistrarHuellaAsync(EscenarioDeSesion e, PcDePrueba pc, X509Certificate2 certificado) =>
        e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{MontajeConCertificadoDeCliente.HuellaHexadecimal(certificado)}'), proteccion = 'software' WHERE id = UUID_TO_BIN('{pc.Id}')");

    private static Task<RespuestaHttp> IniciarAsync(MontajeConCertificadoDeCliente m, X509Certificate2? certificado, object? cuerpoDispositivo = null, string? encabezado = null, params (string, string)[] cabeceras) =>
        m.EnviarAsync(HttpMethod.Post, Iniciar, certificado, null, encabezado, new { nombreAcceso = "cajera", contrasena = EscenarioDeSesion.Contrasena, dispositivo = cuerpoDispositivo }, cabeceras);

    private static Task<RespuestaHttp> RenovarAsync(MontajeConCertificadoDeCliente m, X509Certificate2? certificado, string renovacion, object? cuerpoDispositivo = null, string? encabezado = null) =>
        m.EnviarAsync(HttpMethod.Post, Renovar, certificado, null, encabezado, new { tokenRenovacion = renovacion, dispositivo = cuerpoDispositivo });

    private static string TokenDeRenovacion(RespuestaHttp r) =>
        (r.Cuerpo.TryGetProperty("tokens", out var t) ? t : r.Cuerpo).GetProperty("tokenRenovacion").GetString()!;

    private static void AssertExito(RespuestaHttp r) => Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");

    private static void AssertTerminalRechazada(RespuestaHttp r, string? motivo)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{r.Numero}: {r.Texto}");
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal(motivo, r.Propiedad("motivo"));
    }

    /// <summary>Las sesiones activas de una PC con huella: la del administrador, abierta con la terminal de desarrollo, no cuenta.</summary>
    private static readonly string ActivasDePcs = $"estado = 'activa' AND dispositivo_id <> UUID_TO_BIN('{EscenarioDeSesion.DispositivoId}')";

    private static string DePc(PcDePrueba pc) => $"dispositivo_id = UUID_TO_BIN('{pc.Id}')";

    /// <summary>Una PC activa del método anterior, con el certificado registrado como su huella y la cajera lista.</summary>
    private static async Task<(PcDePrueba Pc, X509Certificate2 Certificado)> PcConHuellaAsync(EscenarioDeSesion e, string admin, string nombre)
    {
        var pc = await e.NuevaPcActivaAsync(admin, nombre);
        var certificado = MontajeConCertificadoDeCliente.NuevoCertificado();
        await RegistrarHuellaAsync(e, pc, certificado);
        return (pc, certificado);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_843_AC1_y_AC2_un_equipo_activo_inicia_y_renueva_sin_dispositivo_ni_X_Dispositivo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (pc, certificado) = await PcConHuellaAsync(e, await e.AdministradorAsync(), "Caja 1");
        using (pc)
        using (certificado)
        {
            var inicio = await IniciarAsync(m, certificado);
            AssertExito(inicio);
            Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), inicio.Cuerpo.GetProperty("sucursalId").GetString());
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc)}"));
            var primero = TokenDeRenovacion(inicio);

            var renovada = await RenovarAsync(m, certificado, primero);
            AssertExito(renovada);
            Assert.NotEqual(primero, TokenDeRenovacion(renovada));
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc)}"));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_843_AC3_con_huella_el_dispositivo_del_cuerpo_y_el_encabezado_de_otra_PC_se_ignoran()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        var admin = await e.AdministradorAsync();
        var (pcA, certificadoA) = await PcConHuellaAsync(e, admin, "Caja A");
        using var pcB = await e.NuevaPcActivaAsync(admin, "Caja B");
        using (pcA)
        using (certificadoA)
        {
            var deB = await e.PruebaAsync(pcB);
            var inicio = await IniciarAsync(m, certificadoA, deB, pcB.Id.ToString());
            AssertExito(inicio);
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pcA)}"));
            Assert.Equal(0L, await e.ContarAsync("core_sesion", DePc(pcB)));

            var renovada = await RenovarAsync(m, certificadoA, TokenDeRenovacion(inicio), await e.PruebaAsync(pcB), pcB.Id.ToString());
            AssertExito(renovada);
            Assert.Equal(0L, await e.ContarAsync("core_sesion", DePc(pcB)));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_315_P2_un_certificado_no_registrado_con_una_prueba_valida_de_otra_PC_da_no_reconocida_y_no_abre_sesion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        using var pcB = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja B");
        using var ajeno = MontajeConCertificadoDeCliente.NuevoCertificado();

        // Sin certificado, la misma prueba abre sesión: lo único que falla abajo es el certificado.
        AssertExito(await IniciarAsync(m, null, await e.PruebaAsync(pcB), pcB.Id.ToString()));
        var antes = await e.ContarAsync("core_sesion", ActivasDePcs);

        AssertTerminalRechazada(await IniciarAsync(m, ajeno, await e.PruebaAsync(pcB), pcB.Id.ToString()), "no-reconocida");
        Assert.Equal(antes, await e.ContarAsync("core_sesion", ActivasDePcs));
        Assert.Equal(1L, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_desconocido' AND dispositivo_id IS NULL AND sucursal_id IS NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_04_sin_certificado_la_huella_en_un_encabezado_o_en_el_cuerpo_no_abre_sesion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (pc, certificado) = await PcConHuellaAsync(e, await e.AdministradorAsync(), "Caja 1");
        using (pc)
        using (certificado)
        {
            var hex = MontajeConCertificadoDeCliente.HuellaHexadecimal(certificado);
            var dePropio = new { huella = hex, certificado = Convert.ToBase64String(certificado.RawData), id = hex, desafio = hex, firma = hex };

            AssertTerminalRechazada(await IniciarAsync(m, null, null, null, ("X-Huella", hex)), null);
            AssertTerminalRechazada(await IniciarAsync(m, null, null, hex), null);
            AssertTerminalRechazada(await IniciarAsync(m, null, dePropio, null, ("X-Client-Cert", Convert.ToBase64String(certificado.RawData))), null);
            Assert.Equal(0L, await e.ContarAsync("core_sesion", ActivasDePcs));

            // Con la conexión, el mismo equipo sí entra.
            AssertExito(await IniciarAsync(m, certificado));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_843_AC6_renovar_con_el_certificado_de_otro_equipo_cierra_la_sesion_con_otro_dispositivo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        var admin = await e.AdministradorAsync();
        var (pcA, certificadoA) = await PcConHuellaAsync(e, admin, "Caja A");
        var (pcB, certificadoB) = await PcConHuellaAsync(e, admin, "Caja B");
        using (pcA)
        using (pcB)
        using (certificadoA)
        using (certificadoB)
        {
            var inicio = await IniciarAsync(m, certificadoA);
            AssertExito(inicio);
            var renovacion = TokenDeRenovacion(inicio);

            var ajena = await RenovarAsync(m, certificadoB, renovacion);
            Assert.Equal(HttpStatusCode.Unauthorized, ajena.Estado);
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'cerrada' AND motivo = 'otro_dispositivo' AND {DePc(pcA)}"));

            // El token ya no sirve ni para el dueño.
            Assert.Equal(HttpStatusCode.Unauthorized, (await RenovarAsync(m, certificadoA, renovacion)).Estado);
            Assert.Equal(0L, await e.ContarAsync("core_sesion", ActivasDePcs));
        }
    }

    [Theory(Timeout = 180_000)]
    [InlineData("suspendida")]
    [InlineData("revocada")]
    public async Task IT_843_AC7_un_equipo_suspendido_o_revocado_no_abre_ni_renueva_sesion(string estado)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (pc, certificado) = await PcConHuellaAsync(e, await e.AdministradorAsync(), "Caja 1");
        using (pc)
        using (certificado)
        {
            var renovacion = TokenDeRenovacion(await IniciarAsync(m, certificado));
            await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = '{estado}' WHERE id = UUID_TO_BIN('{pc.Id}')");

            AssertTerminalRechazada(await IniciarAsync(m, certificado), estado);
            AssertTerminalRechazada(await RenovarAsync(m, certificado, renovacion), estado);
            // El rechazo queda atribuido a la PC dueña de la huella y a su sucursal (IT-690).
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'rechazada' AND motivo = 'dispositivo_no_activo' AND {DePc(pc)} AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_11_una_PC_del_metodo_anterior_sin_certificado_abre_y_renueva_con_desafio_y_firma()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja vieja");

        var inicio = await IniciarAsync(m, null, await e.PruebaAsync(pc), pc.Id.ToString());
        AssertExito(inicio);
        Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc)}"));
        AssertExito(await RenovarAsync(m, null, TokenDeRenovacion(inicio), await e.PruebaAsync(pc), pc.Id.ToString()));

        // Sin prueba ni certificado no hay manera de renovar.
        Assert.Equal(HttpStatusCode.Forbidden, (await RenovarAsync(m, null, TokenDeRenovacion(inicio))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_843_la_sesion_con_huella_funciona_en_conexiones_nuevas_y_reanudadas_y_sin_certificado_falla_cerrado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (pc, certificado) = await PcConHuellaAsync(e, await e.AdministradorAsync(), "Caja 1");
        using (pc)
        using (certificado)
        {
            // Una conexión TLS nueva por petición (el cliente de prueba crea un manejador cada vez): Linux y Windows reanudan la sesión TLS
            // cuando pueden, y en toda reanudación el certificado debe llegar a la ruta o el equipo se rechaza.
            var renovacion = TokenDeRenovacion(await IniciarAsync(m, certificado));
            for (var i = 0; i < 4; i++)
            {
                var r = await RenovarAsync(m, certificado, renovacion);
                AssertExito(r);
                renovacion = TokenDeRenovacion(r);
            }

            // Si el certificado no llegara, la misma petición no se atiende como del equipo.
            AssertTerminalRechazada(await RenovarAsync(m, null, renovacion), null);
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DePc(pc)}"));
        }
    }
}
