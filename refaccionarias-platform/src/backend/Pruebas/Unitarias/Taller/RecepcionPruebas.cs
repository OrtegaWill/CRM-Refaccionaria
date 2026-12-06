using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-398 (OC-07; SPEC-TAL-001 §6.1): la huella de la recepción, los campos configurables, las respuestas y el comprobante, con literales de la prueba (L4).</summary>
public sealed class RecepcionPruebas
{
    private static readonly Guid P1 = Guid.Parse("00000000-0000-7000-8000-000000000001");
    private static readonly Guid P2 = Guid.Parse("00000000-0000-7000-8000-000000000002");

    private static ContenidoDeRecepcion Contenido(string motivo = "Ruido", string? condiciones = "Rayón", IReadOnlyList<RespuestaGuardada>? respuestas = null) =>
        new(motivo, null, 1500m, "kilometros", null, "1/2", condiciones, null, null, respuestas ?? [], [new PertenenciaGuardada(1, "pertenencia", "Gato", false)]);

    [Fact]
    public void CP_TAL_51_la_huella_es_sha256_de_64_caracteres_estable_y_cambia_con_cualquier_dato_firmado()
    {
        var base1 = HuellaDeRecepcion.Calcular(Contenido());

        Assert.Equal(64, base1.Length);
        Assert.Matches("^[0-9a-f]{64}$", base1);
        Assert.Equal(base1, HuellaDeRecepcion.Calcular(Contenido()));
        Assert.NotEqual(base1, HuellaDeRecepcion.Calcular(Contenido(motivo: "Otro ruido")));
        Assert.NotEqual(base1, HuellaDeRecepcion.Calcular(Contenido(condiciones: "Rayón y abolladura")));
        Assert.NotEqual(base1, HuellaDeRecepcion.Calcular(Contenido(respuestas: [new RespuestaGuardada(P1, 1, "Luces", "si_no", true, "si", null)])));
    }

    [Fact]
    public void CP_TAL_51_la_huella_no_depende_del_orden_de_las_respuestas_ni_de_los_ceros_de_la_lectura()
    {
        var a = new RespuestaGuardada(P1, 1, "Luces", "si_no", true, "si", null);
        var b = new RespuestaGuardada(P2, 2, "Llantas", "bien_regular_mal", false, "mal", "Lisas");

        Assert.Equal(HuellaDeRecepcion.Calcular(Contenido(respuestas: [a, b])), HuellaDeRecepcion.Calcular(Contenido(respuestas: [b, a])));
        Assert.Equal(HuellaDeRecepcion.Calcular(Contenido() with { LecturaUso = 1500m }), HuellaDeRecepcion.Calcular(Contenido() with { LecturaUso = 1500.0000m }));
    }

    [Theory]
    [InlineData("lectura_uso", "lectura_uso")]
    [InlineData("lecturaUso", "lectura_uso")]
    [InlineData("fechaPrometida", "fecha_prometida")]
    [InlineData("pertenencias", "pertenencias")]
    [InlineData("color", null)]
    [InlineData(null, null)]
    public void US_TAL_027_los_campos_configurables_se_aceptan_en_las_dos_formas_y_solo_son_seis(string? entrada, string? esperado)
    {
        Assert.Equal(esperado, CamposDeRecepcion.Normalizar(entrada));
        Assert.Equal(6, CamposDeRecepcion.Todos.Count);
    }

    [Theory]
    [InlineData("si_no", "si", true)]
    [InlineData("si_no", "tal vez", false)]
    [InlineData("bien_regular_mal", "regular", true)]
    [InlineData("bien_regular_mal", "si", false)]
    [InlineData("texto", "lo que sea", true)]
    [InlineData("otro", "si", false)]
    public void US_TAL_027_cada_tipo_de_respuesta_admite_sus_valores(string tipo, string respuesta, bool valida) =>
        Assert.Equal(valida, TiposDeRespuesta.EsValida(tipo, respuesta));

    [Fact]
    public void D_T5_el_comprobante_lleva_el_folio_los_datos_capturados_la_marca_de_prueba_y_ninguna_condicion()
    {
        var orden = new OrdenDetalle(
            Guid.NewGuid(), "S1S-000007", "cliente", "recibida", DateTimeOffset.UnixEpoch, new ReferenciaDeTercero(Guid.NewGuid(), "Cliente Ficticio"),
            new UnidadDeOrden(Guid.NewGuid(), Guid.NewGuid(), "ECO-1", "Unidad ficticia", null, null, null), null, "Ruido al frenar", null, null, null, false, true,
            new RecepcionDatos(1500m, "kilometros", null, null, "1/2", "Rayón", null, null, [], [new PertenenciaGuardadaDto(1, "pertenencia", "Gato", false)], null, DateTimeOffset.UnixEpoch, null, null, null, "Lo dejó el chofer", "h", 1),
            [], [], 1, DateTimeOffset.UnixEpoch);

        var lineas = GeneradorDePdfDeRecepcion.Lineas(new DatosDelComprobante(orden, new DateOnly(2026, 12, 6)));

        Assert.Contains("Comprobante de recepción S1S-000007", lineas);
        Assert.Contains("Motivo de ingreso: Ruido al frenar", lineas);
        Assert.Contains("Lectura de uso: 1500 kilometros", lineas);
        Assert.Contains("Pertenencia: Gato", lineas);
        Assert.Contains("Sin aceptación: Lo dejó el chofer", lineas);
        Assert.Equal("DOCUMENTO DE PRUEBA", lineas[^1]);
        Assert.DoesNotContain(lineas, l => l.Contains("condiciones de", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("Condiciones de la unidad", StringComparison.Ordinal));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(GeneradorDePdfDeRecepcion.Generar(new DatosDelComprobante(orden, new DateOnly(2026, 12, 6))), 0, 4), StringComparison.Ordinal);
    }
}
