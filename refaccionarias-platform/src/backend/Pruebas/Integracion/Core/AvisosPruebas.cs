using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// SPEC-CORE-003 §4 a §9 (IT-418, AV1; SC-035 T-01, T-02, T-03; US-CORE-013; AC-CORE-10, AC-CORE-11, CP-CORE-58): la bandeja de avisos. Un módulo publica por
/// <c>IAvisos</c>; cada persona ve, cuenta y marca como leídos solo los suyos y los de sus roles en su sucursal. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AvisosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tipo = "prueba.hecho.ocurrido";
    private const string Clave = "prueba:1:2026-12-10";
    private const string Lista = "/api/v1/core/avisos";
    private const string Resumen = "/api/v1/core/avisos/resumen";
    private const string Bandeja = "SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'core.aviso.publicado'";

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private sealed record Marco(EscenarioDeSesion E, UsuarioDto U1, string T1, UsuarioDto U2, string T2, string Publicador);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (u1, _) = await e.CrearUsuarioConRolAsync("uno", []);
        var (u2, _) = await e.CrearUsuarioConRolAsync("dos", []);
        _ = await e.CrearUsuarioConRolAsync("publicador", []);
        return new Marco(e, u1, await e.TokenDeAsync("uno"), u2, await e.TokenDeAsync("dos"), await e.TokenDeAsync("publicador"));
    }

    private static PublicarAviso AUsuario(Guid usuario, string titulo = "Aviso uno", string? clave = null, string? severidad = null, Guid? sucursal = null, Guid? empresa = null, DateTimeOffset? vence = null) =>
        new(empresa ?? EscenarioDeSesion.EmpresaId, sucursal ?? EscenarioDeSesion.SucursalId, Tipo, titulo, "Mensaje de prueba", usuario, null, severidad, ClaveUnica: clave, VenceEn: vence);

    private static PublicarAviso ARol(Guid rol, string titulo = "Aviso de rol", string? clave = null, string? severidad = null, Guid? sucursal = null) =>
        new(EscenarioDeSesion.EmpresaId, sucursal ?? EscenarioDeSesion.SucursalId, Tipo, titulo, "Mensaje de prueba", null, rol, severidad, ClaveUnica: clave);

    private static Task<Resultado> PublicarAsync(Marco m, PublicarAviso aviso) =>
        m.E.ComoAsync(m.Publicador, s => s.GetRequiredService<IAvisos>().PublicarAsync(aviso, CancellationToken.None));

    private static async Task<Guid> RolAsync(EscenarioDeSesion e, string nombre) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol(nombre, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor.Id;

    private static Task AsignarAsync(EscenarioDeSesion e, Guid usuario, Guid rol, string alcance, Guid alcanceId) =>
        e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), '{alcance}', UUID_TO_BIN('{alcanceId}'), UTC_TIMESTAMP(3))");

    private static Task<long> FilasAsync(EscenarioDeSesion e, string tabla, string condicion = "1 = 1") => e.ContarAsync(tabla, condicion);

    private static async Task<string[]> TitulosAsync(EscenarioDeSesion e, string token, string consulta = "")
    {
        var r = await e.ObtenerAsync(Lista + consulta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("titulo").GetString()!)];
    }

    private static async Task<(int NoLeidos, int Criticos)> ContadorAsync(EscenarioDeSesion e, string token)
    {
        var r = await e.ObtenerAsync(Resumen, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return (r.Cuerpo.GetProperty("noLeidos").GetInt32(), r.Cuerpo.GetProperty("criticosNoLeidos").GetInt32());
    }

    private static async Task<string> IdDeAsync(EscenarioDeSesion e, string token, string titulo)
    {
        var r = await e.ObtenerAsync(Lista, token);
        return r.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("titulo").GetString() == titulo).GetProperty("id").GetString()!;
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_CORE_58_publicar_a_un_usuario_guarda_el_aviso_y_publica_su_evento_con_los_literales_del_contrato()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var r = await PublicarAsync(m, AUsuario(m.U1.Id, clave: Clave));

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal(1, await FilasAsync(e, "core_aviso", $"destino_usuario_id = UUID_TO_BIN('{m.U1.Id}') AND titulo = 'Aviso uno' AND tipo = '{Tipo}' AND severidad = 'info'"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(Bandeja));
        Assert.Equal("Aviso uno", await e.ConsultarEscalarAsync<string>("SELECT JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.titulo')) FROM syn_bandeja_salida WHERE tipo = 'core.aviso.publicado'"));
        Assert.Equal(Tipo, await e.ConsultarEscalarAsync<string>("SELECT JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.tipo')) FROM syn_bandeja_salida WHERE tipo = 'core.aviso.publicado'"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT version_tipo FROM syn_bandeja_salida WHERE tipo = 'core.aviso.publicado'"));
        Assert.Equal(new[] { "Aviso uno" }, await TitulosAsync(e, m.T1));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CORE_10_el_mismo_hecho_publicado_dos_veces_llega_una_sola_vez_y_la_clave_es_por_empresa()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        Assert.True((await PublicarAsync(m, AUsuario(m.U1.Id, clave: Clave))).EsCorrecto);
        Assert.True((await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Repetido", clave: Clave))).EsCorrecto);

        Assert.Equal(1, await FilasAsync(e, "core_aviso"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(Bandeja));
        Assert.Equal(new[] { "Aviso uno" }, await TitulosAsync(e, m.T1));

        // La misma clave en otra empresa es otro aviso: la unicidad es por empresa.
        Assert.True((await PublicarAsync(m, AUsuario(Guid.CreateVersion7(), clave: Clave, empresa: EscenarioDeSesion.OtraEmpresaId, sucursal: EscenarioDeSesion.SucursalDeOtraEmpresaId))).EsCorrecto);
        Assert.Equal(2, await FilasAsync(e, "core_aviso", $"clave_unica = '{Clave}'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>(Bandeja));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CORE_10_dos_publicaciones_a_la_vez_con_la_misma_clave_dejan_un_aviso_y_un_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        using var barrera = new Barrier(2);

        var resultados = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            e.ComoAsync(m.Publicador, s =>
            {
                barrera.SignalAndWait(TimeSpan.FromSeconds(30));
                return s.GetRequiredService<IAvisos>().PublicarAsync(AUsuario(m.U1.Id, clave: Clave), CancellationToken.None);
            }))));

        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Mensaje));
        Assert.Equal(1, await FilasAsync(e, "core_aviso"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(Bandeja));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_destino_o_texto_invalido_da_datos_invalidos_y_no_deja_aviso_ni_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var rol = await RolAsync(e, "rol-validacion");
        var invalidos = new[]
        {
            AUsuario(m.U1.Id) with { UsuarioId = null },
            AUsuario(m.U1.Id) with { RolId = rol },
            AUsuario(m.U1.Id) with { Titulo = new string('t', 121) },
            AUsuario(m.U1.Id) with { Mensaje = new string('m', 501) },
            AUsuario(m.U1.Id) with { Titulo = " " },
            AUsuario(m.U1.Id) with { Severidad = "urgente" },
            AUsuario(m.U1.Id) with { EnlaceTipo = "documento" },
        };

        foreach (var aviso in invalidos)
        {
            var r = await PublicarAsync(m, aviso);
            Assert.Equal("core.datos_invalidos", r.Error?.Codigo);
        }

        Assert.Equal(0, await FilasAsync(e, "core_aviso"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>(Bandeja));
        // Los límites exactos sí valen.
        Assert.True((await PublicarAsync(m, AUsuario(m.U1.Id) with { Titulo = new string('t', 120), Mensaje = new string('m', 500) })).EsCorrecto);
    }

    [Fact(Timeout = 240_000)]
    public async Task Regla_11_una_transaccion_revertida_no_deja_ni_aviso_ni_evento_y_sin_transaccion_falla_sin_escribir()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var revertida = await e.ComoAsync(m.Publicador, async s =>
        {
            var publicado = await s.GetRequiredService<IAvisos>().PublicarAsync(AUsuario(m.U1.Id, clave: Clave), CancellationToken.None);
            Assert.True(publicado.EsCorrecto);
            return Resultado.Fallo(ErroresCore.NoExiste("Hecho"));
        });

        Assert.False(revertida.EsCorrecto);
        Assert.Equal(0, await FilasAsync(e, "core_aviso"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>(Bandeja));

        // Sin una transacción en curso no se publica: el aviso viaja con el hecho que lo causa.
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            e.EnOperacionAsync(s => s.GetRequiredService<IAvisos>().PublicarAsync(AUsuario(m.U1.Id), CancellationToken.None)));
        Assert.Equal(0, await FilasAsync(e, "core_aviso"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CORE_11_un_aviso_a_un_rol_lo_ven_los_del_rol_en_esa_sucursal_y_tambien_quien_lo_recibe_despues()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var rol = await RolAsync(e, "rol-avisado");
        var (u3, _) = await e.CrearUsuarioConRolAsync("tres", []);
        var (u4, _) = await e.CrearUsuarioConRolAsync("cuatro", []);
        await AsignarAsync(e, m.U1.Id, rol, "sucursal", EscenarioDeSesion.SucursalId);
        await AsignarAsync(e, m.U2.Id, rol, "empresa", EscenarioDeSesion.EmpresaId);
        await AsignarAsync(e, u3.Id, rol, "sucursal", EscenarioDeSesion.OtraSucursalId);

        Assert.True((await PublicarAsync(m, ARol(rol))).EsCorrecto);
        var t3 = await e.TokenDeAsync("tres");
        var t4 = await e.TokenDeAsync("cuatro");

        Assert.Equal(new[] { "Aviso de rol" }, await TitulosAsync(e, m.T1));
        Assert.Equal(new[] { "Aviso de rol" }, await TitulosAsync(e, m.T2));
        Assert.Empty(await TitulosAsync(e, t3));
        Assert.Empty(await TitulosAsync(e, t4));

        // El rol se evalúa al leer: quien lo recibe después lo ve, y quien lo pierde deja de verlo.
        await AsignarAsync(e, u4.Id, rol, "sucursal", EscenarioDeSesion.SucursalId);
        await e.EjecutarAsync($"DELETE FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{m.U1.Id}') AND rol_id = UUID_TO_BIN('{rol}')");
        Assert.Equal(new[] { "Aviso de rol" }, await TitulosAsync(e, t4));
        Assert.Empty(await TitulosAsync(e, m.T1));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CORE_11_el_rol_no_alcanza_a_quien_lo_tiene_en_otra_sucursal_aunque_use_la_misma_cuenta_de_rol()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var rol = await RolAsync(e, "rol-solo-segunda");
        var tSegunda = await e.UsuarioEnLaSegundaSucursalAsync("segunda");
        var segunda = await e.ConsultarEscalarAsync<string>("SELECT LOWER(INSERT(INSERT(INSERT(INSERT(HEX(id),9,0,'-'),14,0,'-'),19,0,'-'),24,0,'-')) FROM core_usuario WHERE nombre_acceso = 'segunda'");
        await AsignarAsync(e, Guid.Parse(segunda), rol, "sucursal", EscenarioDeSesion.OtraSucursalId);

        _ = await PublicarAsync(m, ARol(rol, titulo: "En la primera"));
        _ = await PublicarAsync(m, ARol(rol, titulo: "En la segunda", sucursal: EscenarioDeSesion.OtraSucursalId));

        var r = await e.DesdeLaSegundaAsync(HttpMethod.Get, Lista, tSegunda);
        Assert.Equal(new[] { "En la segunda" }, r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("titulo").GetString()).ToArray());
        Assert.Empty(await TitulosAsync(e, m.T1));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CORE_11_marcar_leido_baja_solo_el_contador_de_quien_lo_marca_en_un_aviso_de_rol()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var rol = await RolAsync(e, "rol-contado");
        await AsignarAsync(e, m.U1.Id, rol, "sucursal", EscenarioDeSesion.SucursalId);
        await AsignarAsync(e, m.U2.Id, rol, "sucursal", EscenarioDeSesion.SucursalId);
        _ = await PublicarAsync(m, ARol(rol, titulo: "Para los dos"));
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Solo para uno"));
        Assert.Equal((2, 0), await ContadorAsync(e, m.T1));
        Assert.Equal((1, 0), await ContadorAsync(e, m.T2));

        var leer = await e.PublicarAsync($"{Lista}/{await IdDeAsync(e, m.T1, "Para los dos")}/leer", m.T1);

        Es204(leer);
        Assert.Equal((1, 0), await ContadorAsync(e, m.T1));
        Assert.Equal((1, 0), await ContadorAsync(e, m.T2));
        var lista = await e.ObtenerAsync(Lista, m.T2);
        Assert.False(lista.Cuerpo.GetProperty("datos")[0].GetProperty("leido").GetBoolean());
        Assert.Equal(new[] { "Para los dos" }, await TitulosAsync(e, m.T1, "?leido=true"));
        Assert.Equal(new[] { "Solo para uno" }, await TitulosAsync(e, m.T1, "?leido=false"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Marcar_leido_es_idempotente_y_dos_peticiones_a_la_vez_dejan_una_sola_lectura()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        _ = await PublicarAsync(m, AUsuario(m.U1.Id));
        var ruta = $"{Lista}/{await IdDeAsync(e, m.T1, "Aviso uno")}/leer";

        Es204(await e.PublicarAsync(ruta, m.T1));
        Es204(await e.PublicarAsync(ruta, m.T1));
        Assert.Equal(1, await FilasAsync(e, "core_aviso_lectura"));

        await e.EjecutarAsync("DELETE FROM core_aviso_lectura");
        using var barrera = new Barrier(2);
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => Task.Run(() =>
        {
            barrera.SignalAndWait(TimeSpan.FromSeconds(30));
            return e.EnviarAsync(HttpMethod.Post, ruta, m.T1, new { }, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", "lectura-carrera-" + i));
        })));

        Assert.All(respuestas, Es204);
        Assert.Equal(1, await FilasAsync(e, "core_aviso_lectura"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Leer_todos_marca_los_pendientes_menos_los_criticos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Informativo", severidad: "info"));
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Atencion", severidad: "atencion"));
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Critico", severidad: "critica"));
        _ = await PublicarAsync(m, AUsuario(m.U2.Id, titulo: "De otra persona"));
        Assert.Equal((3, 1), await ContadorAsync(e, m.T1));

        var r = await e.PublicarAsync($"{Lista}/leer-todos", m.T1);

        Es204(r);
        Assert.Equal((1, 1), await ContadorAsync(e, m.T1));
        Assert.Equal(2, await FilasAsync(e, "core_aviso_lectura", $"usuario_id = UUID_TO_BIN('{m.U1.Id}')"));
        Assert.Equal(0, await FilasAsync(e, "core_aviso_lectura", $"usuario_id = UUID_TO_BIN('{m.U2.Id}')"));
        Assert.Equal((1, 0), await ContadorAsync(e, m.T2));
        Assert.Equal(new[] { "Critico" }, await TitulosAsync(e, m.T1, "?leido=false"));
        Assert.Equal(new[] { "Critico" }, await TitulosAsync(e, m.T1, "?severidad=critica"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_002_el_aviso_de_otra_persona_sucursal_o_empresa_ni_se_ve_ni_se_lee_y_da_el_404_de_un_inexistente()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var otraSucursal = EscenarioDeSesion.OtraSucursalId;
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Mio"));
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "De otra sucursal", sucursal: otraSucursal));
        // Misma sucursal pero otra empresa: solo el filtro de empresa lo esconde.
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "De otra empresa", empresa: EscenarioDeSesion.OtraEmpresaId));
        _ = await PublicarAsync(m, AUsuario(m.U2.Id, titulo: "De dos"));
        Assert.Equal(new[] { "Mio" }, await TitulosAsync(e, m.T1));
        Assert.Equal((1, 0), await ContadorAsync(e, m.T1));

        var inexistente = await e.PublicarAsync($"{Lista}/{Guid.NewGuid()}/leer", m.T1);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal("core.no_existe", inexistente.Codigo);
        foreach (var titulo in new[] { "De dos", "De otra sucursal", "De otra empresa" })
        {
            var id = await e.ConsultarEscalarAsync<string>(
                $"SELECT LOWER(INSERT(INSERT(INSERT(INSERT(HEX(id),9,0,'-'),14,0,'-'),19,0,'-'),24,0,'-')) FROM core_aviso WHERE titulo = '{titulo}'");
            var r = await e.PublicarAsync($"{Lista}/{id}/leer", m.T1);
            Assert.True(r.Estado == HttpStatusCode.NotFound, titulo + " " + r.Texto);
            Assert.Equal(SinCorrelacion(inexistente.Texto), SinCorrelacion(r.Texto));
        }

        Assert.Equal(0, await FilasAsync(e, "core_aviso_lectura"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_no_hay_rutas_para_publicar_editar_ni_borrar_un_aviso()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        _ = await PublicarAsync(m, AUsuario(m.U1.Id));
        var id = await IdDeAsync(e, m.T1, "Aviso uno");

        foreach (var (metodo, ruta) in new[] { (HttpMethod.Post, Lista), (HttpMethod.Put, $"{Lista}/{id}"), (HttpMethod.Delete, $"{Lista}/{id}"), (HttpMethod.Patch, $"{Lista}/{id}") })
        {
            var r = await e.EnviarAsync(metodo, ruta, m.T1, new { titulo = "Inventado", mensaje = "x", usuarioId = m.U1.Id });
            Assert.True(r.Estado is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, $"{metodo} {ruta}: {r.Estado}");
        }

        Assert.Equal(1, await FilasAsync(e, "core_aviso"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync(Lista, null)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_204_un_modulo_emisor_deshabilitado_no_publica_y_lo_ya_publicado_se_sigue_viendo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var deRep = AUsuario(m.U1.Id) with { Tipo = "rep.reporte.listo", Titulo = "De reportes" };
        Assert.True((await PublicarAsync(m, deRep)).EsCorrecto);

        await e.DeshabilitarAsync("rep");
        var despues = await PublicarAsync(m, deRep with { Titulo = "Despues de apagar", ClaveUnica = Clave });
        var deOtro = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "De otro modulo"));

        Assert.True(despues.EsCorrecto);
        Assert.True(deOtro.EsCorrecto);
        Assert.Equal(2, await FilasAsync(e, "core_aviso"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>(Bandeja));
        Assert.Equal(new[] { "De otro modulo", "De reportes" }, (await TitulosAsync(e, m.T1)).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact(Timeout = 240_000)]
    public async Task Un_aviso_vencido_deja_de_verse_y_de_contarse()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Vigente", vence: e.Reloj.Ahora.AddDays(1)));
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Vencido", vence: e.Reloj.Ahora.AddDays(-1)));

        Assert.Equal(new[] { "Vigente" }, await TitulosAsync(e, m.T1));
        Assert.Equal((1, 0), await ContadorAsync(e, m.T1));
    }

    [Fact(Timeout = 240_000)]
    public async Task La_lista_pagina_con_orden_total_y_trae_las_llaves_exactas_del_contrato()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        await e.EjecutarAsync(
            "INSERT INTO core_aviso (id, empresa_id, sucursal_id, tipo, titulo, mensaje, destino_usuario_id, severidad, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), '{Tipo}', CONCAT('Aviso ', n.i), 'Mensaje de prueba', "
            + $"UUID_TO_BIN('{m.U1.Id}'), 'info', DATE_ADD('{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}', INTERVAL n.i - 200 SECOND) "
            + "FROM (WITH RECURSIVE n AS (SELECT 1 AS i UNION ALL SELECT i + 1 FROM n WHERE i < 120) SELECT i FROM n) n");
        _ = await PublicarAsync(m, AUsuario(m.U1.Id, titulo: "Con enlace") with { EnlaceTipo = "documento", EnlaceId = Guid.Parse("00000000-0000-7000-8000-0000000003e1") });

        var r = await e.ObtenerAsync(Lista + "?tamano=50", m.T1);
        var segunda = await e.ObtenerAsync(Lista + "?tamano=50&pagina=3", m.T1);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToArray();
        Assert.Equal(50, datos.Length);
        Assert.Equal(121, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(21, segunda.Cuerpo.GetProperty("datos").GetArrayLength());
        var fechas = datos.Select(x => x.GetProperty("creadoEn").GetDateTimeOffset()).ToArray();
        Assert.Equal(fechas.OrderByDescending(f => f), fechas);
        Assert.Equal("Con enlace", datos[0].GetProperty("titulo").GetString());
        Assert.Equal(new[] { "creadoEn", "enlace", "id", "leido", "mensaje", "severidad", "tipo", "titulo" }, datos[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("documento", datos[0].GetProperty("enlace").GetProperty("tipo").GetString());
        Assert.Equal("00000000-0000-7000-8000-0000000003e1", datos[0].GetProperty("enlace").GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, datos[1].GetProperty("enlace").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync(Lista + "?severidad=urgente", m.T1)).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync(Lista + "?leido=quiza", m.T1)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task Esquema_la_base_rechaza_dos_destinos_ninguno_o_una_severidad_invalida()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var rol = await RolAsync(e, "rol-esquema");
        string Insertar(string usuario, string rolSql, string severidad) =>
            "INSERT INTO core_aviso (id, empresa_id, sucursal_id, tipo, titulo, mensaje, destino_usuario_id, destino_rol_id, severidad, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'x.y', 't', 'm', {usuario}, {rolSql}, '{severidad}', UTC_TIMESTAMP(3))";
        var u = $"UUID_TO_BIN('{m.U1.Id}')";
        var r = $"UUID_TO_BIN('{rol}')";

        foreach (var sql in new[] { Insertar(u, r, "info"), Insertar("NULL", "NULL", "info"), Insertar(u, "NULL", "grave") })
        {
            _ = await Assert.ThrowsAnyAsync<Exception>(() => e.EjecutarAsync(sql));
        }

        await e.EjecutarAsync(Insertar(u, "NULL", "critica"));
        await e.EjecutarAsync(Insertar("NULL", r, "atencion"));
        Assert.Equal(2, await FilasAsync(e, "core_aviso"));
    }

    private static void Es204(RespuestaHttp r) => Assert.True(r.Estado == HttpStatusCode.NoContent, r.Estado + " " + r.Texto);

    private static string SinCorrelacion(string cuerpo) =>
        string.Join("|", JsonElement.Parse(cuerpo).EnumerateObject().Where(p => p.Name != "correlacion").Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}
