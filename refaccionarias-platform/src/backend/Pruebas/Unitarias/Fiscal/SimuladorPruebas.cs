using System.Text;
using System.Xml.Linq;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Unitarias.Compartido;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8 (IT-072): el simulador del proveedor. Valida esquema y sello, timbra una sola vez cada documento (mismos bytes = <c>YaTimbrado</c>, punto 2
/// regla 3), cuenta los timbres, obedece los guiones por referencia y solo timbra en ambiente <c>simulado</c> (candado 3).
/// </summary>
public sealed class SimuladorPruebas
{
    private static readonly ReferenciaDeEnvio Referencia = new("0123456789abcdef0123456789abcdef");
    private static readonly ReferenciaDeEnvio Otra = new("fedcba9876543210fedcba9876543210");

    private readonly RelojFijo _reloj = new(new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));

    private ProveedorSimulado Nuevo() => new(_reloj);

    /// <summary>Un ingreso armado y sellado con un certificado nuevo: cada llamada da bytes distintos.</summary>
    private static byte[] XmlSellado()
    {
        using var certificado = XmlYSelloPruebas.Certificado();
        var r = Sellador.Sellar(XmlYSelloPruebas.Ingreso(), certificado);
        Assert.Empty(r.Errores);
        return Encoding.UTF8.GetBytes(r.Sellado!.Xml);
    }

    private static SolicitudDeTimbrado Solicitud(byte[] xml, ReferenciaDeEnvio? referencia = null, string ambiente = "simulado") =>
        SolicitudDeTimbrado.Crear(referencia ?? Referencia, xml, ambiente);

    private static XElement Timbre(ReadOnlyMemory<byte> xml) =>
        XDocument.Parse(Encoding.UTF8.GetString(xml.Span)).Descendants(XName.Get("TimbreFiscalDigital", ProveedorSimulado.EspacioDelTimbre)).Single();

    private static string Uuid(ReadOnlyMemory<byte> xml) => (string)Timbre(xml).Attribute("UUID")!;

    private static async Task<string> TimbrarAsync(ProveedorSimulado p, byte[] xml)
    {
        var r = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        return Uuid(r.Xml);
    }

    private static DatosDeConsulta Consulta(string uuid) => new(uuid, "EKU9003173C9", "XAXX010101000", 116m, "simulado");

    private static SolicitudDeCancelacion Cancelacion(string uuid) => new(uuid, "EKU9003173C9", "XAXX010101000", 116m, "02", null, "simulado", Referencia, 1);

    [Fact]
    public void Punto8_el_simulador_se_declara_de_desarrollo_con_la_clave_simulado()
    {
        var p = Nuevo();

        Assert.Equal("simulado", p.Clave);
        Assert.True(p.EsDeDesarrollo);
        Assert.True(p.Capacidades.SellaElEmisor);
    }

    [Fact]
    public async Task Punto8_timbra_un_xml_sellado_con_un_solo_timbre_que_conserva_nuestro_sello()
    {
        var p = Nuevo();
        var xml = XmlSellado();

        var r = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));

        var timbre = Timbre(r.Xml);
        var sello = (string)XDocument.Parse(Encoding.UTF8.GetString(xml)).Root!.Attribute("Sello")!;
        Assert.Equal(sello, (string)timbre.Attribute("SelloCFD")!);
        Assert.True(Guid.TryParse((string)timbre.Attribute("UUID")!, out _));
        Assert.Equal("2026-12-03T18:00:00", (string)timbre.Attribute("FechaTimbrado")!);
        Assert.Equal(1, p.VecesTimbrado(Referencia));
        Assert.Equal([xml], p.Recibidos(Referencia));
    }

    [Fact]
    public async Task CP_FIS_no_duplicar_los_mismos_bytes_contestan_YaTimbrado_con_el_mismo_folio_y_no_timbran_otra_vez()
    {
        var p = Nuevo();
        var xml = XmlSellado();
        var uuid = await TimbrarAsync(p, xml);

        var r = Assert.IsType<ResultadoDeTimbrado.YaTimbrado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));

        Assert.Equal(uuid, r.Uuid);
        Assert.Equal(uuid, Uuid(r.Xml!.Value));
        Assert.Equal(1, p.VecesTimbrado(Referencia));
        Assert.Equal(2, p.Recibidos(Referencia).Count);
    }

    [Fact(Timeout = 30_000)]
    public async Task CP_FIS_no_duplicar_diez_envios_simultaneos_de_los_mismos_bytes_timbran_una_sola_vez()
    {
        var p = Nuevo();
        var xml = XmlSellado();

        var resultados = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => p.TimbrarAsync(Solicitud(xml), CancellationToken.None))));

        Assert.Single(resultados, r => r is ResultadoDeTimbrado.Timbrado);
        Assert.Equal(9, resultados.Count(r => r is ResultadoDeTimbrado.YaTimbrado));
        Assert.Single(resultados.Select(r => r is ResultadoDeTimbrado.Timbrado t ? Uuid(t.Xml) : ((ResultadoDeTimbrado.YaTimbrado)r).Uuid).Distinct());
        Assert.Equal(1, p.VecesTimbrado(Referencia));
    }

    [Fact]
    public async Task CP_FIS_candado3_fuera_del_ambiente_simulado_no_timbra_y_detiene_la_cuenta()
    {
        var p = Nuevo();
        var xml = XmlSellado();

        foreach (var ambiente in new[] { "pruebas", "produccion", "Simulado", string.Empty })
        {
            Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(await p.TimbrarAsync(Solicitud(xml, ambiente: ambiente), CancellationToken.None));
        }

        Assert.Equal(0, p.VecesTimbrado(Referencia));
    }

    [Fact]
    public async Task Punto8_rechaza_lo_mal_formado_lo_que_no_cumple_el_esquema_lo_no_sellado_y_la_huella_ajena()
    {
        var p = Nuevo();
        var xml = XmlSellado();
        var sinSello = XDocument.Parse(Encoding.UTF8.GetString(xml));
        sinSello.Root!.SetAttributeValue("Sello", "AA==");
        var conDtd = Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e \"1\">]><x>&e;</x>");

        var malFormado = Assert.IsType<ResultadoDeTimbrado.Rechazado>(await p.TimbrarAsync(Solicitud(conDtd), CancellationToken.None));
        var sinEsquema = Assert.IsType<ResultadoDeTimbrado.Rechazado>(await p.TimbrarAsync(Solicitud(Encoding.UTF8.GetBytes("<x/>")), CancellationToken.None));
        var noSellado = Assert.IsType<ResultadoDeTimbrado.Rechazado>(await p.TimbrarAsync(Solicitud(Encoding.UTF8.GetBytes(sinSello.ToString(SaveOptions.DisableFormatting))), CancellationToken.None));
        var huellaAjena = Assert.IsType<ResultadoDeTimbrado.Rechazado>(
            await p.TimbrarAsync(new SolicitudDeTimbrado(Referencia, xml, new byte[32], "simulado"), CancellationToken.None));

        Assert.Equal(["SIM-102", "SIM-103", "SIM-104", "SIM-101"], [malFormado.Codigo, sinEsquema.Codigo, noSellado.Codigo, huellaAjena.Codigo]);
        Assert.Equal(CategoriaDeRechazo.Certificado, noSellado.Categoria);
        Assert.Equal(0, p.VecesTimbrado(Referencia));
    }

    [Fact]
    public async Task CP_FIS_61_timbra_y_corta_deja_el_timbre_que_se_encuentra_por_referencia_y_el_reenvio_no_duplica()
    {
        var p = Nuevo();
        var xml = XmlSellado();
        p.Programar(Referencia, GuionDeTimbrado.TimbraYCorta);

        await Assert.ThrowsAsync<IOException>(() => p.TimbrarAsync(Solicitud(xml), CancellationToken.None));

        var encontrado = Assert.IsType<ResultadoDeBusqueda.Encontrado>(await p.BuscarAsync(Referencia, CancellationToken.None));
        var otraVez = Assert.IsType<ResultadoDeTimbrado.YaTimbrado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        Assert.Equal(Uuid(encontrado.Xml), otraVez.Uuid);
        Assert.Equal(1, p.VecesTimbrado(Referencia));
    }

    [Fact]
    public async Task Punto8_los_guiones_se_consumen_en_orden_y_agotados_timbra_normalmente()
    {
        var p = Nuevo();
        var xml = XmlSellado();
        p.Programar(Referencia, GuionDeTimbrado.SinRed, GuionDeTimbrado.NoDisponible, GuionDeTimbrado.CuentaSinTimbres, GuionDeTimbrado.Rechaza, GuionDeTimbrado.RechazaPorFecha);

        Assert.IsType<ResultadoDeTimbrado.NoEnviado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        Assert.IsType<ResultadoDeTimbrado.NoDisponible>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        Assert.Equal(CategoriaDeRechazo.Otra, Assert.IsType<ResultadoDeTimbrado.Rechazado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None)).Categoria);
        Assert.Equal(CategoriaDeRechazo.Fecha, Assert.IsType<ResultadoDeTimbrado.Rechazado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None)).Categoria);
        Assert.Equal(0, p.VecesTimbrado(Referencia));

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        Assert.Equal(1, p.VecesTimbrado(Referencia));
    }

    [Fact]
    public async Task Punto8_un_guion_solo_afecta_a_su_referencia()
    {
        var p = Nuevo();
        p.Programar(Referencia, GuionDeTimbrado.SinRed);

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(XmlSellado(), Otra), CancellationToken.None));
        Assert.IsType<ResultadoDeTimbrado.NoEnviado>(await p.TimbrarAsync(Solicitud(XmlSellado()), CancellationToken.None));
    }

    [Fact]
    public async Task Punto8_codigo_desconocido_es_una_excepcion_y_no_timbra()
    {
        var p = Nuevo();
        p.Programar(Referencia, GuionDeTimbrado.CodigoDesconocido);

        await Assert.ThrowsAsync<InvalidOperationException>(() => p.TimbrarAsync(Solicitud(XmlSellado()), CancellationToken.None));
        Assert.Equal(0, p.VecesTimbrado(Referencia));
    }

    [Fact]
    public async Task Punto8_timbra_y_devuelve_basura_o_otro_sello_pero_el_timbre_queda()
    {
        var p = Nuevo();
        p.Programar(Referencia, GuionDeTimbrado.TimbraYDevuelveBasura);
        p.Programar(Otra, GuionDeTimbrado.DevuelveOtroSello);
        var xml = XmlSellado();

        var basura = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(xml), CancellationToken.None));
        var otroSello = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(XmlSellado(), Otra), CancellationToken.None));

        Assert.ThrowsAny<System.Xml.XmlException>(() => XDocument.Parse(Encoding.UTF8.GetString(basura.Xml.Span)));
        var sello = (string)XDocument.Parse(Encoding.UTF8.GetString(xml)).Root!.Attribute("Sello")!;
        Assert.NotEqual(sello, (string)Timbre(otroSello.Xml).Attribute("SelloCFD")!);
        Assert.Equal(1, p.VecesTimbrado(Referencia));
        Assert.Equal(1, p.VecesTimbrado(Otra));
    }

    [Fact(Timeout = 20_000)]
    public async Task Punto8_contesta_tarde_espera_la_demora_y_respeta_la_cancelacion()
    {
        var p = Nuevo();
        p.Demora = TimeSpan.FromMinutes(5);
        p.Programar(Referencia, GuionDeTimbrado.ContestaTarde);
        using var corte = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => p.TimbrarAsync(Solicitud(XmlSellado()), corte.Token));
        Assert.Equal(0, p.VecesTimbrado(Referencia));

        p.Demora = TimeSpan.FromMilliseconds(10);
        p.Programar(Referencia, GuionDeTimbrado.ContestaTarde);
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(XmlSellado()), CancellationToken.None));
    }

    [Fact]
    public async Task Punto8_sin_red_nada_sale_y_las_consultas_no_saben()
    {
        var p = Nuevo();
        var uuid = await TimbrarAsync(p, XmlSellado());
        p.SinRed = true;

        Assert.IsType<ResultadoDeTimbrado.NoEnviado>(await p.TimbrarAsync(Solicitud(XmlSellado(), Otra), CancellationToken.None));
        Assert.IsType<ResultadoDeBusqueda.NoSeSabe>(await p.BuscarAsync(Referencia, CancellationToken.None));
        Assert.IsType<ResultadoDeCancelacion.NoEnviado>(await p.CancelarAsync(Cancelacion(uuid), CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.NoSeSabe>(await p.ConsultarEstadoAsync(Consulta(uuid), CancellationToken.None));
        Assert.IsType<ResultadoDeDescarga.NoSeSabe>(await p.DescargarAsync(uuid, TipoDeArchivo.Xml, CancellationToken.None));
        Assert.IsType<ResultadoDePrueba.NoSeSabe>(await p.ProbarAsync(CancellationToken.None));
        Assert.Empty(p.Recibidos(Otra));
        Assert.Equal(0, p.VecesCancelado(uuid));
    }

    [Fact]
    public async Task Punto8_cuenta_sin_timbres_no_timbra_y_la_prueba_de_credenciales_lo_dice()
    {
        var p = Nuevo();
        p.CuentaSinTimbres = true;

        Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(await p.TimbrarAsync(Solicitud(XmlSellado()), CancellationToken.None));
        Assert.IsType<ResultadoDePrueba.CuentaDetenida>(await p.ProbarAsync(CancellationToken.None));
        Assert.Equal(0, p.VecesTimbrado(Referencia));

        p.CuentaSinTimbres = false;
        Assert.IsType<ResultadoDePrueba.Correcta>(await p.ProbarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Punto8_buscar_por_referencia_no_existe_antes_de_timbrar_y_no_admitido_si_el_proveedor_no_busca()
    {
        var p = Nuevo();

        Assert.IsType<ResultadoDeBusqueda.NoExiste>(await p.BuscarAsync(Referencia, CancellationToken.None));
        p.ConsultaPorReferencia = false;
        Assert.IsType<ResultadoDeBusqueda.NoAdmitido>(await p.BuscarAsync(Referencia, CancellationToken.None));
        Assert.False(p.Capacidades.ConsultaPorReferencia);
    }

    [Fact]
    public async Task Punto8_cancelar_acepta_una_vez_y_repetir_no_cuenta_otra_cancelacion()
    {
        var p = Nuevo();
        var uuid = await TimbrarAsync(p, XmlSellado());

        Assert.IsType<ResultadoDeCancelacion.Cancelado>(await p.CancelarAsync(Cancelacion(uuid), CancellationToken.None));
        Assert.IsType<ResultadoDeCancelacion.Cancelado>(await p.CancelarAsync(Cancelacion(uuid), CancellationToken.None));

        Assert.Equal(1, p.VecesCancelado(uuid));
        Assert.Equal(_reloj.Ahora, Assert.IsType<ResultadoDeEstado.Cancelado>(await p.ConsultarEstadoAsync(Consulta(uuid), CancellationToken.None)).Fecha);
        Assert.IsType<ResultadoDeDescarga.Archivo>(await p.DescargarAsync(uuid, TipoDeArchivo.Acuse, CancellationToken.None));
    }

    [Fact]
    public async Task Punto8_cancelacion_con_aceptacion_queda_en_proceso_hasta_que_el_receptor_resuelve()
    {
        var p = Nuevo();
        var acepta = await TimbrarAsync(p, XmlSellado());
        var rechaza = await TimbrarAsync(p, XmlSellado());
        p.ProgramarCancelacion(acepta, GuionDeCancelacion.ConAceptacion);
        p.ProgramarCancelacion(rechaza, GuionDeCancelacion.ConAceptacion);

        Assert.IsType<ResultadoDeCancelacion.EnProceso>(await p.CancelarAsync(Cancelacion(acepta), CancellationToken.None));
        Assert.IsType<ResultadoDeCancelacion.EnProceso>(await p.CancelarAsync(Cancelacion(acepta), CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.CancelacionEnProceso>(await p.ConsultarEstadoAsync(Consulta(acepta), CancellationToken.None));
        Assert.IsType<ResultadoDeDescarga.NoDisponibleAun>(await p.DescargarAsync(acepta, TipoDeArchivo.Acuse, CancellationToken.None));
        Assert.Equal(0, p.VecesCancelado(acepta));

        p.ResolverAceptacion(acepta, acepta: true);
        p.ResolverAceptacion(rechaza, acepta: false);

        Assert.IsType<ResultadoDeEstado.Cancelado>(await p.ConsultarEstadoAsync(Consulta(acepta), CancellationToken.None));
        Assert.Equal(1, p.VecesCancelado(acepta));
        Assert.IsType<ResultadoDeEstado.Vigente>(await p.ConsultarEstadoAsync(Consulta(rechaza), CancellationToken.None));
        Assert.Equal(0, p.VecesCancelado(rechaza));
    }

    [Fact]
    public async Task Punto8_cancelacion_rechazada_silencio_respuesta_perdida_y_folio_desconocido()
    {
        var p = Nuevo();
        var rechazada = await TimbrarAsync(p, XmlSellado());
        var silencio = await TimbrarAsync(p, XmlSellado());
        var perdida = await TimbrarAsync(p, XmlSellado());
        p.ProgramarCancelacion(rechazada, GuionDeCancelacion.Rechaza);
        p.ProgramarCancelacion(silencio, GuionDeCancelacion.Silencio);
        p.ProgramarCancelacion(perdida, GuionDeCancelacion.RespuestaPerdida);

        Assert.IsType<ResultadoDeCancelacion.Rechazada>(await p.CancelarAsync(Cancelacion(rechazada), CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.Vigente>(await p.ConsultarEstadoAsync(Consulta(rechazada), CancellationToken.None));
        Assert.IsType<ResultadoDeCancelacion.EnProceso>(await p.CancelarAsync(Cancelacion(silencio), CancellationToken.None));
        await Assert.ThrowsAsync<IOException>(() => p.CancelarAsync(Cancelacion(perdida), CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.Cancelado>(await p.ConsultarEstadoAsync(Consulta(perdida), CancellationToken.None));
        Assert.Equal(1, p.VecesCancelado(perdida));

        var desconocido = Guid.NewGuid().ToString().ToUpperInvariant();
        Assert.IsType<ResultadoDeCancelacion.Rechazada>(await p.CancelarAsync(Cancelacion(desconocido), CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.NoEncontrado>(await p.ConsultarEstadoAsync(Consulta(desconocido), CancellationToken.None));
        Assert.IsType<ResultadoDeDescarga.NoExiste>(await p.DescargarAsync(desconocido, TipoDeArchivo.Xml, CancellationToken.None));
    }

    [Fact]
    public async Task Punto8_descargar_el_xml_devuelve_el_timbrado()
    {
        var p = Nuevo();
        var r = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await p.TimbrarAsync(Solicitud(XmlSellado()), CancellationToken.None));

        var archivo = Assert.IsType<ResultadoDeDescarga.Archivo>(await p.DescargarAsync(Uuid(r.Xml), TipoDeArchivo.Xml, CancellationToken.None));

        Assert.Equal(r.Xml.ToArray(), archivo.Bytes.ToArray());
    }
}
