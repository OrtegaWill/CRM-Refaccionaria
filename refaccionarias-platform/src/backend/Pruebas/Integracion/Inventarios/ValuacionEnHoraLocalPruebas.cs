using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>La valuación corta el día con la zona de la sucursal y coincide con el reporte de existencias (IT-059 criterio 2, SPEC-REP-001 §6.1). Datos ficticios.</summary>
public sealed class ValuacionEnHoraLocalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal Valor(JsonElement e, string campo) => decimal.Parse(e.GetProperty(campo).GetRawText(), CultureInfo.InvariantCulture);

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_2_un_movimiento_de_las_23_30_locales_cuenta_ese_dia_y_no_el_siguiente_y_la_valuacion_coincide_con_el_reporte()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");
        var admin = await e.UsuarioAsync("admin", [.. EscenarioInventarios.Todos, PermisosDeReportes.InventarioConsultar]);
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var tarde = await e.ProductoAsync(admin, unidad, "LOC-1");
        var madrugada = await e.ProductoAsync(admin, unidad, "LOC-2");
        Assert.True((await e.EntradaAsync(admin, tarde, almacen, 10m, 5.25m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, madrugada, almacen, 4m, 7.50m)).EsCorrecto);

        // 23:30 del 19 de noviembre en la Ciudad de México (UTC-6) es el 20 a las 05:30 UTC; 01:30 del 20 es el 20 a las 07:30 UTC.
        await e.EjecutarAsync($"UPDATE inv_movimiento SET creado_en = '2026-11-20 05:30:00.000' WHERE concepto_id = UUID_TO_BIN('{tarde}')");
        await e.EjecutarAsync($"UPDATE inv_movimiento SET creado_en = '2026-11-20 07:30:00.000' WHERE concepto_id = UUID_TO_BIN('{madrugada}')");

        foreach (var (fecha, filas, valor) in new[] { ("2026-11-18", 0, 0m), ("2026-11-19", 1, 52.50m), ("2026-11-20", 2, 82.50m) })
        {
            var v = await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={fecha}", admin);
            Assert.True(v.Estado == HttpStatusCode.OK, v.Texto);
            Assert.Equal((filas, valor), (v.Cuerpo.GetProperty("total").GetInt32(), Valor(v.Cuerpo, "valorTotal")));

            var r = await e.ObtenerAsync($"/api/v1/rep/existencias?fecha={fecha}", admin);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.Equal(valor, Valor(r.Cuerpo.GetProperty("totales"), "valor"));
        }
    }
}
