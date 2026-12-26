using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Administración de PCs (criterio 6 de IT-018; SPEC-SYN-001 §5, §7): cada ruta con su permiso, el aislamiento por sucursal y empresa
/// (404), el autobloqueo (422), las transiciones (409) y la versión. Los datos son ficticios.
/// </summary>
public sealed class AdministracionDePcPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static string PcAjena(int n) => $"UUID_TO_BIN('00000000-0000-7000-8000-0000000090{n:00}')";

    private static string IdAjeno(int n) => $"00000000-0000-7000-8000-0000000090{n:00}";

    private static Task SembrarPcAsync(EscenarioDeSesion e, int n, Guid empresa, Guid sucursal, string nombre) =>
        e.EjecutarAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, creado_en) VALUES "
            + $"({PcAjena(n)}, UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), '{nombre}', 'caja', 'pendiente', UTC_TIMESTAMP(3))");

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_registrar_responde_201_con_la_PC_pendiente_y_su_forma_exacta()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        var r = await e.RegistrarAsync(token, "  Caja 1  ", "caja");

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var c = r.Cuerpo;
        Assert.Equal(["id", "nombre", "tipo", "estado", "sucursalId", "descripcion", "activadaEn", "ultimaActividadEn", "version"], c.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Caja 1", c.GetProperty("nombre").GetString());
        Assert.Equal("caja", c.GetProperty("tipo").GetString());
        Assert.Equal("pendiente", c.GetProperty("estado").GetString());
        Assert.Equal(EscenarioDeSesion.SucursalId, c.GetProperty("sucursalId").GetGuid());
        Assert.Equal(JsonValueKind.Null, c.GetProperty("descripcion").GetProperty("navegador").ValueKind);
        Assert.Equal(JsonValueKind.Null, c.GetProperty("activadaEn").ValueKind);
        Assert.Equal(JsonValueKind.Null, c.GetProperty("ultimaActividadEn").ValueKind);
        Assert.Equal(1, c.GetProperty("version").GetInt32());
        Assert.Equal($"/api/v1/syn/dispositivos/{c.GetProperty("id").GetString()}", r.Original.Headers.Location!.OriginalString);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_la_empresa_y_la_sucursal_salen_de_la_sesion_y_no_del_cuerpo()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        var r = await e.EnviarAsync(HttpMethod.Post, "/api/v1/syn/dispositivos", token, new { nombre = "Caja 1", tipo = "caja", sucursalId = EscenarioDeSesion.OtraSucursalId, empresaId = EscenarioDeSesion.OtraEmpresaId });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(EscenarioDeSesion.SucursalId, r.Cuerpo.GetProperty("sucursalId").GetGuid());
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_SYN_nombre_repetido_en_la_sucursal_da_422_con_su_codigo_y_en_otra_sucursal_si_se_puede()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        await e.RegistrarAsync(token, "Caja 1");

        var repetido = await e.RegistrarAsync(token, "Caja 1", "mostrador");
        var otraSucursal = await e.AdministradorAsync("admin-dos", EscenarioDeSesion.EmpresaId);
        await e.EjecutarAsync("UPDATE syn_dispositivo SET sucursal_id = UUID_TO_BIN('" + EscenarioDeSesion.OtraSucursalId + "')");
        var yaEnOtra = await e.RegistrarAsync(otraSucursal, "Caja 1");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetido.Estado);
        Assert.Equal("syn.dispositivo.nombre_repetido", repetido.Codigo);
        Assert.Equal("regla-negocio", repetido.Tipo);
        Assert.Equal(HttpStatusCode.Created, yaEnOtra.Estado);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("inventado")]
    [InlineData("CAJA")]
    public async Task DEC_095_un_tipo_que_no_esta_en_la_tabla_da_422_tipo_no_valido(string tipo)
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        var r = await e.RegistrarAsync(token, "Caja 1", tipo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("syn.dispositivo.tipo_no_valido", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("syn_dispositivo"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("", "caja")]
    [InlineData("Caja", "")]
    public async Task SPEC_SYN_001_7_nombre_o_tipo_vacios_dan_422_con_el_detalle_del_campo(string nombre, string tipo)
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        var r = await e.RegistrarAsync(token, nombre, tipo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("syn.datos_invalidos", r.Codigo);
        Assert.Single(r.Cuerpo.GetProperty("detalle").EnumerateArray());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_5_un_cuerpo_que_no_es_JSON_da_400()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/syn/dispositivos") { Content = new StringContent("no es json", System.Text.Encoding.UTF8, "application/json") };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);

        var respuesta = await e.Cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_el_codigo_responde_201_con_8_digitos_y_vence_en_15_minutos_y_en_la_base_solo_queda_su_resumen()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var id = (await e.RegistrarAsync(token, "Caja 1")).Propiedad("id")!;

        var r = await e.GenerarCodigoAsync(token, id);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(["codigo", "venceEn"], r.Cuerpo.EnumerateObject().Select(p => p.Name));
        var codigo = r.Propiedad("codigo")!;
        Assert.Matches("^[0-9]{8}$", codigo);
        Assert.Equal(e.Reloj.Ahora.AddMinutes(15), r.Cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        Assert.Equal("no-store", r.Original.Headers.CacheControl?.ToString());
        Assert.DoesNotContain(codigo, await e.VolcarAsync("syn_codigo_activacion"), StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("syn_codigo_activacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_un_codigo_nuevo_anula_el_anterior_sin_usar()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var id = (await e.RegistrarAsync(token, "Caja 1")).Propiedad("id")!;
        var primero = (await e.GenerarCodigoAsync(token, id)).Propiedad("codigo");
        var segundo = (await e.GenerarCodigoAsync(token, id)).Propiedad("codigo");
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());

        var conElViejo = await e.ActivarAsync(primero, pc);
        var conElNuevo = await e.ActivarAsync(segundo, pc);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, conElViejo.Estado);
        Assert.Equal(HttpStatusCode.Created, conElNuevo.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_listar_es_paginado_y_filtra_por_estado_y_tipo_solo_de_la_sucursal()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        for (var i = 1; i <= 5; i++)
        {
            await e.RegistrarAsync(token, $"PC {i}", i % 2 == 0 ? "mostrador" : "caja");
        }

        await SembrarPcAsync(e, 1, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, "Ajena");
        var id3 = (await e.ObtenerAsync("/api/v1/syn/dispositivos?tamano=200", token)).Cuerpo.GetProperty("datos").EnumerateArray().First(p => p.GetProperty("nombre").GetString() == "PC 3").GetProperty("id").GetString()!;
        await e.PublicarAsync($"{EscenarioSincronizacion.RutaDe(id3)}/revocar", token);

        var pagina = await e.ObtenerAsync("/api/v1/syn/dispositivos?pagina=2&tamano=2", token);
        var cajas = await e.ObtenerAsync("/api/v1/syn/dispositivos?tipo=caja", token);
        var revocadas = await e.ObtenerAsync("/api/v1/syn/dispositivos?estado=revocada", token);
        var todas = await e.ObtenerAsync("/api/v1/syn/dispositivos", token);

        Assert.Equal(["datos", "pagina", "tamano", "total"], pagina.Cuerpo.EnumerateObject().Select(p => p.Name));
        Assert.Equal(2, pagina.Cuerpo.GetProperty("pagina").GetInt32());
        Assert.Equal(2, pagina.Cuerpo.GetProperty("tamano").GetInt32());
        Assert.Equal(5, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["PC 3", "PC 4"], pagina.Cuerpo.GetProperty("datos").EnumerateArray().Select(p => p.GetProperty("nombre").GetString()));
        Assert.Equal(3, cajas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["PC 3"], revocadas.Cuerpo.GetProperty("datos").EnumerateArray().Select(p => p.GetProperty("nombre").GetString()));
        Assert.DoesNotContain("Ajena", todas.Texto, StringComparison.Ordinal);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("?estado=inventado")]
    public async Task SPEC_SYN_001_5_un_filtro_de_estado_que_no_existe_da_422(string consulta)
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        var r = await e.ObtenerAsync("/api/v1/syn/dispositivos" + consulta, token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("?pagina=0")]
    [InlineData("?tamano=abc")]
    public async Task SPEC_SYN_001_5_una_pagina_que_no_es_entero_positivo_da_400(string consulta)
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        var r = await e.ObtenerAsync("/api/v1/syn/dispositivos" + consulta, token);

        Assert.Equal(HttpStatusCode.BadRequest, r.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_obtener_devuelve_la_PC_y_una_inexistente_da_404()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var id = (await e.RegistrarAsync(token, "Caja 1")).Propiedad("id")!;

        var propia = await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(id), token);
        var inexistente = await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(Guid.NewGuid().ToString()), token);

        Assert.Equal(HttpStatusCode.OK, propia.Estado);
        Assert.Equal(id, propia.Propiedad("id"));
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal("core.no_existe", inexistente.Codigo);
    }

    // ---- permiso (DEC-099, punto 8) ----

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_001_6_cada_ruta_de_administracion_exige_su_permiso_y_sin_sesion_da_401()
    {
        using var e = await EscenarioAsync();
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var token = await e.AdministradorAsync();
        var id = (await e.RegistrarAsync(token, "Caja 1")).Propiedad("id")!;
        var rutas = new (HttpMethod Metodo, string Ruta)[]
        {
            (HttpMethod.Get, "/api/v1/syn/dispositivos"),
            (HttpMethod.Post, "/api/v1/syn/dispositivos"),
            (HttpMethod.Get, EscenarioSincronizacion.RutaDe(id)),
            (HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/codigo"),
            (HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/suspender"),
            (HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/reactivar"),
            (HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/revocar"),
        };

        foreach (var (metodo, ruta) in rutas)
        {
            var sinPermiso = await e.EnviarAsync(metodo, ruta, sinPermisos, new { nombre = "x", tipo = "caja" });
            var anonimo = await e.EnviarAsync(metodo, ruta, null, new { nombre = "x", tipo = "caja" });
            Assert.True(sinPermiso.Estado == HttpStatusCode.Forbidden, $"{metodo} {ruta}: sin permiso dio {sinPermiso.Estado}");
            Assert.Equal("core.permiso.denegado", sinPermiso.Codigo);
            Assert.True(anonimo.Estado == HttpStatusCode.Unauthorized, $"{metodo} {ruta}: sin sesión dio {anonimo.Estado}");
        }

        Assert.Equal(1, await e.ContarAsync("syn_dispositivo"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_099_8_el_permiso_de_administrar_PCs_concedido_solo_en_una_sucursal_no_vale()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("solo-sucursal", [EscenarioSincronizacion.Permiso], Plataforma.Core.Dominio.TipoDeAlcance.Sucursal);
        var token = await e.TokenDeAsync("solo-sucursal");

        var r = await e.ObtenerAsync("/api/v1/syn/dispositivos", token);
        var permisos = await e.ObtenerAsync("/api/v1/core/sesiones/permisos", token);

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.DoesNotContain("syn.dispositivo.administrar", permisos.Texto, StringComparison.Ordinal);
    }

    // ---- aislamiento por sucursal y empresa ----

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_una_PC_de_otra_sucursal_o_de_otra_empresa_responde_404_igual_que_una_inexistente_y_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var propia = (await e.RegistrarAsync(token, "Propia")).Propiedad("id")!;
        await SembrarPcAsync(e, 1, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, "Otra sucursal");
        await SembrarPcAsync(e, 2, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, "Otra empresa");
        var operaciones = new List<OperacionSobreRecurso>
        {
            new("obtener", HttpMethod.Get, id => EscenarioSincronizacion.RutaDe(id)),
            new("generar código", HttpMethod.Post, id => EscenarioSincronizacion.RutaDe(id) + "/codigo", _ => new { }),
            new("suspender", HttpMethod.Post, id => EscenarioSincronizacion.RutaDe(id) + "/suspender", _ => new { }),
            new("reactivar", HttpMethod.Post, id => EscenarioSincronizacion.RutaDe(id) + "/reactivar", _ => new { }),
            new("revocar", HttpMethod.Post, id => EscenarioSincronizacion.RutaDe(id) + "/revocar", _ => new { }),
        };

        async Task<RespuestaDeAislamiento> Enviar(HttpMethod metodo, string ruta, object? cuerpo)
        {
            var r = await e.EnviarAsync(metodo, ruta, token, cuerpo);
            return new RespuestaDeAislamiento(r.Numero, r.Texto);
        }

        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(
            Enviar, operaciones, [IdAjeno(1), IdAjeno(2)], async () => await e.VolcarAsync("syn_dispositivo") + await e.VolcarAsync("syn_codigo_activacion"));
        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(Enviar, operaciones, [IdAjeno(1), IdAjeno(2)], propia);
    }

    // ---- autobloqueo, transiciones y versión ----

    [Fact(Timeout = 120_000)]
    public async Task DEC_091_nadie_suspende_ni_revoca_la_PC_desde_la_que_opera()
    {
        using var e = await EscenarioAsync();
        var (acceso, _, pc) = await e.AdministradorDesdeUnaPcAsync();
        var propia = EscenarioSincronizacion.RutaDe(pc.Id.ToString());

        var suspender = await e.ConPcAsync(HttpMethod.Post, propia + "/suspender", acceso, pc);
        var revocar = await e.ConPcAsync(HttpMethod.Post, propia + "/revocar", acceso, pc);
        var despues = await e.ConPcAsync(HttpMethod.Get, propia, acceso, pc);

        foreach (var r in new[] { suspender, revocar })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("syn.dispositivo.es_el_de_la_sesion", r.Codigo);
        }

        Assert.Equal("activa", despues.Propiedad("estado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_094_suspender_reactivar_y_revocar_otra_PC_cambian_su_estado_y_su_version()
    {
        using var e = await EscenarioAsync();
        var (acceso, _, pc) = await e.AdministradorDesdeUnaPcAsync();
        using var otra = await e.NuevaPcActivaAsync(await e.AdministradorAsync("otro-admin"), "Caja 2");
        var ruta = EscenarioSincronizacion.RutaDe(otra.Id.ToString());

        var suspendida = await e.ConPcAsync(HttpMethod.Post, ruta + "/suspender", acceso, pc);
        var reactivada = await e.ConPcAsync(HttpMethod.Post, ruta + "/reactivar", acceso, pc);
        var revocada = await e.ConPcAsync(HttpMethod.Post, ruta + "/revocar", acceso, pc);

        Assert.Equal(HttpStatusCode.OK, suspendida.Estado);
        Assert.Equal(("suspendida", 3), (suspendida.Propiedad("estado")!, suspendida.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(("activa", 4), (reactivada.Propiedad("estado")!, reactivada.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(("revocada", 5), (revocada.Propiedad("estado")!, revocada.Cuerpo.GetProperty("version").GetInt32()));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_7_las_transiciones_que_no_existen_dan_409_transicion_invalida()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var activa = await e.NuevaPcActivaAsync(token, "Activa");
        var pendiente = (await e.RegistrarAsync(token, "Pendiente")).Propiedad("id")!;
        var revocada = (await e.RegistrarAsync(token, "Revocada")).Propiedad("id")!;
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(revocada) + "/revocar", token);
        using var pcSuspendida = await e.NuevaPcActivaAsync(token, "Suspendida");
        var suspendida = pcSuspendida.Id.ToString();
        await e.PublicarAsync(EscenarioSincronizacion.RutaDe(suspendida) + "/suspender", token);
        var casos = new (string Ruta, string Accion)[]
        {
            (EscenarioSincronizacion.RutaDe(activa.Id.ToString()), "reactivar"),
            (EscenarioSincronizacion.RutaDe(pendiente), "suspender"),
            (EscenarioSincronizacion.RutaDe(pendiente), "reactivar"),
            (EscenarioSincronizacion.RutaDe(revocada), "suspender"),
            (EscenarioSincronizacion.RutaDe(revocada), "reactivar"),
            (EscenarioSincronizacion.RutaDe(revocada), "revocar"),
            (EscenarioSincronizacion.RutaDe(suspendida), "codigo"), // IT-845 (DEC-314, decisión 2): revocada y activa ya generan código; la suspendida no.
        };

        foreach (var (ruta, accion) in casos)
        {
            var r = await e.PublicarAsync($"{ruta}/{accion}", token);
            Assert.True(r.Estado == HttpStatusCode.Conflict, $"{accion} sobre {ruta} dio {r.Estado}: {r.Texto}");
            Assert.Equal("syn.dispositivo.transicion_invalida", r.Codigo);
            Assert.Equal("conflicto", r.Tipo);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_7_una_PC_pendiente_se_puede_revocar_y_su_codigo_ya_no_sirve()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var id = (await e.RegistrarAsync(token, "Caja 1")).Propiedad("id")!;
        var codigo = (await e.GenerarCodigoAsync(token, id)).Propiedad("codigo");
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());

        var revocada = await e.PublicarAsync(EscenarioSincronizacion.RutaDe(id) + "/revocar", token);
        var activacion = await e.ActivarAsync(codigo, pc);

        Assert.Equal("revocada", revocada.Propiedad("estado"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, activacion.Estado);
        Assert.Equal("syn.activacion.no_valida", activacion.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_7_la_version_que_el_cliente_envia_debe_ser_la_actual()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(token, "Caja 1");
        var ruta = EscenarioSincronizacion.RutaDe(pc.Id.ToString());
        var version = (await e.ObtenerAsync(ruta, token)).Cuerpo.GetProperty("version").GetInt32();

        var vieja = await e.EnviarAsync(HttpMethod.Post, ruta + "/suspender", token, new { version = version - 1 });
        var actual = await e.EnviarAsync(HttpMethod.Post, ruta + "/suspender", token, new { version });

        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.OK, actual.Estado);
        Assert.Equal(version + 1, actual.Cuerpo.GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_7_dos_cambios_simultaneos_sobre_la_misma_PC_dejan_uno_solo_y_el_otro_recibe_409()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        using var pc = await e.NuevaPcActivaAsync(token, "Caja 1");
        var ruta = EscenarioSincronizacion.RutaDe(pc.Id.ToString());

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => e.PublicarAsync(ruta + "/revocar", token)));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Conflict));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "estado = 'revocada' AND version = 3"));
    }
}
