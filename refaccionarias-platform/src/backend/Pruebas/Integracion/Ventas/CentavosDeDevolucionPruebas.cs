using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-069: reproducción del centavo del documento en devoluciones (SPEC-VEN-003 §5.1; BR-VEN-013; DEC-142). Con líneas de seis decimales y el total redondeado una sola vez, la suma de las
/// líneas devueltas a centavos no es el total, y la especificación no dice cómo repartir la diferencia. Quedan omitidas hasta que se decida la regla (propuesta en la ficha). Datos ficticios.
/// </summary>
public sealed class CentavosDeDevolucionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Pendiente = "IT-069: pendiente de que la especificación fije el reparto del centavo del documento";

    [Fact(Timeout = 240_000, Skip = Pendiente)]
    public async Task BR_VEN_013_Devolver_juntas_seis_lineas_de_pocos_centavos_no_deja_ninguna_negativa()
    {
        var m = await MundoDesglosadoAsync();
        using var e = m.E;
        // IVA desglosado: cinco de 0.0464 y una de 0.0116, total 0.24; a centavos suman 0.26 y la última (0.01) cargaría -0.02.
        var (doc, lineas) = await VenderLineasAsync(m, 0.04m, 0.04m, 0.04m, 0.04m, 0.04m, 0.01m);

        var r = await m.DevolverAutorizadaAsync(doc, Peticion(lineas), "reembolso");

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        await AssertCuadraSinNegativosAsync(m, doc, 0.24m);
    }

    [Fact(Timeout = 240_000, Skip = Pendiente)]
    public async Task BR_VEN_013_El_centavo_del_documento_no_deja_negativo_el_impuesto_de_la_ultima_linea()
    {
        var m = await MundoDesglosadoAsync();
        using var e = m.E;
        // 0.0464 + 0.0464 + 0.0116, total 0.10; la última queda en importe 0.00 con base 0.01 e impuesto -0.01.
        var (doc, lineas) = await VenderLineasAsync(m, 0.04m, 0.04m, 0.01m);

        var r = await m.DevolverAutorizadaAsync(doc, Peticion(lineas), "reembolso");

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        await AssertCuadraSinNegativosAsync(m, doc, 0.10m);
    }

    [Fact(Timeout = 240_000, Skip = Pendiente)]
    public async Task BR_VEN_013_Devolviendo_linea_por_linea_lo_devuelto_nunca_pasa_del_total()
    {
        var m = await MundoDesglosadoAsync();
        using var e = m.E;
        var (doc, lineas) = await VenderLineasAsync(m, [.. Enumerable.Repeat(0.04m, 15)]);

        // Quince de 0.0464: total 0.70 (0.696) y a centavos 0.05 cada una; catorce sueltas ya suman 0.70 y la última queda en 0.00.
        for (var i = 0; i < lineas.Length; i++)
        {
            var r = await m.DevolverAutorizadaAsync(doc, Peticion([lineas[i]]), "reembolso");
            Assert.True(r.Estado == HttpStatusCode.Created, $"Devolución {i + 1} de {lineas.Length}: {r.Texto}");
        }

        await AssertCuadraSinNegativosAsync(m, doc, 0.70m);
    }

    private async Task<MundoDeCorrecciones> MundoDesglosadoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync(impuestoIncluido: false);
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.devolucion.autorizar"]);
        await e.SerieAsync(t.Admin, "ven.devolucion");
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo de prueba', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        return new MundoDeCorrecciones(e, t, cajero, gerente, cajero, motivo, motivo);
    }

    private static object[] Peticion(IEnumerable<string> lineas) => [.. lineas.Select(l => EscenarioCorrecciones.Linea(l, 1m))];

    /// <summary>Vende sin cobrar una pieza de cada precio y devuelve el documento y sus líneas en el orden de la venta.</summary>
    private static async Task<(string Documento, string[] Lineas)> VenderLineasAsync(MundoDeCorrecciones m, params decimal[] precios)
    {
        var productos = new Dictionary<decimal, string>();
        var vendidas = new List<LineaDePrueba>();
        foreach (var precio in precios)
        {
            if (!productos.TryGetValue(precio, out var producto))
            {
                producto = await m.E.ProductoAsync(m.T, "CTV-" + productos.Count, precio, existencia: 50m, costo: 47.31m);
                productos[precio] = producto;
            }

            vendidas.Add(new LineaDePrueba(producto, 1m));
        }

        var doc = await m.VenderAsync(vendidas);
        return (doc, [.. vendidas.Select(l => l.Id)]);
    }

    private static async Task AssertCuadraSinNegativosAsync(MundoDeCorrecciones m, string doc, decimal total)
    {
        Assert.Equal(total, await m.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(total, await m.E.ConsultarEscalarAsync<decimal>($"SELECT importe_devuelto FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(0, await m.E.ContarAsync("ven_devolucion_linea", $"documento_id = UUID_TO_BIN('{doc}') AND (importe < 0 OR base < 0)"));
        Assert.Equal(0L, await m.E.ConsultarEscalarAsync<long>(
            $"SELECT COUNT(*) FROM ven_devolucion_linea_impuesto i JOIN ven_devolucion_linea l ON l.id = i.devolucion_linea_id WHERE l.documento_id = UUID_TO_BIN('{doc}') AND i.monto < 0"));
    }
}
