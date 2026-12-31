using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compras.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Taller;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-1043 (ADR-011; SPEC-CORE-002 §6.3; regla dura 11): en cada ruta de dinero de COM, VEN y TAL, la misma clave de idempotencia con otro importe, cantidad o línea da 422
/// <c>core.idempotencia.cuerpo_distinto</c> y no cambia nada: ni una fila de las tablas del módulo, ni folio, ni bandeja de eventos, ni movimiento de inventario. La primera petición es un éxito real.
/// Las rutas de FIS quedan fuera (DEC-310). Códigos, rutas y estados con literales propios (L4); datos ficticios.
/// </summary>
public sealed class CuerpoDistintoEnRutasDeDineroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Codigo = "core.idempotencia.cuerpo_distinto";

    private static readonly string[] Patrones =
    [
        "com\\_%", "ven\\_%", "tal\\_%", "fin\\_%", "inv\\_%", "pos\\_%", "core\\_autorizacion%", "core\\_serie%", "core\\_folio%", "syn\\_bandeja%",
    ];

    /// <summary>Foto de las tablas del módulo, los folios, las autorizaciones, la bandeja de salida (eventos) y <c>inv_movimiento</c> (todo menos <c>core_idempotencia</c>), con su suma de comprobación.</summary>
    private static async Task<string> FotoAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var filtro = string.Join(" OR ", Patrones.Select(p => $"table_name LIKE '{p}'"));
        var nombres = new List<string>();
        await using (var cmd = new MySqlCommand(
            $"SELECT table_name AS nombre FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia' AND ({filtro}) ORDER BY table_name",
            conexion))
        await using (var lector = await cmd.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                nombres.Add(lector.GetString(0));
            }
        }

        Assert.Contains("syn_bandeja_salida", nombres);
        Assert.Contains("inv_movimiento", nombres);
        Assert.DoesNotContain("core_idempotencia", nombres);
        var texto = new System.Text.StringBuilder();
        await using var suma = new MySqlCommand("CHECKSUM TABLE " + string.Join(", ", nombres), conexion);
        await using var filas = await suma.ExecuteReaderAsync();
        while (await filas.ReadAsync())
        {
            texto.Append(filas.GetString(0)).Append('=').Append(filas.IsDBNull(1) ? "nulo" : Convert.ToString(filas.GetValue(1), System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        }

        return texto.ToString();
    }

    private static bool EsExito(RespuestaHttp r) => (int)r.Estado is >= 200 and < 300;

    /// <summary>
    /// Primera petición con éxito; misma clave con otro cuerpo: 422 con el código exacto y la foto idéntica; reenviar el original devuelve lo guardado (mismo estado) y tampoco cambia nada.
    /// </summary>
    private static async Task ProbarAsync(EscenarioDeSesion e, string ruta, string token, object primero, object otro, string clave)
    {
        var uno = await e.ConClaveAsync(HttpMethod.Post, ruta, token, primero, clave);
        Assert.True(EsExito(uno), $"{ruta} primera: {(int)uno.Estado} {uno.Texto}");
        var antes = await FotoAsync(e);

        var dos = await e.ConClaveAsync(HttpMethod.Post, ruta, token, otro, clave);
        Assert.True(dos.Estado == HttpStatusCode.UnprocessableEntity && dos.Codigo == Codigo, $"{ruta} segunda: esperado 422 {Codigo}; recibido {(int)dos.Estado} {dos.Texto}");
        Assert.Equal(antes, await FotoAsync(e));

        var tres = await e.ConClaveAsync(HttpMethod.Post, ruta, token, primero, clave);
        Assert.Equal(uno.Estado, tres.Estado);
        Assert.Equal(antes, await FotoAsync(e));
    }

    // ---------------------------------------------------------------- COM

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_COM_recepciones_la_misma_clave_con_otra_cantidad_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var (compra, linea) = await m.CompraAsync(10m, 5.25m, "FAC-CD1");
        var recepcion = Guid.CreateVersion7();
        var recepcionLinea = Guid.CreateVersion7();
        object Cuerpo(decimal cantidad) => new { recepcionId = recepcion, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = linea, cantidadRecibida = cantidad, cantidadDanada = 0m } } };

        await ProbarAsync(m.E, $"/api/v1/com/compras/{compra}/recepciones", m.Admin, Cuerpo(4m), Cuerpo(5m), "cd-com-recibir");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_COM_corregir_la_misma_clave_con_otra_cantidad_correcta_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var r = await m.RecibidaAsync(10m, 5.25m, "FAC-CD2");
        var version = await m.VersionDeCompraAsync(r.Compra);
        var correccion = Guid.CreateVersion7();
        var ruta = $"/api/v1/com/recepciones/{r.Recepcion}/corregir";
        const string clave = "cd-com-corregir";

        var pide = await m.E.ConClaveAsync(HttpMethod.Post, ruta, m.Admin, m.CuerpoDeCorreccion(correccion, r.RecepcionLinea, 6m, 0m, version), clave);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Error de captura" })).Estado);

        await ProbarAsync(
            m.E, ruta, m.Admin, m.CuerpoDeCorreccion(correccion, r.RecepcionLinea, 6m, 0m, version, solicitud), m.CuerpoDeCorreccion(correccion, r.RecepcionLinea, 5m, 0m, version, solicitud), clave);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_COM_devoluciones_la_misma_clave_con_otra_cantidad_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var r = await m.RecibidaAsync(10m, 5.25m, "FAC-CD3");
        var devolucion = Guid.CreateVersion7();
        var devolucionLinea = Guid.CreateVersion7();

        await ProbarAsync(
            m.E, "/api/v1/com/devoluciones", m.Admin,
            MarcoDeCompras.CuerpoDeDevolucion(devolucion, r.Recepcion, r.RecepcionLinea, 2m, m.Motivo, devolucionLinea: devolucionLinea),
            MarcoDeCompras.CuerpoDeDevolucion(devolucion, r.Recepcion, r.RecepcionLinea, 3m, m.Motivo, devolucionLinea: devolucionLinea), "cd-com-devolver");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_COM_documentos_proveedor_la_misma_clave_con_otro_importe_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        _ = await m.E.CrearUsuarioConRolAsync("administrativo", [PermisosDeCompras.DocumentoProveedorRegistrar, "cat.costo.consultar"]);
        var token = await m.E.TokenDeAsync("administrativo");
        var r = await m.RecibidaAsync(10m, 100m, "F-CD4");
        var documento = Guid.CreateVersion7();
        object Factura(decimal subtotal, decimal impuestos) => new
        {
            documentoId = documento,
            tipo = "factura",
            proveedorId = m.Proveedor,
            folioProveedor = "F-CD4",
            fechaDocumento = "2026-01-10",
            vence = "2026-02-09",
            subtotal,
            impuestos,
            origenes = new[] { new { tipo = "com.recepcion", id = r.Recepcion } },
        };

        await ProbarAsync(m.E, "/api/v1/com/documentos-proveedor", token, Factura(1000m, 160m), Factura(900m, 144m), "cd-com-documento");
    }

    // ---------------------------------------------------------------- VEN

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_VEN_documentos_la_misma_clave_con_otra_cantidad_y_total_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CD-V1", 100m, existencia: 30m);
        var linea = EscenarioVentas.NuevoId();
        LineaDePrueba Linea(decimal cantidad) => new(p, cantidad, LineaId: linea);
        var documento = EscenarioVentas.NuevoId();
        var uno = await m.E.CalcularAsync(m.Cajero, [Linea(1m)]);
        var dos = await m.E.CalcularAsync(m.Cajero, [Linea(2m)]);
        Assert.Equal(HttpStatusCode.OK, uno.Estado);
        Assert.Equal(HttpStatusCode.OK, dos.Estado);

        await ProbarAsync(
            m.E, "/api/v1/ven/documentos", m.Cajero,
            EscenarioVentas.CuerpoDeVenta(documento, [Linea(1m)], uno.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal()),
            EscenarioVentas.CuerpoDeVenta(documento, [Linea(2m)], dos.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal()), "cd-ven-documento");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_VEN_devoluciones_la_misma_clave_con_otra_cantidad_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CD-V2", 100m, existencia: 30m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con devolución");
        var documento = await m.VenderAsync([new(p, 2m)], cliente);
        await m.CobrarAsync(documento, 200m);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var version = await m.VersionAsync(documento);
        var devolucion = EscenarioVentas.NuevoId();
        const string clave = "cd-ven-devolucion";
        object Cuerpo(decimal cantidad, string? autorizacion) => new
        {
            devolucionId = devolucion,
            documentoId = documento,
            lineas = new[] { EscenarioCorrecciones.Linea(linea, cantidad) },
            resolucion = "saldoFavor",
            motivoId = m.MotivoDevolver,
            observaciones = "Prueba",
            autorizacionIds = autorizacion is null ? null : new[] { autorizacion },
            version,
        };

        var pide = await m.E.ConClaveAsync(HttpMethod.Post, "/api/v1/ven/devoluciones", m.Cajero, Cuerpo(1m, null), clave);
        string? solicitud = null;
        if (pide.Estado == HttpStatusCode.PreconditionRequired)
        {
            solicitud = await m.AprobarSolicitudAsync(pide);
        }

        await ProbarAsync(m.E, "/api/v1/ven/devoluciones", m.Cajero, Cuerpo(1m, solicitud), Cuerpo(2m, solicitud), clave);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_VEN_aplicar_saldo_favor_la_misma_clave_con_otro_importe_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CD-V3", 100m, existencia: 30m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con saldo");
        var origen = await m.VenderAsync([new(p, 1m)], cliente);
        await m.CobrarAsync(origen, 100m);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{origen}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var devuelta = await m.DevolverAutorizadaAsync(origen, [EscenarioCorrecciones.Linea(linea, 1m)], "saldoFavor");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        Assert.Equal(100m, await m.SaldoFavorAsync(cliente));
        var destino = await m.VenderAsync([new(p, 3m)], cliente);
        var version = await m.VersionAsync(destino);
        var aplicacion = EscenarioVentas.NuevoId();

        await ProbarAsync(
            m.E, $"/api/v1/ven/documentos/{destino}/aplicar-saldo-favor", m.Cajero, new { aplicacionId = aplicacion, importe = 50m, version }, new { aplicacionId = aplicacion, importe = 60m, version }, "cd-ven-saldo");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_VEN_aplicar_anticipo_la_misma_clave_con_otro_importe_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var usuario = await EscenarioCatalogo.UsuarioAsync(m.E, "anticipos", [.. EscenarioVentas.Todos, "ven.anticipo.recibir", "ven.venta.cancelar", "ven.devolucion.registrar"]);
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var p = await m.E.ProductoAsync(m.T, "CD-V4", 100m, existencia: 30m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con anticipo");
        var anticipo = EscenarioVentas.NuevoId();
        var recibido = await m.E.EnProcesoAsync(
            usuario, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(Guid.Parse(anticipo), Guid.Parse(cliente), null, null, "Prueba", 417.63m, null), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Codigo);
        var documento = await m.VenderAsync([new(p, 2m)], cliente);
        var version = (await m.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", usuario)).Cuerpo.GetProperty("version").GetInt32();
        var aplicacion = EscenarioVentas.NuevoId();

        await ProbarAsync(
            m.E, $"/api/v1/ven/anticipos/{anticipo}/aplicar", usuario, new { aplicacionId = aplicacion, documentoId = documento, importe = 100.25m, version },
            new { aplicacionId = aplicacion, documentoId = documento, importe = 100.26m, version }, "cd-ven-anticipo");
    }

    // ---------------------------------------------------------------- misma clave en otra ruta (la clave es por usuario, ruta y clave)

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_COM_la_misma_clave_en_otra_ruta_es_otra_operacion_y_se_ejecuta_sin_repetir_la_respuesta_de_la_primera()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var r = await m.RecibidaAsync(10m, 5.25m, "FAC-CD5");
        var (compra, linea) = await m.CompraAsync(10m, 5.25m, "FAC-CD6");
        const string clave = "cd-cruzada-com";

        var devolucion = await m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/com/devoluciones", m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 2m, m.Motivo), clave);
        Assert.True(devolucion.Estado == HttpStatusCode.Created, devolucion.Texto);
        var recepciones = await m.E.ContarAsync("com_recepcion");
        var devoluciones = await m.E.ContarAsync("com_devolucion");

        var otra = await m.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", m.Admin,
            new { recepcionId = Guid.CreateVersion7(), lineas = new[] { new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = linea, cantidadRecibida = 4m, cantidadDanada = 0m } } }, clave);
        Assert.True(otra.Estado == HttpStatusCode.Created, $"misma clave en otra ruta: esperado 201 (operación propia); recibido {(int)otra.Estado} {otra.Texto}");
        Assert.Equal(recepciones + 1, await m.E.ContarAsync("com_recepcion"));
        Assert.Equal(devoluciones, await m.E.ContarAsync("com_devolucion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_VEN_la_misma_clave_en_otra_ruta_es_otra_operacion_y_responde_con_el_error_propio_de_esa_ruta()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CD-V5", 100m, existencia: 30m);
        var linea = new LineaDePrueba(p, 1m);
        var calculo = await m.E.CalcularAsync(m.Cajero, [linea]);
        Assert.Equal(HttpStatusCode.OK, calculo.Estado);
        const string clave = "cd-cruzada-ven";
        var venta = await m.E.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), [linea], calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal(), clave: clave);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        var destino = await m.VenderAsync([new(p, 1m)]);
        var version = await m.VersionAsync(destino);
        var antes = await FotoAsync(m.E);

        var otra = await m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/documentos/{destino}/aplicar-saldo-favor", m.Cajero, new { aplicacionId = EscenarioVentas.NuevoId(), importe = 10m, version }, clave);
        Assert.True(
            otra.Estado == HttpStatusCode.UnprocessableEntity && otra.Codigo == "ven.saldo_favor.cliente_no_identificado",
            $"misma clave en otra ruta: esperado 422 ven.saldo_favor.cliente_no_identificado (error propio de la ruta); recibido {(int)otra.Estado} {otra.Texto}");
        Assert.Equal(antes, await FotoAsync(m.E));
    }

    // ---------------------------------------------------------------- TAL

    private sealed record Orden(Actividades.Marco X, string Gerente, string ManoObra, string Refaccion);

    /// <summary>Orden de taller lista para cerrar (trabajo terminado y calidad aprobada), con la refacción entregada al técnico. Mismo recorrido que el cierre técnico, con datos ficticios.</summary>
    private async Task<Orden> EnCalidadAsync(decimal cantidadR, decimal entregar)
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.refaccion.devolver", "tal.orden.cerrar", "tal.orden.cancelar"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var gerente = await e.UsuarioConLimitesAsync("gerente", ["tal.consumo_no_cobrado.autorizar"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B9", nombre = "Bahía B9" });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        var s = await e.ProductoAsync(t, "TAL-CD-S", 500m, tipo: "servicio");
        var r = await e.ProductoAsync(t, "TAL-CD-R", 250m, existencia: 5m, costo: 100m);
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", s, 1m), ("refaccion", r, cantidadR));
        var c = new Orden(x, gerente, a.Lineas[0], a.Lineas[1]);
        var ruta = Actividades.Orden(x);
        var entrega = await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/lineas/{c.Refaccion}/entregas", jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad = entregar, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        var actividad = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, c.ManoObra));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, actividad, "terminar", new { lineaRealizada = true })).Estado == HttpStatusCode.OK);
        var listo = await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/terminar-trabajo", jefe, new { version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        var pasa = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/calidad", revisor, new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Se probó en el patio", version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        return c;
    }

    private static async Task<RespuestaHttp> CerrarAsync(Orden c, decimal total, object[]? noCobrados, string cierreId, string? autorizacion) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(c.X)}/cerrar", c.X.Jefe,
            new { cierreId, consumosNoCobrados = noCobrados, totalEsperado = total, autorizacionId = autorizacion, version = await Actividades.VersionAsync(c.X) }, EscenarioTaller.NuevoId());

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_TAL_cobro_complementario_la_misma_clave_con_otra_cantidad_y_total_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var c = await EnCalidadAsync(3m, 3m);
        using var e = c.X.E;
        var x = c.X;
        var cortesia = new[] { new { lineaId = c.Refaccion, cantidad = 2m, clasificacion = "cortesia", motivo = "Cliente frecuente" } };
        var principal = EscenarioTaller.NuevoId();
        var pide = await CerrarAsync(c, 750m, cortesia, principal, null);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}/aprobar", c.Gerente, new { motivo = "Cortesía" })).Estado == HttpStatusCode.OK);
        var cerrada = await CerrarAsync(c, 750m, cortesia, principal, pide.Propiedad("solicitudId"));
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);

        var cierre = EscenarioTaller.NuevoId();
        var ruta = $"{Actividades.Orden(x)}/cobro-complementario";
        const string clave = "cd-tal-complementario";
        var version = await Actividades.VersionAsync(x);
        object Cuerpo(decimal cantidad, string? autorizacion) => new
        {
            cierreId = cierre,
            lineas = new object[] { new { lineaId = c.Refaccion, cantidad } },
            totalEsperado = 250m * cantidad,
            autorizacionId = autorizacion,
            version,
        };

        var primera = await e.ConClaveAsync(HttpMethod.Post, ruta, x.Jefe, Cuerpo(1m, null), clave);
        Assert.True(primera.Estado == HttpStatusCode.PreconditionRequired, primera.Texto);
        var solicitud = primera.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Se cobra lo que faltó" })).Estado == HttpStatusCode.OK);

        await ProbarAsync(e, ruta, x.Jefe, Cuerpo(1m, solicitud), Cuerpo(2m, solicitud), clave);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_IDEMPOTENCIA_TAL_entregar_la_misma_clave_con_otra_lectura_da_422_cuerpo_distinto_y_no_cambia_nada()
    {
        var c = await EnCalidadAsync(2m, 2m);
        using var e = c.X.E;
        var x = c.X;
        var cerrada = await CerrarAsync(c, 1000m, null, EscenarioTaller.NuevoId(), null);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        var asesor = await e.UsuarioConLimitesAsync("entrega", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar", "tal.importe.consultar"]);
        var gerente = await e.UsuarioConLimitesAsync("gerentesaldo", ["tal.entrega.sin_pago.autorizar"]);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{x.Orden}')");

        var entrega = EscenarioTaller.NuevoId();
        var ruta = $"{Actividades.Orden(x)}/entregar";
        const string clave = "cd-tal-entregar";
        var version = await Actividades.VersionAsync(x);
        object Cuerpo(decimal lectura, string? autorizacion) => new
        {
            entregaId = entrega,
            lecturaUsoSalida = lectura,
            recibioNombre = "Persona Ficticia Recibe",
            aceptacionArchivoId = (Guid?)null,
            sinAceptacionMotivo = "Firmó en papel; se digitaliza después",
            garantias = Array.Empty<object>(),
            autorizacionId = autorizacion,
            version,
        };

        var pide = await e.ConClaveAsync(HttpMethod.Post, ruta, asesor, Cuerpo(1500m, null), clave);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);

        await ProbarAsync(e, ruta, asesor, Cuerpo(1500m, solicitud), Cuerpo(1600m, solicitud), clave);
    }
}
