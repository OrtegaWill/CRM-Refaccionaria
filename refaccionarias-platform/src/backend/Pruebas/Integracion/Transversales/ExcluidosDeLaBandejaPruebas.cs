using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// BR-CORE-011 (SPEC-CORE-002 §5.1 y §7): el contrato con que un módulo excluye a una persona de aprobar la solicitud que pide. Los literales del código de error y de
/// las columnas son propios de la prueba.
/// </summary>
public sealed class ExcluidosDeLaBandejaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Rechazo = "core.autorizacion.autoautorizacion_no_permitida";

    private async Task<(EscenarioDeSesion E, string Pide, Guid Excluido, string TokenDelExcluido, string Admin)> PrepararAsync()
    {
        var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, admin) = await e.AdminCore002Async();
        var (_, pide) = await e.UsuarioConLimitesAsync("pide", (ModuloTransversalesPrueba.Aplicar, 1m));
        var (excluido, token) = await e.UsuarioConLimitesAsync("excluido", (ModuloTransversalesPrueba.Autorizar, null));
        return (e, pide, excluido.Id, token, admin);
    }

    private static PeticionDeAutorizacion Peticion(Guid documento, params ExclusionDeAutorizador[] excluidos) =>
        new(ModuloTransversalesPrueba.Autorizar, "pruebat.documento", documento, 5m, UnidadDeValor.Porcentaje, 1m, false, Excluidos: excluidos);

    private static Task<Resultado<Guid>> ExigirAsync(EscenarioDeSesion e, string token, PeticionDeAutorizacion peticion) =>
        e.ComoAsync(token, s => s.GetRequiredService<IAutorizaciones>().ExigirAsync(peticion, CancellationToken.None));

    private static async Task<Guid> PedirAsync(EscenarioDeSesion e, string token, PeticionDeAutorizacion peticion)
    {
        var error = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => ExigirAsync(e, token, peticion));
        return error.Solicitud.SolicitudId;
    }

    private static Task<RespuestaHttp> AprobarAsync(EscenarioDeSesion e, string token, Guid solicitud) =>
        e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", token, new { motivo = "prueba" });

    private static async Task<bool> LaVeAsync(EscenarioDeSesion e, string token, Guid solicitud) =>
        (await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", token)).Texto.Contains(solicitud.ToString(), StringComparison.OrdinalIgnoreCase);

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_011_el_excluido_sin_admitir_el_parametro_no_aprueba_ni_permitida_la_autoautorizacion_y_si_puede_rechazar()
    {
        var (e, pide, excluido, token, admin) = await PrepararAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.autoautorizacion_permitida", admin, new { nivel = "empresa", valor = true })).Estado);
        // Repetida: gana la que no admite el parámetro.
        var solicitud = await PedirAsync(e, pide, Peticion(Guid.CreateVersion7(), new(excluido, true), new(excluido, false)));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "JSON_LENGTH(excluidos) = 1"));

        var aprobacion = await AprobarAsync(e, token, solicitud);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, aprobacion.Estado);
        Assert.Equal(Rechazo, aprobacion.Codigo);
        Assert.False(await LaVeAsync(e, token, solicitud));
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", token);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.DoesNotContain("excluidos", detalle.Texto, StringComparison.OrdinalIgnoreCase);
        var rechazo = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/rechazar", token, new { motivo = "prueba" });
        Assert.Equal(HttpStatusCode.OK, rechazo.Estado);
        Assert.DoesNotContain("excluidos", rechazo.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_011_el_excluido_que_admite_el_parametro_no_aprueba_con_el_apagado_y_encendido_queda_marcado()
    {
        var (e, pide, excluido, token, admin) = await PrepararAsync();
        using var _e = e;
        var solicitud = await PedirAsync(e, pide, Peticion(Guid.CreateVersion7(), new ExclusionDeAutorizador(excluido, true)));
        Assert.Equal(Rechazo, (await AprobarAsync(e, token, solicitud)).Codigo);
        Assert.False(await LaVeAsync(e, token, solicitud));

        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.autoautorizacion_permitida", admin, new { nivel = "empresa", valor = true })).Estado);
        Assert.True(await LaVeAsync(e, token, solicitud));
        var aprobacion = await AprobarAsync(e, token, solicitud);

        Assert.True(aprobacion.Estado == HttpStatusCode.OK, aprobacion.Texto);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "estado = 'aprobada' AND autoautorizada = 1"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_011_un_excluido_vacio_o_mas_de_100_personas_es_un_error_del_modulo_que_pide_y_no_deja_solicitud()
    {
        var (e, pide, _, _, _) = await PrepararAsync();
        using var _e = e;
        ExclusionDeAutorizador[][] malas = [[new(Guid.Empty, false)], [.. Enumerable.Range(0, 101).Select(_ => new ExclusionDeAutorizador(Guid.CreateVersion7(), false))]];
        foreach (var excluidos in malas)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => ExigirAsync(e, pide, Peticion(Guid.CreateVersion7(), excluidos)));
        }

        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
    }
}
