using Plataforma.Core.Contratos;
using Plataforma.Taller.Aplicacion;
using Xunit;
using DatosDelComprobante = Plataforma.Core.Contratos.DatosDelComprobante;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-508 (OC-10; SPEC-TAL-002 §6.1 punto 4, «Imprimir»): qué dice el presupuesto impreso según el estado de la versión. Datos ficticios y literales propios (L4).</summary>
public sealed class PresupuestoImpresoPruebas
{
    private static readonly DateTimeOffset Momento = new(2026, 12, 10, 16, 0, 0, TimeSpan.Zero);

    private static FilaDeOrden Orden() => new(
        Guid.CreateVersion7(), "S-000123", "cliente", "presupuestada", Momento, Guid.CreateVersion7(), "Transportes Ficticios", Guid.CreateVersion7(), Guid.CreateVersion7(), "ECO-7", "Tractocamión de prueba",
        "Modelo ficticio 2020", "XYZ-000", null, null, "Ruido al frenar", null, Guid.CreateVersion7(), null, false, false, Momento, 4);

    private static PresupuestoDetalle Presupuesto(string estado, bool vencido = false, bool complementario = false) => new(
        Guid.CreateVersion7(), 2, complementario, estado, vencido, estado == "borrador" ? null : new DateOnly(2026, 12, 24), "MXN", true, 2417.63m, 0m, 333.47m, 2417.63m, "Incluye revisión",
        [
            new LineaOrdenDto(
                Guid.CreateVersion7(), 1, "manoObra", false, Guid.CreateVersion7(), "MO-FRENOS", "Ajuste de frenos", new UnidadDeLinea("E48", "Servicio"),
                new CantidadesDeLinea(1.5m, 0m, 0m, 0m, 0m, 0m, 0m), "propuesta", null, null, 1611.75m, null, 1611.75m, new DescuentoDto("ninguno", 0m, 0m), null, [], 2417.63m, null, null, null, null, []),
        ],
        [], estado == "borrador" ? null : new string('a', 64), estado == "borrador" ? null : Momento, null, 5);

    private static IReadOnlyList<string> Lineas(PresupuestoDetalle p) =>
        GeneradorDePdfDePresupuesto.Lineas(new DatosDelPresupuestoImpreso(Orden(), p, new DateOnly(2026, 12, 10), new DatosDelComprobante(new EmpresaDelComprobante("Empresa Ficticia", "XAXX010101000", null), null)));

    [Fact]
    public void SPEC_TAL_002_el_enviado_lleva_folio_version_vigencia_lineas_totales_y_firma_sin_marca()
    {
        var l = Lineas(Presupuesto("enviado"));
        Assert.Equal("Presupuesto S-000123 versión 2", l[0]);
        Assert.Contains("Empresa Ficticia", l);
        Assert.Contains("Vigente hasta: 24/12/2026", l);
        Assert.Contains("Cliente: Transportes Ficticios", l);
        Assert.Contains("1. MO-FRENOS Ajuste de frenos: 1.5 E48 x 1,611.75 = 2,417.63", l);
        Assert.Contains("Total: 2,417.63 MXN (precios con impuestos)", l);
        Assert.StartsWith("Firma del cliente", l[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(l, x => x.StartsWith("BORRADOR", StringComparison.Ordinal) || x.StartsWith("VENCIDO", StringComparison.Ordinal) || x.StartsWith("REEMPLAZADO", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("borrador", false, "BORRADOR")]
    [InlineData("reemplazado", false, "REEMPLAZADO: no se autoriza")]
    [InlineData("enviado", true, "VENCIDO: no se autoriza")]
    [InlineData("descartado", false, "DESCARTADO")]
    public void SPEC_TAL_002_un_borrador_reemplazado_vencido_o_descartado_lo_dice(string estado, bool vencido, string marca) =>
        Assert.Contains(marca, Lineas(Presupuesto(estado, vencido)));

    [Fact]
    public void SPEC_TAL_002_el_pdf_se_genera_y_reimprimir_da_el_mismo_texto()
    {
        var p = Presupuesto("enviado");
        var datos = new DatosDelPresupuestoImpreso(Orden(), p, new DateOnly(2026, 12, 10), new DatosDelComprobante(null, null));
        Assert.Equal(GeneradorDePdfDePresupuesto.Lineas(datos), GeneradorDePdfDePresupuesto.Lineas(datos));
        var pdf = GeneradorDePdfDePresupuesto.Generar(datos);
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
    }
}
