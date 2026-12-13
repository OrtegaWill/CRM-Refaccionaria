using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-582 (PI-TAL-04, «surtir sin autorización»; BR-TAL-003, BR-TAL-007, BR-TAL-008): entregar al técnico una refacción que el cliente no autorizó se rechaza y no mueve nada en INV, sea porque la
/// orden no está autorizada, porque la línea se rechazó o porque es de un complementario sin decidir. El técnico ya está asignado y hay existencia: lo único que falta es la autorización.
/// Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed class SurtirSinAutorizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_04_surtir_sin_autorizacion_se_rechaza_y_no_mueve_inventario()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", Actividades.PermisosDelJefe);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B4", nombre = "Bahía B4" });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, string.Empty, string.Empty, string.Empty, bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        var a = await e.ProductoAsync(t, "PI04-A", 250m, existencia: 5m, costo: 100m);
        var b = await e.ProductoAsync(t, "PI04-B", 310m, existencia: 5m, costo: 120m);
        var c = await e.ProductoAsync(t, "PI04-C", 190m, existencia: 5m, costo: 80m);

        // 1. Presupuesto enviado y sin decidir: la orden no admite surtir.
        var presupuesto = await EnviadoAsync(x, false, (a, 2m), (b, 1m));
        var asignado = await Actividades.AsignarAsync(x, null, x.TecnicoId);
        Assert.True(asignado.Estado == HttpStatusCode.Created, asignado.Texto);
        await RechazadaSinEfectoAsync(x, presupuesto.Lineas[0], a, "tal.orden.estado_no_admitido");

        // 2. Autorización parcial: la línea rechazada no se surte.
        var decidida = await Actividades.DecidirAsync(x, null, presupuesto.Version, presupuesto.Huella, "parcial", [presupuesto.Lineas[0]], [presupuesto.Lineas[1]]);
        Assert.True(decidida.Estado == HttpStatusCode.Created, decidida.Texto);
        await RechazadaSinEfectoAsync(x, presupuesto.Lineas[1], b, "BR-TAL-003");

        // 3. Complementario enviado y sin decidir: su línea no se surte aunque la orden siga autorizada.
        var complementario = await EnviadoAsync(x, true, (c, 1m));
        await RechazadaSinEfectoAsync(x, complementario.Lineas[^1], c, "BR-TAL-003");

        // Control: la autorizada sí sale, así que el rechazo anterior fue por la autorización y no por el montaje.
        var buena = await EntregaAsync(x, presupuesto.Lineas[0]);
        Assert.True(buena.Estado == HttpStatusCode.Created, buena.Texto);
        Assert.Equal(4m, await e.ExistenciaAsync(a, t.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "origen_tipo LIKE 'tal%'"));
    }

    private static Task<RespuestaHttp> EntregaAsync(Actividades.Marco x, string linea) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{Actividades.Orden(x)}/lineas/{linea}/entregas", x.Jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad = 1m, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());

    private static async Task RechazadaSinEfectoAsync(Actividades.Marco x, string linea, string concepto, string codigo)
    {
        var movimientos = await x.E.ContarAsync("inv_movimiento", "origen_tipo LIKE 'tal%'");
        var existencia = await x.E.ExistenciaAsync(concepto, x.T.Almacen);
        var reservado = await x.E.ReservadoAsync(concepto, x.T.Almacen);
        var version = await Actividades.VersionAsync(x);

        var r = await EntregaAsync(x, linea);

        Assert.Equal((codigo == "BR-TAL-003" ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.Conflict, codigo), (r.Estado, r.Codigo));
        Assert.Equal(movimientos, await x.E.ContarAsync("inv_movimiento", "origen_tipo LIKE 'tal%'"));
        Assert.Equal(existencia, await x.E.ExistenciaAsync(concepto, x.T.Almacen));
        Assert.Equal(reservado, await x.E.ReservadoAsync(concepto, x.T.Almacen));
        Assert.Equal(version, await Actividades.VersionAsync(x));
        Assert.Equal(0, await x.E.ContarAsync("tal_entrega_refaccion", $"orden_linea_id = UUID_TO_BIN('{linea}')"));
    }

    private static async Task<(int Version, string[] Lineas, string Huella)> EnviadoAsync(Actividades.Marco x, bool complementario, params (string Concepto, decimal Cantidad)[] lineas)
    {
        var orden = Actividades.Orden(x);
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{orden}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = complementario, version = await Actividades.VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var numero = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{orden}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = concepto, cantidad, version = await Actividades.VersionAsync(x) },
                EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var total = (await x.E.ObtenerAsync($"{orden}/presupuestos/{numero}", x.Jefe)).Cuerpo.GetProperty("total").GetDecimal();
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{orden}/presupuestos/{numero}/enviar", x.Jefe, new { totalEsperado = total, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        return (numero, [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)], enviado.Propiedad("huella")!);
    }
}
