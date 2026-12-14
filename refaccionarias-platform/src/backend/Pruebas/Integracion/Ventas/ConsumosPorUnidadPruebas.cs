using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-608 (SPEC-VEN-004 §5; FR-VEN-017): <c>GET /ven/consumos-por-unidad</c>. Solo documentos confirmados con unidad, del cliente y de la sucursal de la sesión, por fecha local con los
/// dos días incluidos; importe neto de devoluciones, saldo por pagar de VEN y saldo a crédito de FIN; totales del filtro, paginado y sin costo. Pide <c>rep.ventas.consultar</c> (D2).
/// Los importes son de ejemplo; literales propios (L4) y datos ficticios.
/// </summary>
public sealed class ConsumosPorUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/consumos-por-unidad";

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Producto, string Cliente, string U1, string U2, string Consulta);

    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "CON-608", 100m, existencia: 100m, costo: 41.37m);
        var cliente = await e.ClienteAsync(t, "Flotilla de Consumos 608", new { exigeUnidad = true, version = 0 });
        var unidades = await e.UsuarioConLimitesAsync("unidades608c", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, u1) = await e.TipoYUnidadAsync(unidades, cliente, "U1-608C");
        var (_, u2) = await e.TipoYUnidadAsync(unidades, cliente, "U2-608C");
        var adminFin = await e.UsuarioFinAsync("adminfin608");
        _ = await e.LineaOkAsync(adminFin, cliente, 5000m, 30);
        var consulta = await e.UsuarioConLimitesAsync("consulta608", ["rep.ventas.consultar"]);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        return new Mundo(e, t, producto, cliente, u1, u2, consulta);
    }

    private static async Task<string> VenderAsync(Mundo m, string unidad, decimal cantidad, string fechaLocal, bool aCredito = false)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", m.T.Admin,
            new { documentoId = id, clienteId = m.Cliente, unidadId = unidad, lineas = new[] { new LineaDePrueba(m.Producto, cantidad, LineaId: id).Cuerpo }, totalEsperado = 100m * cantidad, aCredito },
            null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        await m.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '{fechaLocal}' WHERE id = UUID_TO_BIN('{id}')");
        return id;
    }

    private static string Consulta(Mundo m, string desde = "2026-03-01", string hasta = "2026-03-31", string? unidad = null, string pagina = "") =>
        $"{Ruta}?clienteId={m.Cliente}&desde={desde}&hasta={hasta}" + (unidad is null ? string.Empty : $"&unidadId={unidad}") + pagina;

    private static List<string> Ids(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("documentoId").GetString()!)];

    [Fact(Timeout = 300_000)]
    public async Task FR_VEN_017_consumos_confirmados_de_la_sucursal_por_dia_local_con_importe_neto_de_devoluciones_y_saldo_a_credito()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var a = await VenderAsync(m, m.U1, 1m, "2026-03-01");
        var b = await VenderAsync(m, m.U2, 2m, "2026-03-15", aCredito: true);
        var c = await VenderAsync(m, m.U1, 3m, "2026-03-31");
        var cancelado = await VenderAsync(m, m.U1, 1m, "2026-03-10");
        var deOtraSucursal = await VenderAsync(m, m.U1, 1m, "2026-03-10");
        _ = await VenderAsync(m, m.U1, 1m, "2026-02-28");
        _ = await VenderAsync(m, m.U1, 1m, "2026-04-01");

        // c es del último día local aunque en hora universal ya sea el día siguiente; tiene una devolución de 120.37 (decimales distintivos, L42).
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2026-04-01 03:00:00.000', importe_devuelto = 120.37 WHERE id = UUID_TO_BIN('{c}')");
        await e.EjecutarAsync($"UPDATE ven_documento SET estado = 'cancelado' WHERE id = UUID_TO_BIN('{cancelado}')");
        await e.EjecutarAsync($"UPDATE ven_documento SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{deOtraSucursal}')");
        // La copia manda: cambiar la unidad en TER no cambia lo que se lee.
        await e.EjecutarAsync($"UPDATE ter_unidad SET identificador = 'OTRA-608C' WHERE id = UUID_TO_BIN('{m.U1}')");

        var r = await e.ObtenerAsync(Consulta(m), m.Consulta);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal([a, b, c], Ids(r));
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        var totales = r.Cuerpo.GetProperty("totales");
        Assert.Equal((3, 479.63m), (totales.GetProperty("documentos").GetInt32(), totales.GetProperty("importe").GetDecimal()));
        Assert.DoesNotContain("costo", r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("41.37", r.Texto, StringComparison.Ordinal);

        var datos = r.Cuerpo.GetProperty("datos");
        var deA = datos[0];
        Assert.Equal(("2026-03-01", "U1-608C", 100m, 0m, 100m, false, 100m), (deA.GetProperty("fecha").GetString(), deA.GetProperty("unidad").GetProperty("identificador").GetString(),
            deA.GetProperty("total").GetDecimal(), deA.GetProperty("importeDevuelto").GetDecimal(), deA.GetProperty("importe").GetDecimal(), deA.GetProperty("aCredito").GetBoolean(),
            deA.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(JsonValueKind.Null, deA.GetProperty("saldoACredito").ValueKind);
        var deB = datos[1];
        Assert.Equal((true, 0m, 200m), (deB.GetProperty("aCredito").GetBoolean(), deB.GetProperty("saldoPorPagar").GetDecimal(), deB.GetProperty("saldoACredito").GetDecimal()));
        Assert.Equal((m.U2, "U2-608C"), (deB.GetProperty("unidad").GetProperty("id").GetString(), deB.GetProperty("unidad").GetProperty("identificador").GetString()));
        Assert.Equal((300m, 120.37m, 179.63m), (datos[2].GetProperty("total").GetDecimal(), datos[2].GetProperty("importeDevuelto").GetDecimal(), datos[2].GetProperty("importe").GetDecimal()));

        // Por unidad, y paginado: los totales son del filtro completo, no de la página.
        var porUnidad = await e.ObtenerAsync(Consulta(m, unidad: m.U1), m.Consulta);
        Assert.Equal([a, c], Ids(porUnidad));
        Assert.Equal(279.63m, porUnidad.Cuerpo.GetProperty("totales").GetProperty("importe").GetDecimal());
        var segunda = await e.ObtenerAsync(Consulta(m, pagina: "&pagina=2&tamano=1"), m.Consulta);
        Assert.Equal([b], Ids(segunda));
        Assert.Equal((3, 3), (segunda.Cuerpo.GetProperty("total").GetInt32(), segunda.Cuerpo.GetProperty("totales").GetProperty("documentos").GetInt32()));

        // Un solo día local: solo ese día, incluido.
        Assert.Equal([c], Ids(await e.ObtenerAsync(Consulta(m, desde: "2026-03-31"), m.Consulta)));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_608_D2_sin_rep_ventas_consultar_403_y_filtros_obligatorios_422()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var vendedor = await e.UsuarioConLimitesAsync("vendedor608c", [.. EscenarioVentas.PermisosDeVender]);

        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Consulta(m), vendedor)).Estado);
        var sinCliente = await e.ObtenerAsync($"{Ruta}?desde=2026-03-01&hasta=2026-03-31", m.Consulta);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinCliente.Estado, sinCliente.Codigo));
        var sinDias = await e.ObtenerAsync($"{Ruta}?clienteId={m.Cliente}", m.Consulta);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinDias.Estado, sinDias.Codigo));
        var alReves = await e.ObtenerAsync(Consulta(m, desde: "2026-03-31", hasta: "2026-03-01"), m.Consulta);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (alReves.Estado, alReves.Codigo));
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync(Consulta(m, desde: "2026-03-01T00:00:00Z"), m.Consulta)).Estado);
        var vacio = await e.ObtenerAsync(Consulta(m), m.Consulta);
        Assert.True(vacio.Estado == HttpStatusCode.OK, vacio.Texto);
        Assert.Equal((0, 0m), (vacio.Cuerpo.GetProperty("totales").GetProperty("documentos").GetInt32(), vacio.Cuerpo.GetProperty("totales").GetProperty("importe").GetDecimal()));
    }
}
