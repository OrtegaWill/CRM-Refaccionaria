using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// Lecturas históricas de VEN con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-252).
/// Las 9 rutas «Sí» de <c>docs/borradores/rutas-lectura-modulo-apagado.md</c> responden con su permiso y no sin él, sin mostrar lo de otra
/// sucursal ni de otra empresa; todo lo demás de VEN sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaVentasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de VEN (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/ven/anticipos",
        "/api/v1/ven/anticipos/{id:guid}",
        "/api/v1/ven/cotizaciones",
        "/api/v1/ven/cotizaciones/{id:guid}",
        "/api/v1/ven/cotizaciones/{id:guid}/pdf",
        "/api/v1/ven/devoluciones",
        "/api/v1/ven/devoluciones/{id:guid}",
        "/api/v1/ven/documentos",
        "/api/v1/ven/documentos/{id:guid}",
    ];

    private sealed record Registros(string Documento, string Cotizacion, string Anticipo, string Devolucion);

    private static async Task<Registros> RegistrarAsync(MundoDeCorrecciones m, string lector, string producto, string cliente, decimal anticipo)
    {
        // Vende el lector: sin rep.ventas.consultar, la lista de documentos trae solo los propios.
        var documento = EscenarioVentas.NuevoId();
        var vendida = await m.E.CalcularYVenderAsync(lector, documento, [new(producto, 2m)], cliente);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var devolucion = EscenarioVentas.NuevoId();
        var devuelta = await m.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: devolucion);
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);

        var cotizacion = EscenarioVentas.NuevoId();
        var cotizada = await m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", lector,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 2m } }, totalEsperado = 200m },
            null);
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);

        var anticipoId = EscenarioVentas.NuevoId();
        var recibido = await m.E.EnProcesoAsync(
            lector, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(Guid.Parse(anticipoId), Guid.Parse(cliente), null, null, "Prueba", anticipo, null), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Codigo);
        return new Registros(documento, cotizacion, anticipoId, devolucion);
    }

    private static async Task MoverAsync(EscenarioDeSesion e, Registros r, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, id) in new[] { ("ven_documento", r.Documento), ("ven_cotizacion", r.Cotizacion), ("ven_anticipo", r.Anticipo), ("ven_devolucion", r.Devolucion) })
        {
            await e.EjecutarAsync(
                $"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");
        }
    }

    private static string[] Lecturas(Registros r, string cliente) =>
    [
        $"/api/v1/ven/anticipos?clienteId={cliente}",
        $"/api/v1/ven/anticipos/{r.Anticipo}",
        "/api/v1/ven/cotizaciones",
        $"/api/v1/ven/cotizaciones/{r.Cotizacion}",
        $"/api/v1/ven/cotizaciones/{r.Cotizacion}/pdf",
        "/api/v1/ven/devoluciones",
        $"/api/v1/ven/devoluciones/{r.Devolucion}",
        "/api/v1/ven/documentos",
        $"/api/v1/ven/documentos/{r.Documento}",
    ];

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_VEN_apagado_las_nueve_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_ajenos()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        await e.SerieAsync(m.T.Admin, "ven.cotizacion");
        await e.SerieAsync(m.T.Admin, "ven.anticipo");
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var lector = await EscenarioCatalogo.UsuarioAsync(
            e, "lector", [.. EscenarioVentas.Todos, PermisosDeVentas.CotizacionCrear, PermisosDeVentas.AnticipoRecibir, PermisosDeVentas.DevolucionRegistrar]);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var producto = await e.ProductoAsync(m.T, "HIST-1", 100m, existencia: 30m);
        var cliente = await e.ClienteAsync(m.T, "Cliente Histórico Ficticio");
        var propios = await RegistrarAsync(m, lector, producto, cliente, 417.63m);
        var deOtraSucursal = await RegistrarAsync(m, lector, producto, cliente, 61.07m);
        var deOtraEmpresa = await RegistrarAsync(m, lector, producto, cliente, 73.41m);
        await MoverAsync(e, deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(e, deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        // Apagado de verdad (H4): primero lo que requiere VEN.
        await ModulosApagados.DeshabilitarAsync(e, "tal", "fis", "pos", "ven");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'ven' AND habilitado = 0"));

        foreach (var ruta in Lecturas(propios, cliente))
        {
            var leida = await e.ObtenerAsync(ruta, lector);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        // Las listas traen lo propio y nada de otra sucursal ni de otra empresa; el detalle ajeno es 404.
        foreach (var (lista, propio, ajenos) in new[]
        {
            ($"/api/v1/ven/anticipos?clienteId={cliente}", propios.Anticipo, new[] { deOtraSucursal.Anticipo, deOtraEmpresa.Anticipo }),
            ("/api/v1/ven/cotizaciones", propios.Cotizacion, new[] { deOtraSucursal.Cotizacion, deOtraEmpresa.Cotizacion }),
            ("/api/v1/ven/devoluciones", propios.Devolucion, new[] { deOtraSucursal.Devolucion, deOtraEmpresa.Devolucion }),
            ("/api/v1/ven/documentos", propios.Documento, new[] { deOtraSucursal.Documento, deOtraEmpresa.Documento }),
        })
        {
            var texto = (await e.ObtenerAsync(lista, lector)).Texto;
            Assert.True(texto.Contains(propio, StringComparison.Ordinal), $"{lista}: {texto}");
            Assert.All(ajenos, ajeno => Assert.DoesNotContain(ajeno, texto, StringComparison.Ordinal));
        }

        foreach (var ajenos in new[] { deOtraSucursal, deOtraEmpresa })
        {
            foreach (var ruta in new[]
            {
                $"/api/v1/ven/anticipos/{ajenos.Anticipo}", $"/api/v1/ven/cotizaciones/{ajenos.Cotizacion}", $"/api/v1/ven/cotizaciones/{ajenos.Cotizacion}/pdf",
                $"/api/v1/ven/devoluciones/{ajenos.Devolucion}", $"/api/v1/ven/documentos/{ajenos.Documento}",
            })
            {
                var ajena = await e.ObtenerAsync(ruta, lector);
                Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{ruta}: {ajena.Numero} {ajena.Texto}");
            }
        }

        // Todo lo demás de VEN (escrituras, «calcular» y las reglas de descuento) sigue negado, aunque comparta permiso con una lectura (H1).
        Assert.Equal(17, await ModulosApagados.ExigirRutasNegadasAsync(e, lector, "ven")); // 17: GET /ven/consumos-por-unidad (IT-608) no es lectura histórica
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_las_rutas_marcadas_de_VEN_son_exactamente_las_nueve_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/ven/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
