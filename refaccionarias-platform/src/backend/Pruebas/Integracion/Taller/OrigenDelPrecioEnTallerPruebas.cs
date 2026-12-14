using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-619 (SPEC-CAT-002 §5, §6 y §11; BR-VEN-007; AC-V2-05): el taller guarda el origen del precio de lista al presupuestar, la versión enviada lo copia, autorizar y sustituir lo conservan y
/// el cierre técnico crea el documento de VEN con el origen de la copia firme, nunca con el de hoy. Literales del contrato escritos aquí (L4); importes y porcentajes ficticios (DP-26).
/// </summary>
public sealed class OrigenDelPrecioEnTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Orden(Actividades.Marco x) => Actividades.Orden(x);

    private static Task<string> OrigenesAsync(EscenarioDeSesion e, string tabla, string orden) =>
        e.ConsultarEscalarAsync<string>(
            $"SELECT GROUP_CONCAT(CONCAT(codigo, ':', COALESCE(precio_origen, 'NULO'), ':', FORMAT(precio_lista, 2)) ORDER BY codigo SEPARATOR ' ') FROM {tabla} "
            + (tabla == "tal_orden_linea" ? $"WHERE orden_id = UUID_TO_BIN('{orden}')"
                : $"WHERE presupuesto_id IN (SELECT id FROM tal_presupuesto WHERE orden_id = UUID_TO_BIN('{orden}'))"));

    [Fact(Timeout = 400_000)]
    public async Task AC_V2_05_BR_VEN_007_el_cierre_crea_el_documento_con_el_origen_presupuestado_aunque_la_sucursal_cambie_el_precio_y_la_heredada_conserva_el_suyo()
    {
        var falla = new FallaDeTaller();
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.orden.cerrar"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var gerente = await PrecioDeSucursal.GerenteAsync(e);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B6", nombre = "Bahía B6" });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);

        // Servicio S con precio de empresa; R con precio de sucursal 240.00 (empresa 250.00); Q de empresa y su equivalente Q2 más barato en la sucursal (290.00 contra 300.00).
        var politica = await PrecioDeSucursal.PoliticaAsync(e, t.Admin, t.Lista, -10m, 5m);
        Assert.True(politica.Estado == HttpStatusCode.OK, politica.Texto);
        var s = await e.ProductoAsync(t, "ORI-S", 500.00m, tipo: "servicio");
        var r = await e.ProductoAsync(t, "ORI-R", 250.00m, existencia: 5m, costo: 100m);
        var q = await e.ProductoAsync(t, "ORI-Q", 300.00m, existencia: 5m, costo: 100m);
        var q2 = await e.ProductoAsync(t, "ORI-Q2", 310.00m, existencia: 5m, costo: 100m);
        await PrecioDeSucursal.PrecioAsync(e, gerente, r, t.Lista, 240.00m);
        await PrecioDeSucursal.PrecioAsync(e, gerente, q2, t.Lista, 290.00m);
        var equivalencia = await e.PublicarAsync($"/api/v1/cat/conceptos/{q}/equivalencias", t.Admin, new { equivalenteId = q2, direccion = "bidireccional" });
        Assert.True(equivalencia.Estado == HttpStatusCode.Created, equivalencia.Texto);

        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", s, 1m), ("refaccion", r, 1m), ("refaccion", q, 1m));

        // Presupuestar, enviar y autorizar: la línea viva y su copia enviada llevan el origen que dio VEN, con el mismo precio de lista.
        Assert.Equal("ORI-Q:empresa:300.00 ORI-R:sucursal:240.00 ORI-S:empresa:500.00", await OrigenesAsync(e, "tal_orden_linea", orden));
        Assert.Equal("ORI-Q:empresa:300.00 ORI-R:sucursal:240.00 ORI-S:empresa:500.00", await OrigenesAsync(e, "tal_presupuesto_linea", orden));

        // Sustituir Q por Q2 (equivalente y más barata): hereda la autorización y guarda el origen de su cálculo.
        var sustituida = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{a.Lineas[2]}/sustituir", jefe,
            new { sustitucionId = EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = q2, cantidad = 1m, motivo = "Llegó otra marca", version = await Actividades.VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(sustituida.Estado == HttpStatusCode.Created, sustituida.Texto);
        Assert.True(sustituida.Cuerpo.GetProperty("heredaAutorizacion").GetBoolean(), sustituida.Texto);
        var lineaQ2 = sustituida.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;
        Assert.Equal("sucursal", await e.ConsultarEscalarAsync<string>($"SELECT COALESCE(precio_origen, 'NULO') FROM tal_orden_linea WHERE id = UUID_TO_BIN('{lineaQ2}')"));

        foreach (var (linea, cantidad) in new[] { (a.Lineas[1], 1m), (lineaQ2, 1m) })
        {
            var entrega = await e.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/entregas", jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());
            Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        }

        var actividad = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, actividad, "terminar", new { lineaRealizada = true })).Estado == HttpStatusCode.OK);
        var listo = await e.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/terminar-trabajo", jefe, new { version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        var pasa = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/calidad", revisor,
            new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Se probó en el patio", version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);

        // Después de autorizar, la sucursal da precio propio a S: hoy saldría «sucursal» a 520.00, pero el cierre usa la copia firme.
        await PrecioDeSucursal.PrecioAsync(e, gerente, s, t.Lista, 520.00m);
        var hoy = await e.PublicarAsync("/api/v1/ven/precios/calcular", t.Admin, new { lineas = new[] { new { lineaId = EscenarioTaller.NuevoId(), conceptoId = s, cantidad = 1m } } });
        Assert.True(hoy.Estado == HttpStatusCode.OK, hoy.Texto);
        Assert.Equal("sucursal", hoy.Cuerpo.GetProperty("lineas")[0].GetProperty("origenPrecio").GetString());

        var condiciones = await e.ObtenerAsync($"{Orden(x)}/condiciones-cierre", jefe);
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);
        var total = condiciones.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal();
        Assert.Equal(1030.00m, total); // 500.00 + 240.00 + 290.00: agregar el origen no cambia ningún importe
        var cerrado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/cerrar", jefe,
            new { cierreId = EscenarioTaller.NuevoId(), consumosNoCobrados = (object[]?)null, totalEsperado = total, autorizacionId = (string?)null, version = await Actividades.VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(cerrado.Estado == HttpStatusCode.OK || cerrado.Estado == HttpStatusCode.Created, cerrado.Texto);

        // El documento de VEN: S con «empresa» a 500.00 (no el de hoy), R con «sucursal» a 240.00 y la heredada Q2 con «sucursal» a 290.00.
        Assert.Equal(
            "ORI-Q2:sucursal:290.00:290.00 ORI-R:sucursal:240.00:240.00 ORI-S:empresa:500.00:500.00",
            await e.ConsultarEscalarAsync<string>(
                "SELECT GROUP_CONCAT(CONCAT(codigo, ':', COALESCE(precio_origen, 'NULO'), ':', FORMAT(precio_lista, 2), ':', FORMAT(importe, 2)) ORDER BY codigo SEPARATOR ' ') FROM ven_documento_linea"));
        Assert.Equal(1030.00m, await e.ConsultarEscalarAsync<decimal>("SELECT total FROM ven_documento"));
    }
}
