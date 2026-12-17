using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Prueba de posesión al iniciar y renovar la sesión, y validación de la PC en cada petición (criterios 4 y 5 de IT-018;
/// SPEC-SYN-001 §5 y §6; ADR-016 puntos 2 y 3; DEC-090, DEC-094). La firma cruzada con WebCrypto es la prueba unitaria
/// <c>ClavePublicaPruebas</c>. Datos ficticios.
/// </summary>
public sealed class PosesionYCanalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";

    /// <summary>Las sesiones abiertas desde una PC real: la terminal de desarrollo, con la que se arman las pruebas, queda fuera.</summary>
    private static readonly string SoloDePc = $"estado = 'activa' AND dispositivo_id <> UUID_TO_BIN('{EscenarioDeSesion.DispositivoId}')";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static void AssertDispositivoNoAutorizado(RespuestaHttp r, string? motivo)
    {
        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal("acceso-denegado", r.Tipo);
        Assert.Equal(motivo, r.Propiedad("motivo"));
        if (motivo is null)
        {
            Assert.False(r.Cuerpo.TryGetProperty("motivo", out _), "El 403 de una PC que no está registrada no debe traer motivo.");
        }
    }

    // ---- desafío ----

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_el_desafio_son_32_bytes_en_base64url_de_un_solo_uso_y_vence_en_60_segundos()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");

        var uno = await e.DesafioAsync(pc.Id.ToString());
        var dos = await e.DesafioAsync(pc.Id.ToString());

        Assert.Equal(HttpStatusCode.OK, uno.Estado);
        Assert.Equal(["desafio", "venceEn"], uno.Cuerpo.EnumerateObject().Select(p => p.Name));
        var texto = uno.Propiedad("desafio")!;
        Assert.Equal(32, Base64Url.DecodeFromChars(texto).Length);
        Assert.Equal(43, texto.Length);
        Assert.NotEqual(texto, dos.Propiedad("desafio"));
        Assert.Equal(e.Reloj.Ahora.AddSeconds(60), uno.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        Assert.Equal("no-store", uno.Original.Headers.CacheControl?.ToString());
        Assert.DoesNotContain(texto, await e.VolcarAsync("syn_desafio"), StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_el_desafio_de_una_PC_desconocida_suspendida_revocada_o_pendiente_da_403_con_su_motivo()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var suspendida = await e.NuevaPcActivaAsync(token, "Suspendida");
        using var revocada = await e.NuevaPcActivaAsync(token, "Revocada");
        var pendiente = (await e.RegistrarAsync(token, "Pendiente")).Propiedad("id")!;
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(suspendida.Id.ToString()) + "/suspender", token);
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(revocada.Id.ToString()) + "/revocar", token);

        AssertDispositivoNoAutorizado(await e.DesafioAsync(suspendida.Id.ToString()), "suspendida");
        AssertDispositivoNoAutorizado(await e.DesafioAsync(revocada.Id.ToString()), "revocada");
        AssertDispositivoNoAutorizado(await e.DesafioAsync(pendiente), "no-reconocida");
        AssertDispositivoNoAutorizado(await e.DesafioAsync(Guid.NewGuid().ToString()), null);
        AssertDispositivoNoAutorizado(await e.DesafioAsync("no-es-un-guid"), null);
        Assert.Equal(0, await e.ContarAsync("syn_desafio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_cada_PC_conserva_a_lo_mas_20_desafios_vivos_y_la_tabla_no_crece_sin_tope()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        // Un desafío viejo, fechado con el reloj del escenario (no con la hora real de la base): ya venció hace semanas.
        var viejo = e.Reloj.Ahora.AddDays(-29).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        await e.EjecutarAsync(
            "INSERT INTO syn_desafio (id, pc_id, resumen, creado_en, vence_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{pc.Id}'), UNHEX(SHA2('viejo', 256)), '{viejo}', '{viejo}')");

        // Veinticinco vivos sembrados a mano: un solo origen ya no puede acumularlos por la ruta (DEC-212, N-06).
        var ahora = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        var vence = e.Reloj.Ahora.AddSeconds(60).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 0; i < 25; i++)
        {
            await e.EjecutarAsync(
                "INSERT INTO syn_desafio (id, pc_id, resumen, creado_en, vence_en) VALUES "
                + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{pc.Id}'), UNHEX(SHA2('vivo-{i}', 256)), '{ahora}', '{vence}')");
        }

        Assert.Equal(HttpStatusCode.OK, (await e.DesafioAsync(pc.Id.ToString())).Estado);

        Assert.Equal(20, await e.ContarAsync("syn_desafio"));
        Assert.Equal(0, await e.ContarAsync("syn_desafio", $"vence_en < '{e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)}'"));
    }

    // ---- iniciar sesión ----

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_firma_correcta_abre_sesion_y_la_ata_a_la_PC()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");

        var r = await e.IniciarConPcAsync("ana", await e.PruebaAsync(pc), pc.Id.ToString());

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(1, await e.ContarAsync("core_sesion", $"estado = 'activa' AND dispositivo_id = UUID_TO_BIN('{pc.Id}')"));
        Assert.Equal(1, await e.ContarAsync("syn_desafio", "consumido_en IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_firma_de_otra_clave_da_403_con_motivo_no_reconocida_y_queda_en_el_historial_sin_abrir_sesion()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        using var intrusa = new PcDePrueba(pc.Id, EscenarioSincronizacion.NuevaClave());
        await e.CrearUsuarioAsync("ana");
        var desafio = (await e.DesafioAsync(pc.Id.ToString())).Propiedad("desafio")!;

        var r = await e.IniciarConPcAsync("ana", new { id = pc.Id.ToString(), desafio, firma = intrusa.Firmar(desafio) }, pc.Id.ToString());

        AssertDispositivoNoAutorizado(r, "no-reconocida");
        Assert.Equal(0, await e.ContarAsync("core_sesion", SoloDePc));
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_posesion_no_valida'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_un_desafio_reutilizado_da_403_aunque_la_firma_sea_correcta()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");
        var prueba = await e.PruebaAsync(pc);

        var primera = await e.IniciarConPcAsync("ana", prueba, pc.Id.ToString());
        var repetida = await e.IniciarConPcAsync("ana", prueba, pc.Id.ToString());

        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        AssertDispositivoNoAutorizado(repetida, "no-reconocida");
        Assert.Equal(1, await e.ContarAsync("core_sesion", SoloDePc));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_un_desafio_vence_a_los_60_segundos()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");
        var enTiempo = await e.PruebaAsync(pc);
        var vencido = await e.PruebaAsync(pc);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(59));
        var aTiempo = await e.IniciarConPcAsync("ana", enTiempo, pc.Id.ToString());
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));

        var tarde = await e.IniciarConPcAsync("ana", vencido, pc.Id.ToString());

        Assert.Equal(HttpStatusCode.OK, aTiempo.Estado);
        AssertDispositivoNoAutorizado(tarde, "no-reconocida");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_un_desafio_que_el_servidor_no_emitio_o_emitido_a_otra_PC_da_403()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var a = await e.NuevaPcActivaAsync(token, "A");
        using var b = await e.NuevaPcActivaAsync(token, "B");
        await e.CrearUsuarioAsync("ana");
        var inventado = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var deA = (await e.DesafioAsync(a.Id.ToString())).Propiedad("desafio")!;

        var noEmitido = await e.IniciarConPcAsync("ana", new { id = a.Id.ToString(), desafio = inventado, firma = a.Firmar(inventado) }, a.Id.ToString());
        var deOtra = await e.IniciarConPcAsync("ana", new { id = b.Id.ToString(), desafio = deA, firma = b.Firmar(deA) }, b.Id.ToString());
        var sinForma = await e.IniciarConPcAsync("ana", new { id = a.Id.ToString(), desafio = "corto", firma = a.Firmar("corto") }, a.Id.ToString());

        AssertDispositivoNoAutorizado(noEmitido, "no-reconocida");
        AssertDispositivoNoAutorizado(deOtra, "no-reconocida");
        AssertDispositivoNoAutorizado(sinForma, "no-reconocida");
        Assert.Equal(0, await e.ContarAsync("core_sesion", SoloDePc));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("der")]
    [InlineData("vacia")]
    [InlineData("basura")]
    [InlineData("alterada")]
    public async Task AC_SYN_01_una_firma_con_forma_incorrecta_o_alterada_da_403(string forma)
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");
        var desafio = (await e.DesafioAsync(pc.Id.ToString())).Propiedad("desafio")!;
        var buena = pc.Firmar(desafio);
        var firma = forma switch
        {
            "der" => Base64Url.EncodeToString(pc.Clave.SignData(System.Text.Encoding.UTF8.GetBytes(desafio), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)),
            "vacia" => string.Empty,
            "basura" => "!!!no es base64url!!!",
            _ => (buena[0] == 'A' ? "B" : "A") + buena[1..],
        };

        var r = await e.IniciarConPcAsync("ana", new { id = pc.Id.ToString(), desafio, firma }, pc.Id.ToString());

        AssertDispositivoNoAutorizado(r, "no-reconocida");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_PC_suspendida_o_revocada_da_403_con_su_motivo_aunque_el_desafio_se_pidio_antes()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var suspendida = await e.NuevaPcActivaAsync(token, "Suspendida");
        using var revocada = await e.NuevaPcActivaAsync(token, "Revocada");
        await e.CrearUsuarioAsync("ana");
        var pruebaS = await e.PruebaAsync(suspendida);
        var pruebaR = await e.PruebaAsync(revocada);
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(suspendida.Id.ToString()) + "/suspender", token);
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(revocada.Id.ToString()) + "/revocar", token);

        AssertDispositivoNoAutorizado(await e.IniciarConPcAsync("ana", pruebaS, suspendida.Id.ToString()), "suspendida");
        AssertDispositivoNoAutorizado(await e.IniciarConPcAsync("ana", pruebaR, revocada.Id.ToString()), "revocada");
        Assert.Equal(0, await e.ContarAsync("core_sesion", SoloDePc));
        Assert.Equal(2, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_no_activo'"));

        // IT-690: el rechazo queda atribuido a la PC y a su sucursal, y sale como core.sesion.registrada.
        foreach (var pc in new[] { suspendida.Id, revocada.Id })
        {
            Assert.Equal(1, await e.ContarAsync("core_sesion", $"motivo = 'dispositivo_no_activo' AND dispositivo_id = UUID_TO_BIN('{pc}') AND sucursal_id IS NOT NULL"));
            Assert.Equal(1, await e.ContarAsync(
                "syn_bandeja_salida",
                $"tipo = 'core.sesion.registrada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = '{pc}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.resultado')) = 'rechazada'"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_PC_pendiente_o_desconocida_no_abre_sesion()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var pendiente = (await e.RegistrarAsync(token, "Pendiente")).Propiedad("id")!;
        using var intrusa = new PcDePrueba(Guid.Parse(pendiente), EscenarioSincronizacion.NuevaClave());
        await e.CrearUsuarioAsync("ana");
        var ficticio = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        var dePendiente = await e.IniciarConPcAsync("ana", new { id = pendiente, desafio = ficticio, firma = intrusa.Firmar(ficticio) }, pendiente);
        var desconocida = await e.IniciarConPcAsync("ana", new { id = Guid.NewGuid().ToString(), desafio = ficticio, firma = intrusa.Firmar(ficticio) }, null);
        var idInvalido = await e.IniciarConPcAsync("ana", new { id = "x", desafio = ficticio, firma = "y" }, null);

        AssertDispositivoNoAutorizado(dePendiente, "no-reconocida");
        AssertDispositivoNoAutorizado(desconocida, null);
        AssertDispositivoNoAutorizado(idInvalido, null);
    }

    [Fact(Timeout = 120_000)]
    public async Task ADR_016_2_el_identificador_de_la_PC_solo_no_basta_para_abrir_sesion_porque_no_es_secreto()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");

        var soloEncabezado = await e.IniciarConPcAsync("ana", null, pc.Id.ToString());

        AssertDispositivoNoAutorizado(soloEncabezado, null);
        Assert.Equal(0, await e.ContarAsync("core_sesion", SoloDePc));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_el_mismo_desafio_en_dos_inicios_simultaneos_abre_una_sola_sesion()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");
        var prueba = await e.PruebaAsync(pc);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.IniciarConPcAsync("ana", prueba, pc.Id.ToString())));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(3, respuestas.Count(r => r.Estado == HttpStatusCode.Forbidden));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_la_terminal_de_desarrollo_sigue_abriendo_sesion_en_desarrollo_sin_prueba_de_posesion()
    {
        using var e = await EscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        var r = await e.IniciarConPcAsync("ana", null, EscenarioDeSesion.LaDeDesarrollo);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
    }

    // ---- renovar sesión ----

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_renovar_exige_la_prueba_de_la_misma_PC_y_una_firma_mala_da_403_sin_cerrar_la_sesion()
    {
        using var e = await EscenarioAsync();
        using var pc = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");
        await e.CrearUsuarioAsync("ana");
        var (acceso, renovacion) = await e.SesionConPcAsync("ana", pc);
        using var intrusa = new PcDePrueba(pc.Id, EscenarioSincronizacion.NuevaClave());
        var desafio = (await e.DesafioAsync(pc.Id.ToString())).Propiedad("desafio")!;

        var mala = await e.RenovarConPcAsync(renovacion, new { id = pc.Id.ToString(), desafio, firma = intrusa.Firmar(desafio) }, pc.Id.ToString());
        var sinPrueba = await e.RenovarConPcAsync(renovacion, null, pc.Id.ToString());
        var buena = await e.RenovarConPcAsync(renovacion, await e.PruebaAsync(pc), pc.Id.ToString());

        AssertDispositivoNoAutorizado(mala, "no-reconocida");
        AssertDispositivoNoAutorizado(sinPrueba, null);
        Assert.Equal(HttpStatusCode.OK, buena.Estado);
        Assert.NotEqual(acceso, buena.Propiedad("tokenAcceso"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_renovar_con_la_prueba_de_otra_PC_cierra_la_sesion_y_da_401()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var a = await e.NuevaPcActivaAsync(token, "A");
        using var b = await e.NuevaPcActivaAsync(token, "B");
        await e.CrearUsuarioAsync("ana");
        var (_, renovacion) = await e.SesionConPcAsync("ana", a);

        var r = await e.RenovarConPcAsync(renovacion, await e.PruebaAsync(b), b.Id.ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, r.Estado);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'otro_dispositivo'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_090_renovar_con_la_PC_suspendida_da_403_con_su_motivo()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(token, "Caja 1");
        await e.CrearUsuarioAsync("ana");
        var (_, renovacion) = await e.SesionConPcAsync("ana", pc);
        var prueba = await e.PruebaAsync(pc);
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/suspender", token);

        var r = await e.RenovarConPcAsync(renovacion, prueba, pc.Id.ToString());

        AssertDispositivoNoAutorizado(r, "suspendida");
    }

    // ---- canal de peticiones ----

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_PC_suspendida_a_mitad_de_sesion_recibe_403_en_la_peticion_siguiente_y_al_reactivarla_vuelve_a_servir()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);
        var antes = await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);

        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/suspender", admin);
        var suspendida = await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/reactivar", admin);
        var reactivada = await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);

        Assert.Equal(HttpStatusCode.OK, antes.Estado);
        AssertDispositivoNoAutorizado(suspendida, "suspendida");
        Assert.Equal(HttpStatusCode.OK, reactivada.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_PC_revocada_a_mitad_de_sesion_recibe_403_revocada_y_no_vuelve()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);

        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/revocar", admin);

        AssertDispositivoNoAutorizado(await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc), "revocada");
        AssertDispositivoNoAutorizado(await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc), "revocada");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_PC_distinta_de_la_de_la_sesion_da_403_aunque_este_activa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var a = await e.NuevaPcActivaAsync(admin, "A");
        using var b = await e.NuevaPcActivaAsync(admin, "B");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", a);

        var desdeB = await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, b);
        var desdeA = await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, a);

        AssertDispositivoNoAutorizado(desdeB, null);
        Assert.Equal(HttpStatusCode.OK, desdeA.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_sin_encabezado_con_un_identificador_desconocido_o_con_una_PC_pendiente_da_403()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        var pendiente = (await e.RegistrarAsync(admin, "Pendiente")).Propiedad("id")!;
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);

        AssertDispositivoNoAutorizado(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: null), null);
        AssertDispositivoNoAutorizado(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: Guid.NewGuid().ToString()), null);
        AssertDispositivoNoAutorizado(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: "basura"), null);
        AssertDispositivoNoAutorizado(await e.EnviarAsync(HttpMethod.Get, Permisos, acceso, dispositivo: pendiente), "no-reconocida");
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_la_ultima_actividad_se_registra_a_lo_mas_cada_5_minutos_y_sin_cambiar_la_version()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);
        var ruta = EscenarioSincronizacion.RutaDe(pc.Id.ToString());
        var inicio = e.Reloj.Ahora;
        var version = (await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("version").GetInt32();

        await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);
        var primera = (await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("ultimaActividadEn").GetDateTimeOffset();
        e.Reloj.Avanzar(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
        await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);
        var dentroDelIntervalo = (await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("ultimaActividadEn").GetDateTimeOffset();
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);
        var alCumplirse = (await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("ultimaActividadEn").GetDateTimeOffset();

        Assert.Equal(inicio, primera);
        Assert.Equal(inicio, dentroDelIntervalo);
        Assert.Equal(inicio.AddMinutes(5), alCumplirse);
        Assert.Equal(version, (await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_una_PC_no_autorizada_no_deja_registrada_actividad()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("cajera", []);
        var (acceso, _) = await e.SesionConPcAsync("cajera", pc);
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()) + "/suspender", admin);

        await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, pc);

        Assert.Equal(0, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{pc.Id}') AND ultima_actividad_en IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_9_las_rutas_sin_sesion_no_exigen_PC_autorizada_salud_activacion_y_desafio()
    {
        using var e = await EscenarioAsync();

        var salud = await e.EnviarAsync(HttpMethod.Get, "/api/v1/core/salud", null, dispositivo: null);

        Assert.Equal(HttpStatusCode.OK, salud.Estado);
        Assert.Equal("ok", salud.Propiedad("estado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_estado_exige_sesion_y_responde_internet_desconocido_y_central_no_configurado()
    {
        using var e = await EscenarioAsync();
        var (_, token) = await e.UsuarioSinPermisosConSesionAsync();

        var r = await e.ObtenerAsync("/api/v1/syn/estado", token);
        var sinSesion = await e.ObtenerAsync("/api/v1/syn/estado", null);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(["internet", "central"], r.Cuerpo.EnumerateObject().Select(p => p.Name));
        Assert.Equal("desconocido", r.Propiedad("internet"));
        Assert.Equal("no-configurado", r.Propiedad("central"));
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.Estado);
    }
}
