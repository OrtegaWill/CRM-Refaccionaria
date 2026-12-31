using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compras.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// Aislamiento de las lecturas de COM (requisiciones, órdenes, cotizaciones, documentos del proveedor, recepciones, compras, devoluciones, sugerencia, costos y productos por proveedor) con recursos reales de
/// OTRA SUCURSAL y de OTRA EMPRESA (BR-CORE-001, BR-CORE-002; IT-1090). Cada variante prueba un solo filtro: la de empresa deja la sucursal de la sesión en las filas ajenas. El producto por proveedor es de
/// la empresa (<c>ProductosProveedor.cs</c> filtra solo por <c>empresa_id</c>), así que en «otra_sucursal» sigue visible a propósito. Ninguna de estas rutas filtra por persona (<c>git grep UsuarioId</c> en sus
/// archivos solo da escrituras). Datos ficticios.
/// </summary>
public sealed class LecturasDeComprasAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Juego(
        string Proveedor, string Requisicion, string RequisicionLinea, string Cotizacion, string Orden, string C1, string R1, string D1, string C2, string R2, string Documento, string C3,
        string ProductoProveedor, string Etiqueta);

    private sealed record Mundo(MarcoDeCompras M, string Operador, Juego Propio, Juego Ajeno)
    {
        public EscenarioDeSesion E => M.E;
    }

    private static async Task<string> RegistrarAsync(MarcoDeCompras m, string ruta, string token, object cuerpo)
    {
        var r = await m.E.ConClaveAsync(HttpMethod.Post, ruta, token, cuerpo, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, $"{ruta}: {r.Numero} {r.Texto}");
        return r.Propiedad("id")!;
    }

    private static async Task<(string Compra, string Linea)> CompraAsync(MarcoDeCompras m, string proveedor, string documento, decimal cantidad, decimal costo)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var r = await m.E.PublicarAsync(
            "/api/v1/com/compras", m.Admin,
            new { compraId = id, proveedorId = proveedor, documentoProveedor = documento, almacenId = m.Almacen, lineas = new[] { MarcoDeCompras.LineaDeCompra(linea, m.Producto, cantidad, costo) } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id.ToString(), linea.ToString());
    }

    private static async Task<(string Recepcion, string Linea)> RecibirAsync(MarcoDeCompras m, string compra, string compraLinea, decimal cantidad)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var r = await m.RecibirAsync(m.Admin, compra, new { recepcionId = id, lineas = new[] { new { recepcionLineaId = linea, compraLineaId = compraLinea, cantidadRecibida = cantidad, cantidadDanada = 0m } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id.ToString(), linea.ToString());
    }

    /// <summary>Un juego completo: requisición, cotización, orden, tres compras (una con recepción y devolución, una con recepción y factura, una sin recibir) y un producto por proveedor.</summary>
    private static async Task<Juego> JuegoAsync(MarcoDeCompras m, string operador, string etiqueta, string proveedor, decimal costo, decimal cantidadSinRecibir)
    {
        var requisicion = Guid.CreateVersion7();
        var requisicionLinea = Guid.CreateVersion7();
        _ = await RegistrarAsync(m, "/api/v1/com/requisiciones", operador, new { requisicionId = requisicion, area = "Area " + etiqueta, lineas = new[] { new { lineaId = requisicionLinea, conceptoId = m.Producto, cantidad = 10m } } });
        var cotizacion = Guid.CreateVersion7();
        _ = await RegistrarAsync(
            m, "/api/v1/com/cotizaciones-proveedor", operador,
            new
            {
                cotizacionId = cotizacion,
                proveedorId = proveedor,
                requisicionId = requisicion,
                referenciaProveedor = "COT-" + etiqueta,
                fecha = "2026-12-01",
                vigenteHasta = "2099-12-31",
                plazoEntregaDias = 5,
                lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.Producto, cantidad = 10m, costoUnitario = costo + 30m, requisicionLineaId = requisicionLinea } },
            });
        var orden = Guid.CreateVersion7();
        _ = await RegistrarAsync(
            m, "/api/v1/com/ordenes", operador,
            new { ordenId = orden, proveedorId = proveedor, fechaEntregaEsperada = "2099-01-15", lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.Producto, cantidad = 2m, costoUnitario = costo + 40m } } });

        var (c1, l1) = await CompraAsync(m, proveedor, "FAC-" + etiqueta + "-1", 5m, costo);
        var r1 = await RecibirAsync(m, c1, l1, 5m);
        var d1 = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r1.Recepcion, r1.Linea, 1m, m.Motivo));
        Assert.True(d1.Estado == HttpStatusCode.Created, d1.Texto);
        var (c2, l2) = await CompraAsync(m, proveedor, "FAC-" + etiqueta + "-2", 2m, costo + 1m);
        var r2 = await RecibirAsync(m, c2, l2, 2m);
        var (c3, _) = await CompraAsync(m, proveedor, "FAC-" + etiqueta + "-3", cantidadSinRecibir, costo + 2m);

        var documento = Guid.CreateVersion7();
        _ = await RegistrarAsync(
            m, "/api/v1/com/documentos-proveedor", operador,
            new
            {
                documentoId = documento,
                tipo = "factura",
                proveedorId = proveedor,
                folioProveedor = "F-" + etiqueta,
                fechaDocumento = "2026-01-10",
                vence = "2026-02-09",
                subtotal = 2m * (costo + 1m),
                impuestos = 0m,
                origenes = new[] { new { tipo = "com.recepcion", id = r2.Recepcion } },
            });
        var producto = await RegistrarAsync(m, "/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = proveedor, conceptoId = m.Producto, codigoProveedor = "PP-" + etiqueta });
        return new Juego(proveedor, requisicion.ToString(), requisicionLinea.ToString(), cotizacion.ToString(), orden.ToString(), c1, r1.Recepcion, d1.Propiedad("id")!, c2, r2.Recepcion, documento.ToString(), c3, producto, etiqueta);
    }

    /// <summary>
    /// Sesión en (empresa, sucursal). Propio: costos 11.41, 12.41 y 13.41, 7 piezas sin recibir; ajeno: 73.17, 74.17 y 75.17, 13 sin recibir. Además, el resurtido de INV se activa para el producto.
    /// </summary>
    private async Task<Mundo> CrearAsync()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", m.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.SerieAsync(m.Admin, "com.orden");
        _ = await e.CrearUsuarioConRolAsync(
            "operador",
            [PermisosDeCompras.CompraRegistrar, PermisosDeCompras.RecepcionRegistrar, PermisosDeCompras.DevolucionRegistrar, PermisosDeCompras.RequisicionRegistrar, PermisosDeCompras.DocumentoProveedorRegistrar, PermisosDeCatalogo.CostoConsultar]);
        var operador = await e.TokenDeAsync("operador");
        var umbrales = await e.ReemplazarAsync("/api/v1/inv/productos-almacen", m.Admin, new { conceptoId = m.Producto, almacenId = m.Almacen, maximo = 100m, puntoReorden = 50m });
        Assert.True(umbrales.Estado == HttpStatusCode.OK, umbrales.Texto);
        var proveedor2 = await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Dos", "ABC020202XX2", ["proveedor"]);
        var propio = await JuegoAsync(m, operador, "PROPIO", m.Proveedor, 11.41m, 7m);
        var ajeno = await JuegoAsync(m, operador, "AJENO", proveedor2, 73.17m, 13m);
        return new Mundo(m, operador, propio, ajeno);
    }

    private static string Lista(IEnumerable<string> ids) => string.Join(", ", ids.Select(i => $"UUID_TO_BIN('{i}')"));

    /// <summary>Todas las filas de COM del juego ajeno. El producto por proveedor es de la empresa: solo se mueve cuando cambia la empresa.</summary>
    private static (string Tabla, string Condicion, bool PorSucursal)[] FilasAjenas(Juego j, bool conProducto)
    {
        var compras = Lista([j.C1, j.C2, j.C3]);
        var recepciones = $"SELECT id FROM com_recepcion WHERE compra_id IN ({compras})";
        var lineasDeRecepcion = $"SELECT id FROM com_recepcion_linea WHERE recepcion_id IN ({recepciones})";
        var devoluciones = $"SELECT id FROM com_devolucion WHERE recepcion_id IN ({recepciones})";
        var filas = new List<(string, string, bool)>
        {
            ("com_requisicion", $"id = UUID_TO_BIN('{j.Requisicion}')", true), ("com_requisicion_linea", $"requisicion_id = UUID_TO_BIN('{j.Requisicion}')", true),
            ("com_cotizacion_proveedor", $"id = UUID_TO_BIN('{j.Cotizacion}')", true), ("com_cotizacion_proveedor_linea", $"cotizacion_id = UUID_TO_BIN('{j.Cotizacion}')", true),
            ("com_orden", $"id = UUID_TO_BIN('{j.Orden}')", true), ("com_orden_linea", $"orden_id = UUID_TO_BIN('{j.Orden}')", true),
            ("com_compra", $"id IN ({compras})", true), ("com_compra_linea", $"compra_id IN ({compras})", true),
            ("com_recepcion", $"compra_id IN ({compras})", true), ("com_recepcion_linea", $"recepcion_id IN ({recepciones})", true),
            ("com_costo_historial", $"recepcion_linea_id IN ({lineasDeRecepcion})", true),
            ("com_devolucion", $"recepcion_id IN ({recepciones})", true), ("com_devolucion_linea", $"devolucion_id IN ({devoluciones})", true),
            ("com_documento_proveedor", $"id = UUID_TO_BIN('{j.Documento}')", true), ("com_documento_proveedor_origen", $"documento_id = UUID_TO_BIN('{j.Documento}')", true),
        };
        if (conProducto)
        {
            filas.Add(("com_producto_proveedor", $"id = UUID_TO_BIN('{j.ProductoProveedor}')", false));
        }

        return [.. filas];
    }

    private static async Task MoverAsync(EscenarioDeSesion e, Juego j, Guid empresa, Guid sucursal, bool conProducto)
    {
        foreach (var (tabla, condicion, porSucursal) in FilasAjenas(j, conProducto))
        {
            var destino = porSucursal ? $"empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}')" : $"empresa_id = UUID_TO_BIN('{empresa}')";
            await e.EjecutarAsync($"UPDATE {tabla} SET {destino} WHERE {condicion}");
        }
    }

    /// <summary>Lo ajeno existe y quedó de verdad en la empresa y sucursal dadas: sin esto, un 404 o una lista sin el dato no probaría nada.</summary>
    private static async Task ExigirAjenoAsync(EscenarioDeSesion e, Juego j, Guid empresa, Guid sucursal, bool conProducto)
    {
        foreach (var (tabla, condicion, porSucursal) in FilasAjenas(j, conProducto))
        {
            var total = await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {condicion}");
            var destino = porSucursal ? $"empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}')" : $"empresa_id = UUID_TO_BIN('{empresa}')";
            var alla = await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE ({condicion}) AND {destino}");
            Assert.True(total > 0 && alla == total, $"{tabla}: {alla} de {total} filas quedaron ajenas");
        }
    }

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static async Task ExigirSinCambiosAsync(EscenarioDeSesion e, Dictionary<string, long> antes)
    {
        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: las lecturas ajenas no pueden escribir nada: " + string.Join("; ", cambios));
    }

    private static async Task<RespuestaHttp> LeerAsync(Mundo w, string ruta)
    {
        var r = await w.E.ObtenerAsync(ruta, w.Operador);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {r.Numero} {r.Texto}");
        return r;
    }

    /// <summary>La lista trae exactamente <paramref name="total"/> renglones (en <c>total</c> y en <c>datos</c>) y ningún texto de <paramref name="ajenos"/>.</summary>
    private static async Task<RespuestaHttp> ExigirListaAsync(Mundo w, string ruta, int total, params string[] ajenos)
    {
        var r = await LeerAsync(w, ruta);
        Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == total, $"BR-CORE-001 {ruta}: total {r.Texto}");
        Assert.True(r.Cuerpo.GetProperty("datos").GetArrayLength() == total, $"BR-CORE-001 {ruta}: datos {r.Texto}");
        foreach (var ajeno in ajenos)
        {
            Assert.False(r.Texto.Contains(ajeno, StringComparison.OrdinalIgnoreCase), $"BR-CORE-001 {ruta} muestra {ajeno}: {r.Texto}");
        }

        return r;
    }

    /// <summary>404 <c>core.no_existe</c>, con el mismo cuerpo que el de un identificador que no existe.</summary>
    private static async Task ExigirNoExisteAsync(Mundo w, string ruta, string rutaInexistente)
    {
        var r = await w.E.ObtenerAsync(ruta, w.Operador);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {ruta}: {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        var nada = await w.E.ObtenerAsync(rutaInexistente, w.Operador);
        Assert.Equal(HttpStatusCode.NotFound, nada.Estado);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
    }

    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    private static string[] Identificadores(Juego j) => [j.Requisicion, j.Cotizacion, j.Orden, j.C1, j.R1, j.D1, j.C2, j.R2, j.Documento, j.C3];

    [Theory(Timeout = 480_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_las_lecturas_de_compras_no_muestran_nada_de(string variante)
    {
        var w = await CrearAsync();
        using var e = w.E;
        var otraSucursal = variante == "otra_sucursal";
        var empresa = otraSucursal ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.OtraEmpresaId;
        var sucursal = otraSucursal ? EscenarioDeSesion.OtraSucursalId : EscenarioDeSesion.SucursalId;
        var p = w.Propio;
        var a = w.Ajeno;
        var conProducto = !otraSucursal;
        await MoverAsync(e, a, empresa, sucursal, conProducto);
        await ExigirAjenoAsync(e, a, empresa, sucursal, conProducto);
        var antes = await FotoDeTablasAsync(e);
        var ajenos = Identificadores(a);
        var inexistente = Guid.NewGuid();

        // Requisiciones, órdenes y cotizaciones: la lista sin lo ajeno (texto y total) y el detalle 404.
        _ = await ExigirListaAsync(w, "/api/v1/com/requisiciones", 1, [.. ajenos, a.RequisicionLinea, "Area AJENO"]);
        await ExigirNoExisteAsync(w, $"/api/v1/com/requisiciones/{a.Requisicion}", $"/api/v1/com/requisiciones/{inexistente}");
        _ = await ExigirListaAsync(w, "/api/v1/com/ordenes", 1, [.. ajenos, "114.17"]);
        await ExigirNoExisteAsync(w, $"/api/v1/com/ordenes/{a.Orden}", $"/api/v1/com/ordenes/{inexistente}");
        _ = await ExigirListaAsync(w, "/api/v1/com/cotizaciones-proveedor", 1, [.. ajenos, "COT-AJENO", "103.17"]);
        await ExigirNoExisteAsync(w, $"/api/v1/com/cotizaciones-proveedor/{a.Cotizacion}", $"/api/v1/com/cotizaciones-proveedor/{inexistente}");
        await ExigirNoExisteAsync(w, $"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={a.Requisicion}", $"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={inexistente}");
        var comparacion = await LeerAsync(w, $"/api/v1/com/cotizaciones-proveedor/comparacion?conceptoId={w.M.Producto}");
        Assert.True(comparacion.Cuerpo.GetProperty("renglones").GetArrayLength() == 1, $"BR-CORE-001 comparación por concepto: {comparacion.Texto}");
        Assert.False(comparacion.Texto.Contains(a.Cotizacion, StringComparison.OrdinalIgnoreCase), $"BR-CORE-001 comparación por concepto muestra lo ajeno: {comparacion.Texto}");
        Assert.Contains(p.Cotizacion, comparacion.Texto, StringComparison.OrdinalIgnoreCase);

        // Documentos del proveedor y recepciones sin documento.
        _ = await ExigirListaAsync(w, "/api/v1/com/documentos-proveedor", 1, [.. ajenos, "F-AJENO"]);
        await ExigirNoExisteAsync(w, $"/api/v1/com/documentos-proveedor/{a.Documento}", $"/api/v1/com/documentos-proveedor/{inexistente}");
        var sinDocumento = await ExigirListaAsync(w, "/api/v1/com/recepciones?sinDocumento=true", 1, [.. ajenos]);
        Assert.Contains(p.R1, sinDocumento.Texto, StringComparison.OrdinalIgnoreCase);
        _ = await ExigirListaAsync(w, $"/api/v1/com/recepciones?sinDocumento=true&proveedorId={a.Proveedor}", 0, [.. ajenos]);

        // Compras y recepciones: lista (3 propias), detalle, recepciones de la compra y recepción.
        _ = await ExigirListaAsync(w, "/api/v1/com/compras", 3, [.. ajenos, "FAC-AJENO", "73.17"]);
        foreach (var compra in new[] { a.C1, a.C2, a.C3 })
        {
            await ExigirNoExisteAsync(w, $"/api/v1/com/compras/{compra}", $"/api/v1/com/compras/{inexistente}");
            await ExigirNoExisteAsync(w, $"/api/v1/com/compras/{compra}/recepciones", $"/api/v1/com/compras/{inexistente}/recepciones");
        }

        foreach (var recepcion in new[] { a.R1, a.R2 })
        {
            await ExigirNoExisteAsync(w, $"/api/v1/com/recepciones/{recepcion}", $"/api/v1/com/recepciones/{inexistente}");
        }

        // Devoluciones, sugerencia (7 propias por recibir, no 20) y costos.
        _ = await ExigirListaAsync(w, "/api/v1/com/devoluciones", 1, [.. ajenos]);
        await ExigirNoExisteAsync(w, $"/api/v1/com/devoluciones/{a.D1}", $"/api/v1/com/devoluciones/{inexistente}");
        var sugerencia = await ExigirListaAsync(w, "/api/v1/com/sugerencia-compra", 1);
        Assert.True(sugerencia.Cuerpo.GetProperty("datos")[0].GetProperty("pendienteDeRecibir").GetDecimal() == 7m, $"BR-CORE-001 sugerencia: {sugerencia.Texto}");
        _ = await ExigirListaAsync(w, "/api/v1/com/costos-historial", 2, [.. ajenos, "73.17", "74.17"]);

        // Producto por proveedor: es de la empresa. Con otra empresa no se ve; con otra sucursal sigue siendo de la empresa y se ve.
        if (otraSucursal)
        {
            _ = await ExigirListaAsync(w, "/api/v1/com/productos-proveedor", 2);
            Assert.Equal(a.ProductoProveedor, (await LeerAsync(w, $"/api/v1/com/productos-proveedor/{a.ProductoProveedor}")).Propiedad("id"));
        }
        else
        {
            _ = await ExigirListaAsync(w, "/api/v1/com/productos-proveedor", 1, a.ProductoProveedor, "PP-AJENO");
            await ExigirNoExisteAsync(w, $"/api/v1/com/productos-proveedor/{a.ProductoProveedor}", $"/api/v1/com/productos-proveedor/{inexistente}");
        }

        // Las lecturas no escriben (core_idempotencia queda fuera de la foto: el único efecto de una petición es su registro) y lo ajeno sigue ajeno.
        await ExigirSinCambiosAsync(e, antes);
        await ExigirAjenoAsync(e, a, empresa, sucursal, conProducto);

        // Control propio: lo propio responde 200 con su dato.
        Assert.Equal(p.Requisicion, (await LeerAsync(w, $"/api/v1/com/requisiciones/{p.Requisicion}")).Propiedad("id"));
        Assert.Equal(p.Orden, (await LeerAsync(w, $"/api/v1/com/ordenes/{p.Orden}")).Propiedad("id"));
        Assert.Equal(p.Cotizacion, (await LeerAsync(w, $"/api/v1/com/cotizaciones-proveedor/{p.Cotizacion}")).Propiedad("id"));
        Assert.Equal(p.Documento, (await LeerAsync(w, $"/api/v1/com/documentos-proveedor/{p.Documento}")).Propiedad("id"));
        Assert.Equal(p.C1, (await LeerAsync(w, $"/api/v1/com/compras/{p.C1}")).Propiedad("id"));
        Assert.Equal(p.R1, (await LeerAsync(w, $"/api/v1/com/recepciones/{p.R1}")).Propiedad("id"));
        Assert.Equal(p.D1, (await LeerAsync(w, $"/api/v1/com/devoluciones/{p.D1}")).Propiedad("id"));
        _ = await ExigirListaAsync(w, $"/api/v1/com/compras/{p.C1}/recepciones", 1);
        Assert.Equal(p.ProductoProveedor, (await LeerAsync(w, $"/api/v1/com/productos-proveedor/{p.ProductoProveedor}")).Propiedad("id"));
        Assert.Equal(1, (await LeerAsync(w, $"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={p.Requisicion}")).Cuerpo.GetProperty("renglones").GetArrayLength());

        // Control posterior: con todo devuelto a la sesión, las mismas rutas dan 200 con el dato. Así, los 404 y las listas sin él solo los explica el filtro.
        await MoverAsync(e, a, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, conProducto);
        _ = await ExigirListaAsync(w, "/api/v1/com/requisiciones", 2);
        _ = await ExigirListaAsync(w, "/api/v1/com/ordenes", 2);
        _ = await ExigirListaAsync(w, "/api/v1/com/cotizaciones-proveedor", 2);
        _ = await ExigirListaAsync(w, "/api/v1/com/documentos-proveedor", 2);
        _ = await ExigirListaAsync(w, "/api/v1/com/compras", 6);
        _ = await ExigirListaAsync(w, "/api/v1/com/devoluciones", 2);
        _ = await ExigirListaAsync(w, "/api/v1/com/costos-historial", 4);
        _ = await ExigirListaAsync(w, "/api/v1/com/productos-proveedor", 2);
        _ = await ExigirListaAsync(w, "/api/v1/com/recepciones?sinDocumento=true", 2);
        _ = await ExigirListaAsync(w, $"/api/v1/com/recepciones?sinDocumento=true&proveedorId={a.Proveedor}", 1);
        _ = await ExigirListaAsync(w, $"/api/v1/com/compras/{a.C1}/recepciones", 1);
        Assert.Equal(20m, (await ExigirListaAsync(w, "/api/v1/com/sugerencia-compra", 1)).Cuerpo.GetProperty("datos")[0].GetProperty("pendienteDeRecibir").GetDecimal());
        var comparacionCompleta = await LeerAsync(w, $"/api/v1/com/cotizaciones-proveedor/comparacion?conceptoId={w.M.Producto}");
        Assert.Equal(2, comparacionCompleta.Cuerpo.GetProperty("renglones").GetArrayLength());
        _ = await LeerAsync(w, $"/api/v1/com/cotizaciones-proveedor/comparacion?requisicionId={a.Requisicion}");
        Assert.Equal(a.Requisicion, (await LeerAsync(w, $"/api/v1/com/requisiciones/{a.Requisicion}")).Propiedad("id"));
        Assert.Equal(a.Orden, (await LeerAsync(w, $"/api/v1/com/ordenes/{a.Orden}")).Propiedad("id"));
        Assert.Equal(a.Cotizacion, (await LeerAsync(w, $"/api/v1/com/cotizaciones-proveedor/{a.Cotizacion}")).Propiedad("id"));
        Assert.Equal(a.Documento, (await LeerAsync(w, $"/api/v1/com/documentos-proveedor/{a.Documento}")).Propiedad("id"));
        foreach (var compra in new[] { a.C1, a.C2, a.C3 })
        {
            Assert.Equal(compra, (await LeerAsync(w, $"/api/v1/com/compras/{compra}")).Propiedad("id"));
        }

        Assert.Equal(a.R1, (await LeerAsync(w, $"/api/v1/com/recepciones/{a.R1}")).Propiedad("id"));
        Assert.Equal(a.D1, (await LeerAsync(w, $"/api/v1/com/devoluciones/{a.D1}")).Propiedad("id"));
        Assert.Equal(a.ProductoProveedor, (await LeerAsync(w, $"/api/v1/com/productos-proveedor/{a.ProductoProveedor}")).Propiedad("id"));
    }

    /// <summary>
    /// Una compra propia con una recepción parcial cuyas filas son ajenas (el recibido de otra sucursal u otra empresa no cuenta para esta): la sugerencia, las listas y los detalles no lo cuentan
    /// ni lo muestran. Es la única forma de que <c>Sugerencia.cs:68</c> y las sumas de lo recibido de <c>Compras.cs</c> dependan de su filtro de recepción.
    /// </summary>
    [Theory(Timeout = 360_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_lo_recibido_de_una_compra_no_cuenta_si_la_recepcion_es_de(string variante)
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var umbrales = await e.ReemplazarAsync("/api/v1/inv/productos-almacen", m.Admin, new { conceptoId = m.Producto, almacenId = m.Almacen, maximo = 100m, puntoReorden = 50m });
        Assert.True(umbrales.Estado == HttpStatusCode.OK, umbrales.Texto);
        var (compra, linea) = await CompraAsync(m, m.Proveedor, "FAC-S", 10m, 11.41m);
        var recepcion = await RecibirAsync(m, compra, linea, 4m);
        var otraSucursal = variante == "otra_sucursal";
        var empresa = otraSucursal ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.OtraEmpresaId;
        var sucursal = otraSucursal ? EscenarioDeSesion.OtraSucursalId : EscenarioDeSesion.SucursalId;
        var recepciones = $"SELECT id FROM com_recepcion WHERE compra_id = UUID_TO_BIN('{compra}')";
        (string Tabla, string Condicion)[] filas =
        [
            ("com_recepcion", $"compra_id = UUID_TO_BIN('{compra}')"), ("com_recepcion_linea", $"recepcion_id IN ({recepciones})"),
            ("com_costo_historial", $"recepcion_linea_id IN (SELECT id FROM com_recepcion_linea WHERE recepcion_id IN ({recepciones}))"),
        ];
        foreach (var (tabla, condicion) in filas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE {condicion}");
            var total = await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {condicion}");
            var alla = await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE ({condicion}) AND empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}')");
            Assert.True(total > 0 && alla == total, $"{tabla}: {alla} de {total} filas quedaron ajenas");
        }

        var antes = await FotoDeTablasAsync(e);
        var sugerencia = await e.ObtenerAsync("/api/v1/com/sugerencia-compra", m.Admin);
        Assert.True(sugerencia.Estado == HttpStatusCode.OK, sugerencia.Texto);
        Assert.True(sugerencia.Cuerpo.GetProperty("datos")[0].GetProperty("pendienteDeRecibir").GetDecimal() == 10m, $"BR-CORE-001 sugerencia con recepción ajena: {sugerencia.Texto}");
        var detalle = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Admin);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        Assert.True(detalle.Cuerpo.GetProperty("lineas")[0].GetProperty("recibida").GetDecimal() == 0m, $"BR-CORE-001 detalle de compra con recepción ajena: {detalle.Texto}");
        var lista = await e.ObtenerAsync("/api/v1/com/compras", m.Admin);
        Assert.True(lista.Cuerpo.GetProperty("datos")[0].GetProperty("lineas")[0].GetProperty("recibida").GetDecimal() == 0m, $"BR-CORE-001 lista de compras con recepción ajena: {lista.Texto}");
        var deLaCompra = await e.ObtenerAsync($"/api/v1/com/compras/{compra}/recepciones", m.Admin);
        Assert.True(deLaCompra.Estado == HttpStatusCode.OK && deLaCompra.Cuerpo.GetProperty("total").GetInt32() == 0 && deLaCompra.Cuerpo.GetProperty("datos").GetArrayLength() == 0, $"BR-CORE-001 recepciones de la compra: {deLaCompra.Texto}");
        var propia = await e.ObtenerAsync($"/api/v1/com/recepciones/{recepcion.Recepcion}", m.Admin);
        Assert.True(propia.Estado == HttpStatusCode.NotFound && propia.Codigo == "core.no_existe", $"BR-CORE-001 recepción ajena: {propia.Numero} {propia.Texto}");
        var costos = await e.ObtenerAsync("/api/v1/com/costos-historial", m.Admin);
        Assert.True(costos.Estado == HttpStatusCode.OK && costos.Cuerpo.GetProperty("total").GetInt32() == 0, $"BR-CORE-001 costos con recepción ajena: {costos.Texto}");
        await ExigirSinCambiosAsync(e, antes);

        // Control: con la recepción de vuelta en la sesión, quedan 6 por recibir y 4 recibidas.
        foreach (var (tabla, condicion) in filas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') WHERE {condicion}");
        }

        var control = await e.ObtenerAsync("/api/v1/com/sugerencia-compra", m.Admin);
        Assert.Equal(6m, control.Cuerpo.GetProperty("datos")[0].GetProperty("pendienteDeRecibir").GetDecimal());
        var controlDetalle = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Admin);
        Assert.Equal(4m, controlDetalle.Cuerpo.GetProperty("lineas")[0].GetProperty("recibida").GetDecimal());
        Assert.Equal(recepcion.Recepcion, (await e.ObtenerAsync($"/api/v1/com/recepciones/{recepcion.Recepcion}", m.Admin)).Propiedad("id"));
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/costos-historial", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
    }
}
