using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Automotriz;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-659 (SPEC-SYN-002 §7.3, §8.3 y §8.4; BR-CORE-001): el central aplica los eventos <c>com.*</c>. Hace de central la misma base, vaciadas las tablas de COM que viajan: terceros,
/// productos, usuarios y empresas ya están, como en el central cuando llega una sucursal. Opera en las dos sucursales de la empresa. La última prueba usa el anfitrión central real con
/// una sucursal enlazada. Nombres de eventos y de campos, literales propios (L4). Datos ficticios; importes con centavos distintivos.
/// </summary>
public sealed class AplicacionDeComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
    [
        "com_documento_proveedor_origen", "com_documento_proveedor", "com_devolucion_linea", "com_devolucion", "com_costo_historial", "com_recepcion_linea", "com_recepcion",
        "com_orden_linea", "com_orden", "com_compra_linea", "com_compra", "com_cotizacion_proveedor_linea", "com_cotizacion_proveedor", "com_requisicion_linea", "com_requisicion",
    ];

    private static readonly string[] TiposDeCompras =
    [
        "com.compra.registrada", "com.compra.actualizada", "com.compra.cancelada", "com.compra.cerrada", "com.recepcion.registrada", "com.recepcion.corregida", "com.devolucion.registrada",
        "com.requisicion.registrada", "com.requisicion.actualizada", "com.requisicion.cancelada", "com.requisicion.rechazada", "com.cotizacion_proveedor.registrada",
        "com.cotizacion_proveedor.descartada", "com.orden.registrada", "com.orden.actualizada", "com.orden.autorizada", "com.orden.enviada", "com.orden.cancelada", "com.orden.cerrada",
        "com.documento_proveedor.registrado", "com.documento_proveedor.cancelado",
    ];

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filas = new List<string>();
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }

            foto[tabla] = filas;
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'com.%' "
            + $"ORDER BY sucursal_id <> UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static Task<IReadOnlyList<ReferenciaDeEvento>> ClavesAsync(EscenarioDeSesion e, SobreDeEvento sobre) =>
        e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).Claves(sobre)));

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static Guid Campo(SobreDeEvento s, string nombre) => Guid.Parse((string)JsonNode.Parse(s.Datos)![nombre]!);

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static string Nuevo() => Guid.CreateVersion7().ToString();

    private sealed record Operado(MarcoDeCompras C, Recibida Directa, string Compra, string Orden, string Factura) : IDisposable
    {
        public EscenarioDeSesion E => C.E;

        public void Dispose() => C.E.Dispose();
    }

    /// <summary>
    /// En la sucursal: una requisición cambiada (reemplaza su línea), una cotización vigente y otra descartada, una orden enviada (su compra), recibida en parte y cerrada, otra
    /// cancelada; una compra directa recibida, corregida y devuelta en parte; otra cambiada y cancelada; una factura cancelada y otra vigente, y una nota de crédito. En la segunda
    /// sucursal: una compra y su recepción.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        string[] permisos =
        [
            PermisosDeCompras.CompraRegistrar, PermisosDeCatalogo.CostoConsultar, PermisosDeCompras.CompraAutorizar, PermisosDeCompras.RecepcionRegistrar,
            PermisosDeCompras.RequisicionRegistrar, PermisosDeCompras.DocumentoProveedorRegistrar,
        ];
        var comprador = await e.ConPermisosAsync("comprador659", permisos);
        await e.SerieAsync(c.Admin, "com.orden");
        Ok(await e.PublicarAsync("/api/v1/core/series", c.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 }), HttpStatusCode.Created);
        async Task<string> MotivoAsync(string clave, string tipo)
        {
            var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", c.Admin, new { clave, descripcion = "Motivo " + clave, tipo });
            Ok(r, HttpStatusCode.Created);
            return r.Propiedad("id")!;
        }

        var cancelarOrden = await MotivoAsync("CAN", "cancelacionOrden");
        var cerrarOrden = await MotivoAsync("CIE", "cierreOrden");
        var cancelarDocumento = await MotivoAsync("CDP", "cancelacionDocumentoProveedor");
        Task<RespuestaHttp> Post(string ruta, object cuerpo) => e.ConClaveAsync(HttpMethod.Post, ruta, comprador, cuerpo, Guid.NewGuid().ToString());
        async Task<int> VersionAsync(string ruta) => (await e.ObtenerAsync(ruta, comprador)).Cuerpo.GetProperty("version").GetInt32();

        // Requisición: alta y cambio que reemplaza su línea.
        var requisicion = Nuevo();
        var linea = Nuevo();
        Ok(await Post("/api/v1/com/requisiciones", new { requisicionId = requisicion, lineas = new[] { new { lineaId = Nuevo(), conceptoId = c.Producto, cantidad = 10m } } }), HttpStatusCode.Created);
        Ok(await e.ReemplazarAsync(
            $"/api/v1/com/requisiciones/{requisicion}", comprador, new { area = "Mostrador", lineas = new[] { new { lineaId = linea, conceptoId = c.Producto, cantidad = 8m } }, version = 1 }));

        // Cotizaciones: una vigente y otra descartada.
        object Cotizacion(string id, decimal costo) => new
        {
            cotizacionId = id,
            proveedorId = c.Proveedor,
            requisicionId = requisicion,
            referenciaProveedor = "COT-659",
            fecha = "2026-12-01",
            vigenteHasta = "2099-01-01",
            plazoEntregaDias = 3,
            lineas = new[] { new { lineaId = Nuevo(), conceptoId = c.Producto, cantidad = 8m, costoUnitario = costo, requisicionLineaId = linea } },
        };
        var cotizacion = Nuevo();
        Ok(await Post("/api/v1/com/cotizaciones-proveedor", Cotizacion(cotizacion, 100.37m)), HttpStatusCode.Created);
        var descartada = Nuevo();
        Ok(await Post("/api/v1/com/cotizaciones-proveedor", Cotizacion(descartada, 111.11m)), HttpStatusCode.Created);
        Ok(await Post($"/api/v1/com/cotizaciones-proveedor/{descartada}/descartar", new { version = 1 }));

        // Orden: confirmada, enviada (nace su compra), recibida en parte y cerrada; otra cancelada en borrador.
        object Orden(string id) => new
        {
            ordenId = id,
            proveedorId = c.Proveedor,
            cotizacionId = cotizacion,
            almacenId = c.Almacen,
            fechaEntregaEsperada = "2099-01-15",
            lineas = new[] { new { lineaId = Nuevo(), conceptoId = c.Producto, cantidad = 8m, costoUnitario = 100.37m, requisicionLineaId = linea } },
        };
        var orden = Nuevo();
        Ok(await Post("/api/v1/com/ordenes", Orden(orden)), HttpStatusCode.Created);
        Ok(await Post($"/api/v1/com/ordenes/{orden}/confirmar", new { version = await VersionAsync($"/api/v1/com/ordenes/{orden}") }));
        var enviada = await Post($"/api/v1/com/ordenes/{orden}/enviar", new { version = await VersionAsync($"/api/v1/com/ordenes/{orden}") });
        Ok(enviada);
        var compra = enviada.Propiedad("compraId")!;
        var lineaDeCompra = (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", comprador)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var recepcionDeOrden = Guid.CreateVersion7();
        Ok(await c.RecibirAsync(comprador, compra, MarcoDeCompras.CuerpoDeRecepcion(recepcionDeOrden, lineaDeCompra, 5m), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        Ok(await Post($"/api/v1/com/ordenes/{orden}/cerrar", new { motivoId = cerrarOrden, version = await VersionAsync($"/api/v1/com/ordenes/{orden}") }));
        var cancelada = Nuevo();
        Ok(await Post("/api/v1/com/ordenes", Orden(cancelada)), HttpStatusCode.Created);
        Ok(await Post($"/api/v1/com/ordenes/{cancelada}/cancelar", new { motivoId = cancelarOrden, version = 1 }));

        // Compra directa recibida, corregida y devuelta en parte; otra cambiada y cancelada.
        var directa = await c.RecibidaAsync(6m, 100.37m, "REM-659");
        Ok(await c.CorregirAutorizadaAsync(directa.Recepcion, Guid.CreateVersion7(), directa.RecepcionLinea, 5m, 0m), HttpStatusCode.Created);
        var devolucion = await c.DevolverOkAsync(directa.Recepcion, directa.RecepcionLinea, 2m);
        var (otra, _) = await c.CompraAsync(3m, 77.19m, "REM-6592");
        Ok(await e.ReemplazarAsync($"/api/v1/com/compras/{otra}", c.Admin, new { documentoProveedor = "REM-6593", version = 1 }));
        Ok(await e.PublicarAsync($"/api/v1/com/compras/{otra}/cancelar", c.Admin, new { motivo = "Captura ficticia", version = 2 }));

        // Documentos del proveedor: una factura cancelada y otra vigente sobre la recepción de la orden (5 × 100.37), y una nota de crédito por la devolución (2 × 100.37).
        object Documento(string id, string tipo, string folio, decimal subtotal, string origenTipo, string origen) => new
        {
            documentoId = id,
            tipo,
            proveedorId = c.Proveedor,
            folioProveedor = folio,
            fechaDocumento = "2026-01-10",
            vence = tipo == "factura" ? "2026-02-09" : null,
            subtotal,
            impuestos = 16.07m,
            origenes = new[] { new { tipo = origenTipo, id = origen } },
        };
        var primera = Nuevo();
        Ok(await Post("/api/v1/com/documentos-proveedor", Documento(primera, "factura", "F-6591", 501.85m, "com.recepcion", recepcionDeOrden.ToString())), HttpStatusCode.Created);
        Ok(await Post($"/api/v1/com/documentos-proveedor/{primera}/cancelar", new { motivoId = cancelarDocumento, version = 1 }));
        var factura = Nuevo();
        Ok(await Post("/api/v1/com/documentos-proveedor", Documento(factura, "factura", "F-6592", 501.85m, "com.recepcion", recepcionDeOrden.ToString())), HttpStatusCode.Created);
        Ok(await Post("/api/v1/com/documentos-proveedor", Documento(Nuevo(), "notaCredito", "NC-659", 200.74m, "com.devolucion", devolucion.Propiedad("id")!)), HttpStatusCode.Created);

        // La segunda sucursal: su almacén, sus series, su compra y su recepción.
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte659", [.. MarcoDeCompras.PermisosDeCom.Concat(EscenarioInventarios.Todos).Append(PermisosDeCatalogo.CostoConsultar).Distinct()]);
        foreach (var (tipo, prefijo) in new[] { ("com.compra", "N2C-"), ("com.recepcion", "N2R-") })
        {
            Ok(await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/core/series", norte, new { tipoDocumento = tipo, prefijo, siguiente = 1, longitud = 5 }), HttpStatusCode.Created);
        }

        var almacen = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", norte, new { clave = "NORTE", nombre = "Almacén norte", tipo = "vendible" });
        Ok(almacen, HttpStatusCode.Created);
        var compraNorte = Nuevo();
        var lineaNorte = Nuevo();
        Ok(await e.DesdeLaSegundaAsync(
            HttpMethod.Post, "/api/v1/com/compras", norte,
            new { compraId = compraNorte, proveedorId = c.Proveedor, documentoProveedor = "REM-N659", almacenId = almacen.Propiedad("id"), lineas = new[] { MarcoDeCompras.LineaDeCompra(Guid.Parse(lineaNorte), c.Producto, 2m, 88.41m) } }),
            HttpStatusCode.Created);
        Ok(await e.DesdeLaSegundaAsync(HttpMethod.Post, $"/api/v1/com/compras/{compraNorte}/recepciones", norte, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaNorte, 2m)), HttpStatusCode.Created);
        return new Operado(c, directa, compra, orden, factura);
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_central_copia_compras_de_dos_sucursales_y_aplicar_dos_veces_o_al_reves_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Empty(new[]
        {
            "com.compra.actualizada", "com.compra.cancelada", "com.recepcion.registrada", "com.recepcion.corregida", "com.devolucion.registrada", "com.requisicion.actualizada",
            "com.cotizacion_proveedor.descartada", "com.orden.enviada", "com.orden.cerrada", "com.orden.cancelada", "com.documento_proveedor.cancelado",
        }.Except(sobres.Select(s => s.Tipo)));
        Assert.Contains(sobres, s => s.SucursalId == EscenarioDeSesion.OtraSucursalId);
        Assert.All(sobres, s => Assert.NotNull(JsonNode.Parse(s.Datos)!["filas"]));
        Assert.All(foto.Values, filas => Assert.NotEmpty(filas));

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        // Mutación 1: todo aplicado, sin recalcular; la recepción y la devolución completas, con sus líneas y su historial (corregido).
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("com_costo_historial", $"recepcion_linea_id = {Gu(o.Directa.RecepcionLinea)} AND corregido = 1"));
        Assert.Equal(1, await e.ContarAsync("com_orden", $"id = {Gu(o.Orden)} AND estado = 'cerrada'"));
        Assert.Equal(1, await e.ContarAsync("com_requisicion_linea"));

        // Mutación 2: todo otra vez, y en orden inverso (las fotos viejas llegan después): no duplica líneas ni recepciones ni regresa un estado.
        foreach (var sobre in sobres.Concat(Enumerable.Reverse(sobres)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_otra_empresa_u_otra_sucursal_no_se_toca_y_sin_filas_solo_comprueba()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var recepcion = sobres.First(s => s.Tipo == "com.recepcion.registrada" && Campo(s, "recepcionId") == Guid.Parse(o.Directa.Recepcion));
        var compra = sobres.First(s => s.Tipo == "com.compra.registrada" && Campo(s, "compraId") == Guid.Parse(o.Directa.Compra));
        await VaciarAsync(e);

        // D1: la recepción espera a su compra (el evento completo la trae; aquí se quita); un proveedor que no llegó, también. No queda nada escrito.
        var sinCompra = Con(recepcion, c =>
        {
            c["filas"]!.AsObject().Remove("com_compra");
            c["filas"]!.AsObject().Remove("com_compra_linea");
        });
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("com.compra", Guid.Parse(o.Directa.Compra))), Par(await AplicarAsync(e, sinCompra)));
        var otroProveedor = Guid.CreateVersion7();
        var sinProveedor = Con(compra, c => c["filas"]!["com_compra"]![0]!["proveedor_id"] = otroProveedor.ToString());
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("ter.tercero", otroProveedor)), Par(await AplicarAsync(e, sinProveedor)));
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // Sin filas (publicado antes de IT-659): falta hasta que llega el documento, y entonces no escribe nada más.
        var sinFilas = Con(recepcion, c => c.AsObject().Remove("filas"));
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("com.recepcion", Guid.Parse(o.Directa.Recepcion))), Par(await AplicarAsync(e, sinFilas)));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);
        await AplicadoAsync(e, sinFilas);

        // Mutación 3: con otra empresa nada se toca ni se escribe; una fila de la sucursal con el sobre de la otra, tampoco.
        foreach (var sobre in sobres)
        {
            var r = await AplicarAsync(e, sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
            Assert.True(r.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {r.Tipo} {r.Detalle}");
            var deOtra = await AplicarAsync(e, sobre with { SucursalId = sobre.SucursalId == EscenarioDeSesion.SucursalId ? EscenarioDeSesion.OtraSucursalId : EscenarioDeSesion.SucursalId });
            Assert.True(deOtra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {deOtra.Tipo} {deOtra.Detalle}");
        }

        // Una recepción nueva de la segunda sucursal sobre la compra de la primera: la compra es ajena.
        var ajena = Con(recepcion, c =>
        {
            var filas = c["filas"]!.AsObject();
            filas.Remove("com_compra");
            filas.Remove("com_compra_linea");
            filas.Remove("com_costo_historial");
            var r = filas["com_recepcion"]![0]!;
            r["id"] = Nuevo();
            r["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            r["folio"] = "N2R-99999";
            foreach (var l in filas["com_recepcion_linea"]!.AsArray())
            {
                l!["id"] = Nuevo();
                l["recepcion_id"] = r["id"]!.GetValue<string>();
                l["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            }
        }) with
        { SucursalId = EscenarioDeSesion.OtraSucursalId };
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, ajena)).Tipo);
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_4_el_producto_proveedor_de_otra_sucursal_no_choca_y_el_folio_del_proveedor_repetido_va_a_revision()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);

        // La segunda sucursal da de alta su propio producto por proveedor (sin evento): su compra llega y la línea no lo cita.
        var registrada = sobres.First(s => s.Tipo == "com.compra.registrada" && Campo(s, "compraId") == Guid.Parse(o.Directa.Compra));
        var compraNorte = Guid.CreateVersion7();
        var lineaNorte = Guid.CreateVersion7();
        var deNorte = Con(registrada, c =>
        {
            var filas = c["filas"]!;
            var compra = filas["com_compra"]![0]!;
            compra["id"] = compraNorte.ToString();
            compra["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            compra["folio"] = "N2C-99999";
            var l = filas["com_compra_linea"]![0]!;
            l["id"] = lineaNorte.ToString();
            l["compra_id"] = compraNorte.ToString();
            l["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            l["producto_proveedor_id"] = Nuevo();
        }) with
        { SucursalId = EscenarioDeSesion.OtraSucursalId };
        await AplicadoAsync(e, deNorte);
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"id = {Gu(lineaNorte)} AND producto_proveedor_id IS NULL"));
        await e.EjecutarAsync($"DELETE FROM com_compra_linea WHERE id = {Gu(lineaNorte)}; DELETE FROM com_compra WHERE id = {Gu(compraNorte)}");

        // La factura F-6592 registrada también en la segunda sucursal (otro identificador): el folio vigente es de la empresa, revisión sin escribir.
        var factura = sobres.First(s => s.Tipo == "com.documento_proveedor.registrado" && Campo(s, "documentoId") == Guid.Parse(o.Factura));
        var repetida = Con(factura, c =>
        {
            var filas = c["filas"]!;
            var d = filas["com_documento_proveedor"]![0]!;
            d["id"] = Nuevo();
            d["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            var origen = filas["com_documento_proveedor_origen"]![0]!;
            origen["id"] = Nuevo();
            origen["documento_id"] = d["id"]!.GetValue<string>();
            origen["origen_id"] = Nuevo();
            origen["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
        }) with
        { SucursalId = EscenarioDeSesion.OtraSucursalId };
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, repetida)).Tipo);
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_claves_proveedor_compra_y_orden()
    {
        using var o = await OperarAsync();
        var sobres = await BandejaAsync(o.E);
        var proveedor = new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.C.Proveedor));
        var recepcion = sobres.First(s => s.Tipo == "com.recepcion.registrada" && Campo(s, "recepcionId") == Guid.Parse(o.Directa.Recepcion));
        var claves = await ClavesAsync(o.E, recepcion);
        Assert.Equal(proveedor, claves[0]);
        Assert.Contains(new ReferenciaDeEvento("com.compra", Guid.Parse(o.Directa.Compra)), claves);
        Assert.Contains(new ReferenciaDeEvento("com.recepcion", Guid.Parse(o.Directa.Recepcion)), claves);
        var enviada = await ClavesAsync(o.E, sobres.First(s => s.Tipo == "com.orden.enviada"));
        Assert.Contains(new ReferenciaDeEvento("com.orden", Guid.Parse(o.Orden)), enviada);
        Assert.Contains(new ReferenciaDeEvento("com.compra", Guid.Parse(o.Compra)), enviada);
        var deLaOrden = await ClavesAsync(o.E, sobres.First(s => s.Tipo == "com.compra.registrada" && Campo(s, "compraId") == Guid.Parse(o.Compra)));
        Assert.Contains(new ReferenciaDeEvento("com.orden", Guid.Parse(o.Orden)), deLaOrden);
        Assert.Empty(await ClavesAsync(o.E, recepcion with { Datos = "no es json" }));
    }

    /// <summary>
    /// Mutación 4, con el anfitrión central real y una sucursal enlazada: la recepción (con su entrada de inventario en la misma operación) se aplica y la venta posterior del mismo
    /// producto no queda detenida. Sin el aplicador de COM, la recepción iría a revisión y la venta quedaría detrás.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_anfitrion_central_real_aplica_la_recepcion_y_la_venta_posterior_del_producto_no_queda_detenida()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, sucursal: EscenarioInventarios.Ajustes);
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
            Assert.All(TiposDeCompras, t => Assert.Contains(aplicadores, a => a.Tipos.Contains(t, StringComparer.Ordinal)));
        }

        var s = e.Sucursal;

        // Antes del enlace: tienda, proveedor y producto (con el enlace vigente CAT no deja escribir; se aparta mientras tanto).
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var tienda = await s.TiendaAsync();
        var compras = await s.ConPermisosAsync("compras659", [.. MarcoDeCompras.PermisosDeCom, .. EscenarioTerceros.Todos, PermisosDeCatalogo.CostoConsultar]);
        await s.SerieAsync(tienda.Admin, "com.compra");
        await s.SerieAsync(tienda.Admin, "com.recepcion");
        var proveedor = await s.TerceroOkAsync(compras, "Proveedor Ficticio 659", "ABC010101XX1", ["proveedor"]);
        var producto = await s.ProductoAsync(tienda, "COM-659", 150m);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");
        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);

        // Después del enlace: la compra, su recepción (entra al inventario) y una venta del producto recibido.
        var compra = Nuevo();
        var linea = Guid.CreateVersion7();
        Ok(await s.ConClaveAsync(
            HttpMethod.Post, "/api/v1/com/compras", compras,
            new { compraId = compra, proveedorId = proveedor, documentoProveedor = "REM-659", almacenId = tienda.Almacen, lineas = new[] { MarcoDeCompras.LineaDeCompra(linea, producto, 4m, 90.37m) } },
            Guid.NewGuid().ToString()), HttpStatusCode.Created);
        Ok(await s.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", compras, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea.ToString(), 4m), Guid.NewGuid().ToString()),
            HttpStatusCode.Created);
        Ok(await s.VenderAsync(tienda.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(producto, 1m)], 150m), HttpStatusCode.Created);

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado <> 'aplicado'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision WHERE estado <> 'cerrada'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM com_recepcion", "SELECT COUNT(*) FROM com_recepcion_linea", "SELECT COUNT(*) FROM com_costo_historial",
            "SELECT CAST(SUM(sentido * cantidad) * 100 AS SIGNED) FROM inv_movimiento", "SELECT COUNT(*) FROM inv_movimiento",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }
    }

    private static (TipoDeAplicacion, ReferenciaDeEvento) Par(ResultadoDeAplicacion r) => (r.Tipo, r.Referencia!);
}
