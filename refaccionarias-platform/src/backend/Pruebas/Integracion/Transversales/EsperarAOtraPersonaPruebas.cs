using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// SPEC-CORE-002 §5.1 y §6.1, DEC-125 puntos 1 y 2 (IT-028): «esperar a otra persona». Al repetir la operación sin <c>autorizacionId</c>, el
/// servidor usa la autorización aprobada de la misma persona si coinciden acción, documento, valor y unidad, y una sola vez. BR-CORE-004.
/// </summary>
public sealed class EsperarAOtraPersonaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Aplicar = ModuloTransversalesPrueba.Aplicar;
    private const string Autorizar = ModuloTransversalesPrueba.Autorizar;

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "300",
    };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static Task<RespuestaHttp> Descuento(EscenarioDeSesion e, string token, Guid documento, decimal valor, Guid? autorizacion = null, string? unidad = null) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/pruebat/descuento", token, new { documentoId = documento, valor, autorizacionId = autorizacion, unidad }, EscenarioDeSesion.LaDeDesarrollo, []);

    private static Task<RespuestaHttp> Resolver(EscenarioDeSesion e, string token, string solicitud, string accion) =>
        e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/{accion}", token, new { motivo = "prueba" });

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_1_repetir_sin_autorizacion_id_con_la_aprobada_termina_y_repetir_otra_vez_pide_una_nueva()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();

        var pide = await Descuento(e, ana, documento, 10m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;

        // Mientras nadie resuelve, repetir responde 428 con la misma solicitud y no crea otra.
        var espera = await Descuento(e, ana, documento, 10m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, espera.Estado);
        Assert.Equal(solicitud, espera.Propiedad("solicitudId"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "1 = 1"));

        Assert.Equal(HttpStatusCode.OK, (await Resolver(e, sup, solicitud, "aprobar")).Estado);

        var termina = await Descuento(e, ana, documento, 10m);
        Assert.Equal(HttpStatusCode.OK, termina.Estado);
        Assert.Equal(solicitud, termina.Propiedad("autorizacionId"));
        Assert.Equal("usada", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ana)).Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'usar' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));

        // Un solo uso: la siguiente repetición pide una autorización nueva.
        var otra = await Descuento(e, ana, documento, 10m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, otra.Estado);
        Assert.NotEqual(solicitud, otra.Propiedad("solicitudId"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT028_2_dos_repeticiones_a_la_vez_con_una_sola_aprobada_solo_una_termina()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var solicitud = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;
        _ = await Resolver(e, sup, solicitud, "aprobar");

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Descuento(e, ana, documento, 10m)));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(3, respuestas.Count(r => r.Estado == HttpStatusCode.PreconditionRequired));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'usar' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_3_otra_persona_otro_importe_vencida_o_rechazada_no_se_usan()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, beto) = await e.UsuarioConLimitesAsync("beto", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var solicitud = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;
        _ = await Resolver(e, sup, solicitud, "aprobar");

        // Otra persona, mismo documento y valor: no usa la de Ana y pide la suya.
        var deBeto = await Descuento(e, beto, documento, 10m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, deBeto.Estado);
        Assert.NotEqual(solicitud, deBeto.Propiedad("solicitudId"));

        // Otro importe: pide otra y la aprobada sigue sin usar.
        var otroImporte = await Descuento(e, ana, documento, 12m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, otroImporte.Estado);
        Assert.NotEqual(solicitud, otroImporte.Propiedad("solicitudId"));
        Assert.Equal("aprobada", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ana)).Propiedad("estado"));

        // Con el identificador de la de 10 pero pidiendo 12: tampoco (BR-CORE-004: solo para su valor exacto).
        var conIdYOtroImporte = await Descuento(e, ana, documento, 12m, Guid.Parse(solicitud));
        Assert.Equal("core.autorizacion.no_valida", conIdYOtroImporte.Propiedad("codigo"));
        Assert.Equal("aprobada", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", ana)).Propiedad("estado"));

        // Vencida: ni sin identificador ni con él se usa.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        var vencida = await Descuento(e, ana, documento, 10m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, vencida.Estado);
        Assert.NotEqual(solicitud, vencida.Propiedad("solicitudId"));
        Assert.Equal("aprobada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_autorizacion WHERE id = UUID_TO_BIN('{solicitud}')"));

        // Rechazada: pide otra.
        var rechazable = vencida.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await Resolver(e, sup, rechazable, "rechazar")).Estado);
        var trasRechazo = await Descuento(e, ana, documento, 10m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, trasRechazo.Estado);
        Assert.NotEqual(rechazable, trasRechazo.Propiedad("solicitudId"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_3_misma_accion_documento_y_valor_con_otra_unidad_no_se_usa_con_ni_sin_autorizacion_id()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, sup) = await e.UsuarioConLimitesAsync("sup", (Autorizar, 20m));
        var documento = Guid.NewGuid();
        var solicitud = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;
        _ = await Resolver(e, sup, solicitud, "aprobar");

        // Sin identificador: 10 importe no es 10 porcentaje; pide la suya y la aprobada sigue sin usar.
        var sinId = await Descuento(e, ana, documento, 10m, unidad: "importe");
        Assert.Equal(HttpStatusCode.PreconditionRequired, sinId.Estado);
        Assert.NotEqual(solicitud, sinId.Propiedad("solicitudId"));
        Assert.Equal("importe", sinId.Propiedad("unidad"));

        // Con el identificador de la de porcentaje: tampoco.
        var conId = await Descuento(e, ana, documento, 10m, Guid.Parse(solicitud), unidad: "importe");
        Assert.Equal("core.autorizacion.no_valida", conId.Propiedad("codigo"));
        Assert.Equal("aprobada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_autorizacion WHERE id = UUID_TO_BIN('{solicitud}')"));

        // La de la unidad correcta sí termina.
        Assert.Equal(HttpStatusCode.OK, (await Descuento(e, ana, documento, 10m)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_3_otra_persona_no_recibe_ni_reutiliza_la_pendiente_de_la_primera()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, beto) = await e.UsuarioConLimitesAsync("beto", (Aplicar, null));
        var documento = Guid.NewGuid();
        var deAna = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;

        var deBeto = await Descuento(e, beto, documento, 10m);

        Assert.Equal(HttpStatusCode.PreconditionRequired, deBeto.Estado);
        Assert.NotEqual(deAna, deBeto.Propiedad("solicitudId"));
        Assert.Equal(2, await e.ContarAsync("core_autorizacion", $"documento_id = UUID_TO_BIN('{documento}') AND estado = 'pendiente'"));
        // Y cada una repite con la suya.
        Assert.Equal(deAna, (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId"));
        Assert.Equal(deBeto.Propiedad("solicitudId"), (await Descuento(e, beto, documento, 10m)).Propiedad("solicitudId"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT028_1_peticiones_iguales_a_la_vez_dejan_una_sola_pendiente_con_el_mismo_solicitud_id_y_no_estorban_a_otros()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var (_, beto) = await e.UsuarioConLimitesAsync("beto", (Aplicar, null));

        for (var ronda = 0; ronda < 3; ronda++)
        {
            var documento = Guid.NewGuid();
            var otroDocumento = Guid.NewGuid();
            var iguales = Enumerable.Range(0, 8).Select(_ => Descuento(e, ana, documento, 10m)).ToList();
            var ajenas = new[] { Descuento(e, beto, documento, 10m), Descuento(e, ana, otroDocumento, 10m), Descuento(e, ana, documento, 12m) };

            var respuestas = await Task.WhenAll(iguales);
            var otras = await Task.WhenAll(ajenas);

            Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.PreconditionRequired, r.Estado));
            Assert.Single(respuestas.Select(r => r.Propiedad("solicitudId")).Distinct());
            Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"documento_id = UUID_TO_BIN('{documento}') AND valor_solicitado = 10 AND estado = 'pendiente' AND solicitante_id <> (SELECT id FROM core_usuario WHERE nombre_acceso = 'beto')"));
            // Otra persona, otro documento y otro valor no se estorban: cada uno tiene su solicitud, distinta de la de las ocho.
            Assert.All(otras, r => Assert.Equal(HttpStatusCode.PreconditionRequired, r.Estado));
            Assert.Equal(4, new[] { respuestas[0], otras[0], otras[1], otras[2] }.Select(r => r.Propiedad("solicitudId")).Distinct().Count());
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT028_1_una_pendiente_vencida_no_impide_una_nueva_y_las_peticiones_a_la_vez_comparten_la_nueva()
    {
        using var e = await EscenarioAsync();
        var (_, ana) = await e.UsuarioConLimitesAsync("ana", (Aplicar, null));
        var documento = Guid.NewGuid();
        var vieja = (await Descuento(e, ana, documento, 10m)).Propiedad("solicitudId")!;

        e.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Descuento(e, ana, documento, 10m)));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.PreconditionRequired, r.Estado));
        var nueva = Assert.Single(respuestas.Select(r => r.Propiedad("solicitudId")).Distinct());
        Assert.NotEqual(vieja, nueva);
        Assert.Equal("vencida", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_autorizacion WHERE id = UUID_TO_BIN('{vieja}')"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"documento_id = UUID_TO_BIN('{documento}') AND estado = 'pendiente'"));
    }
}
