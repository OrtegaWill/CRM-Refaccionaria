using System.Net;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-750 (DEC-296 punto 2; BR-VEN-007, BR-TAL-012): el documento comercial del taller guarda la unidad de su orden, con placa y VIN según P2, en el cierre técnico y en el cobro complementario.
/// Parte de <see cref="CierreTecnicoPruebas"/> para reutilizar su montaje sin tocar sus archivos. Literales escritos aquí (L4); la placa y el VIN son inventados.
/// La factura con ese texto la prueba FIS (<c>DetalleDeUnidadEnConceptosPruebas</c>): el escenario de taller no incluye FIS.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private const string PlacaDeLaOrden = "ABC-123";
    private const string VinDeLaOrden = "1HGBH41JXMN109186";
    private const string UnidadConPlacaYVin = "Unidad de prueba, Placa ABC-123, VIN 1HGBH41JXMN109186";

    private static Task PlacaYVinAsync(Cierre c) =>
        c.X.E.EjecutarAsync($"UPDATE tal_orden SET unidad_placa = '{PlacaDeLaOrden}', unidad_numero_serie = '{VinDeLaOrden}' WHERE id = UUID_TO_BIN('{c.X.Orden}')");

    private static async Task ComprobarCopiaAsync(Cierre c, string documento, string descripcionEsperada)
    {
        var e = c.X.E;
        Assert.Equal(1, await e.ContarAsync(
            "ven_documento",
            $"id = UUID_TO_BIN('{documento}') AND unidad_id = UUID_TO_BIN('{c.X.M.Unidad}') AND unidad_identificador = 'ECO-1' AND unidad_descripcion = '{descripcionEsperada}'"));
        Assert.Equal(1, await e.ContarAsync(
            "syn_bandeja_salida",
            $"tipo = 'ven.documento.confirmado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.documentoId')) = '{documento}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.unidadId')) = '{c.X.M.Unidad}' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.unidadIdentificador')) = 'ECO-1' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.unidadDescripcion')) = '{descripcionEsperada}'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_750_BR_VEN_007_el_cierre_tecnico_guarda_la_unidad_de_la_orden_con_placa_y_VIN_y_repetirlo_no_cambia_la_copia()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        await PlacaYVinAsync(c);
        var cierre = EscenarioTaller.NuevoId();

        var cerrada = await CerrarAsync(c, 750m, cierreId: cierre);

        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        var documento = Documento(cerrada);
        await ComprobarCopiaAsync(c, documento, UnidadConPlacaYVin);

        // La placa cambia en la orden después de cerrar y el cierre se repite: mismo documento, misma copia, sin otro documento ni otro evento.
        await e.EjecutarAsync($"UPDATE tal_orden SET unidad_placa = 'ZZZ-999' WHERE id = UUID_TO_BIN('{c.X.Orden}')");
        var repetida = await CerrarAsync(c, 750m, cierreId: cierre);
        Assert.Equal(documento, Documento(repetida));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        await ComprobarCopiaAsync(c, documento, UnidadConPlacaYVin);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_750_BR_VEN_007_una_orden_sin_placa_ni_VIN_guarda_solo_identificador_y_descripcion()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;

        var cerrada = await CerrarAsync(c, 750m);

        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        await ComprobarCopiaAsync(c, Documento(cerrada), "Unidad de prueba");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_750_BR_VEN_007_el_cobro_complementario_guarda_la_unidad_de_la_orden_con_placa_y_VIN()
    {
        var c = await EnCalidadAsync(cantidadR: 3m, entregar: 3m, devolver: 0m);
        using var e = c.X.E;
        await PlacaYVinAsync(c);
        var cortesia = new[] { new { lineaId = c.Refaccion, cantidad = 2m, clasificacion = "cortesia", motivo = "Cliente frecuente" } };
        var principal = EscenarioTaller.NuevoId();
        var pide = await CerrarAsync(c, 750m, cortesia, principal);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}/aprobar", c.Gerente, new { motivo = "Cortesía" })).Estado == HttpStatusCode.OK);
        var cerrada = await CerrarAsync(c, 750m, cortesia, principal, pide.Propiedad("solicitudId"));
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);

        var complementario = await ComplementarioAutorizadoAsync(c, [new { lineaId = c.Refaccion, cantidad = 1m }], 250m, EscenarioTaller.NuevoId());

        Assert.True(complementario.Estado == HttpStatusCode.OK, complementario.Texto);
        await ComprobarCopiaAsync(c, Documento(complementario), UnidadConPlacaYVin);
        await ComprobarCopiaAsync(c, Documento(cerrada), UnidadConPlacaYVin);
    }
}
