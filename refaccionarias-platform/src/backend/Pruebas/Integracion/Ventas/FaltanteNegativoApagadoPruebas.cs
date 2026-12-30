using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-1244 (AC-INV-06, BR-INV-006, BR-VEN-003): el 422 del faltante dice solo si se puede ofrecer la venta sin existencia (<c>negativoPermitido</c>), para que la pantalla no la
/// ofrezca con el parámetro apagado. No revela nada más del parámetro. Literales propios (L4) y datos ficticios.
/// </summary>
public sealed class FaltanteNegativoApagadoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task AC_1244_1_AC_1244_4_AC_INV_06_BR_INV_006_el_422_dice_si_se_puede_ofrecer_en_la_venta_directa_y_en_la_venta_con_cobro()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var producto = await e.ProductoAsync(m.T, "NEG-0", 100m);

        // Sin configurar, apagado y encendido, en ese orden. El segundo cambio del parámetro lleva la versión que devolvió el primero.
        int? version = null;
        foreach (var (parametro, esperado) in new (bool?, bool)[] { (null, false), (false, false), (true, true) })
        {
            if (parametro is { } valor)
            {
                var cambio = await e.ReemplazarAsync("/api/v1/core/parametros/inv.negativo_permitido", m.T.Admin, new { nivel = "sucursal", valor, version });
                Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
                version = cambio.Cuerpo.GetProperty("valores")[0].GetProperty("version").GetInt32();
            }

            LineaDePrueba[] sinDecidir = [new(producto, 1m)];
            var directa = await e.VenderAsync(m.T.Admin, EscenarioVentas.NuevoId(), sinDecidir, 100m);
            AssertFaltante(directa, esperado);

            var conCobro = await e.ConClaveAsync(
                HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero,
                new { documentoId = EscenarioVentas.NuevoId(), lineas = sinDecidir.Select(l => l.Cuerpo).ToList(), totalEsperado = 100m, aCredito = false, pagos = new[] { MarcoDeCobro.Pago("efectivo", 100m) } },
                null);
            AssertFaltante(conCobro, esperado);

            // AC-1244-4: lo de hoy se mantiene con «autorizarNegativo» enviado a mano.
            var aMano = await e.VenderAsync(m.T.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m, Faltante: "autorizarNegativo")], 100m);
            if (esperado)
            {
                Assert.True(aMano.Estado == HttpStatusCode.PreconditionRequired, aMano.Texto);
                Assert.Equal("inv.negativo.autorizar", aMano.Propiedad("accion"));
            }
            else
            {
                Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-INV-006"), (aMano.Estado, aMano.Codigo));
                Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
            }
        }

        Assert.Equal(0, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1244_1_BR_VEN_003_la_ultima_pieza_tomada_por_otra_terminal_lleva_el_valor_vigente_del_parametro()
    {
        var fallas = new Fallas();
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var t = await e.TiendaAsync();
        var justa = await e.ProductoAsync(t, "ULT-1", 100m, existencia: 1m);

        // Apagado: el cálculo ve la pieza y la salida ya no.
        fallas.AntesDeLasSalidas = () => e.EjecutarAsync($"UPDATE inv_saldo SET existencia = 0 WHERE concepto_id = UUID_TO_BIN('{justa}')");
        AssertFaltante(await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(justa, 1m)], 100m), false);

        // Encendido, con otra línea que sí pide negativo: el 428 de INV se vuelve el 422 de la línea sin decisión.
        fallas.AntesDeLasSalidas = null;
        await e.NegativoPermitidoAsync(t.Admin, true);
        var decidida = await e.ProductoAsync(t, "ULT-A", 100m, existencia: 1m);
        var otra = await e.ProductoAsync(t, "ULT-B", 10m, existencia: 5m);
        fallas.AntesDeLasSalidas = () => e.EjecutarAsync($"UPDATE inv_saldo SET existencia = 0 WHERE concepto_id = UUID_TO_BIN('{otra}')");
        AssertFaltante(await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(decidida, 3m, Faltante: "autorizarNegativo"), new(otra, 2m)], 320m), true);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_INV_06_por_origen_el_faltante_nunca_dice_que_se_puede_vender_sin_existencia()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        await e.NegativoPermitidoAsync(t.Admin, true);
        var producto = await e.ProductoAsync(t, "ORI-0", 116m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio por Origen");
        var origen = Guid.CreateVersion7();
        var copia = new CopiaFirme(Guid.Parse(t.Lista), 116m, null, "ninguno", 0m, true, [new("IVA16", "IVA 16 %", 16m)]);
        var comando = new CrearDocumentoPorOrigenComando(
            Guid.CreateVersion7(), Guid.Parse(cliente), new OrigenDeDocumento("otro.modulo", origen), ClaseDeDocumento.Principal,
            [new LineaPorOrigen(Guid.CreateVersion7(), Guid.Parse(producto), null, 1m, 116m, null, false, Guid.CreateVersion7(), copia)],
            null, 116m, "otro.modulo:" + origen);

        var r = await e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(comando, CancellationToken.None));

        Assert.Equal("BR-VEN-003", r.Error?.Codigo);
        Assert.Equal(false, r.Error!.Datos!["negativoPermitido"]);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
    }

    // El cuerpo completo del error: los campos de siempre, el indicador y nada más del parámetro (ni su nombre, ni su nivel, ni su valor con otra forma).
    private static void AssertFaltante(RespuestaHttp r, bool negativoPermitido)
    {
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (r.Estado, r.Codigo));
        Assert.Equal(negativoPermitido, r.Cuerpo.GetProperty("negativoPermitido").GetBoolean());
        var campos = r.Cuerpo.EnumerateObject().Select(p => p.Name).Where(n => n != "enRed").Order(StringComparer.Ordinal);
        Assert.Equal(["codigo", "correlacion", "detalle", "lineas", "mensaje", "negativoPermitido", "tipo"], campos);
        Assert.DoesNotContain("negativo_permitido", r.Texto, StringComparison.Ordinal);
    }
}
