using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>Una asignación de alcance de organización: la aplicación no la concede (DEC-080, DEC-099), así que la prueba la siembra.</summary>
internal static class AlcanceDeOrganizacionDePrueba
{
    /// <summary>Copia con alcance de organización las asignaciones del usuario cuyos roles conceden (o no) editar parámetros.</summary>
    public static Task SembrarAsync(EscenarioDeSesion e, Guid usuarioId) =>
        e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), usuario_id, rol_id, 'organizacion', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UTC_TIMESTAMP(3) "
            + $"FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{usuarioId}') AND tipo_alcance = 'empresa'");
}

/// <summary>
/// D-20 (DEC-204, DEC-207; SPEC-CORE-002 §5.1, BR-CORE-013, CP-CORE-60): cambiar o quitar un valor de nivel organización exige <c>core.parametro.editar</c> con alcance de
/// organización. El alcance de empresa no basta.
/// </summary>
public sealed class ParametrosDeOrganizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Vigencia = "core.autorizacion.vigencia_minutos";
    private const string Ruta = "/api/v1/core/parametros/" + Vigencia;

    private static Task SembrarValorAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en, version) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'organizacion', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), '45', UTC_TIMESTAMP(3), 1 FROM core_parametro_definicion WHERE codigo = '{Vigencia}'");

    [Fact(Timeout = 180_000)]
    public async Task CP_CORE_60_con_alcance_de_empresa_no_se_pone_ni_se_cambia_ni_se_quita_el_valor_de_la_organizacion()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, token) = await e.AdminCore002Async();

        var poner = await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = 99 });
        Assert.Equal(HttpStatusCode.Forbidden, poner.Estado);
        Assert.Equal("core.permiso.denegado", poner.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_parametro_valor"));

        await SembrarValorAsync(e);
        var cambiar = await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = 99, version = 1 });
        var quitar = await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = (int?)null, version = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, cambiar.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, quitar.Estado);
        Assert.Equal("core.permiso.denegado", quitar.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_parametro_valor", "nivel = 'organizacion' AND valor = '45' AND version = 1"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'parametro'"));

        // El valor de organización que ya existe sigue rigiendo, y la empresa y la sucursal configuran el suyo.
        var resuelto = await e.EnOperacionAsync(s => s.GetRequiredService<IParametros>().ObtenerAsync(Vigencia, EscenarioDeSesion.SucursalId, CancellationToken.None));
        Assert.Equal(("45", "organizacion"), (resuelto.Valor.Valor, resuelto.Valor.Nivel));
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(Ruta, token, new { nivel = "empresa", valor = 20 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(Ruta, token, new { nivel = "sucursal", valor = 10 })).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CORE_60_con_alcance_de_organizacion_y_el_permiso_se_pone_cambia_y_quita()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _, token) = await e.AdminCore002Async();
        await AlcanceDeOrganizacionDePrueba.SembrarAsync(e, usuario.Id);

        var poner = await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = 99 });
        Assert.True(poner.Estado == HttpStatusCode.OK, poner.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = 98, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = (int?)null, version = 2 })).Estado);
        Assert.Equal(0, await e.ContarAsync("core_parametro_valor"));
        Assert.Equal(3, await e.ContarAsync("core_bitacora", "entidad = 'parametro'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CORE_60_un_alcance_de_organizacion_sin_ese_permiso_no_sirve_aunque_la_empresa_si_lo_conceda()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _, token) = await e.AdminCore002Async();
        await AlcanceDeOrganizacionDePrueba.SembrarAsync(e, usuario.Id);
        // El rol con alcance de organización pierde el permiso; otro rol, solo de empresa, lo conserva.
        var (otro, _) = await e.UsuarioConLimitesAsync("sinparametro", (ModuloTransversalesPrueba.CrearDocumento, null));
        await e.EjecutarAsync(
            $"UPDATE core_asignacion_rol SET rol_id = (SELECT rol_id FROM (SELECT rol_id FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{otro.Id}')) x) "
            + $"WHERE usuario_id = UUID_TO_BIN('{usuario.Id}') AND tipo_alcance = 'organizacion'");

        var poner = await e.ReemplazarAsync(Ruta, token, new { nivel = "organizacion", valor = 99 });

        Assert.Equal(HttpStatusCode.Forbidden, poner.Estado);
        Assert.Equal(0, await e.ContarAsync("core_parametro_valor"));
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(Ruta, token, new { nivel = "empresa", valor = 20 })).Estado);
    }
}
