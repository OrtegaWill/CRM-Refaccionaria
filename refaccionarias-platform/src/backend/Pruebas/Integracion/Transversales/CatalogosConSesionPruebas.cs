using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>IT-051: los catálogos se leen con solo sesión (SPEC-CORE-002 §5.1).</summary>
public sealed class CatalogosConSesionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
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
