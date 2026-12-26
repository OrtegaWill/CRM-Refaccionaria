using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-828 (SPEC-VEN-004 §5 con la enmienda DEC-303; DEC-296 y DEC-297; BR-VEN-007): el documento que crea otro módulo con <see cref="IDocumentosPorOrigen"/> (origen
/// «tal.orden», llamado en proceso como lo hará TAL; no se monta TAL) lleva su unidad. Sale en <c>GET /ven/consumos-por-unidad</c> y, en un consolidado junto a un documento
/// de mostrador, cada concepto lleva «— Unidad: …» con su propia unidad sin cambiar los totales. Formato literal escrito aquí (L4). Datos inventados; sin PAC real.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ConsolidadoConDocumentoPorOrigenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Consolidado = "/api/v1/fis/comprobantes/consolidado";
    private const string Consumos = "/api/v1/ven/consumos-por-unidad";
    private const string OrigenTaller = "tal.orden";

    private sealed record Mundo(MundoDeTimbrado M, string U1, string U2, string Consulta) : IDisposable
    {
        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var quien = await m.E.UsuarioConLimitesAsync("unidades828", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, u1) = await m.E.TipoYUnidadAsync(quien, m.Cliente, "ECO-828A");
        var (_, u2) = await m.E.TipoYUnidadAsync(quien, m.Cliente, "ECO-828B");
        await m.E.EjecutarAsync($"UPDATE ter_unidad SET descripcion = 'Tracto verde' WHERE id = UUID_TO_BIN('{u2}')");
        var consulta = await m.E.UsuarioConLimitesAsync("consulta828", ["rep.ventas.consultar"]);
        return new Mundo(m, u1, u2, consulta);
    }

    /// <summary>Documento «tal.orden» con unidad, creado y cobrado como lo haría TAL: la pieza se surte por origen (sin salida de almacén).</summary>
    private static async Task<string> DocumentoDeTallerAsync(Mundo w, string unidad, string identificador, string descripcion)
    {
        var e = w.M.E;
        var origen = Guid.CreateVersion7();
        var lineaId = Guid.CreateVersion7();
        var firme = new CopiaFirme(Guid.Parse(w.M.T.Lista), 116m, null, "ninguno", 0m, true, [new ImpuestoFirme("IVA16", "IVA 16 %", 16m)]);
        var comando = new CrearDocumentoPorOrigenComando(
            Guid.CreateVersion7(), Guid.Parse(w.M.Cliente), new OrigenDeDocumento(OrigenTaller, origen), ClaseDeDocumento.Principal,
            [new LineaPorOrigen(lineaId, Guid.Parse(w.M.Producto), null, 1m, 116m, null, true, Guid.CreateVersion7(), firme, 47.31m)],
            null, 116m, $"{OrigenTaller}:{origen}:Principal", new UnidadDelDocumento(Guid.Parse(unidad), identificador, descripcion));
        var creado = await e.EnProcesoAsync(w.M.T.Admin, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(comando, CancellationToken.None));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var id = creado.Valor.DocumentoId;
        var pago = await e.EnProcesoAsync(w.M.T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(id, Guid.CreateVersion7(), 116m, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
        await e.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '2026-03-10' WHERE id = UUID_TO_BIN('{id}')");
        return id.ToString();
    }

    /// <summary>Documento de mostrador con unidad (la misma ruta que usa IT-750), cobrado completo.</summary>
    private static async Task<string> DocumentoDeMostradorAsync(Mundo w, string unidad)
    {
        var e = w.M.E;
        var id = EscenarioVentas.NuevoId();
        var linea = new LineaDePrueba(w.M.Producto, 1m, LineaId: id);
        var r = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", w.M.T.Admin,
            new { documentoId = id, clienteId = w.M.Cliente, unidadId = unidad, lineas = new[] { linea.Cuerpo }, totalEsperado = 116m, aCredito = false }, null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var pago = await e.EnProcesoAsync(w.M.T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(id), Guid.CreateVersion7(), 116m, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
        await e.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '2026-03-11' WHERE id = UUID_TO_BIN('{id}')");
        return id;
    }

    private static Task<string> NombreDeLaLineaAsync(Mundo w, string documento) =>
        w.M.E.ConsultarEscalarAsync<string>($"SELECT descripcion FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");

    private static Task<string> DescripcionDelConceptoAsync(Mundo w, string documento) =>
        w.M.E.ConsultarEscalarAsync<string>($"SELECT descripcion FROM fis_comprobante_concepto WHERE documento_id = UUID_TO_BIN('{documento}')");

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_DEC_303_el_documento_de_taller_con_unidad_sale_en_consumos_por_unidad()
    {
        using var w = await MundoAsync();
        var taller = await DocumentoDeTallerAsync(w, w.U1, "ECO-828A", "Unidad de prueba");
        var mostrador = await DocumentoDeMostradorAsync(w, w.U2);
        // La copia manda: cambiar la unidad en TER no cambia lo que se lee.
        await w.M.E.EjecutarAsync($"UPDATE ter_unidad SET identificador = 'OTRA-828' WHERE id = UUID_TO_BIN('{w.U1}')");

        var r = await w.M.E.ObtenerAsync($"{Consumos}?clienteId={w.M.Cliente}&desde=2026-03-01&hasta=2026-03-31", w.Consulta);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal([taller, mostrador], datos.Select(d => d.GetProperty("documentoId").GetString()!).ToList());
        Assert.Equal("ECO-828A", datos[0].GetProperty("unidad").GetProperty("identificador").GetString());
        Assert.Equal(116m, datos[0].GetProperty("importe").GetDecimal());
        Assert.Equal("ECO-828B", datos[1].GetProperty("unidad").GetProperty("identificador").GetString());

        // Filtrar por la unidad del taller deja solo su documento.
        var soloTaller = await w.M.E.ObtenerAsync($"{Consumos}?clienteId={w.M.Cliente}&unidadId={w.U1}&desde=2026-03-01&hasta=2026-03-31", w.Consulta);
        Assert.Equal([taller], soloTaller.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("documentoId").GetString()!).ToList());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_DEC_303_el_consolidado_de_un_documento_de_taller_y_uno_de_mostrador_lleva_a_cada_concepto_su_unidad_y_los_totales_no_cambian()
    {
        using var w = await MundoAsync();
        var taller = await DocumentoDeTallerAsync(w, w.U1, "ECO-828A", "Unidad de prueba");
        var mostrador = await DocumentoDeMostradorAsync(w, w.U2);

        var id = Guid.CreateVersion7();
        var r = await w.M.E.ConClaveAsync(
            HttpMethod.Post, Consolidado, w.M.F.Admin,
            new { comprobanteId = id, clienteId = w.M.Cliente, documentoIds = new[] { taller, mostrador }, usoCfdi = "G03", formaPago = "01" }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        Assert.Equal(await NombreDeLaLineaAsync(w, taller) + " — Unidad: ECO-828A, Unidad de prueba", await DescripcionDelConceptoAsync(w, taller));
        Assert.Equal(await NombreDeLaLineaAsync(w, mostrador) + " — Unidad: ECO-828B, Tracto verde", await DescripcionDelConceptoAsync(w, mostrador));
        Assert.Equal(232.00m, await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(200.00m, await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT subtotal FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
    }
}
