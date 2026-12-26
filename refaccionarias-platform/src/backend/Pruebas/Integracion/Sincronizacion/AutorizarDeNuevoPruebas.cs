using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-845 (SPEC-SYN-001 §5, §7; ADR-018, decisiones 2 y 7; DEC-314, decisión 2; DEC-315, P3 y P4): «autorizar de nuevo» una PC <c>activa</c> o
/// <c>revocada</c> con un código nuevo, contra Kestrel real y certificados efímeros. Literales propios (L4); datos ficticios. Estado exacto y
/// concurrencia sobre la misma huella.
/// </summary>
public sealed class AutorizarDeNuevoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";
    private const string Tope = "core.licencia.tope_alcanzado";

    private static void AssertNoAutorizado(RespuestaHttp r, string? motivo)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{r.Numero}: {r.Texto}");
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal(motivo, r.Propiedad("motivo"));
    }

    private static void AssertPasa(RespuestaHttp r) => Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");

    private static string Hex(X509Certificate2 c) => MontajeConCertificadoDeCliente.HuellaHexadecimal(c);

    private static string Base64(X509Certificate2 c) => Convert.ToBase64String(Convert.FromHexString(Hex(c)));

    private static string DePc(Guid id) => $"id = UUID_TO_BIN('{id}')";

    private static Task RegistrarHuellaAsync(EscenarioDeSesion e, Guid pc, X509Certificate2 certificado) =>
        e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{Hex(certificado)}'), proteccion = 'software' WHERE {DePc(pc)}");

    /// <summary>Una PC del método anterior, activa, con la sesión de una cajera abierta desde ella.</summary>
    private static async Task<(PcDePrueba Pc, string Acceso)> PcConSesionAsync(EscenarioDeSesion e, string admin, string nombre, string usuario)
    {
        var pc = await e.NuevaPcActivaAsync(admin, nombre);
        await e.CrearUsuarioConRolAsync(usuario, []);
        var (acceso, _) = await e.SesionConPcAsync(usuario, pc);
        return (pc, acceso);
    }

    private static async Task<string> CodigoAsync(EscenarioDeSesion e, string admin, Guid id)
    {
        var r = await e.GenerarCodigoAsync(admin, id.ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        return r.Propiedad("codigo")!;
    }

    private static Task<string> UltimaBitacoraAsync(EscenarioDeSesion e, Guid pcId) => e.ConsultarEscalarAsync<string>(
        "SELECT CONCAT_WS('|', accion, IFNULL(NULLIF(JSON_UNQUOTE(JSON_EXTRACT(valores_anteriores, '$.huella')), 'null'), '-'), "
        + "IFNULL(NULLIF(JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.huella')), 'null'), '-')) "
        + $"FROM core_bitacora WHERE entidad = 'pc' AND entidad_id = UUID_TO_BIN('{pcId}') ORDER BY creado_en DESC, id DESC LIMIT 1");

    /// <summary>Activa con un cliente propio cuya conexión sale de la dirección de loopback dada: el servidor ve ese origen (<c>RemoteIpAddress</c>).</summary>
    private static async Task<(HttpStatusCode Estado, string Texto)> ActivarDesdeAsync(MontajeConCertificadoDeCliente m, string origen, X509Certificate2 certificado, object cuerpo)
    {
        using var manejador = new SocketsHttpHandler { UseCookies = false };

        // El certificado del servidor es el efímero del montaje (autofirmado, CN=127.0.0.1); la conexión no sale del equipo.
        manejador.SslOptions.RemoteCertificateValidationCallback = (_, recibido, _, _) => recibido is not null && recibido.Subject == "CN=127.0.0.1";
        manejador.SslOptions.ClientCertificates = [certificado];
        manejador.SslOptions.LocalCertificateSelectionCallback = (_, _, _, _, _) => certificado;
        manejador.ConnectCallback = async (contexto, cancelacion) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                socket.Bind(new IPEndPoint(IPAddress.Parse(origen), 0));
                await socket.ConnectAsync(contexto.DnsEndPoint, cancelacion);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
        using var cliente = new HttpClient(manejador) { BaseAddress = m.Direccion, Timeout = TimeSpan.FromSeconds(60) };
        using var respuesta = await cliente.PostAsJsonAsync(ActivacionDeEquipoPruebas.RutaActivar, cuerpo);
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_08_una_revocada_con_huella_A_se_autoriza_de_nuevo_con_B_conserva_id_nombre_tipo_e_historial_y_A_deja_de_entrar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (pc, acceso) = await PcConSesionAsync(e, admin, "Caja 1", "cajera");
        using (pc)
        {
            using var a = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var b = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, a);
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, a, acceso));
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/revocar", admin)).Estado);
            // Revocar puede cerrar o no las sesiones de la PC (IT-846): desde aquí se comprueba por GET /syn/equipo, que no usa sesión.
            var revocadaA = await ActivacionDeEquipoPruebas.EquipoAsync(m, a);
            Assert.Equal(("false", "revocada"), (revocadaA.Cuerpo.GetProperty("autorizado").ToString().ToLowerInvariant(), revocadaA.Propiedad("motivo")));
            var pcsAntes = await e.ContarAsync("syn_dispositivo");
            var antesDeBitacora = await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND entidad_id = UUID_TO_BIN('{pc.Id}')");
            var codigo = await CodigoAsync(e, admin, pc.Id);

            var r = await ActivacionDeEquipoPruebas.ActivarAsync(m, b, ActivacionDeEquipoPruebas.Cuerpo(codigo, "tpm", "Caja 1"));

            Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
            Assert.Equal(pc.Id.ToString(), r.Propiedad("dispositivoId"));
            Assert.Equal(pcsAntes, await e.ContarAsync("syn_dispositivo"));
            Assert.Equal(
                1L, await e.ContarAsync("syn_dispositivo", $"{DePc(pc.Id)} AND estado = 'activa' AND nombre = 'Caja 1' AND tipo = 'caja' AND proteccion = 'tpm' AND HEX(huella) = '{Hex(b)}'"));
            Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"HEX(huella) = '{Hex(a)}'"));
            // Dos códigos usados en la vida de la PC: el del alta y el de autorizar de nuevo; ninguno sin usar.
            Assert.Equal(2L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{pc.Id}') AND usado_en IS NOT NULL"));
            Assert.Equal(0L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{pc.Id}') AND usado_en IS NULL"));
            var deA = await ActivacionDeEquipoPruebas.EquipoAsync(m, a);
            Assert.Equal(("false", "no-reconocida"), (deA.Cuerpo.GetProperty("autorizado").ToString().ToLowerInvariant(), deA.Propiedad("motivo")));
            var deB = await ActivacionDeEquipoPruebas.EquipoAsync(m, b);
            Assert.Equal("true", deB.Cuerpo.GetProperty("autorizado").ToString().ToLowerInvariant());
            Assert.Equal((pc.Id.ToString(), "Caja 1", "caja"), (deB.Propiedad("dispositivoId"), deB.Propiedad("nombre"), deB.Propiedad("tipo")));
            Assert.Equal($"autorizar_de_nuevo|{Base64(a)}|{Base64(b)}", await UltimaBitacoraAsync(e, pc.Id));
            Assert.Equal(antesDeBitacora + 1, await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND entidad_id = UUID_TO_BIN('{pc.Id}')"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_2_una_activa_con_huella_A_sigue_entrando_hasta_usar_el_codigo_y_despues_solo_entra_B()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (pc, acceso) = await PcConSesionAsync(e, admin, "Caja 1", "cajera");
        using (pc)
        {
            using var a = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var b = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, a);
            var codigo = await CodigoAsync(e, admin, pc.Id);

            // Generar el código no corta nada: la PC sigue activa con A.
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, a, acceso));
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(pc.Id)} AND estado = 'activa' AND HEX(huella) = '{Hex(a)}'"));

            Assert.Equal(HttpStatusCode.Created, (await ActivacionDeEquipoPruebas.ActivarAsync(m, b, ActivacionDeEquipoPruebas.Cuerpo(codigo, "software", "Caja 1"))).Estado);

            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, a, acceso), "no-reconocida");
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, b, acceso));
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(pc.Id)} AND estado = 'activa' AND HEX(huella) = '{Hex(b)}'"));
            Assert.Equal($"autorizar_de_nuevo|{Base64(a)}|{Base64(b)}", await UltimaBitacoraAsync(e, pc.Id));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_315_P3_una_PC_del_metodo_anterior_se_autoriza_de_nuevo_y_conserva_su_clave_publica_sin_que_sirva()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (pc, acceso) = await PcConSesionAsync(e, admin, "Caja 1", "cajera");
        using (pc)
        {
            var desafio = (await e.DesafioAsync(pc.Id.ToString())).Propiedad("desafio")!;
            using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(pc.Id)} AND clave_publica IS NOT NULL AND huella IS NULL"));
            AssertPasa(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: pc.Id.ToString()));
            var codigo = await CodigoAsync(e, admin, pc.Id);

            Assert.Equal(HttpStatusCode.Created, (await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigo, "software", "Caja 1"))).Estado);

            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(pc.Id)} AND estado = 'activa' AND clave_publica IS NOT NULL AND HEX(huella) = '{Hex(cert)}'"));
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, pc.Id.ToString()), "no-reconocida");
            AssertNoAutorizado(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: pc.Id.ToString()), "no-reconocida");
            var inicio = await e.IniciarConPcAsync("cajera", new { id = pc.Id.ToString(), desafio, firma = pc.Firmar(desafio) }, pc.Id.ToString());
            AssertNoAutorizado(inicio, "no-reconocida");
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, cert, acceso));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_4_generar_codigo_sobre_una_suspendida_da_409_y_sobre_una_revocada_con_el_nombre_tomado_da_422_nombre_repetido()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        using var pcSuspendida = await e.NuevaPcActivaAsync(admin, "Suspendida");
        var idSuspendida = pcSuspendida.Id.ToString();
        var (idRevocada, codigoRevocada) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(EscenarioSincronizacion.RutaDe(idSuspendida) + "/suspender", admin)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(EscenarioSincronizacion.RutaDe(idRevocada) + "/revocar", admin)).Estado);

        var suspendida = await e.GenerarCodigoAsync(admin, idSuspendida);
        Assert.True(suspendida.Estado == HttpStatusCode.Conflict, $"{suspendida.Numero}: {suspendida.Texto}");
        Assert.Equal("syn.dispositivo.transicion_invalida", suspendida.Codigo);

        // Revocada sin que nadie tome su nombre: genera. Con el nombre tomado por otra no revocada: 422 y no queda código nuevo.
        var libre = await e.GenerarCodigoAsync(admin, idRevocada);
        Assert.Equal(HttpStatusCode.Created, libre.Estado);
        var tomado = await e.RegistrarAsync(admin, "Caja 1");
        Assert.Equal(HttpStatusCode.Created, tomado.Estado);
        var antes = await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{idRevocada}')");
        var repetida = await e.GenerarCodigoAsync(admin, idRevocada);
        Assert.True(repetida.Estado == HttpStatusCode.UnprocessableEntity, $"{repetida.Numero}: {repetida.Texto}");
        Assert.Equal("syn.dispositivo.nombre_repetido", repetida.Codigo);
        Assert.Equal(antes, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{idRevocada}')"));

        // El código que se generó antes de que otra PC tomara el nombre ya no autoriza: 422 uniforme y la PC sigue revocada, sin huella ni código gastado.
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        var codigo = libre.Propiedad("codigo")!;
        var intentos = await e.ContarAsync("syn_intento_activacion");
        var r = await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigo, "software", "Caja 1"));
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{r.Numero}: {r.Texto}");
        Assert.Equal("syn.activacion.no_valida", r.Codigo);

        // La comprobación explícita del nombre cuenta el intento; el índice único (última defensa) no lo cuenta.
        Assert.Equal(intentos + 1, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{idRevocada}') AND estado = 'revocada'"));
        Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"HEX(huella) = '{Hex(cert)}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{idRevocada}') AND usado_en IS NULL AND vence_en > '{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss}'"));
        Assert.NotEqual(codigoRevocada, codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task P4_con_la_licencia_llena_el_codigo_de_una_revocada_da_el_mismo_error_que_reactivar_y_el_de_una_activa_si_se_genera()
    {
        var licencia = new LicenciaDePrueba();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddScoped<ILicencias>(_ => new LicenciasDePrueba(licencia)));
        var admin = await e.AdministradorAsync();
        using var activa = await e.NuevaPcActivaAsync(admin, "Activa");
        var revocada = (await e.RegistrarAsync(admin, "Revocada")).Propiedad("id")!;
        using var pcSuspendida = await e.NuevaPcActivaAsync(admin, "Suspendida");
        var suspendida = pcSuspendida.Id.ToString();
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(EscenarioSincronizacion.RutaDe(revocada) + "/revocar", admin)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(EscenarioSincronizacion.RutaDe(suspendida) + "/suspender", admin)).Estado);
        licencia.Llena = true;

        var deRevocada = await e.GenerarCodigoAsync(admin, revocada);
        var reactivar = await e.PublicarAsync(EscenarioSincronizacion.RutaDe(suspendida) + "/reactivar", admin);
        var deActiva = await e.GenerarCodigoAsync(admin, activa.Id.ToString());

        Assert.True(deRevocada.Estado == HttpStatusCode.UnprocessableEntity, $"{deRevocada.Numero}: {deRevocada.Texto}");
        Assert.Equal(Tope, deRevocada.Codigo);
        Assert.Equal(reactivar.Estado, deRevocada.Estado);
        Assert.Equal(reactivar.Codigo, deRevocada.Codigo);
        Assert.Equal(0L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{revocada}')"));
        Assert.True(deActiva.Estado == HttpStatusCode.Created, $"{deActiva.Numero}: {deActiva.Texto}");
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{activa.Id}') AND usado_en IS NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_candado_de_huella_dos_PCs_con_el_mismo_certificado_a_la_vez_dejan_un_ganador_y_el_perdedor_suma_su_intento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();

        for (var ronda = 0; ronda < 5; ronda++)
        {
            // Una pendiente y una activa con otra huella (autorizar de nuevo) disputan el mismo certificado N.
            var (idPendiente, codigoPendiente) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, $"Pendiente {ronda}");
            var (idActiva, codigoInicial) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, $"Activa {ronda}");
            using var anterior = MontajeConCertificadoDeCliente.NuevoCertificado();
            Assert.Equal(HttpStatusCode.Created, (await ActivacionDeEquipoPruebas.ActivarAsync(m, anterior, ActivacionDeEquipoPruebas.Cuerpo(codigoInicial))).Estado);
            var codigoNuevo = await CodigoAsync(e, admin, Guid.Parse(idActiva));
            using var n = MontajeConCertificadoDeCliente.NuevoCertificado();
            var intentos = await e.ContarAsync("syn_intento_activacion");

            // Cada petición sale de otro origen (127.0.0.2 y 127.0.0.3): el candado por origen y el del código no las turnan, así que solo el de la huella
            // evita que las dos lleguen al índice único.
            var respuestas = await Task.WhenAll(
                Task.Run(() => ActivarDesdeAsync(m, "127.0.0.2", n, ActivacionDeEquipoPruebas.Cuerpo(codigoPendiente))),
                Task.Run(() => ActivarDesdeAsync(m, "127.0.0.3", n, ActivacionDeEquipoPruebas.Cuerpo(codigoNuevo))));

            Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
            var perdedora = respuestas.Single(r => r.Estado != HttpStatusCode.Created);
            Assert.True(perdedora.Estado == HttpStatusCode.UnprocessableEntity, $"{(int)perdedora.Estado}: {perdedora.Texto}");
            Assert.Contains("syn.activacion.no_valida", perdedora.Texto, StringComparison.Ordinal);
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"HEX(huella) = '{Hex(n)}' AND estado = 'activa'"));
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id IN (UUID_TO_BIN('{idPendiente}'), UUID_TO_BIN('{idActiva}')) AND HEX(huella) = '{Hex(n)}'"));

            // El que perdió suma su intento (el rechazo del candado de la huella, no el del índice único, que no suma): exactamente uno por ronda.
            Assert.Equal(intentos + 1, await e.ContarAsync("syn_intento_activacion"));
            Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id IN (UUID_TO_BIN('{idPendiente}'), UUID_TO_BIN('{idActiva}')) AND usado_en IS NULL AND vence_en > '{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss}'"));
        }
    }
}
