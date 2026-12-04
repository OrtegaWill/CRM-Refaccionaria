using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>CP-TER-51 (BR-TER-002, FR-TER-006, 007 y 011): un tercero con ventas no se elimina, solo se inactiva. Literales propios (L4). Datos ficticios.</summary>
public sealed class EliminacionDeTerceroConVentasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task CP_TER_51_BR_TER_002_un_tercero_con_ventas_no_se_puede_eliminar_y_solo_se_inactiva_conservando_sus_ventas()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var producto = await e.ProductoAsync(m.T, "TER51-A", 58m, existencia: 5m);
        var cliente = await e.ClienteAsync(m.T, "Cliente con ventas que no se borra");
        var venta = await m.VenderAsync([new(producto, 2m)], cliente);
        var ruta = $"/api/v1/ter/terceros/{cliente}";

        var borrar = await e.EliminarAsync(ruta, m.T.Admin);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, borrar.Estado);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{cliente}') AND estado = 'activo'"));

        var version = (await e.ObtenerAsync(ruta, m.T.Admin)).Cuerpo.GetProperty("version").GetInt32();
        var inactivo = await e.PublicarAsync($"{ruta}/inactivar", m.T.Admin, new { motivo = "Ya no opera", version });
        Assert.True(inactivo.Estado == HttpStatusCode.OK, inactivo.Texto);
        Assert.Equal("inactivo", inactivo.Propiedad("estado"));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync(ruta, m.T.Admin)).Estado);
        Assert.Equal("inactivo", (await e.ObtenerAsync(ruta, m.T.Admin)).Propiedad("estado"));
        var conservada = await e.ObtenerAsync($"/api/v1/ven/documentos/{venta}", m.Cajero);
        Assert.Equal((HttpStatusCode.OK, 116m), (conservada.Estado, conservada.Importe("total")));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"cliente_id = UUID_TO_BIN('{cliente}')"));
    }
}
