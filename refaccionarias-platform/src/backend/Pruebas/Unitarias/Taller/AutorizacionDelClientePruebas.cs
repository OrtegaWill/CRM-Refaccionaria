using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-519 (OC-11): cobertura y evidencia de la autorización del cliente (BR-TAL-004) y la fórmula de surtido y espera del modelo común B. Literales propios (L4).</summary>
public sealed class AutorizacionDelClientePruebas
{
    private static readonly Guid A = Guid.Parse("01900000-0000-7000-8000-0000000000a1");
    private static readonly Guid B = Guid.Parse("01900000-0000-7000-8000-0000000000b2");
    private static readonly Guid C = Guid.Parse("01900000-0000-7000-8000-0000000000c3");
    private static readonly Guid[] Version = [A, B, C];

    [Fact]
    public void BR_TAL_004_cada_linea_en_una_sola_lista_y_el_resultado_coherente()
    {
        Assert.Empty(AutorizacionesDelCliente.Cobertura(Version, [A, B], [C], "parcial"));
        Assert.Empty(AutorizacionesDelCliente.Cobertura(Version, [A, B, C], [], "total"));
        Assert.Empty(AutorizacionesDelCliente.Cobertura(Version, [], [A, B, C], "rechazo"));

        Assert.NotEmpty(AutorizacionesDelCliente.Cobertura(Version, [A, B], [B, C], "parcial")); // en las dos
        Assert.NotEmpty(AutorizacionesDelCliente.Cobertura(Version, [A], [C], "parcial")); // B en ninguna
        Assert.NotEmpty(AutorizacionesDelCliente.Cobertura(Version, [A, B, C, Guid.Parse("01900000-0000-7000-8000-0000000000d4")], [], "total")); // ajena
        Assert.Contains(AutorizacionesDelCliente.Cobertura(Version, [A, B], [C], "total"), d => d.Campo == "resultado");
        Assert.Contains(AutorizacionesDelCliente.Cobertura(Version, [A, B, C], [], "parcial"), d => d.Campo == "resultado");
        Assert.Contains(AutorizacionesDelCliente.Cobertura(Version, [], [A, B, C], "total"), d => d.Campo == "resultado");
    }

    [Theory]
    [InlineData("presencial", true, false, null, "evidenciaArchivoId")]
    [InlineData("presencial", false, false, null, null)]
    [InlineData("presencial", true, true, null, null)]
    [InlineData("mensaje", false, false, "Leído", "evidenciaArchivoId")]
    [InlineData("mensaje", false, true, null, null)]
    [InlineData("telefono", true, false, null, "observaciones")]
    [InlineData("telefono", true, false, "Autoriza por llamada", null)]
    [InlineData("liga", false, true, null, "medio")]
    public void BR_TAL_004_N5_la_evidencia_depende_del_medio(string medio, bool exigirFirma, bool conArchivo, string? observaciones, string? campoEnError)
    {
        var errores = AutorizacionesDelCliente.Evidencia("Chofer Ficticio", medio, ["presencial", "telefono", "mensaje"], exigirFirma, conArchivo ? A : null, observaciones);
        if (campoEnError is null)
        {
            Assert.Empty(errores);
        }
        else
        {
            Assert.Equal(campoEnError, Assert.Single(errores).Campo);
        }
    }

    [Theory]
    [InlineData("Al", true)]
    [InlineData("Ana", false)]
    [InlineData("   ", true)]
    public void BR_TAL_004_quien_autoriza_lleva_de_3_a_200_caracteres(string autorizo, bool falla) =>
        Assert.Equal(falla, AutorizacionesDelCliente.Evidencia(autorizo, "presencial", ["presencial"], false, null, null).Any(d => d.Campo == "autorizo"));

    [Fact]
    public void N1_los_medios_salen_del_parametro_y_la_liga_no_entra_en_E2()
    {
        Assert.Equal(["telefono", "mensaje"], AutorizacionesDelCliente.Medios(" telefono, mensaje ,liga,telefono"));
        Assert.Empty(AutorizacionesDelCliente.Medios(null));
    }

    [Theory]
    [InlineData(5, 0, 0, 5)]
    [InlineData(3, 1, 1, 1)]
    [InlineData(2, 2, 1, 0)] // nunca negativo
    public void Modelo_B_pendiente_es_autorizada_menos_consumida_menos_no_requerida(decimal autorizada, decimal consumida, decimal noRequerida, decimal pendiente) =>
        Assert.Equal(pendiente, SurtidoDeOrden.Pendiente(autorizada, consumida, noRequerida));

    [Fact]
    public void Modelo_B_faltante_y_objetivo_de_reserva()
    {
        Assert.Equal(1m, SurtidoDeOrden.Faltante(2m, 1m));
        Assert.Equal(0m, SurtidoDeOrden.Faltante(2m, 3m));
        Assert.Equal(3m, SurtidoDeOrden.ObjetivoDeReserva(1m, 2m)); // lo consumido de la reserva más lo pendiente
    }

    [Theory]
    [InlineData("autorizada", true, "en_espera_refaccion")] // fila 8
    [InlineData("en_proceso", true, "en_espera_refaccion")] // fila 10
    [InlineData("en_espera_refaccion", false, "en_proceso")] // fila 11, CP-TAL-68
    [InlineData("autorizada", false, null)]
    [InlineData("en_espera_refaccion", true, null)]
    [InlineData("rechazada", true, null)]
    [InlineData("presupuestada", true, null)]
    public void RevisarEspera_decide_las_filas_8_10_y_11(string estado, bool hayFaltante, string? destino) =>
        Assert.Equal(destino, SurtidoDeOrden.DestinoDeEspera(estado, hayFaltante));
}
