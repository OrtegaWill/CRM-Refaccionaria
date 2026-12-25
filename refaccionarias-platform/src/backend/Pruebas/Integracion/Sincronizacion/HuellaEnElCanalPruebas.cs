using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-842 (ADR-018, decisiones 3 a 5; DEC-314; DEC-315 P1 y P2; enmienda de SPEC-SYN-001 §5): la huella del equipo sale de la conexión TLS,
/// contra Kestrel real con certificados efímeros (<see cref="MontajeConCertificadoDeCliente"/>). Las sesiones se abren por el método anterior
/// en el escenario; después se registra la huella en la base, como lo hará la activación nueva (IT-844). Datos ficticios.
/// </summary>
public sealed class HuellaEnElCanalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";

    private static void AssertNoAutorizado(RespuestaHttp r, string? motivo)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{r.Numero}: {r.Texto}");
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal(motivo, r.Propiedad("motivo"));
    }

    private static void AssertPasa(RespuestaHttp r) => Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");

    private static Task RegistrarHuellaAsync(EscenarioDeSesion e, Guid pc, X509Certificate2 certificado) =>
        e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{MontajeConCertificadoDeCliente.HuellaHexadecimal(certificado)}'), proteccion = 'software' WHERE id = UUID_TO_BIN('{pc}')");

    /// <summary>Una PC del método anterior, activa, con la sesión de una cajera abierta desde ella.</summary>
    private static async Task<(PcDePrueba Pc, string Acceso)> PcConSesionAsync(EscenarioDeSesion e, string admin, string nombre, string usuario)
    {
        var pc = await e.NuevaPcActivaAsync(admin, nombre);
        await e.CrearUsuarioConRolAsync(usuario, []);
        var (acceso, _) = await e.SesionConPcAsync(usuario, pc);
        return (pc, acceso);
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_03_sin_certificado_ni_X_Dispositivo_da_403_y_un_certificado_no_registrado_da_no_reconocida()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using (pc)
        {
            using var registrado = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var ajeno = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, registrado);

            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso), null);
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, ajeno, acceso), "no-reconocida");
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_315_P2_un_certificado_no_registrado_con_un_X_Dispositivo_valido_del_metodo_anterior_da_no_reconocida()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using (pc)
        {
            using var ajeno = MontajeConCertificadoDeCliente.NuevoCertificado();

            // El encabezado es válido: sin certificado, la misma petición entra.
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, pc.Id.ToString()));
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, ajeno, acceso, pc.Id.ToString()), "no-reconocida");
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_04_sin_certificado_la_huella_en_un_encabezado_o_en_el_cuerpo_no_identifica()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using (pc)
        {
            using var registrado = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, registrado);
            var hex = MontajeConCertificadoDeCliente.HuellaHexadecimal(registrado);
            var cuerpo = new { huella = hex, certificado = Convert.ToBase64String(registrado.RawData) };

            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, null, null, ("X-Huella", hex)), null);
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, hex), null);
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, hex.ToLowerInvariant()), null);
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, null, cuerpo), null);
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, null, null, ("X-Client-Cert", Convert.ToBase64String(registrado.RawData))), null);

            // Con la conexión, la misma PC sí entra: lo que falta arriba es solo el certificado.
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_05_una_PC_con_huella_no_entra_por_su_id_ni_por_la_prueba_de_posesion_con_la_clave_que_conserva()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using (pc)
        {
            // Desafío pedido antes de tener huella: su firma con la clave pública conservada (P3) es válida.
            var desafio = (await e.DesafioAsync(pc.Id.ToString())).Propiedad("desafio")!;
            using var registrado = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, registrado);
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{pc.Id}') AND clave_publica IS NOT NULL AND estado = 'activa'"));

            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, pc.Id.ToString()), "no-reconocida");
            AssertNoAutorizado(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: pc.Id.ToString()), "no-reconocida");

            var inicio = await e.IniciarConPcAsync("cajera", new { id = pc.Id.ToString(), desafio, firma = pc.Firmar(desafio) }, pc.Id.ToString());
            AssertNoAutorizado(inicio, "no-reconocida");
            Assert.Equal(1L, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_posesion_no_valida'"));
            AssertNoAutorizado(await e.DesafioAsync(pc.Id.ToString()), "no-reconocida");
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_06_suspender_o_revocar_en_la_base_corta_la_siguiente_peticion_sin_cerrar_la_sesion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using (pc)
        {
            using var registrado = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, registrado);
            var dePc = $"id = UUID_TO_BIN('{pc.Id}')";

            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso));
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso));

            await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE {dePc}");
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso), "suspendida");

            await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'activa' WHERE {dePc}");
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso));

            await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE {dePc}");
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, registrado, acceso), "revocada");

            // La sesión siguió abierta todo el tiempo: el corte salió del estado del equipo, consultado en cada petición.
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND dispositivo_id = UUID_TO_BIN('{pc.Id}')"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_10_un_certificado_registrado_en_la_base_de_otra_sucursal_da_no_reconocida()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var otra = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using var deLaOtra = await otra.NuevaPcActivaAsync(await otra.AdministradorAsync(), "Caja de la otra");
        using (pc)
        {
            using var propio = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var ajeno = MontajeConCertificadoDeCliente.NuevoCertificado();
            await RegistrarHuellaAsync(e, pc.Id, propio);
            await RegistrarHuellaAsync(otra, deLaOtra.Id, ajeno);
            Assert.Equal(1L, await otra.ContarAsync("syn_dispositivo", "huella IS NOT NULL AND estado = 'activa'"));

            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, ajeno, acceso), "no-reconocida");
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, propio, acceso));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_314_11_una_PC_del_metodo_anterior_sin_certificado_sigue_entrando_igual()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (pc, acceso) = await PcConSesionAsync(e, await e.AdministradorAsync(), "Caja 1", "cajera");
        using (pc)
        {
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, null, acceso, pc.Id.ToString()));
            AssertPasa(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: pc.Id.ToString()));
            Assert.Equal(HttpStatusCode.OK, (await e.DesafioAsync(pc.Id.ToString())).Estado);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_842_8_la_huella_se_calcula_igual_con_ECDSA_P256_y_con_RSA_2048()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (conEcdsa, accesoEcdsa) = await PcConSesionAsync(e, admin, "Caja 1", "cajera");
        var (conRsa, accesoRsa) = await PcConSesionAsync(e, admin, "Caja 2", "cajero");
        using (conEcdsa)
        using (conRsa)
        {
            using var ecdsa = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var rsa = MontajeConCertificadoDeCliente.NuevoCertificado(rsa: true);
            Assert.NotNull(ecdsa.GetECDsaPublicKey());
            Assert.NotNull(rsa.GetRSAPublicKey());
            await RegistrarHuellaAsync(e, conEcdsa.Id, ecdsa);
            await RegistrarHuellaAsync(e, conRsa.Id, rsa);

            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, ecdsa, accesoEcdsa));
            AssertPasa(await m.EnviarAsync(HttpMethod.Get, Permisos, rsa, accesoRsa));

            // Cada certificado identifica a su PC: con el de la otra, la terminal no es la de la sesión.
            AssertNoAutorizado(await m.EnviarAsync(HttpMethod.Get, Permisos, rsa, accesoEcdsa), null);
        }
    }
}

