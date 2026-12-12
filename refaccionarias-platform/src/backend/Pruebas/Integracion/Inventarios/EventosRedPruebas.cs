using System.Text.Json;
using Plataforma.Compartido.Rutas;
using Plataforma.Inventarios.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-452, AC-INV-14.3 (SPEC-INV-003 §5.2; L4, L5): la forma exacta de cada evento de la red, escrita a mano. Es el contrato que IN2 a IN5 publican y IN6 conecta: un campo que se
/// agrega, se quita o cambia de nombre rompe esta prueba. Ningún evento de la red lleva costo, salvo <c>costoEnvio</c> del traspaso entre sucursales de la misma empresa (RP-INV-07).
/// Datos ficticios.
/// </summary>
public sealed class EventosRedPruebas
{
    private static readonly Guid Concepto = Guid.Parse("00000000-0000-7000-8000-0000000000c1");
    private static readonly Guid Linea = Guid.Parse("00000000-0000-7000-8000-0000000000d1");
    private static readonly Guid Origen = Guid.Parse("00000000-0000-7000-8000-0000000000a1");
    private static readonly Guid Destino = Guid.Parse("00000000-0000-7000-8000-0000000000a2");
    private static readonly Guid Documento = Guid.Parse("00000000-0000-7000-8000-0000000000e1");
    private static readonly Guid Solicitud = Guid.Parse("00000000-0000-7000-8000-0000000000e2");
    private static readonly Guid Almacen = Guid.Parse("00000000-0000-7000-8000-0000000000b1");
    private static readonly Guid Persona = Guid.Parse("00000000-0000-7000-8000-0000000000f1");
    private static readonly DateTimeOffset Momento = new(2026, 12, 8, 15, 30, 0, TimeSpan.Zero);

    private static string Serializar(object carga) => JsonSerializer.Serialize(carga, RespuestasApi.OpcionesJson);

    private static string Ids(string texto) =>
        texto.Replace(Concepto.ToString(), "<concepto>", StringComparison.Ordinal).Replace(Linea.ToString(), "<linea>", StringComparison.Ordinal)
            .Replace(Origen.ToString(), "<origen>", StringComparison.Ordinal).Replace(Destino.ToString(), "<destino>", StringComparison.Ordinal)
            .Replace(Documento.ToString(), "<doc>", StringComparison.Ordinal).Replace(Solicitud.ToString(), "<sol>", StringComparison.Ordinal)
            .Replace(Almacen.ToString(), "<almacen>", StringComparison.Ordinal).Replace(Persona.ToString(), "<persona>", StringComparison.Ordinal);

    [Fact]
    public void AC_INV_14_3_existencia_publicada_lleva_sucursal_corte_y_por_concepto_solo_el_disponible()
    {
        var texto = Ids(Serializar(new CargaExistenciaPublicada(Origen, Momento, [new ConceptoPublicado(Concepto, 5m)])));

        Assert.Equal("{\"sucursalId\":\"<origen>\",\"fechaCorte\":\"2026-12-08T15:30:00+00:00\",\"conceptos\":[{\"conceptoId\":\"<concepto>\",\"disponible\":5}]}", texto);
        SinCosto(texto);
    }

    [Fact]
    public void AC_INV_14_3_solicitud_red_lleva_el_documento_completo_sin_costos()
    {
        var texto = Ids(Serializar(new CargaSolicitudRed(Solicitud, "S2N-00001", Origen, Destino, Almacen, "solicitada", "Falta en mostrador", [new LineaDeSolicitudRed(Concepto, 3m)], Persona, Momento)));

        Assert.Equal(
            "{\"solicitudId\":\"<sol>\",\"folio\":\"S2N-00001\",\"sucursalOrigenId\":\"<origen>\",\"sucursalDestinoId\":\"<destino>\",\"almacenDestinoId\":\"<almacen>\",\"estado\":\"solicitada\","
            + "\"motivo\":\"Falta en mostrador\",\"lineas\":[{\"conceptoId\":\"<concepto>\",\"cantidad\":3}],\"actorId\":\"<persona>\",\"ocurrio\":\"2026-12-08T15:30:00+00:00\"}",
            texto);
        SinCosto(texto);
    }

