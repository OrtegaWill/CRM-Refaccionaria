using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Sincronizacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// <c>GET /core/usuarios/{id}/accesos</c> (SPEC-CORE-001 §5.1; FR-CORE-006, BR-CORE-001; DEC-226, SC-027): AC-CORE-09 y CP-CORE-61 a
/// 65. Además, el historial de accesos de PC (IT-690, E1): el evento <c>core.sesion.registrada</c> v1 en la sucursal y su tabla y consulta en el central. Datos ficticios.
/// </summary>
public sealed class HistorialDeAccesosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Equivocada = "contrasena-incorrecta-999";
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private async Task<(EscenarioDeSesion E, string Admin)> EscenarioAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, token) = await e.AdministradorConSesionAsync();
        return (e, token);
    }

    private static string Ruta(Guid usuarioId, string consulta = "") => $"/api/v1/core/usuarios/{usuarioId}/accesos{consulta}";

    [Fact(Timeout = 120_000)]
    public async Task AC_CORE_09_el_administrador_ve_el_acceso_y_el_fallo_del_mas_reciente_al_mas_antiguo_sin_contrasena_ni_token()
    {
        var (e, admin) = await EscenarioAsync();
        using var _e = e;
        var ana = await e.CrearUsuarioAsync("ana");
        await e.IniciarAsync("ana", Equivocada);
        var fallo = e.Reloj.Ahora;
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        var r = await e.ObtenerAsync(Ruta(ana.Id), admin);

        Assert.True(r.Estado == HttpStatusCode.OK, "AC-CORE-09: " + r.Texto);
        Assert.True(r.Original.Headers.CacheControl?.NoStore, "La respuesta lleva Cache-Control: no-store.");
        Assert.Equal(["datos", "pagina", "tamano", "total"], r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2, r.Cuerpo.GetProperty("total").GetInt32());
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(["activa", "rechazada"], datos.Select(d => d.GetProperty("estado").GetString()));
        foreach (var d in datos)
        {
            // Ni un campo de más: nada de contraseñas, tokens, resúmenes ni prueba de posesión.
            Assert.Equal(
                ["cerradaEn", "dispositivoId", "estado", "fecha", "id", "motivo", "sucursalId", "usuarioId"],
                d.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(ana.Id, d.GetProperty("usuarioId").GetGuid());
            Assert.Equal(EscenarioDeSesion.SucursalId, d.GetProperty("sucursalId").GetGuid());
            Assert.Equal(EscenarioDeSesion.DispositivoId, d.GetProperty("dispositivoId").GetGuid());
        }

        Assert.Equal(JsonValueKind.Null, datos[0].GetProperty("motivo").ValueKind);
        Assert.Equal("credenciales", datos[1].GetProperty("motivo").GetString());
        Assert.Equal(fallo, datos[1].GetProperty("fecha").GetDateTimeOffset());
        Assert.DoesNotContain(sesion.Tokens.TokenAcceso, r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(sesion.Tokens.TokenRenovacion, r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Equivocada, r.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_61_un_acceso_un_cierre_y_un_rechazo_salen_con_su_estado_y_motivo_y_consultar_no_cambia_nada()
    {
        var (e, admin) = await EscenarioAsync();
        using var _e = e;
        var ana = await e.CrearUsuarioAsync("ana");
        var cerrada = await e.IniciarCorrectamenteAsync("ana");
        var actual = (await e.ValidarAsync(cerrada.Tokens.TokenAcceso)).Valor;
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var cierre = e.Reloj.Ahora;
        Assert.True((await e.EnOperacionAsync(s => s.GetRequiredService<CerrarSesion>().EjecutarAsync(actual, CancellationToken.None))).EsCorrecto);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        _ = await e.IniciarCorrectamenteAsync("ana");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        await e.IniciarAsync("ana", Equivocada);
        var antes = await e.VolcarAsync("core_sesion");

        var r = await e.ObtenerAsync(Ruta(ana.Id), admin);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(
            [("rechazada", "credenciales"), ("activa", null), ("cerrada", "cierre_del_usuario")],
            datos.Select(d => (d.GetProperty("estado").GetString(), d.GetProperty("motivo").GetString())));
        Assert.Equal(cierre, datos[2].GetProperty("cerradaEn").GetDateTimeOffset());
        Assert.Equal(antes, await e.VolcarAsync("core_sesion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_62_sin_sesion_401_sin_permiso_403_y_con_el_permiso_solo_en_una_sucursal_403()
    {
        var (e, _) = await EscenarioAsync();
        using var _e = e;
        var ana = await e.CrearUsuarioAsync("ana");
        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();
        _ = await e.CrearUsuarioConRolAsync("de-sucursal", [PermisosDeCore.UsuarioAdministrar], TipoDeAlcance.Sucursal);
        var deSucursal = await e.TokenDeAsync("de-sucursal");

        var anonimo = await e.ObtenerAsync(Ruta(ana.Id), null);
        var sin = await e.ObtenerAsync(Ruta(ana.Id), sinPermiso);
        var parcial = await e.ObtenerAsync(Ruta(ana.Id), deSucursal);

        Assert.True(anonimo.Estado == HttpStatusCode.Unauthorized, anonimo.Texto);
        Assert.True(sin.Estado == HttpStatusCode.Forbidden, sin.Texto);
        Assert.Equal("core.permiso.denegado", sin.Codigo);
        Assert.True(parcial.Estado == HttpStatusCode.Forbidden, parcial.Texto);
        Assert.Equal("core.permiso.denegado", parcial.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_63_BR_CORE_001_un_usuario_de_otra_empresa_u_organizacion_responde_404_igual_que_uno_inexistente()
    {
        var (e, admin) = await EscenarioAsync();
        using var _e = e;
        var ajeno = await e.CrearUsuarioAsync("ajeno", alcance: TipoDeAlcance.Empresa, alcanceId: EscenarioDeSesion.OtraEmpresaId, empresaDelRol: EscenarioDeSesion.OtraEmpresaId);
        var lejano = await e.CrearUsuarioAsync("lejano");
        var organizacion = Guid.Parse("00000000-0000-7000-8000-00000000f0a9");
        await e.EjecutarAsync($"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{organizacion}'), 'Otra Organización Ficticia', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync($"UPDATE core_usuario SET organizacion_id = UUID_TO_BIN('{organizacion}') WHERE id = UUID_TO_BIN('{lejano.Id}')");
        await InsertarRechazoAsync(e, ajeno.Id, EscenarioDeSesion.SucursalId, 0);
        await InsertarRechazoAsync(e, lejano.Id, EscenarioDeSesion.SucursalId, 0);

        var respuestas = new List<RespuestaHttp>();
        foreach (var id in new[] { ajeno.Id, lejano.Id, Guid.CreateVersion7() })
        {
            respuestas.Add(await e.ObtenerAsync(Ruta(id), admin));
        }

        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.NotFound, r.Texto));
        Assert.All(respuestas, r => Assert.Equal("core.no_existe", r.Codigo));
        Assert.Single(respuestas.Select(SinRastreo).Distinct(StringComparer.Ordinal));

        static string SinRastreo(RespuestaHttp r) => string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => p.Name + "=" + p.Value.GetRawText()));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_64_BR_CORE_001_cada_empresa_ve_y_cuenta_solo_los_accesos_en_sus_sucursales_y_ninguno_sin_sucursal()
    {
        var (e, admin) = await EscenarioAsync();
        using var _e = e;
        var ana = await e.CrearUsuarioAsync("ana");
        var rolAjeno = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, new DatosDeRol("rol-ana-dos", null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{ana.Id}'), UUID_TO_BIN('{rolAjeno.Id}'), 'empresa', UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UTC_TIMESTAMP(3))");
        await InsertarRechazoAsync(e, ana.Id, EscenarioDeSesion.SucursalId, 0);
        await InsertarRechazoAsync(e, ana.Id, EscenarioDeSesion.OtraSucursalId, 1);
        await InsertarRechazoAsync(e, ana.Id, EscenarioDeSesion.SucursalDeOtraEmpresaId, 2);
        await InsertarRechazoAsync(e, ana.Id, null, 3);

        var propia = await e.ObtenerAsync(Ruta(ana.Id), admin);
        var otra = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarHistorialDeAccesos>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, ana.Id, ParametrosDePagina.Normalizar(null, null), CancellationToken.None));

        Assert.True(propia.Estado == HttpStatusCode.OK, propia.Texto);
        Assert.Equal(2, propia.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(
            [EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.SucursalId],
            propia.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("sucursalId").GetGuid()));
        Assert.Equal(1, otra.Valor.Total);
        Assert.Equal(EscenarioDeSesion.SucursalDeOtraEmpresaId, Assert.Single(otra.Valor.Datos).SucursalId);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CORE_65_las_paginas_no_repiten_ni_pierden_registros_y_el_tamano_se_acota()
    {
        var (e, admin) = await EscenarioAsync();
        using var _e = e;
        var ana = await e.CrearUsuarioAsync("ana");
        // Dos pares con la misma hora: el orden se completa con el identificador.
        foreach (var minuto in new[] { 0, 1, 1, 2, 2 })
        {
            await InsertarRechazoAsync(e, ana.Id, EscenarioDeSesion.SucursalId, minuto);
        }

        var vistos = new List<(DateTimeOffset Fecha, Guid Id)>();
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            var r = await e.ObtenerAsync(Ruta(ana.Id, $"?pagina={pagina}&tamano=2"), admin);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.Equal(5, r.Cuerpo.GetProperty("total").GetInt32());
            vistos.AddRange(r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => (d.GetProperty("fecha").GetDateTimeOffset(), d.GetProperty("id").GetGuid())));
        }

        Assert.Equal(5, vistos.Select(v => v.Id).Distinct().Count());
        Assert.Equal(vistos.Select(v => v.Fecha).OrderDescending(), vistos.Select(v => v.Fecha));
        Assert.Equal(200, (await e.ObtenerAsync(Ruta(ana.Id, "?tamano=500"), admin)).Cuerpo.GetProperty("tamano").GetInt32());
        foreach (var consulta in new[] { "?tamano=0", "?pagina=abc" })
        {
            var mala = await e.ObtenerAsync(Ruta(ana.Id, consulta), admin);
            Assert.True(mala.Estado == HttpStatusCode.BadRequest, mala.Texto);
            Assert.Equal("core.peticion_mal_formada", mala.Codigo);
        }
    }

    private static Task InsertarRechazoAsync(EscenarioDeSesion e, Guid usuarioId, Guid? sucursalId, int minuto)
    {
        var sucursal = sucursalId is { } s ? $"UUID_TO_BIN('{s}')" : "NULL";
        var momento = e.Reloj.Ahora.AddMinutes(minuto).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        return e.EjecutarAsync(
            "INSERT INTO core_sesion (id, usuario_id, sucursal_id, estado, motivo, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuarioId}'), {sucursal}, 'rechazada', 'credenciales', '{momento}')");
    }

    // ---- IT-690 (E1): core.sesion.registrada v1, core_acceso_de_sucursal e IAccesosDeSucursal ----

    private const string TipoDelEvento = "core.sesion.registrada";
    private const string Eventos = "syn_bandeja_salida";
    private static readonly string DelTipo = $"tipo = '{TipoDelEvento}'";

    private static async Task<List<JsonElement>> CuerposAsync(EscenarioDeSesion e)
    {
        var texto = await e.ConsultarEscalarAsync<string>(
            $"SELECT COALESCE(JSON_ARRAYAGG(cuerpo), JSON_ARRAY()) FROM (SELECT cuerpo FROM syn_bandeja_salida WHERE {DelTipo} ORDER BY secuencia) x");
        return [.. JsonElement.Parse(texto).EnumerateArray()];
    }

    [Fact(Timeout = 120_000)]
    public async Task IT690_inicio_y_cierre_dejan_una_fila_en_core_sesion_y_un_evento_cada_uno_sin_el_nombre_tecleado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var ana = await e.CrearUsuarioAsync("ana");
        var iniciada = await e.IniciarCorrectamenteAsync("ana");
        Assert.Equal(1, await e.ContarAsync("core_sesion"));
        Assert.Equal(1, await e.ContarAsync(Eventos, DelTipo + " AND version_tipo = 1"));

        var actual = (await e.ValidarAsync(iniciada.Tokens.TokenAcceso)).Valor;
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var cierre = e.Reloj.Ahora;
        Assert.True((await e.EnOperacionAsync(s => s.GetRequiredService<CerrarSesion>().EjecutarAsync(actual, CancellationToken.None))).EsCorrecto);

        var cuerpos = await CuerposAsync(e);
        Assert.Equal(2, cuerpos.Count);
        foreach (var c in cuerpos)
        {
            // Ni un campo de más: nada de nombre tecleado, IP, navegador ni token.
            Assert.Equal(
                ["dispositivoId", "motivo", "ocurrio", "resultado", "sesionId", "sucursalId", "usuarioId"],
                c.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(iniciada.SesionId, c.GetProperty("sesionId").GetGuid());
            Assert.Equal(EscenarioDeSesion.SucursalId, c.GetProperty("sucursalId").GetGuid());
            Assert.Equal(EscenarioDeSesion.DispositivoId, c.GetProperty("dispositivoId").GetGuid());
            Assert.Equal(ana.Id, c.GetProperty("usuarioId").GetGuid());
        }

        Assert.Equal("iniciada", cuerpos[0].GetProperty("resultado").GetString());
        Assert.Equal(JsonValueKind.Null, cuerpos[0].GetProperty("motivo").ValueKind);
        Assert.Equal("cerrada", cuerpos[1].GetProperty("resultado").GetString());
        Assert.Equal("cierre_del_usuario", cuerpos[1].GetProperty("motivo").GetString());
        Assert.Equal(cierre, cuerpos[1].GetProperty("ocurrio").GetDateTimeOffset());
        Assert.Equal(1, await e.ContarAsync(Eventos, $"{DelTipo} AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND JSON_EXTRACT(cuerpo, '$.resultado') = 'cerrada'"));

        // Un rechazo por credenciales con un nombre tecleado que no existe: se publica (la sucursal se conoce) y el nombre no viaja.
        const string Tecleado = "nombre-tecleado-zq7";
        await e.IniciarAsync(Tecleado, Equivocada);
        var rechazo = (await CuerposAsync(e))[^1];
        Assert.Equal("rechazada", rechazo.GetProperty("resultado").GetString());
        Assert.Equal("credenciales", rechazo.GetProperty("motivo").GetString());
        Assert.Equal(JsonValueKind.Null, rechazo.GetProperty("usuarioId").ValueKind);
        var bandeja = await e.VolcarAsync(Eventos);
        Assert.DoesNotContain(Tecleado, bandeja, StringComparison.Ordinal);
        Assert.DoesNotContain(Equivocada, bandeja, StringComparison.Ordinal);
        Assert.DoesNotContain(iniciada.Tokens.TokenAcceso, bandeja, StringComparison.Ordinal);
    }

    [Theory(Timeout = 120_000)]
    [InlineData(EstadoDeDispositivo.Suspendido, "suspendida")]
    [InlineData(EstadoDeDispositivo.Revocado, "revocada")]
    public async Task IT690_el_rechazo_de_una_pc_no_activa_conserva_la_pc_y_la_sucursal_y_publica(EstadoDeDispositivo estado, string publico)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        await e.CrearUsuarioAsync("ana");
        var pc = Guid.Parse("00000000-0000-7000-8000-00000000f0e7");
        e.Verificador.Conocer("terminal-ficticia-no-activa", new DispositivoVerificado(pc, EscenarioDeSesion.SucursalId, estado));

        var r = await e.IniciarAsync("ana", dispositivo: "terminal-ficticia-no-activa");

        Assert.Equal(RechazoDeInicio.Dispositivo, r.Valor.Rechazo);
        Assert.Equal(publico, r.Valor.MotivoDeDispositivo);
        Assert.Equal(1, await e.ContarAsync(
            "core_sesion", $"estado = 'rechazada' AND motivo = 'dispositivo_no_activo' AND dispositivo_id = UUID_TO_BIN('{pc}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        var cuerpo = Assert.Single(await CuerposAsync(e));
        Assert.Equal("rechazada", cuerpo.GetProperty("resultado").GetString());
        Assert.Equal("dispositivo_no_activo", cuerpo.GetProperty("motivo").GetString());
        Assert.Equal(pc, cuerpo.GetProperty("dispositivoId").GetGuid());
        Assert.Equal(EscenarioDeSesion.SucursalId, cuerpo.GetProperty("sucursalId").GetGuid());

        // Una PC desconocida sigue sin PC ni sucursal, y sin evento.
        _ = await e.IniciarAsync("ana", dispositivo: "terminal-ficticia-que-nadie-conoce");
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'dispositivo_desconocido' AND dispositivo_id IS NULL AND sucursal_id IS NULL"));
        Assert.Equal(1, await e.ContarAsync(Eventos, DelTipo));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT690_una_renovacion_no_publica_y_un_cierre_por_renovacion_reutilizada_si()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        await e.CrearUsuarioAsync("ana");
        var iniciada = await e.IniciarCorrectamenteAsync("ana");

        var renovada = await e.RenovarAsync(iniciada.Tokens.TokenRenovacion);
        Assert.Equal(RechazoDeRenovacion.Ninguno, renovada.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync(Eventos, DelTipo));

        _ = await e.RenovarAsync(iniciada.Tokens.TokenRenovacion);
        var cuerpos = await CuerposAsync(e);
        Assert.Equal(2, cuerpos.Count);
        Assert.Equal("cerrada", cuerpos[1].GetProperty("resultado").GetString());
        Assert.Equal("renovacion_reutilizada", cuerpos[1].GetProperty("motivo").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT690_si_la_transaccion_se_revierte_no_queda_ni_la_fila_ni_el_evento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        await e.CrearUsuarioAsync("ana");

        var r = await e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var iniciar = s.GetRequiredService<IniciarSesion>();
            return await operacion.EjecutarAsync(
                async ct =>
                {
                    var inicio = await iniciar.EjecutarAsync(new ComandoDeInicio("ana", EscenarioDeSesion.Contrasena, EscenarioDeSesion.TokenDeDispositivo), ct);
                    Assert.Equal(RechazoDeInicio.Ninguno, inicio.Valor.Rechazo);
                    return Resultado.Fallo(ErroresCore.SesionNoValida());
                },
                CancellationToken.None);
        });

        Assert.False(r.EsCorrecto);
        Assert.Equal(0, await e.ContarAsync("core_sesion"));
        Assert.Equal(0, await e.ContarAsync(Eventos, DelTipo));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT690_cambiar_y_restablecer_la_contrasena_publican_el_cierre_de_cada_sesion_que_cierran()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var ana = await e.CrearUsuarioAsync("ana");
        var propia = await e.IniciarCorrectamenteAsync("ana");
        var otra = await e.IniciarCorrectamenteAsync("ana");

        var cambio = await e.CambiarContrasenaAsync(ana.Id, propia.SesionId, EscenarioDeSesion.Contrasena, "otra-contrasena-ficticia-456");
        Assert.Equal(ResultadoDeCambioDeContrasena.Cambiada, cambio.Valor);
        var cuerpos = await CuerposAsync(e);
        Assert.Equal(3, cuerpos.Count);
        Assert.Equal(otra.SesionId, cuerpos[2].GetProperty("sesionId").GetGuid());
        Assert.Equal("cerrada", cuerpos[2].GetProperty("resultado").GetString());
        Assert.Equal("contrasena_cambiada", cuerpos[2].GetProperty("motivo").GetString());

        var restablecida = await e.EnOperacionAsync(s => s.GetRequiredService<RestablecerContrasena>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, ana.Id, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(restablecida.EsCorrecto, restablecida.Error?.Mensaje);
        cuerpos = await CuerposAsync(e);
        Assert.Equal(4, cuerpos.Count);
        Assert.Equal(propia.SesionId, cuerpos[3].GetProperty("sesionId").GetGuid());
        Assert.Equal("contrasena_restablecida", cuerpos[3].GetProperty("motivo").GetString());
        Assert.Equal(await e.ContarAsync("core_sesion", "estado = 'cerrada'"), await e.ContarAsync(Eventos, DelTipo + " AND JSON_EXTRACT(cuerpo, '$.resultado') = 'cerrada'"));
    }

    // ---- en el central ----

    private static readonly Guid Pc = Guid.Parse("00000000-0000-7000-8000-00000000f0e1");

    private static SobreDeEvento Sobre(Guid id, DateTimeOffset ocurrio, Guid? empresa = null, Guid? sucursalDelSobre = null, Guid? sucursalDelCuerpo = null, string resultado = "rechazada") =>
        new(
            id, TipoDelEvento, 1, EscenarioDeSesion.OrganizacionId, empresa ?? EscenarioDeSesion.EmpresaId, sucursalDelSobre ?? EscenarioDeSesion.SucursalId, Pc, null, id, 1, 1, ocurrio,
            $$"""{"sesionId":"{{Guid.CreateVersion7()}}","sucursalId":"{{sucursalDelCuerpo ?? EscenarioDeSesion.SucursalId}}","dispositivoId":"{{Pc}}","usuarioId":null,"resultado":"{{resultado}}","motivo":{{(resultado == "iniciada" ? "null" : "\"credenciales\"")}},"ocurrio":"{{ocurrio:O}}"}""");

    private static Task<List<ResultadoDeAplicacion>> AplicarAsync(EscenarioDeSesion e, params SobreDeEvento[] sobres) =>
        e.EnOperacionAsync(async s =>
        {
            var aplicador = s.GetServices<IAplicadorDeEvento>().OfType<AplicadorDeAccesosDeSucursal>().Single();
            var resultados = new List<ResultadoDeAplicacion>();
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var sobre in sobres)
                    {
                        resultados.Add(await aplicador.AplicarAsync(sobre, ct));
                    }

                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return resultados;
        });

    private static Task<IReadOnlyList<AccesoDePc>> ListarAsync(EscenarioDeSesion e, Guid empresa, CursorDeAccesos? antesDe, int tamano) =>
        e.EnOperacionAsync(s => s.GetRequiredService<IAccesosDeSucursal>()
            .ListarDePcAsync(empresa, EscenarioDeSesion.SucursalId, Pc, antesDe, tamano, CancellationToken.None));

    [Fact(Timeout = 120_000)]
    public async Task IT690_en_el_central_aplicar_dos_veces_deja_una_fila_y_una_sucursal_ajena_va_a_revision()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var id = Guid.CreateVersion7();
        var sobre = Sobre(id, e.Reloj.Ahora);

        var dos = await AplicarAsync(e, sobre, sobre);
        Assert.All(dos, r => Assert.Equal(TipoDeAplicacion.Aplicado, r.Tipo));
        _ = await AplicarAsync(e, sobre);
        Assert.Equal(1, await e.ContarAsync("core_acceso_de_sucursal"));
        Assert.Equal(1, await e.ContarAsync("core_acceso_de_sucursal", $"id = UUID_TO_BIN('{id}') AND resultado = 'rechazada' AND motivo = 'credenciales' AND usuario_id IS NULL"));

        // La llave única por id de evento está en el esquema, no solo en el código.
        Assert.Equal(1, await e.ContarAsync(
            "information_schema.KEY_COLUMN_USAGE",
            "TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'core_acceso_de_sucursal' AND CONSTRAINT_NAME = 'PRIMARY' AND COLUMN_NAME = 'id'"));
        Assert.Equal(1, await e.ContarAsync("information_schema.KEY_COLUMN_USAGE", "TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'core_acceso_de_sucursal' AND CONSTRAINT_NAME = 'PRIMARY'"));

        var ajenas = await AplicarAsync(
            e,
            Sobre(Guid.CreateVersion7(), e.Reloj.Ahora, sucursalDelCuerpo: EscenarioDeSesion.OtraSucursalId),
            Sobre(Guid.CreateVersion7(), e.Reloj.Ahora, empresa: EscenarioDeSesion.OtraEmpresaId),
            Sobre(Guid.CreateVersion7(), e.Reloj.Ahora, empresa: EscenarioDeSesion.OtraEmpresaId, sucursalDelSobre: EscenarioDeSesion.SucursalDeOtraEmpresaId));
        Assert.All(ajenas, r => Assert.Equal(TipoDeAplicacion.OtraEmpresa, r.Tipo));
        var falta = await AplicarAsync(e, Sobre(Guid.CreateVersion7(), e.Reloj.Ahora, sucursalDelSobre: Guid.Parse("00000000-0000-7000-8000-00000000f0f9"), sucursalDelCuerpo: Guid.Parse("00000000-0000-7000-8000-00000000f0f9")));
        Assert.Equal(TipoDeAplicacion.Falta, Assert.Single(falta).Tipo);
        Assert.Equal(1, await e.ContarAsync("core_acceso_de_sucursal"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT690_en_el_central_el_cursor_no_repite_ni_salta_el_tope_es_200_y_otra_empresa_no_ve_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var inicio = e.Reloj.Ahora;

        // Fechas repetidas a propósito: el orden lo desempata el id.
        var sobres = Enumerable.Range(0, 205).Select(i => Sobre(Guid.CreateVersion7(), inicio.AddMinutes(i % 7), resultado: i % 3 == 0 ? "iniciada" : "rechazada")).ToArray();
        Assert.All(await AplicarAsync(e, sobres), r => Assert.Equal(TipoDeAplicacion.Aplicado, r.Tipo));

        Assert.Equal(200, (await ListarAsync(e, EscenarioDeSesion.EmpresaId, null, 500)).Count);
        Assert.Empty(await ListarAsync(e, EscenarioDeSesion.OtraEmpresaId, null, 200));

        var vistos = new List<AccesoDePc>();
        CursorDeAccesos? cursor = null;
        for (var vuelta = 0; vuelta < 100; vuelta++)
        {
            var pagina = await ListarAsync(e, EscenarioDeSesion.EmpresaId, cursor, 30);
            if (pagina.Count == 0)
            {
                break;
            }

            vistos.AddRange(pagina);
            cursor = new CursorDeAccesos(pagina[^1].Ocurrio, pagina[^1].Id);
        }

        Assert.Equal(205, vistos.Count);
        Assert.Equal(sobres.Select(s => s.Id).Order(), vistos.Select(v => v.Id).Order());
        Assert.Equal(vistos.Select(v => v.Ocurrio).OrderDescending(), vistos.Select(v => v.Ocurrio));
        Assert.All(vistos.Where(v => v.Resultado == "iniciada"), v => Assert.Null(v.Motivo));
    }
}
