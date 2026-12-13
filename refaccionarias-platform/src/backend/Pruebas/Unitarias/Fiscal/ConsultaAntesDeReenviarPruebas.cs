using System.Text;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-002 (IT-415, FX2): consulta antes de reenviar (§6.2.1), clave de idempotencia (§6.2), <c>Retry-After</c> (§6.3) y D-07 (§6.8) como reglas puras. Plazos, claves y motivos
/// escritos aquí con literales propios (L4).
/// </summary>
public sealed class ConsultaAntesDeReenviarPruebas
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Vigencia = TimeSpan.FromHours(72);
    private static readonly TimeSpan Margen = TimeSpan.FromMinutes(10);

    [Fact]
    public void Mutacion_10_con_id_del_proveedor_siempre_se_consulta_aunque_la_clave_siga_vigente_o_ya_haya_vencido()
    {
        Assert.Equal(PasoAntesDeEnviar.Consultar, ConsultaAntesDeReenviar.Decidir("inv_1", null, T0, Vigencia, Margen));
        Assert.Equal(PasoAntesDeEnviar.Consultar, ConsultaAntesDeReenviar.Decidir("inv_1", T0, T0.AddMinutes(1), Vigencia, Margen));
        Assert.Equal(PasoAntesDeEnviar.Consultar, ConsultaAntesDeReenviar.Decidir("inv_1", T0, T0.AddHours(500), Vigencia, Margen));
    }

    [Fact]
    public void CP_FIS_118_sin_id_y_sin_envio_previo_es_el_primero_y_dentro_de_la_vigencia_menos_el_margen_se_reenvia()
    {
        Assert.Equal(PasoAntesDeEnviar.PrimerEnvio, ConsultaAntesDeReenviar.Decidir(null, null, T0, Vigencia, Margen));
        Assert.Equal(PasoAntesDeEnviar.PrimerEnvio, ConsultaAntesDeReenviar.Decidir(string.Empty, null, T0, Vigencia, Margen));
        Assert.Equal(PasoAntesDeEnviar.Reenviar, ConsultaAntesDeReenviar.Decidir(null, T0, T0.AddHours(71).AddMinutes(49).AddSeconds(59), Vigencia, Margen));
    }

    [Fact]
    public void Mutacion_11_sin_id_y_con_la_clave_vencida_no_se_reenvia_se_busca_desde_el_borde_exacto()
    {
        // 72 h - 10 min = 71 h 50 min: en el borde ya se busca.
        Assert.Equal(PasoAntesDeEnviar.Buscar, ConsultaAntesDeReenviar.Decidir(null, T0, T0.AddHours(71).AddMinutes(50), Vigencia, Margen));
        Assert.Equal(PasoAntesDeEnviar.Buscar, ConsultaAntesDeReenviar.Decidir(null, T0, T0.AddHours(80), Vigencia, Margen));
        Assert.Equal(PasoAntesDeEnviar.Buscar, ConsultaAntesDeReenviar.Decidir(null, T0, T0.AddHours(72), Vigencia, TimeSpan.Zero));
    }

    [Fact]
    public void La_vigencia_debe_ser_positiva_y_mayor_que_el_margen()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsultaAntesDeReenviar.Decidir(null, T0, T0, TimeSpan.Zero, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsultaAntesDeReenviar.Decidir(null, T0, T0, TimeSpan.FromHours(1), TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsultaAntesDeReenviar.Decidir(null, T0, T0, TimeSpan.FromHours(1), TimeSpan.FromMinutes(-1)));
    }

    [Theory]
    [InlineData(EstadoDelRecurso.Timbrado, false, AccionTrasConsulta.DescargarYVerificar)]
    [InlineData(EstadoDelRecurso.Timbrando, false, AccionTrasConsulta.EsperarYConsultar)]
    [InlineData(EstadoDelRecurso.Fallido, false, AccionTrasConsulta.Rechazado)]
    [InlineData(EstadoDelRecurso.NoReconocido, false, AccionTrasConsulta.NoReconocidoConAtencion)]
    [InlineData(EstadoDelRecurso.Timbrado, true, AccionTrasConsulta.EsperarYConsultar)]
    [InlineData(EstadoDelRecurso.Fallido, true, AccionTrasConsulta.EsperarYConsultar)]
    [InlineData(EstadoDelRecurso.Timbrando, true, AccionTrasConsulta.EsperarYConsultar)]
    [InlineData(EstadoDelRecurso.NoReconocido, true, AccionTrasConsulta.NoReconocidoConAtencion)]
    public void CP_FIS_117_y_122_la_consulta_por_id_se_traduce_y_needsReconciliation_nunca_se_da_por_resuelta(EstadoDelRecurso estado, bool conciliacion, AccionTrasConsulta esperada) =>
        Assert.Equal(esperada, ConsultaAntesDeReenviar.TrasConsulta(estado, conciliacion));

    private static readonly ComprobanteBuscado Buscado = new("F", "1207", "XAXX010101000", 2417.63m);

    [Fact]
    public void CP_FIS_123_la_coincidencia_exacta_de_serie_folio_receptor_y_total_da_su_id_aunque_venga_entre_otras()
    {
        var renglones = new List<RenglonDeBusqueda>
        {
            new("inv_a", "F", "1207", "XAXX010101000", 2417.64m),
            new("inv_b", "F", "12070", "XAXX010101000", 2417.63m),
            new("inv_c", "G", "1207", "XAXX010101000", 2417.63m),
            new("inv_d", "F", "1207", "XEXX010101000", 2417.63m),
            new("inv_e", "F", "1207", "XAXX010101000", 2417.63m),
        };

        Assert.Equal(new DesenlaceDeBusqueda.Una("inv_e"), ConsultaAntesDeReenviar.Clasificar(renglones, completa: true, Buscado));
    }

    [Fact]
    public void CP_FIS_124_sin_coincidencia_es_ninguna_con_dos_es_posible_duplicado_y_una_busqueda_cortada_nunca_es_ninguna()
    {
        Assert.IsType<DesenlaceDeBusqueda.Ninguna>(ConsultaAntesDeReenviar.Clasificar([new("inv_a", "f", "1207", "XAXX010101000", 2417.63m)], completa: true, Buscado));
        Assert.Equal(
            new DesenlaceDeBusqueda.Varias(2),
            ConsultaAntesDeReenviar.Clasificar([new("inv_a", "F", "1207", "XAXX010101000", 2417.63m), new("inv_b", "F", "1207", "XAXX010101000", 2417.63m)], completa: true, Buscado));
        Assert.IsType<DesenlaceDeBusqueda.Incompleta>(ConsultaAntesDeReenviar.Clasificar([], completa: false, Buscado));
        Assert.IsType<DesenlaceDeBusqueda.Incompleta>(ConsultaAntesDeReenviar.Clasificar([new("inv_a", "F", "1207", "XAXX010101000", 2417.63m)], completa: false, Buscado));
    }

    [Fact]
    public void CP_FIS_124_el_mismo_id_repetido_es_una_sola_coincidencia()
    {
        var renglon = new RenglonDeBusqueda("inv_a", "F", "1207", "XAXX010101000", 2417.63m);

        Assert.Equal(new DesenlaceDeBusqueda.Una("inv_a"), ConsultaAntesDeReenviar.Clasificar([renglon, renglon], completa: true, Buscado));
    }

    [Fact]
    public void Mutacion_3_la_clave_de_idempotencia_es_la_referencia_y_el_numero_de_armado()
    {
        var referencia = new ReferenciaDeEnvio("0123456789abcdef0123456789abcdef");
        var s = SolicitudDeTimbrado.Crear(referencia, Encoding.UTF8.GetBytes("<x/>"), "pruebas");

        Assert.Equal("0123456789abcdef0123456789abcdef-1", s.ClaveDeIdempotencia);
        Assert.Equal("0123456789abcdef0123456789abcdef-1", SolicitudDeTimbrado.Crear(referencia, Encoding.UTF8.GetBytes("<x/>"), "pruebas").ClaveDeIdempotencia);
        Assert.Equal("0123456789abcdef0123456789abcdef-12", (s with { ArmadoNumero = 12 }).ClaveDeIdempotencia);
        Assert.Throws<ArgumentOutOfRangeException>(() => SolicitudDeTimbrado.ClaveDe(referencia, 0));
    }

    [Fact]
    public void Las_capacidades_nuevas_son_aditivas_y_por_omision_el_rechazo_no_es_definitivo()
    {
        var c = new CapacidadesDeProveedor(SellaElEmisor: false, ConsultaPorReferencia: false, TamanoMaximoXml: 0, ConsultaReceptor: false);

        Assert.False(c.RechazoDefinitivo);
        Assert.True(c.DescuentoPorConcepto);
    }

    [Theory]
    [InlineData(1, 600, 600)]
    [InlineData(1, 10, 30)]
    [InlineData(6, 3600, 3600)]
    [InlineData(6, 60, 1800)]
    public void Mutacion_12_la_espera_nunca_es_menor_que_el_retry_after(int fallos, int retryAfter, int esperados) =>
        Assert.Equal(TimeSpan.FromSeconds(esperados), EsperasDeLaCola.Siguiente(fallos, 0, TimeSpan.FromSeconds(retryAfter)));

    [Fact]
    public void Sin_retry_after_la_espera_es_la_de_la_tabla() =>
        Assert.Equal(TimeSpan.FromMinutes(2), EsperasDeLaCola.Siguiente(3, 0, null));

    [Theory]
    [InlineData(1, 0, 1, false)] // solo la toma que se anota
    [InlineData(3, 2, 5, false)] // dos sin red o 429 antes
    [InlineData(2, 0, 3, true)] // un «no se sabe» antes
    [InlineData(2, 0, 2, true)] // una toma sin resultado (corte)
    [InlineData(2, 1, 4, true)] // uno sin salir y otro de otra clase
    public void D07_hubo_envio_incierto_si_alguna_toma_anterior_no_prueba_que_no_salio(long tomas, long sinSalir, long total, bool incierto) =>
        Assert.Equal(incierto, ReglasDeRecuperacion.HuboEnvioIncierto(tomas, sinSalir, total));

    [Theory]
    [InlineData(false, false, false, DecisionTrasRechazoPorFecha.VolverAFechar)]
    [InlineData(false, true, false, DecisionTrasRechazoPorFecha.VolverAFechar)]
    [InlineData(true, true, false, DecisionTrasRechazoPorFecha.RechazarYLiberar)]
    [InlineData(true, false, false, DecisionTrasRechazoPorFecha.AtencionSinRechazoDefinitivo)]
    [InlineData(true, true, true, DecisionTrasRechazoPorFecha.AtencionPorEnvioIncierto)]
    [InlineData(false, true, true, DecisionTrasRechazoPorFecha.AtencionPorEnvioIncierto)]
    [InlineData(false, false, true, DecisionTrasRechazoPorFecha.AtencionPorEnvioIncierto)]
    public void Mutacion_6_CP_FIS_106_y_107_solo_libera_el_segundo_rechazo_por_fecha_con_rechazo_definitivo_y_sin_envio_incierto(
        bool yaSeVolvioAFechar, bool definitivo, bool incierto, DecisionTrasRechazoPorFecha esperada) =>
        Assert.Equal(esperada, ReglasDeRecuperacion.TrasRechazoPorFecha(yaSeVolvioAFechar, definitivo, incierto));
}
