using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>CP-VEN-10 / AC-VEN-10 (BR-VEN-011): documento con una línea surtida por su origen, confirmado y cobrado en caja. El origen es opaco: TAL es de E2. Literales propios (L4). Datos ficticios.</summary>
public sealed class CobroDeLineaSurtidaPorOrigenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_10_AC_VEN_10_confirmar_y_cobrar_una_linea_surtida_por_su_origen_no_genera_ningun_movimiento_de_inventario()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var cliente = await e.ClienteAsync(m.T, "Cliente de surtido por origen");
        var producto = await e.ProductoAsync(m.T, "SUR-10", 116m, existencia: 7m, costo: 31.19m);
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 0m);
        var movimientos = await e.ContarAsync("inv_movimiento");
        Assert.True(movimientos > 0);

        var origen = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var firme = new CopiaFirme(Guid.Parse(m.T.Lista), 116m, null, "ninguno", 0m, true, [new ImpuestoFirme("IVA16", "IVA 16 %", 16m)]);
        var creado = await e.EnProcesoAsync(m.T.Admin, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(
            new CrearDocumentoPorOrigenComando(
                Guid.CreateVersion7(), Guid.Parse(cliente), new OrigenDeDocumento("origen.ficticio", origen), ClaseDeDocumento.Principal,
                [new LineaPorOrigen(Guid.CreateVersion7(), Guid.Parse(producto), null, 2m, 116m, null, true, linea, firme, 31.19m)],
                null, 232m, "cp-ven-10:" + origen),
            CancellationToken.None));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var documento = creado.Valor.DocumentoId.ToString();
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

        var cobro = await m.CobrarAsync(m.Cajero, documento, [MarcoDeCobro.Pago("efectivo", 232m)]);
        Assert.True(cobro.Estado == HttpStatusCode.Created, cobro.Texto);

        Assert.Equal(232m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe - cambio) FROM pos_pago"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND estado = 'confirmado'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}') AND surtida_por_origen = 1"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(7m, await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(existencia) FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{producto}')"));
    }
}
