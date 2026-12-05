using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// Quién cambia el margen mínimo (SPEC-CAT-001 §5, enmienda de DEC-209; IT-215, hallazgo H2): vale para toda la empresa, así que escribirlo
/// exige <c>cat.costo.consultar</c> y además <c>cat.precio.administrar</c> con alcance de empresa. Leerlo sigue exigiendo solo el costo.
/// </summary>
public sealed class MargenPermisosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/cat/margenes-minimos";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static async Task<string> ConceptoAsync(EscenarioDeSesion e)
    {
        var admin = await e.UsuarioAsync("admin");
        return await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin), "MAR-1", costo: 80m);
    }

    private static async Task AfirmarDenegadoSinRastroAsync(EscenarioDeSesion e, RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, r.Texto);
        Assert.Equal("core.permiso.denegado", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("cat_margen_minimo"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'cat_margen_minimo'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_209_H2_con_solo_el_permiso_de_costo_se_lee_el_margen_pero_no_se_cambia()
    {
        using var e = await EscenarioAsync();
        var concepto = await ConceptoAsync(e);
        var direccion = await e.UsuarioAsync("direccion", PermisosDeCatalogo.CostoConsultar);

        var escribe = await e.ReemplazarAsync(Ruta, direccion, new { conceptoId = concepto, porcentaje = 30 });
        var lee = await e.ObtenerAsync(Ruta, direccion);

        await AfirmarDenegadoSinRastroAsync(e, escribe);
        Assert.Equal(HttpStatusCode.OK, lee.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_209_H2_administrar_precios_sin_el_permiso_de_costo_no_cambia_el_margen()
    {
        using var e = await EscenarioAsync();
        var concepto = await ConceptoAsync(e);
        var precios = await e.UsuarioAsync("precios", PermisosDeCatalogo.PrecioAdministrar);

        var escribe = await e.ReemplazarAsync(Ruta, precios, new { conceptoId = concepto, porcentaje = 30 });

        await AfirmarDenegadoSinRastroAsync(e, escribe);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_209_H2_con_un_alcance_de_sucursal_no_se_cambia_el_margen_de_la_empresa()
    {
        using var e = await EscenarioAsync();
        var concepto = await ConceptoAsync(e);
        var (_, rol) = await e.CrearUsuarioConRolAsync("de-sucursal", [PermisosDeCatalogo.CostoConsultar], TipoDeAlcance.Sucursal);
        // CORE no deja asignar por sucursal un rol que ya lo trae: se agrega a la fila del rol para probar que la ruta tampoco lo reconoce.
        await e.EjecutarAsync(
            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol.Id}'), id, NULL, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = '{PermisosDeCatalogo.PrecioAdministrar}'");
        var token = await e.TokenDeAsync("de-sucursal");

        var escribe = await e.ReemplazarAsync(Ruta, token, new { conceptoId = concepto, porcentaje = 30 });

        await AfirmarDenegadoSinRastroAsync(e, escribe);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta, token)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_209_H2_con_los_dos_permisos_y_alcance_de_empresa_el_margen_se_fija_y_queda_en_bitacora()
    {
        using var e = await EscenarioAsync();
        var concepto = await ConceptoAsync(e);
        var dueno = await e.UsuarioAsync("dueno", PermisosDeCatalogo.CostoConsultar, PermisosDeCatalogo.PrecioAdministrar);

        var escribe = await e.ReemplazarAsync(Ruta, dueno, new { conceptoId = concepto, porcentaje = 30 });

        Assert.True(escribe.Estado == HttpStatusCode.OK, escribe.Texto);
        Assert.Equal(1, await e.ContarAsync("cat_margen_minimo"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_margen_minimo'"));
    }
}