    [Fact]
    public void AC_INV_14_3_traspaso_enviado_lleva_sucursal_destino_solicitud_y_por_linea_cantidad_enviada_y_costo_de_envio()
    {
        var texto = Ids(Serializar(new CargaTraspasoEnviadoRed(Documento, "T-00001", Destino, Solicitud, "enviado", null, Momento, [new LineaDeTraspasoEnviado(Linea, Concepto, 4m, 3m, 12.5m)])));

        Assert.Equal(
            "{\"traspasoId\":\"<doc>\",\"folio\":\"T-00001\",\"sucursalDestinoId\":\"<destino>\",\"solicitudId\":\"<sol>\",\"estado\":\"enviado\",\"motivo\":null,\"enviadoEn\":\"2026-12-08T15:30:00+00:00\","
            + "\"lineas\":[{\"lineaId\":\"<linea>\",\"conceptoId\":\"<concepto>\",\"cantidadSolicitada\":4,\"cantidadEnviada\":3,\"costoEnvio\":12.5}]}",
            texto);
    }

    [Fact]
    public void AC_INV_14_3_traspaso_recibido_lleva_la_recepcion_y_las_cantidades_sin_costos()
    {
        var texto = Ids(Serializar(new CargaTraspasoRecibidoRed(Documento, Solicitud, Origen, "recibidoParcial", Momento, [new LineaDeTraspasoRecibido(Linea, Concepto, 2m, 1m, 2m, 1m)])));

        Assert.Equal(
            "{\"traspasoId\":\"<doc>\",\"recepcionId\":\"<sol>\",\"sucursalOrigenId\":\"<origen>\",\"estado\":\"recibidoParcial\",\"recibidoEn\":\"2026-12-08T15:30:00+00:00\","
            + "\"lineas\":[{\"lineaId\":\"<linea>\",\"conceptoId\":\"<concepto>\",\"cantidadRecibida\":2,\"cantidadDanada\":1,\"acumuladaRecibida\":2,\"acumuladaDanada\":1,"
            + "\"recepcionLineaId\":null,\"movimientoId\":null}],\"almacenId\":null}",
            texto);
        SinCosto(texto);
    }

    [Fact]
    public void AC_INV_14_3_traspaso_cerrado_lleva_estado_final_diferencia_y_ajuste()
    {
        var texto = Ids(Serializar(new CargaTraspasoCerradoRed(Documento, Destino, null, "cerrado", Solicitud, Momento, [new LineaDeTraspasoCerrado(Linea, Concepto, 3m, 2m, 0m, 1m)])));

        Assert.Equal(
            "{\"traspasoId\":\"<doc>\",\"sucursalDestinoId\":\"<destino>\",\"solicitudId\":null,\"estado\":\"cerrado\",\"ajusteId\":\"<sol>\",\"cerradoEn\":\"2026-12-08T15:30:00+00:00\","
            + "\"lineas\":[{\"lineaId\":\"<linea>\",\"conceptoId\":\"<concepto>\",\"cantidadEnviada\":3,\"cantidadRecibida\":2,\"cantidadDanada\":0,\"diferencia\":1}]}",
            texto);
        SinCosto(texto);
    }

    [Fact]
    public void AC_INV_14_3_los_nombres_de_los_eventos_son_los_de_la_especificacion()
    {
        Assert.Equal("inv.existencia.publicada", EventosDeInventarios.ExistenciaPublicada);
        Assert.Equal("inv.solicitud_red.registrada", EventosDeInventarios.SolicitudRedRegistrada);
        Assert.Equal("inv.solicitud_red.cancelada", EventosDeInventarios.SolicitudRedCancelada);
        Assert.Equal("inv.solicitud_red.rechazada", EventosDeInventarios.SolicitudRedRechazada);
        Assert.Equal("inv.traspaso.enviado", EventosDeInventarios.TraspasoEnviado);
        Assert.Equal("inv.traspaso.recibido", EventosDeInventarios.TraspasoRecibido);
        Assert.Equal("inv.traspaso.cerrado", EventosDeInventarios.TraspasoCerrado);
        Assert.Equal(1, CargasDeEventosDeRed.Version);
    }

    private static void SinCosto(string texto)
    {
        Assert.DoesNotContain("costo", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("precio", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("margen", texto, StringComparison.OrdinalIgnoreCase);
    }
}
