using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>IT-051: la serie de la venta pasa a <c>ven.venta</c> sin perder prefijo ni siguiente (core/0012) y los catálogos se leen con solo sesión (SPEC-CORE-002 §5.1).</summary>
public sealed class FolioDeVentaYCatalogosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Guion = "0012_serie_ven_venta.sql";

    [Fact(Timeout = 120_000)]
    public async Task AC_IT051_2_la_migracion_renombra_la_serie_con_su_prefijo_y_su_siguiente_y_no_choca_con_una_ven_venta_hecha_a_mano()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s1 = EscenarioDeSesion.SucursalId;
        var s2 = EscenarioDeSesion.OtraSucursalId;
        string Fila(Guid s, string tipo, string prefijo, int siguiente, int emitidos) =>
            "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa, creado_en, version) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{s}'), '{tipo}', '{prefijo}', {siguiente}, 4, {emitidos}, 1, UTC_TIMESTAMP(3), 1)";
        await e.EjecutarAsync(Fila(s1, "ven.documento", "MAN-", 50, 49));
        await e.EjecutarAsync(Fila(s2, "ven.documento", "DOC-", 7, 6));
        await e.EjecutarAsync(Fila(s2, "ven.venta", "VEN-", 3, 2));

        await e.EjecutarAsync(await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "core", Guion)));

        Assert.Equal("MAN-|50|4|49", await e.ConsultarEscalarAsync<string>($"SELECT CONCAT_WS('|', prefijo, siguiente, longitud, folios_emitidos) FROM core_serie_folio WHERE sucursal_id = UUID_TO_BIN('{s1}') AND tipo_documento = 'ven.venta'"));
        Assert.Equal(0, await e.ContarAsync("core_serie_folio", $"sucursal_id = UUID_TO_BIN('{s1}') AND tipo_documento = 'ven.documento'"));
        // La sucursal que ya tenía ven.venta conserva la suya; la ven.documento queda como estaba, sin error.
        Assert.Equal("VEN-|3", await e.ConsultarEscalarAsync<string>($"SELECT CONCAT_WS('|', prefijo, siguiente) FROM core_serie_folio WHERE sucursal_id = UUID_TO_BIN('{s2}') AND tipo_documento = 'ven.venta'"));
        Assert.Equal(1, await e.ContarAsync("core_serie_folio", $"sucursal_id = UUID_TO_BIN('{s2}') AND tipo_documento = 'ven.documento'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT051_3_con_sesion_y_sin_permiso_se_leen_los_catalogos_de_la_empresa_sin_sesion_401_y_crear_o_editar_403()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await e.CrearUsuarioConRolAsync("sinpermisos", []);
        var token = await e.TokenDeAsync("sinpermisos");

        foreach (var catalogo in new[] { "monedas", "formas-pago", "motivos", "divisiones-territoriales" })
        {
            var r = await e.ObtenerAsync($"/api/v1/core/catalogos/{catalogo}", token);
            Assert.True(r.Estado == HttpStatusCode.OK, catalogo + " " + r.Texto);
        }

        Assert.Equal(3, (await e.ObtenerAsync("/api/v1/core/catalogos/formas-pago", token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync("/api/v1/core/catalogos/inventados", token)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync("/api/v1/core/catalogos/formas-pago", null)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave = "X1", descripcion = "No debe crearse", tipo = "inventario" })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync($"/api/v1/core/catalogos/monedas/{Guid.NewGuid()}", token, new { clave = "XTS", descripcion = "No", activo = true, version = 1 })).Estado);
        Assert.Equal(0, await e.ContarAsync("core_motivo", "clave = 'X1'"));
    }
}
