using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Lecturas históricas de INV con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-262).
/// Las 15 rutas «Sí» de <c>docs/borradores/rutas-lectura-modulo-apagado.md</c> responden con su permiso y no sin él, sin mostrar lo de otra
/// sucursal ni de otra empresa; todo lo demás de INV sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaInventariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de INV (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/inv/ajustes",
        "/api/v1/inv/ajustes/{id:guid}",
        "/api/v1/inv/almacenes",
        "/api/v1/inv/almacenes/{id:guid}",
        "/api/v1/inv/conteos",
        "/api/v1/inv/conteos/{id:guid}",
        "/api/v1/inv/movimientos",
        "/api/v1/inv/movimientos/{id:guid}",
        "/api/v1/inv/reservas",
        "/api/v1/inv/reservas/{id:guid}",
        "/api/v1/inv/saldos",
        "/api/v1/inv/traspasos",
        "/api/v1/inv/traspasos/{id:guid}",
        "/api/v1/inv/ubicaciones",
        "/api/v1/inv/valuacion",
    ];

    private sealed record Registros(
        string Almacen, string Destino, string Ubicacion, string Producto, string Movimiento, string Reserva, string Conteo, string Ajuste, string Traspaso);

    private sealed record Personas(string Admin, string Lector, string Resuelve, string Unidad, string Motivo);

    /// <summary>Un juego completo de documentos de INV, todos en estado final: con procesos abiertos el módulo no se puede apagar (IT-224).</summary>
    private static async Task<Registros> RegistrarAsync(EscenarioDeSesion e, Personas p, string clave, decimal cantidad, decimal costo)
    {
        var almacen = await e.AlmacenAsync(p.Admin, clave + "-A");
        var destino = await e.AlmacenAsync(p.Admin, clave + "-B");
        var zona = await e.PublicarAsync("/api/v1/inv/ubicaciones", p.Admin, new { almacenId = almacen, nivel = "zona", clave, nombre = "Zona " + clave });
        Assert.True(zona.Estado == HttpStatusCode.Created, zona.Texto);
        var producto = await e.ProductoAsync(p.Admin, p.Unidad, "HIST-" + clave);
        var entrada = await e.EntradaAsync(p.Admin, producto, almacen, cantidad, costo);
        Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);

        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        var reservada = await e.ComoAsync(p.Admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(producto), Guid.Parse(almacen), 1m, null, false, CancellationToken.None));
        Assert.True(reservada.EsCorrecto, reservada.Error?.Mensaje);
        var liberada = await e.ComoAsync(p.Admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(origen.Tipo, origen.DocumentoId, null, "Prueba", CancellationToken.None));
        Assert.True(liberada.EsCorrecto, liberada.Error?.Mensaje);

        var conteo = await e.PublicarAsync("/api/v1/inv/conteos", p.Lector, new { almacenId = almacen, tipo = "completo" });
        Assert.True(conteo.Estado == HttpStatusCode.Created, conteo.Texto);
        var cancelado = await e.PublicarAsync($"/api/v1/inv/conteos/{conteo.Propiedad("id")}/cancelar", p.Lector, new { motivo = "Prueba", version = 1 });
        Assert.True(cancelado.Estado == HttpStatusCode.OK, cancelado.Texto);

        var ajuste = await e.PublicarAsync(
            "/api/v1/inv/ajustes", p.Lector, new { clase = "ajuste", almacenId = almacen, motivoId = p.Motivo, lineas = new[] { new { conceptoId = producto, sentido = 1, cantidad = 1 } } });
        Assert.True(ajuste.Estado == HttpStatusCode.Created, ajuste.Texto);
        var sinAjuste = await e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste.Propiedad("id")}/rechazar", p.Resuelve, new { motivo = "Prueba", version = 1 });
        Assert.True(sinAjuste.Estado == HttpStatusCode.OK, sinAjuste.Texto);

        var traspaso = await e.PublicarAsync(
            "/api/v1/inv/traspasos", p.Lector, new { almacenOrigenId = almacen, almacenDestinoId = destino, lineas = new[] { new { conceptoId = producto, cantidad = 1 } } });
        Assert.True(traspaso.Estado == HttpStatusCode.Created, traspaso.Texto);
        var sinTraspaso = await e.PublicarAsync($"/api/v1/inv/traspasos/{traspaso.Propiedad("id")}/rechazar", p.Resuelve, new { motivo = "Prueba", version = 1 });
        Assert.True(sinTraspaso.Estado == HttpStatusCode.OK, sinTraspaso.Texto);

        var movimiento = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM inv_movimiento WHERE almacen_id = UUID_TO_BIN('{almacen}')");
        var reserva = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM inv_reserva WHERE almacen_id = UUID_TO_BIN('{almacen}')");
        return new Registros(almacen, destino, zona.Propiedad("id")!, producto, movimiento, reserva, conteo.Propiedad("id")!, ajuste.Propiedad("id")!, traspaso.Propiedad("id")!);
    }

    /// <summary>Pasa un juego completo, con sus líneas y su costo, a otra empresa o sucursal.</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, Registros r, Guid empresa, Guid sucursal)
    {
        var almacenes = $"UUID_TO_BIN('{r.Almacen}'), UUID_TO_BIN('{r.Destino}')";
        foreach (var (tabla, condicion) in new[]
        {
            ("inv_conteo_linea", $"conteo_id = UUID_TO_BIN('{r.Conteo}')"),
            ("inv_ajuste_linea", $"ajuste_id = UUID_TO_BIN('{r.Ajuste}')"),
            ("inv_traspaso_linea", $"traspaso_id = UUID_TO_BIN('{r.Traspaso}')"),
            ("inv_conteo", $"id = UUID_TO_BIN('{r.Conteo}')"),
            ("inv_ajuste", $"id = UUID_TO_BIN('{r.Ajuste}')"),
            ("inv_traspaso", $"id = UUID_TO_BIN('{r.Traspaso}')"),
            ("inv_movimiento", $"almacen_id IN ({almacenes})"),
            ("inv_reserva", $"almacen_id IN ({almacenes})"),
            ("inv_saldo", $"almacen_id IN ({almacenes})"),
            ("inv_costo", $"concepto_id = UUID_TO_BIN('{r.Producto}')"),
            ("inv_ubicacion", $"almacen_id IN ({almacenes})"),
            ("inv_almacen", $"id IN ({almacenes})"),
        })
        {
            await e.EjecutarAsync(
                $"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE {condicion}; SET foreign_key_checks = 1");
        }
    }

    private static string[] Lecturas(Registros r, string fecha) =>
    [
        "/api/v1/inv/ajustes",
        $"/api/v1/inv/ajustes/{r.Ajuste}",
        "/api/v1/inv/almacenes",
        $"/api/v1/inv/almacenes/{r.Almacen}",
        "/api/v1/inv/conteos",
        $"/api/v1/inv/conteos/{r.Conteo}",
        $"/api/v1/inv/movimientos?conceptoId={r.Producto}&almacenId={r.Almacen}",
        $"/api/v1/inv/movimientos/{r.Movimiento}",
        "/api/v1/inv/reservas?estado=liberada",
        $"/api/v1/inv/reservas/{r.Reserva}",
        "/api/v1/inv/saldos",
        "/api/v1/inv/traspasos",
        $"/api/v1/inv/traspasos/{r.Traspaso}",
        "/api/v1/inv/ubicaciones",
        $"/api/v1/inv/valuacion?fecha={fecha}",
    ];

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_INV_apagado_las_quince_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_ajenos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var lector = await e.AdminAsync("lector");
        var resuelve = await e.AdminAsync("resuelve");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        foreach (var serie in new[] { "inv.conteo", "inv.ajuste", "inv.traspaso" })
        {
            await e.SerieAsync(admin, serie);
        }

        var personas = new Personas(admin, lector, resuelve, await e.UnidadAsync(admin), await e.MotivoAsync(admin));
        var propios = await RegistrarAsync(e, personas, "PROPIO", 5m, 11.41m);
        var deOtraSucursal = await RegistrarAsync(e, personas, "SUCURSAL", 7m, 73.17m);
        var deOtraEmpresa = await RegistrarAsync(e, personas, "EMPRESA", 9m, 29.31m);
        await MoverAsync(e, deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(e, deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);
        var fecha = Uri.EscapeDataString(e.Reloj.Ahora.ToString("O", System.Globalization.CultureInfo.InvariantCulture));

        // Apagado de verdad (H4): primero lo que requiere INV.
        await ModulosApagados.DeshabilitarAsync(e, "tal", "com", "inv");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'inv' AND habilitado = 0"));

        foreach (var ruta in Lecturas(propios, fecha))
        {
            var leida = await e.ObtenerAsync(ruta, lector);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        // Las listas traen lo propio y nada de otra sucursal ni de otra empresa.
        foreach (var (lista, propio, ajenos) in new (string, string, Func<Registros, string>)[]
        {
            ("/api/v1/inv/ajustes", propios.Ajuste, r => r.Ajuste),
            ("/api/v1/inv/almacenes", propios.Almacen, r => r.Almacen),
            ("/api/v1/inv/conteos", propios.Conteo, r => r.Conteo),
            ("/api/v1/inv/reservas?estado=liberada", propios.Reserva, r => r.Reserva),
            ("/api/v1/inv/saldos", propios.Almacen, r => r.Almacen),
            ("/api/v1/inv/traspasos", propios.Traspaso, r => r.Traspaso),
            ("/api/v1/inv/ubicaciones", propios.Ubicacion, r => r.Ubicacion),
            ($"/api/v1/inv/valuacion?fecha={fecha}", propios.Almacen, r => r.Almacen),
        })
        {
            var texto = (await e.ObtenerAsync(lista, lector)).Texto;
            Assert.True(texto.Contains(propio, StringComparison.Ordinal), $"{lista}: {texto}");
            foreach (var ajeno in new[] { ajenos(deOtraSucursal), ajenos(deOtraEmpresa) })
            {
                Assert.False(texto.Contains(ajeno, StringComparison.Ordinal), $"{lista} muestra {ajeno}: {texto}");
            }
        }

        // La existencia valuada suma solo lo de la sucursal de la sesión.
        var valuada = await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={fecha}", lector);
        Assert.Equal(1, valuada.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(57.05m, valuada.Cuerpo.GetProperty("valorTotal").GetDecimal());

        // El detalle ajeno (y el kardex de un almacén ajeno) es 404.
        foreach (var r in new[] { deOtraSucursal, deOtraEmpresa })
        {
            foreach (var ruta in new[]
            {
                $"/api/v1/inv/ajustes/{r.Ajuste}", $"/api/v1/inv/almacenes/{r.Almacen}", $"/api/v1/inv/conteos/{r.Conteo}",
                $"/api/v1/inv/movimientos?conceptoId={r.Producto}&almacenId={r.Almacen}", $"/api/v1/inv/movimientos/{r.Movimiento}",
                $"/api/v1/inv/reservas/{r.Reserva}", $"/api/v1/inv/traspasos/{r.Traspaso}",
            })
            {
                var ajena = await e.ObtenerAsync(ruta, lector);
                Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{ruta}: {ajena.Numero} {ajena.Texto}");
            }
        }

        // Las 8 lecturas «No» (la 7.ª, `/existencia-red`, IT-452: nace sin marca; la 8.ª, `/sucursales-red`, IT-463: también) y las 25 escrituras (la 25.ª, recibir en red, IT-459) siguen negadas, aunque compartan permiso con una lectura marcada (H1).
        Assert.Equal(39, await ModulosApagados.ExigirRutasNegadasAsync(e, lector, "inv"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_las_rutas_marcadas_de_INV_son_exactamente_las_quince_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/inv/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
