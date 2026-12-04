using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>IT-142 hallazgo 1 (SPEC-COM-001 §5.1, BR-INV-006): con <c>inv.negativo_permitido</c> encendido, la devolución a proveedor sigue sin ofrecer existencia negativa.</summary>
public sealed class DevolucionConNegativoPermitidoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task BR_INV_006_con_el_negativo_permitido_la_devolucion_sin_existencia_es_422_y_no_pide_autorizacion()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-NEG1");
        await e.NegativoPermitidoAsync(m.Admin, true);
        Assert.True((await e.SalidaAsync(m.Admin, m.Producto, m.Almacen, 9m)).EsCorrecto);

        var devolucion = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 3m, m.Motivo));

        Assert.True(devolucion.Estado == HttpStatusCode.UnprocessableEntity, devolucion.Texto);
        Assert.Equal("com.devolucion.sin_existencia", devolucion.Codigo);
        Assert.Equal(1m, devolucion.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(1m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion", "accion = 'inv.negativo.autorizar'"));
        Assert.Equal(0, await e.ContarAsync("com_devolucion"));
    }
}
