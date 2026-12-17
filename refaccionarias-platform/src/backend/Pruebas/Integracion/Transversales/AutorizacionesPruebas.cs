using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// SPEC-CORE-002 §6.1 y §10 (IT-021, paso 5): autorización por un tercero, rechazo, autoautorización impedida, límite insuficiente,
/// credenciales en la misma terminal, vencimiento y uso único. BR-CORE-004, BR-CORE-011. Todo por HTTP, contra el anfitrión real.
/// </summary>
public sealed class AutorizacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Aplicar = ModuloTransversalesPrueba.Aplicar;
    private const string Autorizar = ModuloTransversalesPrueba.Autorizar;

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        // Las pruebas de vencimiento mueven el reloj; el token de acceso debe vivir más que la autorización (30 minutos de prueba).
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "300",
    };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static Task<RespuestaHttp> Descuento(EscenarioDeSesion e, string token, Guid documento, decimal valor, Guid? autorizacion = null, string? clave = null) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/pruebat/descuento", token, new { documentoId = documento, valor, autorizacionId = autorizacion }, EscenarioDeSesion.LaDeDesarrollo,
            clave is null ? [] : [("Idempotency-Key", clave)]);

    private static Task<RespuestaHttp> Resolver(EscenarioDeSesion e, string token, string solicitud, string accion, object? cuerpo = null) =>
        e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/{accion}", token, cuerpo ?? new { motivo = "prueba" });

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_una_operacion_fuera_de_politica_responde_428_y_la_aprueba_un_tercero_que_la_ve_en_su_bandeja()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (sup, tokenSup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();

        var pide = await Descuento(e, ana, documento, 10m);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("requiere-autorizacion", pide.Tipo);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(Autorizar, pide.Propiedad("accion"));
        Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean());
        Assert.Equal(10m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(5m, pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.Equal("porcentaje", pide.Propiedad("unidad"));

        // La solicitud quedó guardada aunque la operación se revirtió, y solo la ve quien puede resolverla.
        var bandeja = await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", tokenSup);
        Assert.Equal(HttpStatusCode.OK, bandeja.Estado);
        var elemento = Assert.Single(bandeja.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(solicitud, elemento.GetProperty("id").GetString());
        Assert.Equal("pendiente", elemento.GetProperty("estado").GetString());
        Assert.Equal("ana", elemento.GetProperty("solicitante").GetProperty("nombre").GetString()!.Replace("Persona ", string.Empty, StringComparison.Ordinal));
        Assert.Empty((await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", ana)).Cuerpo.GetProperty("datos").EnumerateArray());

        var aprobada = await Resolver(e, tokenSup, solicitud, "aprobar", new { motivo = "cliente frecuente" });

        Assert.Equal(HttpStatusCode.OK, aprobada.Estado);
        Assert.Equal("aprobada", aprobada.Propiedad("estado"));
        Assert.Equal(sup.Id.ToString(), aprobada.Cuerpo.GetProperty("autorizador").GetProperty("id").GetString());
        Assert.False(aprobada.Cuerpo.GetProperty("autoautorizada").GetBoolean());
        Assert.Equal("cliente frecuente", aprobada.Propiedad("motivo"));

        var reenvio = await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud));
        Assert.Equal(HttpStatusCode.OK, reenvio.Estado);
        Assert.Equal(solicitud, reenvio.Propiedad("autorizacionId"));
        Assert.Equal("usada", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ana)).Propiedad("estado"));

        // BR-CORE-004: quién solicita, quién autoriza, motivo y momento quedan en la bitácora, enlazados a la autorización.
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'solicitar' AND usuario_id <> UUID_TO_BIN('{sup.Id}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'aprobar' AND usuario_id = UUID_TO_BIN('{sup.Id}') AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'usar' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_una_autorizacion_sirve_una_sola_vez_y_solo_para_su_documento_y_su_solicitante()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, otra) = await e.UsuarioConLimitesAsync("beto", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var solicitud = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;
        _ = await Resolver(e, sup, solicitud, "aprobar");

        // De otro documento, de otro solicitante: no valen y no se gastan.
        Assert.Equal("core.autorizacion.no_valida", (await Descuento(e, ana, Guid.NewGuid(), 10m, Guid.Parse(solicitud))).Propiedad("codigo"));
        Assert.Equal("core.autorizacion.no_valida", (await Descuento(e, otra, documento, 10m, Guid.Parse(solicitud))).Propiedad("codigo"));
        Assert.Equal(HttpStatusCode.OK, (await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud))).Estado);

        // Uso único.
        var segunda = await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, segunda.Estado);
        Assert.Equal("core.autorizacion.no_valida", segunda.Propiedad("codigo"));
        // Y una autorización que no existe, tampoco.
        Assert.Equal("core.autorizacion.no_valida", (await Descuento(e, ana, documento, 10m, Guid.NewGuid())).Propiedad("codigo"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_el_rechazo_queda_registrado_y_la_operacion_original_no_procede()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var solicitud = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;

        var rechazada = await Resolver(e, sup, solicitud, "rechazar", new { motivo = "no hay margen" });

        Assert.Equal(HttpStatusCode.OK, rechazada.Estado);
        Assert.Equal("rechazada", rechazada.Propiedad("estado"));
        Assert.Equal("core.autorizacion.no_valida", (await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud))).Propiedad("codigo"));
        var otraVez = await Resolver(e, sup, solicitud, "aprobar");
        Assert.Equal(HttpStatusCode.Conflict, otraVez.Estado);
        Assert.Equal("core.autorizacion.transicion_invalida", otraVez.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'autorizacion' AND accion = 'rechazar'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_nadie_autoriza_lo_que_solicito_salvo_que_el_parametro_de_la_empresa_lo_permita_y_queda_marcada()
    {
        using var e = await EscenarioAsync();
        var (_, ambos) = await e.UsuarioConLimitesAsync("solo", (Aplicar, null), (Autorizar, 20m));
        var (_, _, admin) = await e.AdminCore002Async();
        var solicitud = (await Descuento(e, ambos, Guid.NewGuid(), 10m)).Propiedad("solicitudId")!;

        var impedida = await Resolver(e, ambos, solicitud, "aprobar");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, impedida.Estado);
        Assert.Equal("core.autorizacion.autoautorizacion_no_permitida", impedida.Codigo);
        Assert.Equal("pendiente", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ambos)).Propiedad("estado"));

        var parametro = await e.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.autoautorizacion_permitida", admin, new { nivel = "empresa", valor = true });
        Assert.Equal(HttpStatusCode.OK, parametro.Estado);
        var permitida = await Resolver(e, ambos, solicitud, "aprobar");

        Assert.Equal(HttpStatusCode.OK, permitida.Estado);
        Assert.True(permitida.Cuerpo.GetProperty("autoautorizada").GetBoolean());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_el_autorizador_necesita_el_permiso_de_la_accion_con_un_limite_que_alcance()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, corto) = await e.UsuarioConLimitesAsync("corto", (Autorizar, 8m));
        var (_, sinPermiso) = await e.UsuarioConLimitesAsync("curioso", (Aplicar, null));
        var solicitud = (await Descuento(e, ana, Guid.NewGuid(), 10m)).Propiedad("solicitudId")!;

        var insuficiente = await Resolver(e, corto, solicitud, "aprobar");
        var sinAcceso = await Resolver(e, sinPermiso, solicitud, "aprobar");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, insuficiente.Estado);
        Assert.Equal("core.autorizacion.limite_insuficiente", insuficiente.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, sinAcceso.Estado);
        Assert.Equal("core.permiso.denegado", sinAcceso.Codigo);
        // La solicitud que su límite no alcanza no aparece en la bandeja de quien no puede resolverla.
        Assert.Empty((await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", corto)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal("pendiente", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ana)).Propiedad("estado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_el_autorizador_se_identifica_con_sus_credenciales_en_la_misma_terminal_sin_abrir_sesion()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (sup, _) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var solicitud = (await Descuento(e, ana, Guid.NewGuid(), 10m)).Propiedad("solicitudId")!;
        var sesionesAntes = await e.ContarAsync("core_sesion", "estado = 'activa'");

        var aprobada = await Resolver(e, ana, solicitud, "aprobar", new { motivo = "prueba", credenciales = new { nombreAcceso = "sup", contrasena = EscenarioDeSesion.Contrasena } });

        Assert.Equal(HttpStatusCode.OK, aprobada.Estado);
        Assert.Equal(sup.Id.ToString(), aprobada.Cuerpo.GetProperty("autorizador").GetProperty("id").GetString());
        Assert.Equal(sesionesAntes, await e.ContarAsync("core_sesion", "estado = 'activa'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'aprobar' AND usuario_id = UUID_TO_BIN('{sup.Id}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_un_fallo_de_credenciales_responde_401_uniforme_y_cuenta_para_el_bloqueo_de_la_cuenta()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (sup, _) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var solicitud = (await Descuento(e, ana, Guid.NewGuid(), 10m)).Propiedad("solicitudId")!;

        var mala = await Resolver(e, ana, solicitud, "aprobar", new { motivo = "prueba", credenciales = new { nombreAcceso = "sup", contrasena = "mala" } });
        var inexistente = await Resolver(e, ana, solicitud, "aprobar", new { motivo = "prueba", credenciales = new { nombreAcceso = "nadie", contrasena = "mala" } });

        Assert.Equal(HttpStatusCode.Unauthorized, mala.Estado);
        Assert.Equal("core.sesion.credenciales_o_acceso_no_validos", mala.Codigo);
        Assert.Equal(mala.Texto.Length, inexistente.Texto.Replace(inexistente.Original.Headers.GetValues("X-Correlacion").First(), mala.Original.Headers.GetValues("X-Correlacion").First(), StringComparison.Ordinal).Length);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT intentos_fallidos FROM core_usuario WHERE id = UUID_TO_BIN('{sup.Id}')"));

        // Cinco fallos seguidos bloquean la cuenta, igual que en el inicio de sesión (DEC-085): ni con la contraseña buena entra.
        for (var i = 0; i < 4; i++)
        {
            _ = await Resolver(e, ana, solicitud, "aprobar", new { motivo = "prueba", credenciales = new { nombreAcceso = "sup", contrasena = "mala" } });
        }

        var buenaPeroBloqueada = await Resolver(e, ana, solicitud, "aprobar", new { motivo = "prueba", credenciales = new { nombreAcceso = "sup", contrasena = EscenarioDeSesion.Contrasena } });
        Assert.Equal(HttpStatusCode.Unauthorized, buenaPeroBloqueada.Estado);
        var inicio = await e.IniciarAsync("sup");
        Assert.NotEqual(Plataforma.Core.Aplicacion.RechazoDeInicio.Ninguno, inicio.Valor.Rechazo);
        Assert.Equal("pendiente", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ana)).Propiedad("estado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT710_el_bloqueo_que_nace_de_credenciales_malas_del_autorizador_publica_core_sesion_registrada_a_nombre_del_autorizador()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (sup, _) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var solicitud = (await Descuento(e, ana, Guid.NewGuid(), 10m)).Propiedad("solicitudId")!;
        const string Rechazadas = "tipo = 'core.sesion.registrada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.resultado')) = 'rechazada'";

        async Task FallarAsync(int veces)
        {
            for (var i = 0; i < veces; i++)
            {
                _ = await Resolver(e, ana, solicitud, "aprobar", new { motivo = "prueba", credenciales = new { nombreAcceso = "sup", contrasena = "mala" } });
            }
        }

        // Criterio 1: cuatro fallos solo cuentan, no bloquean ni publican.
        await FallarAsync(4);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", Rechazadas));

        // Criterio 2: el quinto bloquea; el evento es del autorizador y copia la fila de core_sesion.
        await FallarAsync(1);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", Rechazadas));
        var cuerpo = JsonDocument.Parse(await e.ConsultarEscalarAsync<string>($"SELECT cuerpo FROM syn_bandeja_salida WHERE {Rechazadas}")).RootElement;
        Assert.Equal(sup.Id.ToString(), cuerpo.GetProperty("usuarioId").GetString());
        Assert.Equal("bloqueo_temporal_aplicado", cuerpo.GetProperty("motivo").GetString());
        var fila = $"motivo = 'bloqueo_temporal_aplicado' AND usuario_id = UUID_TO_BIN('{sup.Id}')";
        Assert.Equal(1, await e.ContarAsync("core_sesion", fila));
        Assert.Equal(await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(id)) FROM core_sesion WHERE {fila}"), cuerpo.GetProperty("sesionId").GetString());
        Assert.Equal(await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(sucursal_id)) FROM core_sesion WHERE {fila}"), cuerpo.GetProperty("sucursalId").GetString());
        Assert.Equal(await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(dispositivo_id)) FROM core_sesion WHERE {fila}"), cuerpo.GetProperty("dispositivoId").GetString());

        // Criterio 3: el tercer bloqueo del día exige al administrador.
        var paso = TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos + 1);
        e.Reloj.Avanzar(paso);
        await FallarAsync(5);
        e.Reloj.Avanzar(paso);
        await FallarAsync(5);
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", Rechazadas));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"{Rechazadas} AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.motivo')) = 'bloqueo_exige_administrador'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_una_solicitud_vence_y_una_aprobada_que_vencio_obliga_a_pedirla_otra_vez_con_428()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var vieja = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;
        var aprobadaYVencida = (await Descuento(e, ana, Guid.NewGuid(), 10m)).Propiedad("solicitudId")!;
        _ = await Resolver(e, sup, aprobadaYVencida, "aprobar");

        e.Reloj.Avanzar(TimeSpan.FromMinutes(31));

        Assert.Equal("vencida", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{vieja}", sup)).Propiedad("estado"));
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=vencida", sup)).Cuerpo.GetProperty("datos").GetArrayLength());
        var tarde = await Resolver(e, sup, vieja, "aprobar");
        Assert.Equal(HttpStatusCode.Conflict, tarde.Estado);
        Assert.Equal("core.autorizacion.transicion_invalida", tarde.Codigo);

        // La operación original vuelve a pedirla: 428 con una solicitud nueva.
        var otraVez = await Descuento(e, ana, documento, 10m, Guid.Parse(vieja));
        Assert.Equal(HttpStatusCode.PreconditionRequired, otraVez.Estado);
        Assert.NotEqual(vieja, otraVez.Propiedad("solicitudId"));
        Assert.Single((await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", sup)).Cuerpo.GetProperty("datos").EnumerateArray());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_1_un_428_no_se_guarda_bajo_la_clave_de_idempotencia_y_el_reenvio_con_autorizacion_es_una_peticion_nueva()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();

        var primera = await Descuento(e, ana, documento, 10m, clave: "k-428");
        Assert.Equal(HttpStatusCode.PreconditionRequired, primera.Estado);
        Assert.Equal(0, await e.ContarAsync("core_idempotencia"));
        var solicitud = primera.Propiedad("solicitudId")!;
        _ = await Resolver(e, sup, solicitud, "aprobar");

        // Misma clave, cuerpo distinto (lleva autorizacionId): no es «cuerpo distinto», es una petición nueva.
        var reenvio = await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud), clave: "k-428");
        Assert.Equal(HttpStatusCode.OK, reenvio.Estado);
        Assert.Equal(1, await e.ContarAsync("core_idempotencia"));

        // Lo que se guardó es la primera respuesta definitiva: repetirla devuelve lo mismo y no gasta otra autorización.
        var repetida = await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud), clave: "k-428");
        Assert.Equal(HttpStatusCode.OK, repetida.Estado);
        Assert.Equal(reenvio.Texto, repetida.Texto);
        Assert.Equal("true", repetida.Original.Headers.GetValues("Idempotency-Replayed").Single());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_4_quien_resolvio_se_lee_en_la_misma_transaccion_que_la_consume_y_solo_de_esta_sucursal()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (sup, tokenSup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var solicitud = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;
        var pendiente = await e.ObtenerAsync($"/api/v1/pruebat/resolucion/{solicitud}", ana);
        Assert.Equal(JsonValueKind.Null, pendiente.Cuerpo.GetProperty("resolucion").ValueKind);
        _ = await Resolver(e, tokenSup, solicitud, "aprobar", new { motivo = "ok" });

        var consumida = await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud));

        Assert.Equal(HttpStatusCode.OK, consumida.Estado);
        var r = consumida.Cuerpo.GetProperty("resolucion");
        Assert.Equal(sup.Id.ToString(), r.GetProperty("autorizadorId").GetString());
        Assert.StartsWith("Persona sup", r.GetProperty("autorizadorNombre").GetString(), StringComparison.Ordinal);
        Assert.True(r.GetProperty("resueltaEn").GetDateTimeOffset() > DateTimeOffset.UnixEpoch);
        // Una autorización de otra sucursal no se ve, aunque se conozca su identificador.
        var ajena = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, valor_solicitado, unidad, solicitante_id, autorizador_id, estado, solicitada_en, resuelta_en, vence_en, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajena}'), empresa_id, UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), accion, documento_tipo, documento_id, valor_solicitado, unidad, solicitante_id, autorizador_id, 'aprobada', solicitada_en, resuelta_en, vence_en, creado_en FROM core_autorizacion WHERE id = UUID_TO_BIN('{solicitud}')");
        Assert.Equal(JsonValueKind.Null, (await e.ObtenerAsync($"/api/v1/pruebat/resolucion/{ajena}", ana)).Cuerpo.GetProperty("resolucion").ValueKind);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("2026-12-03T05:30:00Z", "2026-12-02")]
    [InlineData("2026-12-03T06:00:00Z", "2026-12-03")]
    [InlineData("2026-12-03T05:59:59.999Z", "2026-12-02")]
    public async Task AC_IT034_4_la_fecha_local_usa_la_zona_de_la_sucursal_tambien_cerca_de_la_medianoche(string instante, string esperada)
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");

        var r = await e.ObtenerAsync($"/api/v1/pruebat/fecha-local?instante={Uri.EscapeDataString(instante)}", ana);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("America/Mexico_City", r.Propiedad("zona"));
        Assert.Equal(esperada, r.Propiedad("fecha"));
    }
}
