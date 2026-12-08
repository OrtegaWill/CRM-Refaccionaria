using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// SPEC-CORE-003 §6.5 y §8 (IT-436, AV2; SC-035 T-04; CP-CORE-58 «purga conserva lo no leído»): la tarea <c>core.avisos.purgar</c> borra lo leído por todos hace más de N días y
/// lo caducado; sin N solo lo caducado; nunca lo no leído por antigüedad ni lo de otra empresa. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AvisosPurgaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid Sucursal = EscenarioDeSesion.SucursalId;

    private static string Hace(EscenarioDeSesion e, double dias) =>
        "'" + e.Reloj.Ahora.UtcDateTime.AddDays(-dias).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "'";

    private static string EnElFuturo(EscenarioDeSesion e, double dias) => Hace(e, -dias);

    private static Task AvisoAsync(EscenarioDeSesion e, string titulo, Guid? usuario, Guid? rol, double creadoHace, string? vence = null, Guid? empresa = null, Guid? sucursal = null) =>
        e.EjecutarAsync(
            "INSERT INTO core_aviso (id, empresa_id, sucursal_id, tipo, titulo, mensaje, destino_usuario_id, destino_rol_id, severidad, creado_en, vence_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa ?? Empresa}'), UUID_TO_BIN('{sucursal ?? Sucursal}'), 'prueba.hecho.ocurrido', '{titulo}', 'Mensaje de prueba', "
            + $"{(usuario is null ? "NULL" : $"UUID_TO_BIN('{usuario}')")}, {(rol is null ? "NULL" : $"UUID_TO_BIN('{rol}')")}, 'info', {Hace(e, creadoHace)}, {vence ?? "NULL"})");

    private static Task LeidoAsync(EscenarioDeSesion e, string titulo, Guid usuario, double leidoHace) =>
        e.EjecutarAsync(
            "INSERT INTO core_aviso_lectura (aviso_id, usuario_id, leido_en) "
            + $"SELECT id, UUID_TO_BIN('{usuario}'), {Hace(e, leidoHace)} FROM core_aviso WHERE titulo = '{titulo}'");

    private static Task DiasAsync(EscenarioDeSesion e, Guid empresa, string dias) =>
        e.EjecutarAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'empresa', UUID_TO_BIN('{empresa}'), '{dias}', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'core.avisos.dias_leidos'");

    private static async Task<int> PurgarAsync(EscenarioDeSesion e)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<PurgarAvisos>().EjecutarAsync(CancellationToken.None);
    }

    private static Task<long> HayAsync(EscenarioDeSesion e, string titulo) => e.ContarAsync("core_aviso", $"titulo = '{titulo}'");

    private async Task<(EscenarioDeSesion E, Guid U1, Guid U2)> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (u1, _) = await e.CrearUsuarioConRolAsync("uno", []);
        var (u2, _) = await e.CrearUsuarioConRolAsync("dos", []);
        return (e, u1.Id, u2.Id);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_1_y_2_un_no_leido_nunca_se_purga_y_lo_leido_se_purga_solo_pasado_el_plazo()
    {
        var (e, u1, _) = await PrepararAsync();
        using var _e = e;
        await DiasAsync(e, Empresa, "30");
        await AvisoAsync(e, "no-leido-viejo", u1, null, creadoHace: 400);
        await AvisoAsync(e, "leido-31", u1, null, creadoHace: 50);
        await LeidoAsync(e, "leido-31", u1, 31);
        await AvisoAsync(e, "leido-29", u1, null, creadoHace: 50);
        await LeidoAsync(e, "leido-29", u1, 29);

        var borrados = await PurgarAsync(e);

        Assert.Equal(1, borrados);
        Assert.Equal(1, await HayAsync(e, "no-leido-viejo"));
        Assert.Equal(0, await HayAsync(e, "leido-31"));
        Assert.Equal(1, await HayAsync(e, "leido-29"));
        Assert.Equal(1, await e.ContarAsync("core_aviso_lectura"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_3_un_aviso_a_rol_se_purga_solo_cuando_todos_los_usuarios_activos_del_rol_lo_leyeron()
    {
        var (e, u1, u2) = await PrepararAsync();
        using var _e = e;
        var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("rol-purga", null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor.Id;
        var (u3, _) = await e.CrearUsuarioConRolAsync("tres", []);
        string Asignar(Guid u, string alcance, Guid id) =>
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{u}'), UUID_TO_BIN('{rol}'), '{alcance}', UUID_TO_BIN('{id}'), UTC_TIMESTAMP(3))";
        await e.EjecutarAsync(Asignar(u1, "sucursal", Sucursal));
        await e.EjecutarAsync(Asignar(u2, "empresa", Empresa));
        await e.EjecutarAsync(Asignar(u3.Id, "sucursal", Sucursal));
        await e.EjecutarAsync($"UPDATE core_usuario SET estado = 'desactivado' WHERE id = UUID_TO_BIN('{u3.Id}')");
        await DiasAsync(e, Empresa, "30");
        await AvisoAsync(e, "de-rol", null, rol, creadoHace: 100);
        await LeidoAsync(e, "de-rol", u1, 40);

        Assert.Equal(0, await PurgarAsync(e)); // u2 sigue sin leerlo; u3 está desactivado y no cuenta.
        Assert.Equal(1, await HayAsync(e, "de-rol"));

        await LeidoAsync(e, "de-rol", u2, 35);

        Assert.Equal(1, await PurgarAsync(e));
        Assert.Equal(0, await HayAsync(e, "de-rol"));
        Assert.Equal(0, await e.ContarAsync("core_aviso_lectura"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_4_un_caducado_se_purga_aunque_no_se_haya_leido_y_uno_que_caduca_despues_se_conserva()
    {
        var (e, u1, _) = await PrepararAsync();
        using var _e = e;
        await DiasAsync(e, Empresa, "30");
        await AvisoAsync(e, "caducado", u1, null, creadoHace: 5, vence: Hace(e, 1));
        await AvisoAsync(e, "caducado-justo", u1, null, creadoHace: 5, vence: Hace(e, 0));
        await AvisoAsync(e, "vigente", u1, null, creadoHace: 5, vence: EnElFuturo(e, 1));
        await AvisoAsync(e, "sin-vence", u1, null, creadoHace: 5);

        Assert.Equal(2, await PurgarAsync(e));
        Assert.Equal(0, await HayAsync(e, "caducado"));
        Assert.Equal(0, await HayAsync(e, "caducado-justo"));
        Assert.Equal(1, await HayAsync(e, "vigente"));
        Assert.Equal(1, await HayAsync(e, "sin-vence"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_5_sin_valor_de_n_solo_se_purgan_los_caducados()
    {
        var (e, u1, _) = await PrepararAsync();
        using var _e = e;
        await AvisoAsync(e, "leido-400", u1, null, creadoHace: 500);
        await LeidoAsync(e, "leido-400", u1, 400);
        await AvisoAsync(e, "caducado", u1, null, creadoHace: 5, vence: Hace(e, 1));

        Assert.Equal(1, await PurgarAsync(e));
        Assert.Equal(1, await HayAsync(e, "leido-400"));
        Assert.Equal(0, await HayAsync(e, "caducado"));

        // Un valor puesto y luego vacío tampoco purga por lectura.
        await DiasAsync(e, Empresa, string.Empty);
        Assert.Equal(0, await PurgarAsync(e));
        Assert.Equal(1, await HayAsync(e, "leido-400"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_6_el_n_de_una_empresa_no_purga_la_otra()
    {
        var (e, u1, _) = await PrepararAsync();
        using var _e = e;
        var otra = EscenarioDeSesion.OtraEmpresaId;
        var sucOtra = EscenarioDeSesion.SucursalDeOtraEmpresaId;
        await DiasAsync(e, Empresa, "30");
        await AvisoAsync(e, "leido-a", u1, null, creadoHace: 200);
        await LeidoAsync(e, "leido-a", u1, 100);
        await AvisoAsync(e, "leido-b", u1, null, creadoHace: 200, empresa: otra, sucursal: sucOtra);
        await e.EjecutarAsync(
            "INSERT INTO core_aviso_lectura (aviso_id, usuario_id, leido_en) "
            + $"SELECT id, UUID_TO_BIN('{u1}'), {Hace(e, 100)} FROM core_aviso WHERE titulo = 'leido-b'");
        await AvisoAsync(e, "caducado-b", u1, null, creadoHace: 5, vence: Hace(e, 1), empresa: otra, sucursal: sucOtra);

        Assert.Equal(2, await PurgarAsync(e));
        Assert.Equal(0, await HayAsync(e, "leido-a"));
        Assert.Equal(1, await HayAsync(e, "leido-b")); // la otra empresa no tiene N: su leído se conserva.
        Assert.Equal(0, await HayAsync(e, "caducado-b")); // pero su caducado sí se purga.
        Assert.Equal(1, await e.ContarAsync("core_aviso_lectura"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_7_la_tarea_queda_registrada_y_la_bitacora_anota_lo_borrado_sin_el_texto_de_los_avisos()
    {
        var (e, u1, _) = await PrepararAsync();
        using var _e = e;
        await DiasAsync(e, Empresa, "30");
        await AvisoAsync(e, "leido-viejo", u1, null, creadoHace: 90);
        await LeidoAsync(e, "leido-viejo", u1, 60);
        await AvisoAsync(e, "nada-que-purgar", u1, null, creadoHace: 1);

        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            var purga = alcance.ServiceProvider.GetRequiredService<PurgarAvisos>();
            var ok = await alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>()
                .EjecutarAsync(PurgarAvisos.Tarea, async ct => $"{await purga.EjecutarAsync(ct)} avisos purgados", CancellationToken.None);
            Assert.True(ok);
        }

        Assert.Equal("core.avisos.purgar", PurgarAvisos.Tarea);
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'core.avisos.purgar' AND resultado = 'correcto' AND detalle = '1 avisos purgados'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'core_aviso' AND accion = 'purgar' AND empresa_id = UUID_TO_BIN('{Empresa}') AND JSON_EXTRACT(valores_nuevos, '$.borrados') = 1 AND JSON_EXTRACT(valores_nuevos, '$.diasLeidos') = 30"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "valores_nuevos LIKE '%leido-viejo%'"));

        // Otra vuelta sin nada que purgar no vuelve a anotar en la bitácora.
        Assert.Equal(0, await PurgarAsync(e));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'core_aviso' AND accion = 'purgar'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AV2_8_la_purga_sigue_por_lotes_hasta_agotar_lo_purgable()
    {
        var (e, u1, _) = await PrepararAsync();
        using var _e = e;
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO core_aviso (id, empresa_id, sucursal_id, tipo, titulo, mensaje, destino_usuario_id, severidad, creado_en, vence_en) "
            + "WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1201) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), 'prueba.hecho.ocurrido', CONCAT('masivo-', i), 'Mensaje de prueba', UUID_TO_BIN('{u1}'), 'info', {Hace(e, 3)}, "
            + $"IF(i <= 1200, {Hace(e, 1)}, {EnElFuturo(e, 1)}) FROM n");

        Assert.Equal(1200, await PurgarAsync(e)); // más de dos lotes de 500
        Assert.Equal(1, await e.ContarAsync("core_aviso"));
    }
}