/// <summary>IT-842: la forma de <see cref="HuellaDeConexion"/> obliga a que la huella salga de un certificado (ADR-018, decisión 4). Sin base.</summary>
public sealed class HuellaEnElCanalContratoPruebas
{
    [Fact]
    public void IT_842_sin_certificado_no_hay_huella_y_con_certificado_son_32_bytes_del_SHA_256_de_RawData()
    {
        Assert.Null(HuellaDeConexion.DeCertificado(null));
        foreach (var rsa in new[] { false, true })
        {
            using var certificado = MontajeConCertificadoDeCliente.NuevoCertificado(rsa: rsa);
            var huella = HuellaDeConexion.DeCertificado(certificado)!;
            Assert.Equal(32, huella.Bytes.Length);
            Assert.Equal(SHA256.HashData(certificado.RawData), huella.Bytes);
            Assert.Equal(MontajeConCertificadoDeCliente.HuellaHexadecimal(certificado)[..8].ToLowerInvariant(), huella.ToString());
            Assert.Equal(huella, HuellaDeConexion.DeCertificado(certificado));
        }
    }

    [Fact]
    public void IT_842_la_huella_no_tiene_constructor_publico_ni_fabrica_desde_texto_o_bytes()
    {
        var tipo = typeof(HuellaDeConexion);
        Assert.Empty(tipo.GetConstructors(BindingFlags.Public | BindingFlags.Instance));
        var fabricas = tipo.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.ReturnType == tipo || f.ReturnType == typeof(HuellaDeConexion))
            .ToList();
        Assert.Equal(["DeCertificado"], fabricas.Select(f => f.Name));
        Assert.Equal([typeof(X509Certificate2)], fabricas[0].GetParameters().Select(p => p.ParameterType));

        // Ni conversiones implícitas o explícitas, ni métodos públicos que reciban texto, bytes o memoria y devuelvan una huella.
        Type[] prohibidos = [typeof(string), typeof(byte[]), typeof(ReadOnlySpan<byte>), typeof(ReadOnlyMemory<byte>), typeof(Memory<byte>), typeof(Span<byte>)];
        foreach (var metodo in tipo.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
        {
            if (metodo.ReturnType == tipo)
            {
                Assert.DoesNotContain(metodo.GetParameters(), p => prohibidos.Contains(p.ParameterType));
            }
        }

        // Tampoco se puede escribir la huella desde fuera.
        Assert.DoesNotContain(tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance), p => p.CanWrite);
    }
}
