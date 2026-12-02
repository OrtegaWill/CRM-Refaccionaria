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

    private static Task<RespuestaHttp> Descuento(EscenarioDeSesion e, string token, Guid documento, decimal valor, Guid? autorizacion = null) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/pruebat/descuento", token, new { documentoId = documento, valor, autorizacionId = autorizacion }, EscenarioDeSesion.LaDeDesarrollo, []);

    private static Task<RespuestaHttp> Resolver(EscenarioDeSesion e, string token, string solicitud, string accion) =>
        e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/{accion}", token, null);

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
}
