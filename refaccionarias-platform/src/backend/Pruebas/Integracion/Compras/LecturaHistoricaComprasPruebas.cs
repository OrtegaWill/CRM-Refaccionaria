using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// Lecturas históricas de COM con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-271).
/// Las 9 rutas «Sí» de <c>docs/borradores/rutas-lectura-modulo-apagado.md</c> responden con su permiso y no sin él, sin mostrar lo de otra
/// sucursal ni de otra empresa; todo lo demás de COM sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de COM (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/com/compras",
        "/api/v1/com/compras/{id:guid}",
        "/api/v1/com/compras/{id:guid}/recepciones",
        "/api/v1/com/costos-historial",
        "/api/v1/com/devoluciones",
        "/api/v1/com/devoluciones/{id:guid}",
        "/api/v1/com/productos-proveedor",
        "/api/v1/com/productos-proveedor/{id:guid}",
        "/api/v1/com/recepciones/{id:guid}",
    ];

    private sealed record Registros(string Compra, string Recepcion, string Devolucion, string Producto);

    /// <summary>Un juego completo: producto por proveedor, compra recibida y una devolución.</summary>
    private static async Task<Registros> RegistrarAsync(MarcoDeCompras m, string clave, string proveedor, decimal costo)
    {
        var producto = await m.E.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = proveedor, conceptoId = m.Producto, codigoProveedor = clave });
        Assert.True(producto.Estado == HttpStatusCode.Created, producto.Texto);
        var recibida = await m.RecibidaAsync(5m, costo, "FAC-" + clave);
        var devuelta = await m.DevolverOkAsync(recibida.Recepcion, recibida.RecepcionLinea, 1m);
        return new Registros(recibida.Compra, recibida.Recepcion, devuelta.Propiedad("id")!, producto.Propiedad("id")!);
    }

    /// <summary>Pasa los documentos de un juego a otra empresa o sucursal; el producto por proveedor es de la empresa, no de la sucursal.</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, Registros r, Guid empresa, Guid sucursal)
    {
        var destino = $"empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}')";
        var recepciones = $"SELECT id FROM com_recepcion WHERE compra_id = UUID_TO_BIN('{r.Compra}')";
        foreach (var (tabla, condicion) in new[]
        {
            ("com_costo_historial", $"recepcion_linea_id IN (SELECT id FROM com_recepcion_linea WHERE recepcion_id IN ({recepciones}))"),
            ("com_devolucion_linea", $"devolucion_id = UUID_TO_BIN('{r.Devolucion}')"),
            ("com_devolucion", $"id = UUID_TO_BIN('{r.Devolucion}')"),
            ("com_recepcion_linea", $"recepcion_id IN ({recepciones})"),
            ("com_recepcion", $"compra_id = UUID_TO_BIN('{r.Compra}')"),
            ("com_compra_linea", $"compra_id = UUID_TO_BIN('{r.Compra}')"),
            ("com_compra", $"id = UUID_TO_BIN('{r.Compra}')"),
        })
        {
            await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET {destino} WHERE {condicion}; SET foreign_key_checks = 1");
        }

        if (empresa != EscenarioDeSesion.EmpresaId)
        {
            await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE com_producto_proveedor SET empresa_id = UUID_TO_BIN('{empresa}') WHERE id = UUID_TO_BIN('{r.Producto}'); SET foreign_key_checks = 1");
        }
    }

    private static string[] Lecturas(Registros r) =>
    [
        "/api/v1/com/compras",
        $"/api/v1/com/compras/{r.Compra}",
        $"/api/v1/com/compras/{r.Compra}/recepciones",
        "/api/v1/com/costos-historial",
        "/api/v1/com/devoluciones",
        $"/api/v1/com/devoluciones/{r.Devolucion}",
        "/api/v1/com/productos-proveedor",
        $"/api/v1/com/productos-proveedor/{r.Producto}",
        $"/api/v1/com/recepciones/{r.Recepcion}",
    ];

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_COM_apagado_las_nueve_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_ajenos()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();

        var propios = await RegistrarAsync(m, "PROPIO", m.Proveedor, 11.41m);
        var deOtraSucursal = await RegistrarAsync(m, "SUCURSAL", await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Dos", "ABC020202XX2", ["proveedor"]), 73.17m);
        var deOtraEmpresa = await RegistrarAsync(m, "EMPRESA", await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Tres", "ABC030303XX3", ["proveedor"]), 29.31m);
        await MoverAsync(e, deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(e, deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        // Apagado de verdad (H4): primero lo que requiere COM.
        await ModulosApagados.DeshabilitarAsync(e, "tal", "com");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'com' AND habilitado = 0"));

        foreach (var ruta in Lecturas(propios))
        {
            var leida = await e.ObtenerAsync(ruta, m.Admin);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        // Las listas traen lo propio y nada de otra sucursal ni de otra empresa.
        foreach (var (lista, propio, ajenos) in new (string, string, string[])[]
        {
            ("/api/v1/com/compras", propios.Compra, [deOtraSucursal.Compra, deOtraEmpresa.Compra]),
            ($"/api/v1/com/compras/{propios.Compra}/recepciones", propios.Recepcion, [deOtraSucursal.Recepcion, deOtraEmpresa.Recepcion]),
            ("/api/v1/com/costos-historial", propios.Recepcion, [deOtraSucursal.Recepcion, deOtraEmpresa.Recepcion]),
            ("/api/v1/com/devoluciones", propios.Devolucion, [deOtraSucursal.Devolucion, deOtraEmpresa.Devolucion]),
            ("/api/v1/com/productos-proveedor", propios.Producto, [deOtraEmpresa.Producto]),
        })
        {
            var texto = (await e.ObtenerAsync(lista, m.Admin)).Texto;
            Assert.True(texto.Contains(propio, StringComparison.Ordinal), $"{lista}: {texto}");
            foreach (var ajeno in ajenos)
            {
                Assert.False(texto.Contains(ajeno, StringComparison.Ordinal), $"{lista} muestra {ajeno}: {texto}");
            }
        }

        // El detalle ajeno es 404.
        string[] rutasAjenas =
        [
            .. new[] { deOtraSucursal, deOtraEmpresa }.SelectMany(r => new[]
            {
                $"/api/v1/com/compras/{r.Compra}", $"/api/v1/com/compras/{r.Compra}/recepciones", $"/api/v1/com/recepciones/{r.Recepcion}", $"/api/v1/com/devoluciones/{r.Devolucion}",
            }),
            $"/api/v1/com/productos-proveedor/{deOtraEmpresa.Producto}",
        ];
        foreach (var ruta in rutasAjenas)
        {
            var ajena = await e.ObtenerAsync(ruta, m.Admin);
            Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{ruta}: {ajena.Numero} {ajena.Texto}");
        }

        // La sugerencia de compra y las 9 escrituras siguen negadas, aunque compartan permiso con una lectura marcada (H1). Más las 6 rutas de requisición (IT-395, SPEC-COM-002 §5.1):
        // sus 2 lecturas no están entre las nueve aprobadas de DEC-212 (la lista aprobada no crece sin decisión), así que con COM apagado también se niegan: 10 + 6 = 16. Más las 5 rutas de cotización
        // de proveedor (IT-400, SPEC-COM-002 §5.2: alta, lista, detalle, comparación y descartar), por la misma razón: 16 + 5 = 21. Más las 8 rutas de orden de compra (IT-404, SPEC-COM-002 §5.3: lista, detalle, alta,
        // cambio, confirmar, enviar, cancelar y cerrar), que tampoco están entre las nueve: 21 + 8 + 5 (documentos del proveedor y la lista de recepciones sin documento, IT-408) = 34.
        Assert.Equal(34, await ModulosApagados.ExigirRutasNegadasAsync(e, m.Admin, "com"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_las_rutas_marcadas_de_COM_son_exactamente_las_nueve_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/com/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
