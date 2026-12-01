using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Activación de una PC con su código y su clave pública (criterio 3 de IT-018; SPEC-SYN-001 §5 y §7; ADR-016 punto 1; DEC-094).
/// Código correcto, vencido, usado, inexistente y quinto intento fallido: el mismo 422. Datos ficticios.
/// </summary>
public sealed class ActivacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static async Task<(string Id, string Codigo, PcDePrueba Pc)> PendienteConCodigoAsync(EscenarioDeSesion e, string token, string nombre)
    {
        var id = (await e.RegistrarAsync(token, nombre)).Propiedad("id")!;
        var codigo = (await e.GenerarCodigoAsync(token, id)).Propiedad("codigo")!;
        return (id, codigo, new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave()));
    }

    /// <summary>El cuerpo de error sin lo que cambia en cada petición, para comparar que dos rechazos son idénticos.</summary>
    private static string Uniforme(RespuestaHttp r)
    {
        var campos = r.Cuerpo.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => $"{p.Name}={p.Value.GetRawText()}");
        return $"{(int)r.Estado}|{string.Join("|", campos)}";
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_un_codigo_correcto_activa_la_PC_responde_201_y_guarda_solo_la_clave_publica()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (id, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;

        var r = await e.ActivarAsync(codigo, pc);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(["dispositivoId", "sucursal", "tipo"], r.Cuerpo.EnumerateObject().Select(p => p.Name));
        Assert.Equal(id, r.Propiedad("dispositivoId"));
        Assert.Equal("caja", r.Propiedad("tipo"));
        var sucursal = r.Cuerpo.GetProperty("sucursal");
        Assert.Equal(["id", "codigo", "nombre"], sucursal.EnumerateObject().Select(p => p.Name));
        Assert.Equal(EscenarioDeSesion.SucursalId, sucursal.GetProperty("id").GetGuid());
        Assert.Equal("S1", sucursal.GetProperty("codigo").GetString());
        Assert.Equal("Sucursal Uno", sucursal.GetProperty("nombre").GetString());
        Assert.Equal("no-store", r.Original.Headers.CacheControl?.ToString());

        var pcActiva = await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(id), token);
        Assert.Equal("activa", pcActiva.Propiedad("estado"));
        Assert.Equal("Chrome 140", pcActiva.Cuerpo.GetProperty("descripcion").GetProperty("navegador").GetString());
        Assert.Equal("Windows", pcActiva.Cuerpo.GetProperty("descripcion").GetProperty("sistema").GetString());
        Assert.Equal(e.Reloj.Ahora, pcActiva.Cuerpo.GetProperty("activadaEn").GetDateTimeOffset());
        var guardada = await e.ConsultarEscalarAsync<string>($"SELECT clave_publica FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')");
        using var jwk = JsonDocument.Parse(guardada);
        Assert.Equal(["crv", "kty", "x", "y"], jwk.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(pc.X, jwk.RootElement.GetProperty("x").GetString());
        Assert.Equal(pc.Y, jwk.RootElement.GetProperty("y").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task ADR_016_9_en_la_base_no_hay_secretos_ni_el_codigo_ni_el_desafio_en_claro()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (id, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        await e.ActivarAsync(codigo, pc);
        var desafio = (await e.DesafioAsync(id)).Propiedad("desafio")!;

        var volcado = string.Concat(await Task.WhenAll(new[] { "syn_dispositivo", "syn_codigo_activacion", "syn_desafio", "syn_intento_activacion" }.Select(t => e.VolcarAsync(t))));

        Assert.DoesNotContain(codigo, volcado, StringComparison.Ordinal);
        Assert.DoesNotContain(desafio, volcado, StringComparison.Ordinal);
        Assert.DoesNotContain("\"d\"", volcado, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("information_schema.columns", "table_schema = DATABASE() AND table_name LIKE 'syn\\_%' AND (column_name LIKE '%secreto%' OR column_name LIKE '%token%' OR column_name LIKE '%privada%')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_un_codigo_vencido_un_codigo_usado_y_uno_inexistente_dan_el_mismo_422()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (idVencida, vencido, pcVencida) = await PendienteConCodigoAsync(e, token, "Vence");
        var (_, usado, pcUsada) = await PendienteConCodigoAsync(e, token, "Usada");
        using var _1 = pcVencida;
        using var _2 = pcUsada;
        Assert.Equal(HttpStatusCode.Created, (await e.ActivarAsync(usado, pcUsada)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(15));
        token = await e.TokenDeAsync("admin-syn");
        var (_, nuevoParaOtra, pcOtra) = await PendienteConCodigoAsync(e, token, "Otra");
        using var _3 = pcOtra;
        var inexistente = nuevoParaOtra == "00000000" ? "11111111" : "00000000";

        var delVencido = await e.ActivarAsync(vencido, pcVencida);
        var delUsado = await e.ActivarAsync(usado, pcUsada);
        var delInexistente = await e.ActivarAsync(inexistente, pcOtra);
        var conClaveAjena = await e.ActivarAsync(vencido, pcOtra);

        foreach (var r in new[] { delVencido, delUsado, delInexistente, conClaveAjena })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("syn.activacion.no_valida", r.Codigo);
            Assert.Equal("regla-negocio", r.Tipo);
            Assert.Equal(Uniforme(delVencido), Uniforme(r));
        }

        Assert.Equal("pendiente", (await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(idVencida), token)).Propiedad("estado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_un_codigo_ya_usado_no_sirve_aunque_la_PC_vuelva_a_estar_pendiente()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (id, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        Assert.Equal(HttpStatusCode.Created, (await e.ActivarAsync(codigo, pc)).Estado);
        // Se devuelve la PC a pendiente a mano para que el único motivo del rechazo sea el código ya usado.
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'pendiente', clave_publica = NULL, activada_en = NULL WHERE id = UUID_TO_BIN('{id}')");

        var r = await e.ActivarAsync(codigo, pc);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("syn.activacion.no_valida", r.Codigo);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("abcdefgh")]
    [InlineData("")]
    [InlineData(null)]
    public async Task AC_SYN_01_un_codigo_que_no_son_8_digitos_da_el_mismo_422(string? codigo)
    {
        using var e = await EscenarioAsync();
        using var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());

        var r = await e.ActivarAsync(codigo, pc);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("syn.activacion.no_valida", r.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_el_quinto_intento_fallido_da_el_mismo_422_y_mientras_dura_la_espera_ni_el_codigo_correcto_sirve()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (_, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        var malo = codigo == "00000000" ? "11111111" : "00000000";

        var fallos = new List<RespuestaHttp>();
        for (var i = 0; i < 5; i++)
        {
            fallos.Add(await e.ActivarAsync(malo, pc));
        }

        var conElCorrecto = await e.ActivarAsync(codigo, pc);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(14));
        var casiLibre = await e.ActivarAsync(codigo, pc);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));

        // A los 15 minutos el código de la prueba ya venció, así que se genera otro (con una sesión nueva: la anterior también venció).
        var tokenNuevo = await e.TokenDeAsync("admin-syn");
        var (_, codigoNuevo, pcNueva) = await PendienteConCodigoAsync(e, tokenNuevo, "Caja 2");
        using var liberarNueva = pcNueva;
        var libre = await e.ActivarAsync(codigoNuevo, pcNueva);

        Assert.All(fallos, r => Assert.Equal(Uniforme(fallos[0]), Uniforme(r)));
        Assert.Equal(Uniforme(fallos[0]), Uniforme(conElCorrecto));
        Assert.Equal(Uniforme(fallos[0]), Uniforme(casiLibre));
        Assert.Equal(HttpStatusCode.Created, libre.Estado);
        Assert.Equal(5, await e.ContarAsync("syn_intento_activacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_cuatro_intentos_fallidos_todavia_dejan_activar_con_el_codigo_correcto()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (_, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        var malo = codigo == "00000000" ? "11111111" : "00000000";
        for (var i = 0; i < 4; i++)
        {
            await e.ActivarAsync(malo, pc);
        }

        var r = await e.ActivarAsync(codigo, pc);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_los_fallos_viejos_no_cuentan_cinco_en_15_minutos_es_un_ritmo_no_un_total()
    {
        using var e = await EscenarioAsync();
        _ = await e.AdministradorAsync();
        using var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());
        for (var i = 0; i < 4; i++)
        {
            await e.ActivarAsync("00000000", pc);
            e.Reloj.Avanzar(TimeSpan.FromMinutes(4));
        }

        // Hay 4 fallos, el primero de hace 16 minutos: con un quinto ya serían 4 en la ventana, no 5.
        await e.ActivarAsync("00000000", pc);
        var tokenNuevo = await e.TokenDeAsync("admin-syn");
        var (_, codigo, pcReal) = await PendienteConCodigoAsync(e, tokenNuevo, "Caja 1");
        using var liberarReal = pcReal;
        var r = await e.ActivarAsync(codigo, pcReal);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_una_clave_publica_mal_formada_da_400_y_no_gasta_el_codigo_ni_cuenta_como_intento()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (_, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        var malas = new object[]
        {
            new { kty = "RSA", crv = "P-256", x = pc.X, y = pc.Y },
            new { kty = "EC", crv = "P-384", x = pc.X, y = pc.Y },
            new { kty = "EC", crv = "P-256", x = "corto", y = pc.Y },
            new { kty = "EC", crv = "P-256", x = pc.X, y = pc.X },
        };

        foreach (var clave in malas)
        {
            var r = await e.EnviarAsync(HttpMethod.Post, "/api/v1/syn/activacion", null, new { codigo, clavePublica = clave, descripcion = new { navegador = "x", sistema = "y" } }, dispositivo: null);
            Assert.Equal(HttpStatusCode.BadRequest, r.Estado);
            Assert.Equal("syn.peticion_mal_formada", r.Codigo);
        }

        var sinClave = await e.EnviarAsync(HttpMethod.Post, "/api/v1/syn/activacion", null, new { codigo }, dispositivo: null);
        Assert.Equal(HttpStatusCode.BadRequest, sinClave.Estado);
        Assert.Equal(0, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(HttpStatusCode.Created, (await e.ActivarAsync(codigo, pc)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_la_descripcion_es_opcional_y_se_recorta()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (id, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;

        var r = await e.EnviarAsync(
            HttpMethod.Post, "/api/v1/syn/activacion", null, new { codigo, clavePublica = new { kty = "EC", crv = "P-256", x = pc.X, y = pc.Y } }, dispositivo: null);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var descripcion = (await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(id), token)).Cuerpo.GetProperty("descripcion");
        Assert.Equal(JsonValueKind.Null, descripcion.GetProperty("navegador").ValueKind);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_PC_revocada_despues_de_generar_el_codigo_no_se_activa_con_el_mismo_422()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (id, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(id) + "/revocar", token);

        var r = await e.ActivarAsync(codigo, pc);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("syn.activacion.no_valida", r.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_una_sucursal_suspendida_no_activa_PCs_con_el_mismo_422()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (_, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        await e.EjecutarAsync($"UPDATE core_sucursal SET estado = 'suspendida' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");

        var r = await e.ActivarAsync(codigo, pc);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("syn.activacion.no_valida", r.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_01_dos_activaciones_simultaneas_con_el_mismo_codigo_dejan_una_sola()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (id, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;
        using var otra = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());

        var respuestas = await Task.WhenAll(e.ActivarAsync(codigo, pc), e.ActivarAsync(codigo, otra));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.UnprocessableEntity));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_9_la_activacion_no_exige_sesion_ni_encabezado_de_dispositivo()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var (_, codigo, pc) = await PendienteConCodigoAsync(e, token, "Caja 1");
        using var liberarPc = pc;

        var r = await e.EnviarAsync(
            HttpMethod.Post, "/api/v1/syn/activacion", null,
            new { codigo, clavePublica = new { kty = "EC", crv = "P-256", x = pc.X, y = pc.Y }, descripcion = new { navegador = "a", sistema = "b" } },
            dispositivo: null);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
    }
}
