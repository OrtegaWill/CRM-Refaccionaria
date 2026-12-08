using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;
using static Plataforma.Pruebas.Integracion.Crm.EscenarioOportunidades;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// SPEC-CRM-002 §4 a §9, AC-CRM-05 (IT-417): oportunidades. Reglas (perder con motivo, cerrada definitiva), concurrencia con barrera, idempotencia, visibilidad por responsable y por sucursal, y
/// que ganar no crea ventas. Rutas, códigos y estados con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class OportunidadesPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private sealed record Mundo(EscenarioDeSesion E, UsuarioCrm Config, EtapasDePrueba Etapas);

    private async Task<Mundo> MundoAsync()
    {
        var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        return new Mundo(e, config, await e.EtapasAsync(config));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_crear_nace_en_la_primera_etapa_abierta_con_su_probabilidad_responsable_el_usuario_bitacora_y_evento()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");

        var r = await e.OportunidadAsync(ana, cliente);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal("abierta", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(10, r.Cuerpo.GetProperty("probabilidad").GetInt32());
        Assert.Equal(et.Contacto, r.Cuerpo.GetProperty("etapa").GetProperty("id").GetString());
        Assert.Equal("Contacto", r.Cuerpo.GetProperty("etapa").GetProperty("nombre").GetString());
        Assert.Equal(1000.00m, r.Cuerpo.GetProperty("montoEstimado").GetDecimal());
        Assert.Equal("MXN", r.Cuerpo.GetProperty("moneda").GetString());
        Assert.Equal(e.Dia(30), r.Cuerpo.GetProperty("fechaEsperada").GetString());
        Assert.Equal(ana.Id.ToString(), r.Cuerpo.GetProperty("responsable").GetProperty("id").GetString());
        Assert.Equal(1, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'alta'"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.creada"));
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad_historial"));
        // La bitácora no lleva el título (datos personales).
        Assert.DoesNotContain("Flotilla norte", await e.VolcarAsync("core_bitacora"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_datos_invalidos_al_crear_son_422_sin_fila_bitacora_ni_evento_y_el_cuerpo_no_acepta_empresa_ni_sucursal()
    {
        var (e, _, _) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        const string Ruta = "/api/v1/crm/oportunidades";

        var negativo = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = -1, moneda = "MXN" });
        var probabilidad = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = 5, moneda = "MXN", probabilidad = 101 });
        var ayer = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = 5, moneda = "MXN", fechaEsperada = e.Dia(-1) });
        var sinTitulo = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "  ", montoEstimado = 5, moneda = "MXN" });
        var moneda = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = 5, moneda = "mxn" });
        var tresDecimales = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = 5.123, moneda = "MXN" });
        var conEmpresa = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = 5, moneda = "MXN", empresaId = EscenarioDeSesion.OtraEmpresaId });
        var conSucursal = await e.PublicarAsync(Ruta, ana.Token, new { terceroId = cliente, titulo = "T", montoEstimado = 5, moneda = "MXN", sucursalId = EscenarioDeSesion.OtraSucursalId });

        foreach (var r in new[] { negativo, probabilidad, ayer, sinTitulo, moneda, tresDecimales })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.datos_invalidos", r.Codigo);
        }

        Assert.Equal(HttpStatusCode.BadRequest, conEmpresa.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, conSucursal.Estado);
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad'"));
        Assert.Equal(0, await e.EventosAsync("crm.oportunidad.creada"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_el_tercero_publico_en_general_o_de_otra_empresa_no_vale()
    {
        var (e, _, _) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var publico = await e.EnOperacionAsync(s => s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en, version) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Tercero de otra empresa', 'tercero de otra empresa', UTC_TIMESTAMP(3), 1)");

        var delPublico = await e.OportunidadAsync(ana, publico.Id.ToString());
        var delAjeno = await e.OportunidadAsync(ana, ajeno.ToString());
        var inexistente = await e.OportunidadAsync(ana, Guid.NewGuid().ToString());

        Assert.Equal("crm.tercero.publico_general", delPublico.Codigo);
        Assert.Equal("crm.tercero.no_valido", delAjeno.Codigo);
        Assert.Equal("crm.tercero.no_valido", inexistente.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_avanzar_y_regresar_deja_dos_filas_de_historial_en_orden_con_bitacora_evento_y_la_probabilidad_de_la_etapa()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);

        var adelante = await e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 });
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var atras = await e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Contacto, probabilidad = 33, version = 2 });
        var leida = await e.ObtenerAsync(Ruta(op), ana.Token);

        Assert.Equal(HttpStatusCode.OK, adelante.Estado);
        Assert.Equal("Propuesta", adelante.Cuerpo.GetProperty("etapa").GetProperty("nombre").GetString());
        Assert.Equal(50, adelante.Cuerpo.GetProperty("probabilidad").GetInt32());
        Assert.Equal(2, adelante.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, atras.Estado);
        Assert.Equal(33, atras.Cuerpo.GetProperty("probabilidad").GetInt32());
        var historial = leida.Cuerpo.GetProperty("historial").EnumerateArray().ToList();
        Assert.Equal(2, historial.Count);
        Assert.Equal(["Contacto", "Propuesta"], historial.Select(h => h.GetProperty("etapaAnterior").GetProperty("nombre").GetString()!));
        Assert.Equal(["Propuesta", "Contacto"], historial.Select(h => h.GetProperty("etapaNueva").GetProperty("nombre").GetString()!));
        Assert.Equal([2, 3], historial.Select(h => h.GetProperty("versionResultante").GetInt32()));
        Assert.Equal(2, await e.ContarAsync("crm_oportunidad_historial", $"usuario_id = UUID_TO_BIN('{ana.Id}')"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'avance'"));
        Assert.Equal(2, await e.EventosAsync("crm.oportunidad.avanzada"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_avanzar_a_la_misma_etapa_a_una_cerrada_inactiva_o_ajena_es_422_sin_historial_ni_evento()
    {
        var (e, config, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);
        var inactiva = await e.EtapaAsync(config, "Vieja", 5, 5, "abierta");
        _ = await e.ReemplazarAsync($"/api/v1/crm/etapas/{inactiva}", config.Token, new { activa = false, version = 1 });
        var ajena = await e.EtapaAsync(config, "Ajena", 6, 5, "abierta");
        await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE crm_etapa SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{ajena}'); SET foreign_key_checks = 1");

        foreach (var destino in new[] { et.Contacto, et.Ganada, et.Perdida, inactiva, ajena, Guid.NewGuid().ToString() })
        {
            var r = await e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { etapaId = destino, version = 1 });
            Assert.Equal("core.datos_invalidos", r.Codigo);
        }

        var sinEtapa = await e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { version = 1 });
        var probabilidad = await e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, probabilidad = 101, version = 1 });

        Assert.Equal("core.datos_invalidos", sinEtapa.Codigo);
        Assert.Equal("core.datos_invalidos", probabilidad.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad_historial"));
        Assert.Equal(0, await e.EventosAsync("crm.oportunidad.avanzada"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'avance'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_BR_CRM_003_perder_sin_motivo_es_422_y_con_un_motivo_valido_cierra_como_perdida()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);
        var bueno = await e.MotivoAsync();
        var deOtroTipo = await e.MotivoAsync("perdidaCotizacion");
        var inactivo = await e.MotivoAsync(activo: false);

        var sin = await e.PublicarAsync(Ruta(op, "perder"), ana.Token, new { version = 1 });
        var nulo = await e.PublicarAsync(Ruta(op, "perder"), ana.Token, new { motivoId = (string?)null, version = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sin.Estado);
        Assert.Equal("crm.oportunidad.motivo_requerido", sin.Codigo);
        Assert.Equal("crm.oportunidad.motivo_requerido", nulo.Codigo);
        foreach (var malo in new[] { deOtroTipo, inactivo, Guid.NewGuid().ToString() })
        {
            Assert.Equal("core.datos_invalidos", (await e.PublicarAsync(Ruta(op, "perder"), ana.Token, new { motivoId = malo, version = 1 })).Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("crm_oportunidad", "estado = 'perdida'"));
        Assert.Equal(0, await e.EventosAsync("crm.oportunidad.perdida"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'perder'"));

        var bien = await e.PublicarAsync(Ruta(op, "perder"), ana.Token, new { motivoId = bueno, version = 1 });
        Assert.Equal(HttpStatusCode.OK, bien.Estado);
        Assert.Equal("perdida", bien.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(bueno, bien.Cuerpo.GetProperty("motivoCierreId").GetString());
        Assert.Equal("Perdida", bien.Cuerpo.GetProperty("etapa").GetProperty("nombre").GetString());
        Assert.Equal(0, bien.Cuerpo.GetProperty("probabilidad").GetInt32());
        Assert.NotNull(bien.Cuerpo.GetProperty("cerradaEn").GetString());
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad_historial", $"etapa_nueva_id = UUID_TO_BIN('{et.Perdida}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'perder'"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.perdida"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_003_la_base_rechaza_una_perdida_sin_motivo_una_probabilidad_fuera_de_rango_y_un_monto_negativo()
    {
        var (e, _, _) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);
        var id = $"UUID_TO_BIN('{op}')";

        foreach (var sql in new[]
        {
            $"UPDATE crm_oportunidad SET estado = 'perdida', cerrada_en = UTC_TIMESTAMP(3) WHERE id = {id}",
            $"UPDATE crm_oportunidad SET motivo_cierre_id = UUID_TO_BIN('{Guid.NewGuid()}') WHERE id = {id}",
            $"UPDATE crm_oportunidad SET estado = 'ganada' WHERE id = {id}",
            $"UPDATE crm_oportunidad SET probabilidad = 101 WHERE id = {id}",
            $"UPDATE crm_oportunidad SET monto_estimado = -1 WHERE id = {id}",
        })
        {
            var ex = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync(sql));
            Assert.Equal(3819, (int)ex.ErrorCode); // ER_CHECK_CONSTRAINT_VIOLATED
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_una_oportunidad_cerrada_es_definitiva_no_se_avanza_ni_se_edita_ni_se_gana_ni_se_pierde_otra_vez()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var perdida = await e.OportunidadOkAsync(ana, cliente, "Perdida");
        var ganada = await e.OportunidadOkAsync(ana, cliente, "Ganada");
        var motivo = await e.MotivoAsync();
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Ruta(perdida, "perder"), ana.Token, new { motivoId = motivo, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Ruta(ganada, "ganar"), ana.Token, new { version = 1 })).Estado);
        var bitacora = await e.ContarAsync("core_bitacora");
        var eventos = await e.ContarAsync("syn_bandeja_salida");
        var historial = await e.ContarAsync("crm_oportunidad_historial");

        foreach (var cerrada in new[] { perdida, ganada })
        {
            var intentos = new[]
            {
                await e.PublicarAsync(Ruta(cerrada, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 2 }),
                await e.ReemplazarAsync(Ruta(cerrada), ana.Token, new { titulo = "Otro", version = 2 }),
                await e.PublicarAsync(Ruta(cerrada, "ganar"), ana.Token, new { version = 2 }),
                await e.PublicarAsync(Ruta(cerrada, "perder"), ana.Token, new { motivoId = motivo, version = 2 }),
            };
            foreach (var r in intentos)
            {
                Assert.Equal(HttpStatusCode.Conflict, r.Estado);
                Assert.Equal("crm.oportunidad.transicion_invalida", r.Codigo);
            }
        }

        Assert.Equal([bitacora, eventos, historial], [await e.ContarAsync("core_bitacora"), await e.ContarAsync("syn_bandeja_salida"), await e.ContarAsync("crm_oportunidad_historial")]);
        Assert.Equal(2, await e.ContarAsync("crm_oportunidad", "version = 2 AND estado <> 'abierta'"));
        Assert.Equal("Perdida", (await e.ObtenerAsync(Ruta(perdida), ana.Token)).Cuerpo.GetProperty("titulo").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CRM_004_ganar_guarda_la_referencia_a_una_cotizacion_visible_y_no_crea_nada_en_ventas()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var config = await e.ConfiguradorAsync("config");
        _ = await e.EtapasAsync(config);
        var ana = await e.UsuarioAsync("ana", Administrar, EscenarioCrm.CotizacionCrear);
        var (cotizacion, folio) = await e.CotizarAsync(m, ana.Token);
        var op = await e.OportunidadOkAsync(ana, m.Cliente);
        var otra = await e.OportunidadOkAsync(ana, m.Cliente, "Otra");
        const string Ven = "(SELECT COUNT(*) FROM ven_documento) + (SELECT COUNT(*) FROM ven_documento_linea) + (SELECT COUNT(*) FROM ven_cotizacion) + (SELECT COUNT(*) FROM ven_cotizacion_linea) + (SELECT COUNT(*) FROM ven_anticipo)";
        var antes = await e.ConsultarEscalarAsync<long>($"SELECT {Ven}");

        var inexistente = await e.PublicarAsync(Ruta(op, "ganar"), ana.Token, new { relacionado = new { tipo = "ven.cotizacion", id = Guid.NewGuid() }, version = 1 });
        var sinId = await e.PublicarAsync(Ruta(op, "ganar"), ana.Token, new { relacionado = new { tipo = "ven.cotizacion" }, version = 1 });
        Assert.Equal("crm.relacionado.no_valido", inexistente.Codigo);
        Assert.Equal("core.datos_invalidos", sinId.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad", "estado = 'ganada'"));

        var ganada = await e.PublicarAsync(Ruta(op, "ganar"), ana.Token, new { relacionado = new { tipo = "ven.cotizacion", id = cotizacion }, version = 1 });
        var sinReferencia = await e.PublicarAsync(Ruta(otra, "ganar"), ana.Token, new { version = 1 });

        Assert.Equal(HttpStatusCode.OK, ganada.Estado);
        Assert.Equal("ganada", ganada.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(folio, ganada.Cuerpo.GetProperty("relacionado").GetProperty("folio").GetString());
        Assert.Equal(100, ganada.Cuerpo.GetProperty("probabilidad").GetInt32());
        Assert.Equal(HttpStatusCode.OK, sinReferencia.Estado);
        Assert.Equal(antes, await e.ConsultarEscalarAsync<long>($"SELECT {Ven}"));
        Assert.Equal(2, await e.EventosAsync("crm.oportunidad.ganada"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'ganar'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_corregir_compara_version_y_un_409_no_deja_bitacora_ni_evento()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);

        var sinVersion = await e.ReemplazarAsync(Ruta(op), ana.Token, new { titulo = "Nuevo" });
        var vieja = await e.ReemplazarAsync(Ruta(op), ana.Token, new { titulo = "Nuevo", version = 7 });
        var invalida = await e.ReemplazarAsync(Ruta(op), ana.Token, new { montoEstimado = -5, version = 1 });
        var nula = await e.ReemplazarAsync(Ruta(op), ana.Token, new { titulo = (string?)null, version = 1 });
        var igual = await e.ReemplazarAsync(Ruta(op), ana.Token, new { titulo = "Flotilla norte", version = 1 });
        var bien = await e.ReemplazarAsync(Ruta(op), ana.Token, new { titulo = "Flotilla sur", montoEstimado = 2500.50m, fechaEsperada = (string?)null, probabilidad = 40, version = 1 });
        var otraVieja = await e.ReemplazarAsync(Ruta(op), ana.Token, new { titulo = "Tarde", version = 1 });

        Assert.Equal("core.datos_invalidos", sinVersion.Codigo);
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal("core.datos_invalidos", invalida.Codigo);
        Assert.Equal("core.datos_invalidos", nula.Codigo);
        Assert.Equal(1, igual.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, bien.Estado);
        Assert.Equal(2, bien.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("Flotilla sur", bien.Cuerpo.GetProperty("titulo").GetString());
        Assert.Equal(2500.50m, bien.Cuerpo.GetProperty("montoEstimado").GetDecimal());
        Assert.Equal(JsonValueKindNulo, bien.Cuerpo.GetProperty("fechaEsperada").ValueKind);
        Assert.Equal(40, bien.Cuerpo.GetProperty("probabilidad").GetInt32());
        Assert.Equal("core.version_obsoleta", otraVieja.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'correccion'"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.actualizada"));
        Assert.Equal(et.Contacto, bien.Cuerpo.GetProperty("etapa").GetProperty("id").GetString());
        Assert.DoesNotContain("Flotilla sur", await e.VolcarAsync("core_bitacora"));
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNulo = System.Text.Json.JsonValueKind.Null;

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_dos_avanzar_con_la_misma_version_a_la_vez_uno_gana_y_el_otro_recibe_409_version_obsoleta()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);

        // Barrera determinista: una conexión retiene la fila (FOR UPDATE) hasta que las dos peticiones están esperando ese bloqueo en MySQL; al soltarla compiten.
        await using var retenedora = new MySqlConnection(e.Cadena);
        await retenedora.OpenAsync();
        await using var transaccion = await retenedora.BeginTransactionAsync();
        await using (var bloqueo = new MySqlCommand($"SELECT version FROM crm_oportunidad WHERE id = UUID_TO_BIN('{op}') FOR UPDATE", retenedora, transaccion))
        {
            _ = await bloqueo.ExecuteScalarAsync();
        }

        var primera = e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 });
        var segunda = e.PublicarAsync(Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 });
        var esperando = await EsperarBloqueosAsync(e, 2, primera, segunda);
        await transaccion.CommitAsync();
        var respuestas = await Task.WhenAll(primera, segunda);

        Assert.True(esperando, "Las dos peticiones debían quedar esperando el bloqueo de la fila (FOR UPDATE).");
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respuestas.Select(r => r.Estado).Order());
        Assert.Equal("core.version_obsoleta", respuestas.Single(r => r.Estado == HttpStatusCode.Conflict).Codigo);
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad_historial"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.avanzada"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_oportunidad' AND accion = 'avance'"));
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", "version = 2"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_dos_perder_a_la_vez_dejan_una_sola_perdida_y_la_otra_es_409()
    {
        var (e, _, _) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);
        var motivo = await e.MotivoAsync();
        await using var retenedora = new MySqlConnection(e.Cadena);
        await retenedora.OpenAsync();
        await using var transaccion = await retenedora.BeginTransactionAsync();
        await using (var bloqueo = new MySqlCommand($"SELECT version FROM crm_oportunidad WHERE id = UUID_TO_BIN('{op}') FOR UPDATE", retenedora, transaccion))
        {
            _ = await bloqueo.ExecuteScalarAsync();
        }

        var a = e.PublicarAsync(Ruta(op, "perder"), ana.Token, new { motivoId = motivo, version = 1 });
        var b = e.PublicarAsync(Ruta(op, "ganar"), ana.Token, new { version = 1 });
        var esperando = await EsperarBloqueosAsync(e, 2, a, b);
        await transaccion.CommitAsync();
        var respuestas = await Task.WhenAll(a, b);

        Assert.True(esperando);
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respuestas.Select(r => r.Estado).Order());
        Assert.Equal("crm.oportunidad.transicion_invalida", respuestas.Single(r => r.Estado == HttpStatusCode.Conflict).Codigo);
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", "estado <> 'abierta'"));
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad_historial"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.perdida") + await e.EventosAsync("crm.oportunidad.ganada"));
    }

    private static async Task<bool> EsperarBloqueosAsync(EscenarioDeSesion e, int cuantas, params Task[] peticiones)
    {
        var limite = DateTime.UtcNow.AddSeconds(40);
        while (DateTime.UtcNow < limite && peticiones.All(p => !p.IsCompleted))
        {
            // Solo las conexiones de ESTA base (el MySQL de pruebas es compartido).
            if (await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.INNODB_TRX t JOIN information_schema.PROCESSLIST p ON p.id = t.trx_mysql_thread_id WHERE t.trx_state = 'LOCK WAIT' AND p.db = DATABASE()") >= cuantas)
            {
                return true;
            }

            await Task.Delay(100);
        }

        return false;
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_la_misma_clave_de_idempotencia_devuelve_la_misma_respuesta_sin_repetir_fila_ni_evento()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var cuerpo = new { terceroId = cliente, titulo = "Flotilla norte", montoEstimado = 1000.00m, moneda = "MXN", fechaEsperada = e.Dia(30) };

        var primera = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/crm/oportunidades", ana.Token, cuerpo, "clave-oportunidad-1");
        var repetida = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/crm/oportunidades", ana.Token, cuerpo, "clave-oportunidad-1");
        var op = primera.Propiedad("id")!;
        var avance1 = await e.ConClaveAsync(HttpMethod.Post, Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 }, "clave-avance-1");
        var avance2 = await e.ConClaveAsync(HttpMethod.Post, Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 }, "clave-avance-1");

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal(primera.Estado, repetida.Estado);
        Assert.Equal(primera.Propiedad("id"), repetida.Propiedad("id"));
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.creada"));
        Assert.Equal(HttpStatusCode.OK, avance1.Estado);
        Assert.Equal(HttpStatusCode.OK, avance2.Estado);
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad_historial"));
        Assert.Equal(1, await e.EventosAsync("crm.oportunidad.avanzada"));
    }

    [Fact(Timeout = 180_000)]
    public async Task T09_N01_el_vendedor_ve_solo_lo_suyo_el_gerente_con_consultar_todas_la_sucursal_y_otra_sucursal_u_otra_empresa_es_404()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var v1 = await e.VendedorOpAsync("v1");
        var v2 = await e.VendedorOpAsync("v2");
        var gerente = await e.GerenteOpAsync("gerente");
        var lector = await e.UsuarioAsync("lector", Todas);
        var cliente = await e.NuevoTerceroAsync(v1, "Cliente Uno Ficticio");
        var deV1 = await e.OportunidadOkAsync(v1, cliente, "De V1");
        var deV2 = await e.OportunidadOkAsync(v2, cliente, "De V2");
        var motivo = await e.MotivoAsync();

        // V1 no ve la de V2 en ninguna operación, y no se modifica nada.
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(deV2), v1.Token)).Estado);
        Assert.Equal("core.no_existe", (await e.ObtenerAsync(Ruta(deV2), v1.Token)).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync(Ruta(deV2), v1.Token, new { titulo = "x", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(Ruta(deV2, "avanzar"), v1.Token, new { etapaId = et.Propuesta, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(Ruta(deV2, "ganar"), v1.Token, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(Ruta(deV2, "perder"), v1.Token, new { motivoId = motivo, version = 1 })).Estado);
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", "titulo = 'De V2' AND version = 1 AND estado = 'abierta'"));
        var lista1 = await e.ObtenerAsync("/api/v1/crm/oportunidades", v1.Token);
        Assert.Equal(1, lista1.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(deV1, lista1.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());

        // El gerente (administrar + consultar_todas) ve ambas y puede trabajarlas; el lector solo las ve.
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/crm/oportunidades", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Ruta(deV2, "avanzar"), gerente.Token, new { etapaId = et.Propuesta, version = 1 })).Estado);
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/crm/oportunidades", lector.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta(deV1), lector.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync(Ruta(deV1, "avanzar"), lector.Token, new { etapaId = et.Propuesta, version = 1 })).Estado);
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", "titulo = 'De V1' AND version = 1"));

        // Otra sucursal de la misma empresa y otra empresa: la fila existe, pero no es de esta sesión.
        await e.MoverAAsync(deV2, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(deV2), gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(Ruta(deV2, "avanzar"), gerente.Token, new { etapaId = et.Contacto, version = 2 })).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/crm/oportunidades", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        await e.MoverAAsync(deV1, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(deV1), gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync(Ruta(deV1), gerente.Token, new { titulo = "x", version = 1 })).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/crm/oportunidades", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", "titulo = 'De V1' AND version = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_sin_el_permiso_de_oportunidades_toda_escritura_es_403_aun_con_otros_permisos_de_crm()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var soloSeguimiento = await e.UsuarioAsync("seguimiento", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);

        foreach (var token in new[] { soloSeguimiento.Token, sinPermisos })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/crm/oportunidades", token, new { terceroId = cliente, titulo = "T", montoEstimado = 1, moneda = "MXN" })).Estado);
            Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync(Ruta(op), token, new { titulo = "x", version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync(Ruta(op, "avanzar"), token, new { etapaId = et.Propuesta, version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync(Ruta(op, "ganar"), token, new { version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync(Ruta(op, "perder"), token, new { version = 1 })).Estado);
        }

        // Leer sin ninguno de los dos permisos es 403; con consultar_todas, sí.
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/crm/oportunidades", sinPermisos)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta(op), sinPermisos)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta(op), soloSeguimiento.Token)).Estado);
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad"));
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad_historial"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_el_filtro_de_la_lista_por_estado_etapa_y_tercero_y_los_valores_malos_son_422()
    {
        var (e, _, et) = await MundoAsync();
        using var escenario = e;
        var ana = await e.VendedorOpAsync("ana");
        var uno = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var dos = await e.NuevoTerceroAsync(ana, "Cliente Dos Ficticio");
        var a = await e.OportunidadOkAsync(ana, uno, "A");
        _ = await e.OportunidadOkAsync(ana, dos, "B");
        _ = await e.PublicarAsync(Ruta(a, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 });

        var enPropuesta = await e.ObtenerAsync($"/api/v1/crm/oportunidades?etapaId={et.Propuesta}", ana.Token);
        var deDos = await e.ObtenerAsync($"/api/v1/crm/oportunidades?terceroId={dos}", ana.Token);
        var ganadas = await e.ObtenerAsync("/api/v1/crm/oportunidades?estado=ganada", ana.Token);
        var mal = await e.ObtenerAsync("/api/v1/crm/oportunidades?estado=otra", ana.Token);

        Assert.Equal(1, enPropuesta.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(a, enPropuesta.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(1, deDos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, ganadas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("core.datos_invalidos", mal.Codigo);
    }
}
