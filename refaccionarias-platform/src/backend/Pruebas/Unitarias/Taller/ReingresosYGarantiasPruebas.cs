using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-554 (SPEC-TAL-004 §6.1 puntos 8, 9 y 10; AC-TAL-20): tope del reingreso, estados que lo admiten, vigencia de la garantía y comprobante de entrega. Literales escritos aquí (L4).</summary>
public sealed class ReingresosYGarantiasPruebas
{
    [Fact]
    public void SPEC_TAL_004_9_el_tope_es_consumida_menos_cobrada_mas_devuelta_en_ventas()
    {
        Assert.Equal(0m, Reingresos.Tope(1m, 1m, 0m));
        Assert.Equal(1m, Reingresos.Tope(1m, 1m, 1m));
        Assert.Equal(2m, Reingresos.Tope(3m, 1m, 0m));
        Assert.Equal(2.5m, Reingresos.Tope(2m, 1m, 1.5m));
        Assert.Equal(0m, Reingresos.Tope(0m, 1m, 0m));
    }

    [Theory]
    [InlineData("lista_entrega", true)]
    [InlineData("entregada", true)]
    [InlineData("cancelada", true)]
    [InlineData("en_proceso", false)]
    [InlineData("en_control_calidad", false)]
    [InlineData("autorizada", false)]
    public void SPEC_TAL_004_9_estados_que_admiten_el_reingreso(string estado, bool admite) => Assert.Equal(admite, Reingresos.AdmiteReingresar(estado));

    [Fact]
    public void AC_TAL_20_activa_hasta_el_dia_final_y_hasta_el_limite_de_uso_y_vence_el_que_llegue_primero()
    {
        var hasta = new DateOnly(2026, 12, 31);
        Assert.Equal(new EstadoDeGarantia(true, null), Garantias.Estado(hasta, hasta, null, null));
        Assert.Equal(new EstadoDeGarantia(false, "fecha"), Garantias.Estado(hasta.AddDays(1), hasta, null, null));
        Assert.Equal(new EstadoDeGarantia(true, null), Garantias.Estado(hasta, null, 6500m, 6500m));
        Assert.Equal(new EstadoDeGarantia(false, "uso"), Garantias.Estado(hasta, hasta, 6500.0001m, 6500m));
        Assert.Equal(new EstadoDeGarantia(false, "fecha"), Garantias.Estado(hasta.AddDays(1), hasta, 9000m, 6500m));
        Assert.Equal(new EstadoDeGarantia(true, null), Garantias.Estado(hasta, hasta, null, 6500m));
    }

    private static DatosDelComprobanteDeEntrega Datos(decimal? saldo, string condicion = "con_saldo")
    {
        var linea = Guid.NewGuid();
        return new DatosDelComprobanteDeEntrega(
            "S1S-000009", new UnidadDeOrden(Guid.NewGuid(), Guid.NewGuid(), "ECO-12", "Tractocamión ficticio", null, "XYZ-123", null), "Cliente Ficticio", new DateOnly(2026, 12, 13),
            DateTimeOffset.UnixEpoch, 1000m, 1500m, "kilometros", [new RenglonDelComprobante("S-1", "Afinación", 1m, "Servicio")], [new RenglonDelComprobante("R-1", "Balata", 1m, "Pieza")],
            [new GarantiaDto(Guid.NewGuid(), linea, "manoObra", new DateOnly(2026, 12, 13), new DateOnly(2027, 1, 12), 6500m, "No cubre mal uso")],
            new Dictionary<Guid, string> { [linea] = "Afinación" }, "Persona Ficticia Recibe", null, condicion, saldo);
    }

    [Fact]
    public void SPEC_TAL_004_8_comprobante_con_lecturas_trabajos_piezas_garantias_y_quien_recibio_sin_precios()
    {
        var lineas = GeneradorDePdfDeEntrega.Lineas(Datos(null));

        Assert.Equal("Comprobante de entrega S1S-000009", lineas[0]);
        Assert.Contains("Lectura de ingreso: 1000 kilometros", lineas);
        Assert.Contains("Lectura de salida: 1500 kilometros", lineas);
        Assert.Contains("Trabajo: Afinación", lineas);
        Assert.Contains("Pieza: R-1 Balata × 1 Pieza", lineas);
        Assert.Contains("Garantía: Afinación, hasta el 12/01/2027 o hasta 6500 kilometros (No cubre mal uso)", lineas);
        Assert.Contains("Pago: Entregada con saldo", lineas);
        Assert.Contains("Recibió: Persona Ficticia Recibe", lineas);
        Assert.Equal("DOCUMENTO DE PRUEBA", lineas[^1]);
        Assert.DoesNotContain(lineas, l => l.Contains("Saldo", StringComparison.Ordinal) || l.Contains('$', StringComparison.Ordinal));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(GeneradorDePdfDeEntrega.Generar(Datos(null)), 0, 4), StringComparison.Ordinal);
    }

    [Fact]
    public void SPEC_TAL_004_8_el_saldo_al_entregar_solo_sale_si_viene_y_es_mayor_que_cero()
    {
        Assert.Contains("Saldo al entregar: 750.00", GeneradorDePdfDeEntrega.Lineas(Datos(750m)));
        Assert.DoesNotContain(GeneradorDePdfDeEntrega.Lineas(Datos(0m, "pagado")), l => l.StartsWith("Saldo", StringComparison.Ordinal));
    }
}
