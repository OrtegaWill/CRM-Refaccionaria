using System.Net;
using System.Security.Cryptography.X509Certificates;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-844 (SPEC-SYN-001 §5, §7 y §9; ADR-018, decisión 2; DEC-314; DEC-315): <c>POST /syn/activacion/equipo</c> y <c>GET /syn/equipo</c>
/// contra Kestrel real con certificados efímeros (<see cref="MontajeConCertificadoDeCliente"/>). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ActivacionDeEquipoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    internal const string RutaActivar = "/api/v1/syn/activacion/equipo";
    internal const string RutaEquipo = "/api/v1/syn/equipo";

    internal static object Cuerpo(string? codigo, string? proteccion = "software", string nombre = "Caja del mostrador") =>
        new { codigo, proteccion, descripcion = new { nombre, sistema = "Windows 11" } };

    internal static string Hex(X509Certificate2 certificado) => MontajeConCertificadoDeCliente.HuellaHexadecimal(certificado);

    internal static string DePc(string id) => $"id = UUID_TO_BIN('{id}')";

    internal static Task<RespuestaHttp> ActivarAsync(MontajeConCertificadoDeCliente m, X509Certificate2? certificado, object cuerpo, params (string, string)[] cabeceras) =>
        m.EnviarAsync(HttpMethod.Post, RutaActivar, certificado, null, null, cuerpo, cabeceras);

    internal static Task<RespuestaHttp> EquipoAsync(MontajeConCertificadoDeCliente m, X509Certificate2? certificado) =>
        m.EnviarAsync(HttpMethod.Get, RutaEquipo, certificado, null);

    /// <summary>Una PC pendiente con su código vigente, registrada por un administrador.</summary>
    internal static async Task<(string Id, string Codigo)> PendienteAsync(EscenarioDeSesion e, string admin, string nombre, string tipo = "caja")
    {
        var registrada = await e.RegistrarAsync(admin, nombre, tipo);
        Assert.Equal(HttpStatusCode.Created, registrada.Estado);
        var id = registrada.Propiedad("id")!;
        var codigo = await e.GenerarCodigoAsync(admin, id);
        Assert.Equal(HttpStatusCode.Created, codigo.Estado);
        return (id, codigo.Propiedad("codigo")!);
    }

    private static void AssertRechazoUniforme(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{r.Numero}: {r.Texto}");
        Assert.Equal("syn.activacion.no_valida", r.Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_04_la_huella_es_la_de_la_conexion_aunque_el_cuerpo_o_un_encabezado_traigan_otra()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var usado = MontajeConCertificadoDeCliente.NuevoCertificado();
        using var ajeno = MontajeConCertificadoDeCliente.NuevoCertificado();

        var cuerpo = new
        {
            codigo,
            proteccion = "tpm",
            huella = Hex(ajeno),
            certificado = Convert.ToBase64String(ajeno.RawData),
            descripcion = new { nombre = "Caja del mostrador", sistema = "Windows 11" },
        };
        var r = await ActivarAsync(m, usado, cuerpo, ("X-Huella", Hex(ajeno)), ("X-Client-Cert", Convert.ToBase64String(ajeno.RawData)));

        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(id, r.Propiedad("dispositivoId"));
        Assert.Equal("caja", r.Propiedad("tipo"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'activa' AND proteccion = 'tpm' AND HEX(huella) = '{Hex(usado)}'"));
        Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"HEX(huella) = '{Hex(ajeno)}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND nombre_declarado = 'Caja del mostrador' AND sistema = 'Windows 11'"));
        Assert.DoesNotContain(Hex(usado), r.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_02_codigo_vencido_usado_anulado_o_equivocado_dan_el_mismo_422_con_cuerpo_identico()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (_, deUnUso) = await PendienteAsync(e, admin, "Caja 1");
        var (idAnulado, anulado) = await PendienteAsync(e, admin, "Caja 2");
        var nuevo = (await e.GenerarCodigoAsync(admin, idAnulado)).Propiedad("codigo")!;
        var (_, deVencer) = await PendienteAsync(e, admin, "Caja 3");
        using var uno = MontajeConCertificadoDeCliente.NuevoCertificado();
        using var dos = MontajeConCertificadoDeCliente.NuevoCertificado();
        using var tres = MontajeConCertificadoDeCliente.NuevoCertificado();

        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, uno, Cuerpo(deUnUso))).Estado);
        var usado = await ActivarAsync(m, dos, Cuerpo(deUnUso));
        var anuladoR = await ActivarAsync(m, dos, Cuerpo(anulado));
        var equivocado = await ActivarAsync(m, dos, Cuerpo(deUnUso == "12345678" ? "87654321" : "12345678"));
        e.Reloj.Avanzar(TimeSpan.FromMinutes(16));
        var vencido = await ActivarAsync(m, tres, Cuerpo(deVencer));

        foreach (var r in new[] { usado, anuladoR, equivocado, vencido })
        {
            AssertRechazoUniforme(r);
        }

        // El cuerpo es idéntico salvo el identificador de correlación de cada petición (32 hexadecimales).
        static string SinCorrelacion(RespuestaHttp r) => System.Text.RegularExpressions.Regex.Replace(r.Texto, "[0-9a-f]{32}", "X");
        Assert.Equal(SinCorrelacion(usado), SinCorrelacion(anuladoR));
        Assert.Equal(SinCorrelacion(usado), SinCorrelacion(equivocado));
        Assert.Equal(SinCorrelacion(usado), SinCorrelacion(vencido));
        Assert.NotEqual(anulado, nuevo);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", "huella IS NOT NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_03_sin_certificado_y_con_codigo_valido_da_422_uniforme_cuenta_como_intento_y_el_codigo_sigue_sin_usar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");

        var sin = await ActivarAsync(m, null, Cuerpo(codigo));

        AssertRechazoUniforme(sin);
        Assert.Equal(1L, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente' AND huella IS NULL"));

        var consulta = await EquipoAsync(m, null);
        Assert.Equal(HttpStatusCode.OK, consulta.Estado);
        Assert.Equal("false", consulta.Cuerpo.GetProperty("autorizado").ToString().ToLowerInvariant());
        Assert.Equal("sin-certificado", consulta.Propiedad("motivo"));

        // El mismo código, con certificado, sigue sirviendo: el intento anterior no lo gastó.
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigo))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task Limites_el_sexto_fallo_en_15_minutos_se_rechaza_aunque_el_codigo_sea_bueno()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        var mal = codigo == "00000000" ? "11111111" : "00000000";

        for (var i = 0; i < 5; i++)
        {
            AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(mal)));
        }

        AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(codigo)));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente'"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Limites_cinco_fallos_sobre_el_mismo_codigo_bloquean_el_codigo_bueno_aunque_cambie_el_certificado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();

        // Cinco fallos sobre ESTE código (protección inválida, que cuenta como intento con el resumen del código).
        for (var i = 0; i < 5; i++)
        {
            AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(codigo, "otra")));
        }

        AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(codigo)));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Huella_repetida_un_certificado_vigente_en_otra_PC_da_422_uniforme_cuenta_como_intento_y_la_pendiente_sigue_pendiente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idA, codigoA) = await PendienteAsync(e, admin, "Caja 1");
        var (idB, codigoB) = await PendienteAsync(e, admin, "Caja 2");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigoA))).Estado);
        var antes = await e.ContarAsync("syn_intento_activacion");

        var repetida = await ActivarAsync(m, cert, Cuerpo(codigoB));

        AssertRechazoUniforme(repetida);
        Assert.Equal(antes + 1, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(idB)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(idA)} AND estado = 'activa' AND HEX(huella) = '{Hex(cert)}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{idB}') AND usado_en IS NULL"));

        // Revocada la primera, la huella queda libre (el índice solo mira las vigentes) y la segunda se autoriza.
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE {DePc(idA)}");
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigoB))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task Huella_repetida_que_solo_atrapa_el_indice_unico_da_el_mismo_422_y_no_deja_nada_a_medias()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        // La base de la prueba responde como si el índice uq_syn_dispositivo_huella_vigente rechazara la huella (llave repetida, 1062).
        await e.EjecutarAsync("CREATE TRIGGER tg_it844_llave_repetida BEFORE UPDATE ON syn_dispositivo FOR EACH ROW SIGNAL SQLSTATE '23000' SET MYSQL_ERRNO = 1062, MESSAGE_TEXT = 'prueba'");

        var r = await ActivarAsync(m, cert, Cuerpo(codigo));

        AssertRechazoUniforme(r);
        await e.EjecutarAsync("DROP TRIGGER tg_it844_llave_repetida");
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL"));
        Assert.True(0L == await e.ContarAsync("core_bitacora", "entidad = 'pc' AND accion = 'activar'"), "la activación fallida no deja bitácora");
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigo))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT861b_8_una_Mac_con_proteccion_enclave_se_activa_y_queda_guardada_como_enclave()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Mac 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();

        var r = await ActivarAsync(m, cert, Cuerpo(codigo, "enclave", "Mac del mostrador"));

        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(id, r.Propiedad("dispositivoId"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'activa' AND BINARY proteccion = 'enclave' AND HEX(huella) = '{Hex(cert)}'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("llavero")]
    [InlineData("Enclave")]
    [InlineData("enclave2")]
    [InlineData("archivo")]
    [InlineData("TPM")]
    [InlineData("otra")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Proteccion_distinta_de_tpm_o_software_da_422_uniforme_y_no_gasta_el_codigo(string? proteccion)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();

        AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(codigo, proteccion)));

        Assert.Equal(1L, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigo, "software"))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_07_GET_equipo_responde_activo_suspendida_revocada_o_no_reconocida_y_nunca_la_huella_ni_el_codigo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        using var ajeno = MontajeConCertificadoDeCliente.NuevoCertificado();

        // Aún pendiente: el certificado no está registrado.
        Assert.Equal("no-reconocida", (await EquipoAsync(m, cert)).Propiedad("motivo"));
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigo))).Estado);

        var activo = await EquipoAsync(m, cert);
        Assert.Equal(HttpStatusCode.OK, activo.Estado);
        Assert.Equal("true", activo.Cuerpo.GetProperty("autorizado").ToString().ToLowerInvariant());
        Assert.Equal(id, activo.Propiedad("dispositivoId"));
        Assert.Equal("Caja 1", activo.Propiedad("nombre"));
        Assert.Equal("caja", activo.Propiedad("tipo"));
        Assert.False(string.IsNullOrEmpty(activo.Cuerpo.GetProperty("sucursal").GetProperty("codigo").GetString()));
        Assert.False(activo.Cuerpo.TryGetProperty("motivo", out _));
        Assert.DoesNotContain(Hex(cert), activo.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(codigo, activo.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("huella", activo.Texto, StringComparison.OrdinalIgnoreCase);

        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE {DePc(id)}");
        var suspendida = await EquipoAsync(m, cert);
        Assert.Equal("false", suspendida.Cuerpo.GetProperty("autorizado").ToString().ToLowerInvariant());
        Assert.Equal("suspendida", suspendida.Propiedad("motivo"));
        Assert.False(suspendida.Cuerpo.TryGetProperty("dispositivoId", out _));

        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE {DePc(id)}");
        Assert.Equal("revocada", (await EquipoAsync(m, cert)).Propiedad("motivo"));
        Assert.Equal("no-reconocida", (await EquipoAsync(m, ajeno)).Propiedad("motivo"));
        Assert.Equal("sin-certificado", (await EquipoAsync(m, null)).Propiedad("motivo"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_08_la_activacion_deja_bitacora_activar_y_el_evento_en_la_misma_transaccion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        var antesBitacora = await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND accion = 'activar'");
        var antesEventos = await e.ContarAsync("syn_bandeja_salida", "tipo = 'syn.pc.actualizada'");

        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, cert, Cuerpo(codigo))).Estado);

        Assert.Equal(antesBitacora + 1, await e.ContarAsync("core_bitacora", "entidad = 'pc' AND accion = 'activar'"));
        Assert.Equal(antesEventos + 1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.id' = '{id}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NOT NULL"));

        // IT-857 manda: la huella viaja en el evento (opcional, v1), en base64 y calculada aquí por su cuenta desde el certificado usado.
        var cuerpo = await e.ConsultarEscalarAsync<string>(
            $"SELECT cuerpo FROM syn_bandeja_salida WHERE tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.id' = '{id}' ORDER BY secuencia DESC LIMIT 1");
        using var documento = System.Text.Json.JsonDocument.Parse(cuerpo);
        Assert.Equal(Convert.ToBase64String(Convert.FromHexString(Hex(cert))), documento.RootElement.GetProperty("huella").GetString());
        Assert.Equal("activa", documento.RootElement.GetProperty("estado").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_08_si_falla_el_evento_no_queda_la_PC_activa_ni_el_codigo_usado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        // La base de la prueba rechaza la inserción del evento: la activación entera debe revertirse.
        await e.EjecutarAsync("CREATE TRIGGER tg_it844_sin_eventos BEFORE INSERT ON syn_bandeja_salida FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'prueba'");

        var r = await ActivarAsync(m, cert, Cuerpo(codigo));

        Assert.True((int)r.Estado >= 500, $"{r.Numero}: {r.Texto}");
        await e.EjecutarAsync("DROP TRIGGER tg_it844_sin_eventos");
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL"));
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'pc' AND accion = 'activar'"));
    }

    // ---- IT-1119 (hallazgo P5; SPEC-SYN-001 §5 y §9): el código de un teléfono o tableta no se canjea por la ruta de PC ----

    private static string SinCorrelacionDe(RespuestaHttp r) => System.Text.RegularExpressions.Regex.Replace(r.Texto, "[0-9a-f]{32}", "X");

    private static async Task AssertRechazadoPorTipoAsync(EscenarioDeSesion e, MontajeConCertificadoDeCliente m, string id, string codigo, string tipo, string? mover = null)
    {
        if (mover is not null)
        {
            await e.EjecutarAsync(mover);
        }

        // Referencia: el mismo 422 que un código equivocado, con el cuerpo idéntico.
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        var r = await ActivarAsync(m, cert, Cuerpo(codigo, "software"));

        AssertRechazoUniforme(r);
        var antes = await e.ContarAsync("syn_intento_activacion");
        Assert.Equal(1L, antes);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND tipo = '{tipo}' AND estado = 'pendiente' AND huella IS NULL AND proteccion IS NULL AND clave_publica IS NULL AND activada_en IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL"));
        Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"huella IS NOT NULL"));
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "entidad = 'pc' AND accion = 'activar'"));

        // El cuerpo es el de cualquier otro rechazo: un código con forma que no existe.
        var equivocado = await ActivarAsync(m, cert, Cuerpo(codigo == "12345678" ? "87654321" : "12345678"));
        Assert.Equal(SinCorrelacionDe(equivocado), SinCorrelacionDe(r));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("movil")]
    [InlineData("tableta")]
    public async Task AC_IT1119_1_2_el_codigo_de_un_movil_o_tableta_da_el_422_uniforme_no_se_gasta_y_cuenta_un_intento(string tipo)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Equipo movil", tipo);

        await AssertRechazadoPorTipoAsync(e, m, id, codigo, tipo);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT1119_1_el_movil_de_otra_sucursal_de_la_misma_empresa_tambien_da_el_422_uniforme()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Telefono otra sucursal", "movil");

        await AssertRechazadoPorTipoAsync(
            e, m, id, codigo, "movil", $"UPDATE syn_dispositivo SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE {DePc(id)}");
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT1119_1_el_movil_de_otra_empresa_tambien_da_el_422_uniforme()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await PendienteAsync(e, await e.AdministradorAsync(), "Telefono otra empresa", "movil");

        await AssertRechazadoPorTipoAsync(
            e, m, id, codigo, "movil",
            $"UPDATE syn_dispositivo SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}') WHERE {DePc(id)}");
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT1119_3_control_una_PC_de_tipo_caja_con_codigo_vigente_si_se_activa_y_el_movil_vecino_sigue_pendiente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idMovil, _) = await PendienteAsync(e, admin, "Telefono 1", "movil");
        var (idCaja, codigoCaja) = await PendienteAsync(e, admin, "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();

        var r = await ActivarAsync(m, cert, Cuerpo(codigoCaja));

        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(idCaja, r.Propiedad("dispositivoId"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(idCaja)} AND estado = 'activa' AND HEX(huella) = '{Hex(cert)}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(idMovil)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(0L, await e.ContarAsync("syn_intento_activacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT1119_4_el_rechazo_por_tipo_cuenta_como_cualquier_otro_y_al_sexto_seguido_el_codigo_bueno_tambien_se_rechaza()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (_, deMovil) = await PendienteAsync(e, admin, "Telefono 1", "movil");
        var (idCaja, deCaja) = await PendienteAsync(e, admin, "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();

        for (var i = 0; i < 4; i++)
        {
            AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(deMovil)));
        }

        // Quinto fallo, esta vez por otro motivo (código equivocado): suma al mismo origen.
        AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(deMovil == "00000000" ? "11111111" : "00000000")));
        Assert.Equal(5L, await e.ContarAsync("syn_intento_activacion"));

        // Sexto: la espera por origen rechaza hasta el código bueno de una caja, sin gastarlo.
        AssertRechazoUniforme(await ActivarAsync(m, cert, Cuerpo(deCaja)));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(idCaja)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{idCaja}') AND usado_en IS NULL"));
    }
}
