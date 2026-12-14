using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-598 (SPEC-VEN-004 §4 y §9; US-VEN-030a): la marca «exige unidad» en las condiciones de cliente. Se guarda con <c>ter.tercero.condiciones</c> (D1), queda en bitácora,
/// viaja en <c>ter.tercero.actualizado</c> y la da el contrato <c>CondicionesDeCliente</c>. Ausente en el PUT no cambia (D2). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class CondicionExigeUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static async Task<bool?> MarcaDelEventoAsync(EscenarioDeSesion e, string terceroId)
    {
        var cuerpo = await e.ConsultarEscalarAsync<string>(
            "SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ter.tercero.actualizado' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.terceroId')) = '{terceroId}' ORDER BY secuencia DESC LIMIT 1");
        var condiciones = JsonElement.Parse(cuerpo).GetProperty("condicionesCliente");
        return condiciones.ValueKind == JsonValueKind.Null ? null : condiciones.GetProperty("exigeUnidad").GetBoolean();
    }

    private static async Task<bool> MarcaDelContratoAsync(EscenarioDeSesion e, string terceroId)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        var condiciones = await alcance.ServiceProvider.GetRequiredService<ITerceros>().CondicionesDeClienteAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(terceroId), default);
        return condiciones!.ExigeUnidad;
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_VEN_014_la_marca_exige_unidad_se_guarda_con_su_permiso_queda_en_bitacora_viaja_en_el_evento_y_la_da_el_contrato()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroEditar, PermisosDeTerceros.TerceroConsultar);
        var id = await e.TerceroOkAsync(admin, "Flotilla Ficticia 598", roles: ["cliente"]);
        var ruta = $"/api/v1/ter/terceros/{id}/condiciones";

        // Sin condiciones guardadas la marca vale falso.
        Assert.False((await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("cliente").GetProperty("exigeUnidad").GetBoolean());

        // Sin ter.tercero.condiciones, 403 y nada guardado.
        var sinPermiso = await e.ReemplazarAsync(ruta, editor, new { cliente = new { exigeUnidad = true, version = 0 }, motivo = "Flotilla" });
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(0, await e.ContarAsync("ter_condicion_cliente"));

        var puesta = await e.ReemplazarAsync(ruta, admin, new { cliente = new { exigeUnidad = true, version = 0 }, motivo = "La flotilla pide la unidad en cada venta" });
        Assert.True(puesta.Estado == HttpStatusCode.OK, puesta.Texto);
        Assert.True(puesta.Cuerpo.GetProperty("cliente").GetProperty("exigeUnidad").GetBoolean());
        Assert.True((await e.ObtenerAsync(ruta, admin)).Cuerpo.GetProperty("cliente").GetProperty("exigeUnidad").GetBoolean());
        Assert.Equal(1, await e.ContarAsync("ter_condicion_cliente", "exige_unidad = 1"));
        Assert.Equal(
            1,
            await e.ContarAsync(
                "core_bitacora",
                "entidad = 'ter_tercero' AND accion = 'condiciones' AND JSON_EXTRACT(valores_nuevos, '$.clienteExigeUnidad') = true AND JSON_EXTRACT(valores_anteriores, '$.clienteExigeUnidad') = false"));
        Assert.True(await MarcaDelEventoAsync(e, id));
        Assert.True(await MarcaDelContratoAsync(e, id));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_598_D2_editar_el_descuento_sin_enviar_exigeUnidad_conserva_la_marca_y_solo_true_o_false_explicitos_la_cambian()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Transportes Ficticios 598", roles: ["cliente"]);
        var ruta = $"/api/v1/ter/terceros/{id}/condiciones";
        Task<RespuestaHttp> Poner(object cliente) => e.ReemplazarAsync(ruta, admin, new { cliente, motivo = "Acuerdo de prueba" });

        Assert.Equal(HttpStatusCode.OK, (await Poner(new { exigeUnidad = true, version = 0 })).Estado);

        // La pantalla actual no envía el campo: editar el descuento no apaga la marca.
        var descuento = await Poner(new { descuentoPorcentaje = 7.25m, version = 1 });
        Assert.True(descuento.Estado == HttpStatusCode.OK, descuento.Texto);
        Assert.True(descuento.Cuerpo.GetProperty("cliente").GetProperty("exigeUnidad").GetBoolean());
        Assert.Equal(7.25m, descuento.Cuerpo.GetProperty("cliente").GetProperty("descuentoPorcentaje").GetDecimal());
        Assert.True(await MarcaDelContratoAsync(e, id));

        // Nulo explícito tampoco la cambia; false explícito sí.
        Assert.True((await Poner(new { descuentoPorcentaje = 7.25m, exigeUnidad = (bool?)null, version = 2 })).Cuerpo.GetProperty("cliente").GetProperty("exigeUnidad").GetBoolean());
        var apagada = await Poner(new { descuentoPorcentaje = 7.25m, exigeUnidad = false, version = 3 });
        Assert.True(apagada.Estado == HttpStatusCode.OK, apagada.Texto);
        Assert.False(apagada.Cuerpo.GetProperty("cliente").GetProperty("exigeUnidad").GetBoolean());
        Assert.False(await MarcaDelContratoAsync(e, id));
        Assert.False(await MarcaDelEventoAsync(e, id));
        Assert.Equal(1, await e.ContarAsync("ter_condicion_cliente", "exige_unidad = 0 AND descuento_porcentaje = 7.2500"));
    }
}
