using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 4 (unión), SPEC-REP-001 §6.1 punto 1: con <c>alcance=empresa</c> el margen en porcentaje no se suma entre sucursales; se recalcula con los totales ya sumados.
/// Conjunto de <see cref="ConjuntoDeMargenes"/>; la venta bajo margen S3 (PM: base 200.00, costo 90.50, margen 109.50, 54.75 %) pasa a la sucursal dos.
/// A mano: sucursal uno, venta 350.00, sin costo 50.00, costo 119.97, margen 180.03 (60.01 %); sucursal dos, 54.75 %. Empresa: venta 550.00, costo 210.47, margen 289.53, 289.53 / 500.00 = 57.91 %
/// (sumar daría 114.76).
/// </summary>
public sealed class ReportesDeMargenesEmpresaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_el_margen_porcentual_de_la_empresa_se_recalcula_y_no_se_suma()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        var destino = $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')";
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET {destino} WHERE id = UUID_TO_BIN('{c.S3}')");
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");

        var sucursal = await c.ConsultarAsync("margenes", c.Margen, "&agrupar=marca");
        Assert.Equal(HttpStatusCode.OK, sucursal.Estado);
        var s = sucursal.Cuerpo.GetProperty("totales");
        Assert.Equal((350.00m, 119.97m, 180.03m, 60.01m), (D(s, "ventaSinImpuesto"), D(s, "costo"), D(s, "margen"), D(s, "margenPorcentaje")));

        var empresa = await c.ConsultarAsync("margenes", c.Margen, "&agrupar=marca&alcance=empresa");
        Assert.Equal(HttpStatusCode.OK, empresa.Estado);
        var t = empresa.Cuerpo.GetProperty("totales");
        Assert.Equal((550.00m, 50.00m, 210.47m, 289.53m), (D(t, "ventaSinImpuesto"), D(t, "ventaSinCosto"), D(t, "costo"), D(t, "margen")));
        Assert.Equal(57.91m, D(t, "margenPorcentaje"));   // sumar las sucursales daría 114.76

        var bajo = await c.ConsultarAsync("ventas-bajo-margen", c.Margen, "&alcance=empresa");
        Assert.Equal(HttpStatusCode.OK, bajo.Estado);
        Assert.Equal(1, bajo.Cuerpo.GetProperty("totales").GetProperty("lineas").GetInt32());
    }

    [Fact]
    public void BR_REP_001_todo_total_de_margenes_y_excepciones_esta_declarado_y_un_derivado_trae_formula()
    {
        foreach (var d in Plataforma.Reportes.Dominio.ReportesDeMargenesDefinidos.Todos)
        {
            Assert.NotEmpty(d.TotalesDeclarados);
            Assert.All(d.TotalesDeclarados.Where(x => x.Naturaleza == Plataforma.Reportes.Dominio.NaturalezaDeTotal.Derivado), x => Assert.NotNull(x.Formula));
            Assert.All(d.TotalesPropios, x => Assert.False(string.IsNullOrEmpty(x.Titulo) || string.IsNullOrEmpty(x.Tipo), $"{d.Clave}/{x.Clave}"));
        }
    }
}
