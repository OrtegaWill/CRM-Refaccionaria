using System.Net;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1015 (resto de IT-1011 e IT-1007; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): cancelar una línea de mano de obra y enviar un presupuesto responden 404 core.no_existe y sin efecto cuando la
/// orden es de OTRA EMPRESA (misma sucursal) o de OTRA SUCURSAL. Cada ruta se prueba de dos formas. «Toda la orden»: todas sus tablas cambian de dueño (recurso ajeno real). «Solo la fila de la orden»:
/// únicamente <c>tal_orden</c> cambia; las líneas y las versiones se quedan en la sesión, así que el único filtro que puede rechazar la llamada es el de <c>ConsultarOrdenes.CargarAsync</c>
/// (con todo movido, los filtros de líneas y versiones también responden 404 y ocultarían que ese filtro falte). Después la orden vuelve y el control propio da 200. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private sealed record It1015Envio(Actividades.Marco X, int Presupuesto, decimal Total);

    /// <summary>Orden aceptada con un presupuesto en borrador de una línea de mano de obra, sin enviar.</summary>
    private async Task<It1015Envio> It1015BorradorAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", Actividades.PermisosDelJefe);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        var servicio = await e.ProductoAsync(t, "TAL-AJE-1015", 613.27m, tipo: "servicio");
        var crear = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos", jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var presupuesto = crear.Cuerpo.GetProperty("version").GetInt32();
        var linea = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas", jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = servicio, cantidad = 1m, version = await Actividades.VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(linea.Estado == HttpStatusCode.Created, linea.Texto);
        var total = (await e.ObtenerAsync($"{Orden(x)}/presupuestos/{presupuesto}", jefe)).Cuerpo.GetProperty("total").GetDecimal();
        return new It1015Envio(x, presupuesto, total);
    }

    private static Task<RespuestaHttp> It1015EnviarAsync(It1015Envio p, int version) =>
        p.X.E.ConClaveAsync(HttpMethod.Post, $"{Orden(p.X)}/presupuestos/{p.Presupuesto}/enviar", p.X.Jefe, new { totalEsperado = p.Total, version }, EscenarioTaller.NuevoId());

    /// <summary>La petición de cancelar una línea de mano de obra autorizada y sin actividades (la versión se lee antes de mover la orden).</summary>
    private async Task<(Actividades.Marco X, string Linea, Func<Task<RespuestaHttp>> Cancelar)> It1015CancelableAsync()
    {
        var p = await It1015BorradorAsync();
        var enviado = await It1015EnviarAsync(p, await Actividades.VersionAsync(p.X));
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        var linea = enviado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var autorizada = await Actividades.DecidirAsync(p.X, null, p.Presupuesto, enviado.Propiedad("huella")!, "total", [linea], []);
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var version = await Actividades.VersionAsync(p.X);
        return (p.X, linea, () => p.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(p.X)}/lineas/{linea}/cancelar", p.X.Jefe, new { motivo = "El cliente lo hará después", version }, EscenarioTaller.NuevoId()));
    }

    /// <summary>Solo la fila de <c>tal_orden</c> pasa a otro dueño (<paramref name="columna"/>), se hace la llamada y se exige 404 core.no_existe sin cambio alguno; la fila vuelve.</summary>
    private static async Task It1015ExigirSoloLaFilaAjenaAsync(EscenarioDeSesion e, string orden, string columna, Guid ajeno, Guid propio, Func<Task<RespuestaHttp>> llamada)
    {
        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, orden);
        await e.EjecutarAsync($"UPDATE tal_orden SET {columna} = UUID_TO_BIN('{ajeno}') WHERE id = UUID_TO_BIN('{orden}')");
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND {columna} = UUID_TO_BIN('{ajeno}')"));
        RespuestaHttp r;
        try
        {
            r = await llamada();
        }
        finally
        {
            await e.EjecutarAsync($"UPDATE tal_orden SET {columna} = UUID_TO_BIN('{propio}') WHERE id = UUID_TO_BIN('{orden}')");
        }

        Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: la orden ajena debe responder 404, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.no_existe", r.Codigo);
        var fotoDespues = await FotoDeTablasAsync(e);
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    private static async Task It1015ControlCancelarAsync(Actividades.Marco x, string linea, Func<Task<RespuestaHttp>> cancelar)
    {
        var control = await cancelar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("cancelada", control.Propiedad("estado"));
        Assert.Equal(1, await x.E.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{linea}') AND estado = 'cancelada'"));
    }

    private static async Task It1015ControlEnviarAsync(It1015Envio p, int version)
    {
        var control = await It1015EnviarAsync(p, version);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("presupuestada", await Actividades.EstadoAsync(p.X));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_cancelar_linea_toda_la_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var (x, linea, cancelar) = await It1015CancelableAsync();
        using var e = x.E;

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, x.Orden, cancelar);
        await It1015ControlCancelarAsync(x, linea, cancelar);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_cancelar_linea_solo_la_fila_de_la_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var (x, linea, cancelar) = await It1015CancelableAsync();
        using var e = x.E;

        await It1015ExigirSoloLaFilaAjenaAsync(e, x.Orden, "empresa_id", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId, cancelar);
        await It1015ControlCancelarAsync(x, linea, cancelar);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_cancelar_linea_toda_la_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var (x, linea, cancelar) = await It1015CancelableAsync();
        using var e = x.E;

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, cancelar);
        await It1015ControlCancelarAsync(x, linea, cancelar);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_cancelar_linea_solo_la_fila_de_la_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var (x, linea, cancelar) = await It1015CancelableAsync();
        using var e = x.E;

        await It1015ExigirSoloLaFilaAjenaAsync(e, x.Orden, "sucursal_id", EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.SucursalId, cancelar);
        await It1015ControlCancelarAsync(x, linea, cancelar);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_enviar_toda_la_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var p = await It1015BorradorAsync();
        using var e = p.X.E;
        var version = await Actividades.VersionAsync(p.X);

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, p.X.Orden, () => It1015EnviarAsync(p, version));
        await It1015ControlEnviarAsync(p, version);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_enviar_solo_la_fila_de_la_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var p = await It1015BorradorAsync();
        using var e = p.X.E;
        var version = await Actividades.VersionAsync(p.X);

        await It1015ExigirSoloLaFilaAjenaAsync(e, p.X.Orden, "empresa_id", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId, () => It1015EnviarAsync(p, version));
        await It1015ControlEnviarAsync(p, version);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_enviar_toda_la_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var p = await It1015BorradorAsync();
        using var e = p.X.E;
        var version = await Actividades.VersionAsync(p.X);

        await ExigirNoExisteSinEfectoAsync(e, p.X.Orden, () => It1015EnviarAsync(p, version));
        await It1015ControlEnviarAsync(p, version);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenAjenaEnCancelarLineaYEnviarPresupuesto_enviar_solo_la_fila_de_la_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var p = await It1015BorradorAsync();
        using var e = p.X.E;
        var version = await Actividades.VersionAsync(p.X);

        await It1015ExigirSoloLaFilaAjenaAsync(e, p.X.Orden, "sucursal_id", EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.SucursalId, () => It1015EnviarAsync(p, version));
        await It1015ControlEnviarAsync(p, version);
    }
}
