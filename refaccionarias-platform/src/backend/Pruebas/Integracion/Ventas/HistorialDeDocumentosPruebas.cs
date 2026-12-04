using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Ventas y devoluciones en la vista única del cliente (FR-TER-009, US-TER-004, CP-TER-52; IT-115). Datos ficticios; rutas y literales propios (L4).</summary>
public sealed class HistorialDeDocumentosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Titulo = "Ventas y devoluciones";

    private static JsonElement? Seccion(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("secciones").EnumerateArray().Where(s => s.GetProperty("titulo").GetString() == Titulo).Select(s => (JsonElement?)s).SingleOrDefault();
    }

    private static List<string?> Ids(JsonElement seccion) => [.. seccion.GetProperty("elementos").EnumerateArray().Select(x => x.GetProperty("id").GetString())];

    [Fact(Timeout = 300_000)]
    public async Task CP_TER_52_BR_CORE_002_la_ficha_trae_ventas_y_devoluciones_en_orden_cronologico_con_aislamiento_alcance_propio_y_permisos()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var p = await e.ProductoAsync(m.T, "HIS-1", 100m, existencia: 50m);
        var cliente = await e.ClienteAsync(m.T, "Cliente con ficha");
        var otroCliente = await e.ClienteAsync(m.T, "Otro cliente");

        var antigua = await m.VenderAsync([new(p, 1m)], cliente);
        var reciente = await m.VenderAsync([new(p, 5m)], cliente);
        var otraSucursal = await m.VenderAsync([new(p, 1m)], cliente);
        var otraEmpresa = await m.VenderAsync([new(p, 1m)], cliente);
        _ = await m.VenderAsync([new(p, 1m)], otroCliente);
        var vendedor = await EscenarioCatalogo.UsuarioAsync(e, "otro_vendedor", [.. EscenarioVentas.Todos]);
        var ajena = EscenarioVentas.NuevoId();
        var vendida = await e.CalcularYVenderAsync(vendedor, ajena, [new(p, 1m)], cliente, false);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);

        var linea = (await e.ObtenerAsync($"/api/v1/ven/documentos/{reciente}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var devoluciones = new[] { EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId() };
        foreach (var id in devoluciones)
        {
            var r = await m.DevolverAutorizadaAsync(reciente, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: id);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        }

        var (devolucion, devolucionOtraSucursal, devolucionOtraEmpresa) = (devoluciones[0], devoluciones[1], devoluciones[2]);
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2025-01-10' WHERE id = UUID_TO_BIN('{antigua}')");
        await e.EjecutarAsync($"UPDATE ven_devolucion SET creado_en = '2025-02-10' WHERE id = UUID_TO_BIN('{devolucion}')");
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2025-03-10' WHERE id = UUID_TO_BIN('{reciente}')");
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2025-04-10' WHERE id = UUID_TO_BIN('{ajena}')");
        foreach (var (tabla, columna, id) in new[]
        {
            ("ven_documento", "sucursal_id", otraSucursal), ("ven_documento", "empresa_id", otraEmpresa),
            ("ven_devolucion", "sucursal_id", devolucionOtraSucursal), ("ven_devolucion", "empresa_id", devolucionOtraEmpresa),
        })
        {
            await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET {columna} = UUID_TO_BIN('{EscenarioVentas.NuevoId()}') WHERE id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");
        }

        var ruta = $"/api/v1/ter/terceros/{cliente}/historial?modulo=ven";

        // Alcance propio: ventas del cajero y devoluciones (tiene ven.devolucion.registrar), intercaladas por fecha.
        var propia = Seccion(await e.ObtenerAsync(ruta, m.Cajero))!.Value;
        Assert.Equal(3, propia.GetProperty("total").GetInt32());
        Assert.Equal([reciente, devolucion, antigua], Ids(propia));
        var elementos = propia.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal(["venta", "devolucion", "venta"], elementos.Select(x => x.GetProperty("tipo").GetString()));
        var folio = (await e.ObtenerAsync($"/api/v1/ven/documentos/{reciente}", m.Cajero)).Propiedad("folio");
        var detalle = await e.ObtenerAsync($"/api/v1/ven/devoluciones/{devolucion}", m.Cajero);
        Assert.Equal(
            (detalle.Propiedad("folio"), detalle.Cuerpo.GetProperty("importeDevolucion").GetDecimal(), $"De la venta {folio}", "registrada"),
            (elementos[1].GetProperty("folio").GetString(), elementos[1].GetProperty("importe").GetDecimal(), elementos[1].GetProperty("resumen").GetString(), elementos[1].GetProperty("estado").GetString()));
        Assert.Equal((folio, "confirmado"), (elementos[0].GetProperty("folio").GetString(), elementos[0].GetProperty("estado").GetString()));

        // Paginado y fechas sobre la mezcla.
        var segunda = Seccion(await e.ObtenerAsync($"{ruta}&pagina=2&tamano=1", m.Cajero))!.Value;
        Assert.Equal((3, devolucion), (segunda.GetProperty("total").GetInt32(), Assert.Single(Ids(segunda))));
        var enFebrero = Seccion(await e.ObtenerAsync($"{ruta}&desde=2025-02-01&hasta=2025-03-01", m.Cajero))!.Value;
        Assert.Equal([devolucion], Ids(enFebrero));

        // Sin permiso de devoluciones: solo sus ventas. Con rep.ventas.consultar: las de todos, siempre de su sucursal.
        Assert.Equal([ajena], Ids(Seccion(await e.ObtenerAsync(ruta, vendedor))!.Value));
        var jefe = await EscenarioCatalogo.UsuarioAsync(e, "jefe_ventas", [.. EscenarioVentas.Todos, "rep.ventas.consultar"]);
        Assert.Equal([ajena, reciente, devolucion, antigua], Ids(Seccion(await e.ObtenerAsync(ruta, jefe))!.Value));

        // Sin ven.venta.crear la sección no viaja.
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "lector", ["ter.tercero.consultar", "ter.tercero.crear"]);
        Assert.Null(Seccion(await e.ObtenerAsync(ruta, lector)));
    }
}
