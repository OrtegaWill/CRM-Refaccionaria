using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// <c>GET /core/usuarios/{id}/accesos</c> (SPEC-CORE-001 §5.1; FR-CORE-006, BR-CORE-001; DEC-226, SC-027): AC-CORE-09 y CP-CORE-61 a
/// 65. Datos ficticios.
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
}
