using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-529 (SPEC-SYN-002 §13.2 y §9.2; SPEC-VEN-001 §6.1; DEC-143): <c>ven.documento.confirmado</c> lleva lo que el central necesita para consolidar, con la copia que guarda
/// el documento (BR-VEN-007): <c>fechaLocal</c> y, por línea, <c>categoriaNombre</c> y <c>marcaNombre</c>, además de lo que ya viajaba. Literales propios (L4), importes con
/// decimales distintivos (L42) y el reloj del escenario (L25). Datos ficticios.
/// </summary>
public sealed class EventoDeVentaConfirmadaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    // 04:30 en UTC del 1 de diciembre son las 22:30 del 30 de noviembre en la Ciudad de México: la fecha local no es la de UTC.
    private static readonly DateTimeOffset CercaDeMedianoche = new(2026, 12, 1, 4, 30, 0, TimeSpan.Zero);

    private static Task ZonaDeMexicoAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");

    private static async Task<JsonElement> EventoAsync(EscenarioDeSesion e, string documentoId) =>
        JsonElement.Parse(await e.ConsultarEscalarAsync<string>(
            $"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.documento.confirmado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.documentoId')) = '{documentoId}'"));

    private static JsonElement Linea(JsonElement evento, string lineaId) =>
        evento.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == lineaId);

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_13_2_BR_VEN_007_la_venta_confirmada_publica_fecha_local_categoria_marca_costo_y_la_copia_completa_de_cada_linea()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await ZonaDeMexicoAsync(e);
        e.Reloj.Ahora = CercaDeMedianoche;
        var t = await e.TiendaAsync();
        var categoria = await e.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "SUS529", nombre = "Suspensión ficticia 529" });
        var marca = await e.PublicarAsync("/api/v1/cat/marcas", t.Admin, new { clave = "MAR529", nombre = "Marca ficticia 529" });
        Assert.True(categoria.Estado == HttpStatusCode.Created && marca.Estado == HttpStatusCode.Created, categoria.Texto + marca.Texto);
        var muelle = await e.ProductoAsync(t, "MUE-529", 231.47m, existencia: 9m, costo: 147.31m, categoriaId: categoria.Propiedad("id"), marcaId: marca.Propiedad("id"));
        var servicio = await e.ProductoAsync(t, "SRV-529", 150m, tipo: "servicio");
        var cliente = await e.ClienteAsync(t, "Fletes Ficticios del Norte", new { descuentoPorcentaje = 8m, version = 0 });
        LineaDePrueba[] lineas = [new(muelle, 2m), new(servicio, 1m)];
        var documentoId = EscenarioVentas.NuevoId();

        var r = await e.CalcularYVenderAsync(t.Admin, documentoId, lineas, cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        // Lo que se guardó: la fecha local de la sucursal y la copia de categoría y marca de la línea.
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documentoId}') AND fecha_local = '2026-11-30'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "codigo = 'MUE-529' AND categoria_nombre = 'Suspensión ficticia 529' AND marca_nombre = 'Marca ficticia 529' AND costo_unitario = 147.31"));

        // Un solo evento, publicado con el documento; lleva lo guardado (no lo recalcula).
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.confirmado'"));
        var ev = await EventoAsync(e, documentoId);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.confirmado' AND version_tipo = 1"));
        Assert.Equal(("2026-11-30", "principal", "Fletes Ficticios del Norte", true, 1), (
            ev.GetProperty("fechaLocal").GetString(), ev.GetProperty("clase").GetString(), ev.GetProperty("clienteNombre").GetString(), ev.GetProperty("preciosConImpuesto").GetBoolean(),
            ev.GetProperty("version").GetInt32()));
        Assert.Equal(Guid.Parse(await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(vendedor_id) FROM ven_documento WHERE id = UUID_TO_BIN('{documentoId}')")), ev.GetProperty("vendedorId").GetGuid());

        // Totales y coberturas del evento = los del documento guardado.
        var guardado = await e.ConsultarEscalarAsync<string>(
            $"SELECT CONCAT_WS('|', subtotal, descuento_total, impuestos, total, importe_a_credito, importe_pagado, importe_anticipos, importe_saldo_favor, importe_devuelto, saldo_por_pagar) FROM ven_documento WHERE id = UUID_TO_BIN('{documentoId}')");
        var delEvento = string.Join('|', new[] { "subtotal", "descuentoTotal", "impuestos", "total", "importeACredito", "importePagado", "importeAnticipos", "importeSaldoFavor", "importeDevuelto", "saldoPorPagar" }
            .Select(c => ev.GetProperty(c).GetDecimal().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(guardado, delEvento);

        // La línea con existencias: categoría, marca, costo y almacén al vender, impuestos y descuento de la copia.
        var l0 = Linea(ev, lineas[0].Id);
        Assert.Equal(("Suspensión ficticia 529", "Marca ficticia 529", 147.31m, t.Almacen, "MUE-529", 2m, 231.47m, "cliente", 8m), (
            l0.GetProperty("categoriaNombre").GetString(), l0.GetProperty("marcaNombre").GetString(), l0.GetProperty("costoUnitario").GetDecimal(), l0.GetProperty("almacenId").GetString(),
            l0.GetProperty("codigo").GetString(), l0.GetProperty("cantidad").GetDecimal(), l0.GetProperty("precioLista").GetDecimal(), l0.GetProperty("descuento").GetProperty("tipo").GetString(),
            l0.GetProperty("descuento").GetProperty("porcentaje").GetDecimal()));
        var impuesto = Assert.Single(l0.GetProperty("impuestos").EnumerateArray());
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", $"linea_id = UUID_TO_BIN('{lineas[0].Id}') AND clave = '{impuesto.GetProperty("clave").GetString()}' AND monto = {impuesto.GetProperty("monto").GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"id = UUID_TO_BIN('{lineas[0].Id}') AND base = {l0.GetProperty("base").GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture)} AND importe = {l0.GetProperty("importe").GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture)}"));

        // El servicio no tiene categoría ni marca, ni costo ni almacén: viajan nulos, no inventados.
        var l1 = Linea(ev, lineas[1].Id);
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null, JsonValueKind.Null, JsonValueKind.Null), (
            l1.GetProperty("categoriaNombre").ValueKind, l1.GetProperty("marcaNombre").ValueKind, l1.GetProperty("costoUnitario").ValueKind, l1.GetProperty("almacenId").ValueKind));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_13_2_BR_VEN_007_el_documento_por_origen_publica_la_fecha_local_y_la_copia_guardada_sin_leer_el_catalogo()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        await ZonaDeMexicoAsync(e);
        e.Reloj.Ahora = CercaDeMedianoche;
        var categoria = (await e.PublicarAsync("/api/v1/cat/categorias", m.T.Admin, new { clave = "ORI529", nombre = "Categoría de origen 529" })).Propiedad("id");
        var marca = (await e.PublicarAsync("/api/v1/cat/marcas", m.T.Admin, new { clave = "MOR529", nombre = "Marca de origen 529" })).Propiedad("id");
        var refaccion = await e.ProductoAsync(m.T, "ORI-529", 116m, existencia: 5m, costo: 47.31m, categoriaId: categoria, marcaId: marca);
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio de Origen 529");
        var origen = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var firme = new CopiaFirme(Guid.Parse(m.T.Lista), 116m, null, "ninguno", 0m, true, [new ImpuestoFirme("IVA16", "IVA 16 %", 16m)]);
        var comando = new CrearDocumentoPorOrigenComando(
            Guid.CreateVersion7(), Guid.Parse(cliente), new OrigenDeDocumento("otro.modulo", origen), ClaseDeDocumento.Principal,
            [new LineaPorOrigen(linea, Guid.Parse(refaccion), null, 1m, 116m, null, true, Guid.CreateVersion7(), firme, 73.17m)],
            null, 116.00m, $"otro.modulo:{origen}");

        var r = await e.EnProcesoAsync(m.Cajero, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(comando, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);

        var ev = await EventoAsync(e, r.Valor.DocumentoId.ToString());
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{r.Valor.DocumentoId}') AND fecha_local = '2026-11-30'"));
        Assert.Equal("2026-11-30", ev.GetProperty("fechaLocal").GetString());
        // DEC-267: la copia por origen toma categoría y marca del concepto al crear el documento, sin consultar precios (SPEC-TAL-002 §6.1 punto 3); el evento lleva lo guardado.
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"id = UUID_TO_BIN('{linea}') AND categoria_nombre = 'Categoría de origen 529' AND marca_nombre = 'Marca de origen 529' AND costo_unitario = 73.17"));
        var l = Linea(ev, linea.ToString());
        Assert.Equal(("Categoría de origen 529", "Marca de origen 529", 73.17m, true), (
            l.GetProperty("categoriaNombre").GetString(), l.GetProperty("marcaNombre").GetString(), l.GetProperty("costoUnitario").GetDecimal(), l.GetProperty("surtidaPorOrigen").GetBoolean()));
    }
}
