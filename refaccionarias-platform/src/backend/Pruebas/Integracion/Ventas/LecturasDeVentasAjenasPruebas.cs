using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-1092: aislamiento de las lecturas de VEN (documentos, cotizaciones y su PDF, devoluciones, anticipos, reglas de descuento y consumos por unidad) con recursos reales de OTRA SUCURSAL y de
/// OTRA EMPRESA (BR-CORE-001, BR-CORE-002; SPEC-VEN-001 a SPEC-VEN-004). Cada variante prueba un solo filtro: la de empresa deja la sucursal de la sesión en las filas ajenas. El cliente, su unidad
/// y quien captura son los mismos en lo propio y lo ajeno, para que ningún otro filtro oculte lo ajeno. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class LecturasDeVentasAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ven = "/api/v1/ven";
    private const decimal PrecioPropio = 118.29m;
    private const decimal PrecioAjeno = 2417.63m;

    /// <summary>Un juego de recursos de venta: venta cobrada con unidad y devolución, venta pendiente con anticipo y nacida de la cotización, venta cancelada, cotización, devolución, anticipo y regla.</summary>
    private sealed record Juego(string Producto, string ConUnidad, string Pendiente, string Cancelada, string Cotizacion, string Devolucion, string Anticipo, string Regla)
    {
        public string[] Documentos => [ConUnidad, Pendiente, Cancelada];
    }

    private sealed record Mundo(MundoDeCorrecciones M, string Lector, string Cliente, string Unidad, Juego Propio, Juego Ajeno, string[] Marcas)
    {
        public EscenarioDeSesion E => M.E;

        public string Consumos => $"{Ven}/consumos-por-unidad?clienteId={Cliente}&desde={Dia(-3)}&hasta={Dia(3)}";

        private string Dia(int dias) => E.Reloj.Ahora.AddDays(dias).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string Bin(string id) => $"UUID_TO_BIN('{id}')";

    private static async Task<RespuestaHttp> ExigirAsync(HttpStatusCode estado, Task<RespuestaHttp> llamada)
    {
        var r = await llamada;
        Assert.True(r.Estado == estado, $"{r.Numero} {r.Texto}");
        return r;
    }

    private static async Task<Juego> SembrarAsync(MundoDeCorrecciones m, string lector, string cliente, string unidad, string codigo, decimal precio, decimal anticipado, decimal porcentaje)
    {
        var e = m.E;
        var producto = await e.ProductoAsync(m.T, codigo, precio, existencia: 50m);

        // Venta con unidad, cobrada y con una pieza devuelta.
        var linea = new LineaDePrueba(producto, 2m);
        var conUnidad = EscenarioVentas.NuevoId();
        await ExigirAsync(HttpStatusCode.Created, e.ConClaveAsync(
            HttpMethod.Post, $"{Ven}/documentos", m.Cajero, new { documentoId = conUnidad, clienteId = cliente, unidadId = unidad, lineas = new[] { linea.Cuerpo }, totalEsperado = 2m * precio, aCredito = false }, null));
        await m.CobrarAsync(conUnidad, 2m * precio);
        var devolucion = EscenarioVentas.NuevoId();
        await ExigirAsync(HttpStatusCode.Created, m.DevolverAutorizadaAsync(conUnidad, [EscenarioCorrecciones.Linea(linea.Id, 1m)], devolucionId: devolucion));

        // Cotización, y la venta pendiente que nació de ella con un anticipo aplicado en parte.
        var cotizacion = EscenarioVentas.NuevoId();
        await ExigirAsync(HttpStatusCode.Created, e.ConClaveAsync(
            HttpMethod.Post, $"{Ven}/cotizaciones", lector,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 3m } }, totalEsperado = 3m * precio }, null));
        var pendiente = await m.VenderAsync([new LineaDePrueba(producto, 1m)], cliente);
        await e.EjecutarAsync($"UPDATE ven_documento SET origen_tipo = 'ven.cotizacion', origen_id = {Bin(cotizacion)} WHERE id = {Bin(pendiente)}");
        var anticipo = EscenarioVentas.NuevoId();
        var recibido = await e.EnProcesoAsync(lector, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
            new RecibirAnticipoComando(Guid.Parse(anticipo), Guid.Parse(cliente), null, null, "Prueba", anticipado, null), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Mensaje);
        await ExigirAsync(HttpStatusCode.OK, e.ConClaveAsync(
            HttpMethod.Post, $"{Ven}/anticipos/{anticipo}/aplicar", lector, new { aplicacionId = EscenarioVentas.NuevoId(), documentoId = pendiente, importe = 10m, version = 1 }, null));

        var cancelada = await m.VenderAsync([new LineaDePrueba(producto, 1m)], cliente);
        await ExigirAsync(HttpStatusCode.OK, m.CancelarAutorizadaAsync(cancelada));

        // Una autorización por línea, para que el detalle tenga también esa tabla que leer.
        foreach (var (tabla, padre, columnas, valores) in new[]
        {
            ("ven_documento_linea", $"documento_id = {Bin(conUnidad)}", ", heredada", ", 0"), ("ven_cotizacion_linea", $"cotizacion_id = {Bin(cotizacion)}", string.Empty, string.Empty),
        })
        {
            await e.EjecutarAsync(
                $"INSERT INTO {tabla}_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id{columnas}) "
                + $"SELECT UUID_TO_BIN(UUID()), l.empresa_id, l.id, 'ven.descuento.autorizar', 'descuento', UUID_TO_BIN(UUID()), l.id{valores} FROM {tabla} l WHERE l.{padre}");
        }

        var regla = await ExigirAsync(HttpStatusCode.Created, e.PublicarAsync(
            $"{Ven}/reglas-descuento", lector, new { tipo = "producto", nombre = "Regla " + codigo, conceptoId = producto, porcentaje, vigenteDesde = "2099-01-01T00:00:00Z" }));
        return new Juego(producto, conUnidad, pendiente, cancelada, cotizacion, devolucion, anticipo, regla.Propiedad("id")!);
    }

    private async Task<Mundo> CrearAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        await e.SerieAsync(m.T.Admin, "ven.anticipo");
        await e.SerieAsync(m.T.Admin, "ven.cotizacion");
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var lector = await EscenarioCatalogo.UsuarioAsync(
            e, "lector", [.. EscenarioVentas.Todos, "ven.cotizacion.crear", "ven.cotizacion.consultar_todas", "ven.devolucion.registrar", "ven.anticipo.recibir", "rep.ventas.consultar"]);
        var cliente = await e.ClienteAsync(m.T, "Cliente Compartido");
        var unidades = await e.UsuarioConLimitesAsync("unidades", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, unidad) = await e.TipoYUnidadAsync(unidades, cliente, "U-1092");
        var propio = await SembrarAsync(m, lector, cliente, unidad, "AISL-PROPIA", PrecioPropio, 47.83m, 11.17m);
        var ajeno = await SembrarAsync(m, lector, cliente, unidad, "AISL-AJENA", PrecioAjeno, 321.19m, 23.71m);

        // La copia del nombre y de la unidad en lo ajeno es distinta: si se filtra una fila, se ve.
        await e.EjecutarAsync($"UPDATE ven_documento SET cliente_nombre = 'Nombre Vecino' WHERE id IN ({Lista(ajeno.Documentos)})");
        await e.EjecutarAsync($"UPDATE ven_documento SET unidad_identificador = 'PLACA-VECINA' WHERE id = {Bin(ajeno.ConUnidad)}");
        await e.EjecutarAsync($"UPDATE ven_cotizacion SET cliente_nombre = 'Nombre Vecino' WHERE id = {Bin(ajeno.Cotizacion)}");
        await e.EjecutarAsync($"UPDATE ven_anticipo SET cliente_nombre = 'Nombre Vecino' WHERE id = {Bin(ajeno.Anticipo)}");

        var folios = new List<string>();
        foreach (var (tabla, id) in new[]
        {
            ("ven_documento", ajeno.ConUnidad), ("ven_documento", ajeno.Pendiente), ("ven_documento", ajeno.Cancelada), ("ven_cotizacion", ajeno.Cotizacion), ("ven_devolucion", ajeno.Devolucion),
            ("ven_anticipo", ajeno.Anticipo),
        })
        {
            folios.Add(await FolioAsync(e, tabla, id));
        }

        // Importes ajenos: 1, 2 y 3 piezas a 2417.63, lo pendiente tras el anticipo, el anticipo y su saldo, y el porcentaje de la regla.
        string[] marcas =
        [
            "Nombre Vecino", "PLACA-VECINA", "AISL-AJENA", "2417.63", "4835.26", "7252.89", "2407.63", "321.19", "311.19", "23.71", .. folios,
            .. ajeno.Documentos, ajeno.Producto, ajeno.Cotizacion, ajeno.Devolucion, ajeno.Anticipo, ajeno.Regla,
        ];
        return new Mundo(m, lector, cliente, unidad, propio, ajeno, marcas);
    }

    private static string Lista(IEnumerable<string> ids) => string.Join(", ", ids.Select(Bin));

    private static Task<string> FolioAsync(EscenarioDeSesion e, string tabla, string id) => e.ConsultarEscalarAsync<string>($"SELECT folio FROM {tabla} WHERE id = {Bin(id)}");

    private sealed record Filas(string Tabla, string Condicion, bool ConSucursal = true);

    private static Filas[] Encabezados(Juego j) =>
    [
        new("ven_documento", $"id IN ({Lista(j.Documentos)})"), new("ven_cotizacion", $"id = {Bin(j.Cotizacion)}"), new("ven_devolucion", $"id = {Bin(j.Devolucion)}"),
        new("ven_anticipo", $"id = {Bin(j.Anticipo)}"),
    ];

    private static Filas[] Lineas(Juego j) =>
    [
        new("ven_documento_linea", $"documento_id IN ({Lista(j.Documentos)})"), new("ven_cotizacion_linea", $"cotizacion_id = {Bin(j.Cotizacion)}"),
        new("ven_devolucion_linea", $"devolucion_id = {Bin(j.Devolucion)}"), new("ven_anticipo_aplicacion", $"anticipo_id = {Bin(j.Anticipo)}"),
        new("ven_cancelacion", $"documento_id = {Bin(j.Cancelada)}"), new("ven_documento_pago_aplicado", $"documento_id = {Bin(j.ConUnidad)}"),
    ];

    /// <summary>Las tablas que solo llevan empresa: impuestos y autorizaciones de las líneas, y la regla de descuento (es de empresa).</summary>
    private static Filas[] SoloDeEmpresa(Juego j)
    {
        var deVenta = $"linea_id IN (SELECT id FROM ven_documento_linea WHERE documento_id IN ({Lista(j.Documentos)}))";
        var deCotizacion = $"linea_id IN (SELECT id FROM ven_cotizacion_linea WHERE cotizacion_id = {Bin(j.Cotizacion)})";
        return
        [
            new("ven_documento_linea_impuesto", deVenta, false), new("ven_documento_linea_autorizacion", deVenta, false),
            new("ven_cotizacion_linea_impuesto", deCotizacion, false), new("ven_cotizacion_linea_autorizacion", deCotizacion, false),
            new("ven_devolucion_linea_impuesto", $"devolucion_linea_id IN (SELECT id FROM ven_devolucion_linea WHERE devolucion_id = {Bin(j.Devolucion)})", false),
            new("ven_regla_descuento", $"id = {Bin(j.Regla)}", false),
        ];
    }

    private static Filas[] Todas(Juego j) => [.. Encabezados(j), .. Lineas(j), .. SoloDeEmpresa(j)];

    /// <summary>Pasa las filas a la empresa y sucursal dadas, con las llaves foráneas activas.</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, IEnumerable<Filas> filas, Guid empresa, Guid sucursal)
    {
        foreach (var f in filas)
        {
            await e.EjecutarAsync($"UPDATE {f.Tabla} SET empresa_id = UUID_TO_BIN('{empresa}'){(f.ConSucursal ? $", sucursal_id = UUID_TO_BIN('{sucursal}')" : string.Empty)} WHERE {f.Condicion}");
        }
    }

    private static Task DevolverALaSesionAsync(EscenarioDeSesion e, IEnumerable<Filas> filas) => MoverAsync(e, filas, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);

    /// <summary>Lo ajeno existe y está de verdad en la empresa y sucursal dadas: sin esto, un 404 o una lista sin el dato no probaría nada.</summary>
    private static async Task ExigirUbicacionAsync(EscenarioDeSesion e, IEnumerable<Filas> filas, Guid empresa, Guid sucursal)
    {
        foreach (var f in filas)
        {
            var total = await e.ContarAsync(f.Tabla, f.Condicion);
            var alla = await e.ContarAsync(f.Tabla, $"{f.Condicion} AND empresa_id = UUID_TO_BIN('{empresa}')" + (f.ConSucursal ? $" AND sucursal_id = UUID_TO_BIN('{sucursal}')" : string.Empty));
            Assert.True(total > 0 && alla == total, $"{f.Tabla}: {alla} de {total} filas quedaron donde se dijo");
        }
    }

    /// <summary>Filas y <c>CHECKSUM TABLE</c> de todas las tablas, salvo <c>core_idempotencia</c> (el registro de la petición, no un efecto).</summary>
    private static async Task<Dictionary<string, (long Filas, long Suma)>> FotoAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, (long, long)>();
        foreach (var tabla in tablas)
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = (filas, suma.IsDBNull(1) ? 0 : suma.GetInt64(1));
        }

        return foto;
    }

    private static async Task ExigirSinCambiosAsync(EscenarioDeSesion e, Dictionary<string, (long Filas, long Suma)> antes)
    {
        var despues = await FotoAsync(e);
        var cambios = antes.Keys.Union(despues.Keys).Where(t => antes.GetValueOrDefault(t) != despues.GetValueOrDefault(t)).ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: las lecturas ajenas no pueden escribir nada: " + string.Join(", ", cambios));
    }

    private static async Task<RespuestaHttp> LeerAsync(Mundo w, string ruta, string? token = null)
    {
        var r = await w.E.ObtenerAsync(ruta, token ?? w.Lector);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {r.Numero} {r.Texto}");
        return r;
    }

    private static void ExigirSinMarcas(Mundo w, string ruta, RespuestaHttp r)
    {
        foreach (var marca in w.Marcas)
        {
            Assert.False(r.Texto.Contains(marca, StringComparison.Ordinal), $"BR-CORE-001 {ruta} muestra {marca}: {r.Texto}");
        }
    }

    /// <summary>La lista trae exactamente esos identificadores (en <c>datos</c> y en <c>total</c>).</summary>
    private static async Task<RespuestaHttp> ExigirListaAsync(Mundo w, string ruta, string[] ids, string campo = "id", string? token = null)
    {
        var r = await LeerAsync(w, ruta, token);
        Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == ids.Length, $"BR-CORE-001 {ruta}: total {r.Texto}");
        var vistos = r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty(campo).GetString()!).Order(StringComparer.Ordinal);
        Assert.True(ids.Order(StringComparer.Ordinal).SequenceEqual(vistos), $"BR-CORE-001 {ruta}: datos {r.Texto}");
        return r;
    }

    private static async Task ExigirListaPropiaAsync(Mundo w, string ruta, string[] ids, string campo = "id") => ExigirSinMarcas(w, ruta, await ExigirListaAsync(w, ruta, ids, campo));

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    /// <summary>404 <c>core.no_existe</c> con el mismo cuerpo que un identificador que no existe, y sin nada ajeno.</summary>
    private static async Task ExigirNoExisteAsync(Mundo w, string recurso, string id, string sufijo = "", string? token = null)
    {
        var ruta = $"{Ven}/{recurso}/{id}{sufijo}";
        var r = await w.E.ObtenerAsync(ruta, token ?? w.Lector);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {ruta}: {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        var nada = await w.E.ObtenerAsync($"{Ven}/{recurso}/{EscenarioVentas.NuevoId()}{sufijo}", token ?? w.Lector);
        Assert.Equal(HttpStatusCode.NotFound, nada.Estado);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
        ExigirSinMarcas(w, ruta, r);
    }

    private static async Task ExigirDetallePropioAsync(Mundo w, string recurso, string id)
    {
        var r = await LeerAsync(w, $"{Ven}/{recurso}/{id}");
        Assert.Equal(id, r.Propiedad("id"));
        ExigirSinMarcas(w, recurso, r);
    }

    private static async Task ExigirPdfAsync(Mundo w, string cotizacion, string? token = null)
    {
        var r = await LeerAsync(w, $"{Ven}/cotizaciones/{cotizacion}/pdf", token);
        Assert.Equal("application/pdf", r.Original.Content.Headers.ContentType?.MediaType);
    }

    private static int Cuantos(RespuestaHttp r, string campo) => r.Cuerpo.GetProperty(campo).GetArrayLength();

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_002_las_lecturas_de_ventas_no_muestran_nada_de(string variante)
    {
        var w = await CrearAsync();
        using var e = w.E;
        var (propio, ajeno) = (w.Propio, w.Ajeno);
        var deOtraEmpresa = variante == "otra_empresa";
        var empresa = deOtraEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.EmpresaId;
        var sucursal = deOtraEmpresa ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId;

        // La regla de descuento es de empresa (ReglasDeDescuento.cs:37): en la variante de otra sucursal no hay nada que mover en ella y se sigue viendo.
        await MoverAsync(e, Todas(ajeno), empresa, sucursal);
        await ExigirUbicacionAsync(e, Todas(ajeno), empresa, sucursal);
        await ExigirUbicacionAsync(e, Todas(propio), EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        var antes = await FotoAsync(e);

        // Documentos.
        await ExigirListaPropiaAsync(w, $"{Ven}/documentos", propio.Documentos);
        await ExigirListaPropiaAsync(w, $"{Ven}/documentos?clienteId={w.Cliente}", propio.Documentos);
        await ExigirListaPropiaAsync(w, $"{Ven}/documentos?unidadId={w.Unidad}", [propio.ConUnidad]);
        await ExigirListaPropiaAsync(w, $"{Ven}/documentos?pendienteDeCobro=true", [propio.Pendiente]);
        await ExigirListaPropiaAsync(w, $"{Ven}/documentos?folio={await FolioAsync(e, "ven_documento", ajeno.ConUnidad)}", []);
        foreach (var documento in ajeno.Documentos)
        {
            await ExigirNoExisteAsync(w, "documentos", documento);
        }

        foreach (var documento in propio.Documentos)
        {
            await ExigirDetallePropioAsync(w, "documentos", documento);
        }

        // Cotizaciones y su PDF.
        await ExigirListaPropiaAsync(w, $"{Ven}/cotizaciones", [propio.Cotizacion]);
        await ExigirListaPropiaAsync(w, $"{Ven}/cotizaciones?clienteId={w.Cliente}", [propio.Cotizacion]);
        await ExigirListaPropiaAsync(w, $"{Ven}/cotizaciones?folio={await FolioAsync(e, "ven_cotizacion", ajeno.Cotizacion)}", []);
        await ExigirNoExisteAsync(w, "cotizaciones", ajeno.Cotizacion);
        await ExigirNoExisteAsync(w, "cotizaciones", ajeno.Cotizacion, "/pdf");
        await ExigirDetallePropioAsync(w, "cotizaciones", propio.Cotizacion);
        await ExigirPdfAsync(w, propio.Cotizacion);

        // Devoluciones.
        await ExigirListaPropiaAsync(w, $"{Ven}/devoluciones", [propio.Devolucion]);
        await ExigirListaPropiaAsync(w, $"{Ven}/devoluciones?clienteId={w.Cliente}", [propio.Devolucion]);
        await ExigirListaPropiaAsync(w, $"{Ven}/devoluciones?documentoId={ajeno.ConUnidad}", []);
        await ExigirNoExisteAsync(w, "devoluciones", ajeno.Devolucion);
        await ExigirDetallePropioAsync(w, "devoluciones", propio.Devolucion);

        // Anticipos, con y sin cliente.
        await ExigirListaPropiaAsync(w, $"{Ven}/anticipos", [propio.Anticipo]);
        await ExigirListaPropiaAsync(w, $"{Ven}/anticipos?clienteId={w.Cliente}", [propio.Anticipo]);
        await ExigirListaPropiaAsync(w, $"{Ven}/anticipos?folio={await FolioAsync(e, "ven_anticipo", ajeno.Anticipo)}", []);
        await ExigirNoExisteAsync(w, "anticipos", ajeno.Anticipo);
        await ExigirDetallePropioAsync(w, "anticipos", propio.Anticipo);

        // Consumos por unidad: ni el renglón ni su importe en los totales (2 piezas menos 1 devuelta).
        await ExigirListaPropiaAsync(w, w.Consumos, [propio.ConUnidad], "documentoId");
        await ExigirListaPropiaAsync(w, $"{w.Consumos}&unidadId={w.Unidad}", [propio.ConUnidad], "documentoId");
        var totales = (await LeerAsync(w, w.Consumos)).Cuerpo.GetProperty("totales");
        Assert.Equal((1, PrecioPropio), (totales.GetProperty("documentos").GetInt32(), totales.GetProperty("importe").GetDecimal()));

        // Reglas de descuento: solo de empresa.
        if (deOtraEmpresa)
        {
            await ExigirListaPropiaAsync(w, $"{Ven}/reglas-descuento", [propio.Regla]);
            await ExigirListaPropiaAsync(w, $"{Ven}/reglas-descuento?conceptoId={ajeno.Producto}", []);
            await ExigirNoExisteAsync(w, "reglas-descuento", ajeno.Regla);
        }

        await ExigirDetallePropioAsync(w, "reglas-descuento", propio.Regla);

        await ExigirSinCambiosAsync(e, antes);
        await ExigirUbicacionAsync(e, Todas(ajeno), empresa, sucursal);

        await ExigirSegundaBarreraAsync(w, deOtraEmpresa);

        // Control: con todo de vuelta en la sesión, lo mismo responde con datos. Así, los 404 y las listas de arriba solo los explica el filtro.
        await DevolverALaSesionAsync(e, Todas(ajeno));
        await ExigirUbicacionAsync(e, Todas(ajeno), EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirListaAsync(w, $"{Ven}/documentos", [.. propio.Documentos, .. ajeno.Documentos]);
        await ExigirListaAsync(w, $"{Ven}/cotizaciones", [propio.Cotizacion, ajeno.Cotizacion]);
        await ExigirListaAsync(w, $"{Ven}/devoluciones", [propio.Devolucion, ajeno.Devolucion]);
        await ExigirListaAsync(w, $"{Ven}/anticipos", [propio.Anticipo, ajeno.Anticipo]);
        await ExigirListaAsync(w, $"{Ven}/anticipos?clienteId={w.Cliente}", [propio.Anticipo, ajeno.Anticipo]);
        await ExigirListaAsync(w, $"{Ven}/reglas-descuento", [propio.Regla, ajeno.Regla]);
        await ExigirListaAsync(w, w.Consumos, [propio.ConUnidad, ajeno.ConUnidad], "documentoId");
        totales = (await LeerAsync(w, w.Consumos)).Cuerpo.GetProperty("totales");
        Assert.Equal(PrecioPropio + PrecioAjeno, totales.GetProperty("importe").GetDecimal());
        var venta = await LeerAsync(w, $"{Ven}/documentos/{ajeno.ConUnidad}");
        Assert.Equal(2m * PrecioAjeno, venta.Cuerpo.GetProperty("total").GetDecimal());
        var linea = venta.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((1, 1), (linea.GetProperty("impuestos").GetArrayLength(), linea.GetProperty("autorizaciones").GetArrayLength()));
        await LeerAsync(w, $"{Ven}/documentos/{ajeno.Pendiente}");
        Assert.Equal(JsonValueKind.Object, (await LeerAsync(w, $"{Ven}/documentos/{ajeno.Cancelada}")).Cuerpo.GetProperty("cancelacion").ValueKind);
        var cotizacion = await LeerAsync(w, $"{Ven}/cotizaciones/{ajeno.Cotizacion}");
        Assert.Equal((1, 1), (Cuantos(cotizacion, "lineas"), Cuantos(cotizacion, "conversiones")));
        linea = cotizacion.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((1, 1), (linea.GetProperty("impuestos").GetArrayLength(), linea.GetProperty("autorizaciones").GetArrayLength()));
        await ExigirPdfAsync(w, ajeno.Cotizacion);
        Assert.Equal(1, Cuantos(await LeerAsync(w, $"{Ven}/devoluciones/{ajeno.Devolucion}"), "lineas"));
        Assert.Equal(1, Cuantos(await LeerAsync(w, $"{Ven}/anticipos/{ajeno.Anticipo}"), "aplicaciones"));
        await LeerAsync(w, $"{Ven}/reglas-descuento/{ajeno.Regla}");
    }

    /// <summary>
    /// Segunda barrera: el encabezado vuelve a la sesión y lo que cuelga de él sigue siendo ajeno. Cada consulta de hijos trae su propio filtro, así que el detalle responde sin ellos.
    /// </summary>
    private static async Task ExigirSegundaBarreraAsync(Mundo w, bool deOtraEmpresa)
    {
        var (e, ajeno) = (w.E, w.Ajeno);
        var encabezados = Encabezados(ajeno);

        // Primero la cotización sola: la venta que nació de ella es ajena y no aparece entre sus conversiones.
        await DevolverALaSesionAsync(e, encabezados.Where(f => f.Tabla == "ven_cotizacion"));
        var cotizacion = await LeerAsync(w, $"{Ven}/cotizaciones/{ajeno.Cotizacion}");
        Assert.True(Cuantos(cotizacion, "conversiones") == 0 && Cuantos(cotizacion, "lineas") == 0, $"BR-CORE-001 hijos de la cotización: {cotizacion.Texto}");

        await DevolverALaSesionAsync(e, encabezados);
        var venta = await LeerAsync(w, $"{Ven}/documentos/{ajeno.ConUnidad}");
        Assert.True(Cuantos(venta, "lineas") == 0, $"BR-CORE-001 líneas de la venta: {venta.Texto}");
        var cancelada = await LeerAsync(w, $"{Ven}/documentos/{ajeno.Cancelada}");
        Assert.True(!cancelada.Cuerpo.TryGetProperty("cancelacion", out var c) || c.ValueKind == JsonValueKind.Null, $"BR-CORE-001 cancelación: {cancelada.Texto}");
        var devolucion = await LeerAsync(w, $"{Ven}/devoluciones/{ajeno.Devolucion}");
        Assert.True(Cuantos(devolucion, "lineas") == 0, $"BR-CORE-001 líneas de la devolución: {devolucion.Texto}");
        var anticipo = await LeerAsync(w, $"{Ven}/anticipos/{ajeno.Anticipo}");
        Assert.True(Cuantos(anticipo, "aplicaciones") == 0, $"BR-CORE-001 movimientos del anticipo: {anticipo.Texto}");

        if (!deOtraEmpresa)
        {
            return;
        }

        // Impuestos y autorizaciones de línea solo llevan empresa: con la línea propia y ellos ajenos, la línea sale sin ellos.
        await DevolverALaSesionAsync(e, Lineas(ajeno));
        foreach (var ruta in new[] { $"{Ven}/documentos/{ajeno.ConUnidad}", $"{Ven}/cotizaciones/{ajeno.Cotizacion}" })
        {
            var r = await LeerAsync(w, ruta);
            Assert.True(Cuantos(r, "lineas") == 1, $"{ruta}: {r.Texto}");
            var linea = r.Cuerpo.GetProperty("lineas")[0];
            Assert.True(linea.GetProperty("impuestos").GetArrayLength() == 0, $"BR-CORE-001 {ruta} impuestos: {r.Texto}");
            Assert.True(linea.GetProperty("autorizaciones").GetArrayLength() == 0, $"BR-CORE-001 {ruta} autorizaciones: {r.Texto}");
        }
    }

    /// <summary>
    /// Otro propietario, misma empresa y sucursal: sin <c>rep.ventas.consultar</c> la lista de documentos solo trae los propios (salvo por folio exacto, SPEC-VEN-001 duda T10) y sin
    /// <c>ven.cotizacion.consultar_todas</c> una cotización de otro no existe (SPEC-VEN-002 §9). Devoluciones, anticipos, reglas y consumos no filtran por persona.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_9_sin_ver_todas_lo_de_otro_vendedor_no_sale_en_listas_ni_en_la_cotizacion_ni_en_su_pdf()
    {
        var w = await CrearAsync();
        using var e = w.E;
        var (propio, ajeno) = (w.Propio, w.Ajeno);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("vendedor", ["ven.venta.crear", "ven.cotizacion.crear"]);
        var vendedor = await e.TokenDeAsync("vendedor");
        async Task AsignarAsync(Juego j)
        {
            await e.EjecutarAsync($"UPDATE ven_documento SET vendedor_id = UUID_TO_BIN('{usuario.Id}') WHERE id IN ({Lista(j.Documentos)})");
            await e.EjecutarAsync($"UPDATE ven_cotizacion SET creado_por = UUID_TO_BIN('{usuario.Id}') WHERE id = {Bin(j.Cotizacion)}");
        }

        await AsignarAsync(propio);
        var antes = await FotoAsync(e);
        ExigirSinMarcas(w, "documentos", await ExigirListaAsync(w, $"{Ven}/documentos", propio.Documentos, token: vendedor));
        ExigirSinMarcas(w, "cotizaciones", await ExigirListaAsync(w, $"{Ven}/cotizaciones", [propio.Cotizacion], token: vendedor));
        await ExigirNoExisteAsync(w, "cotizaciones", ajeno.Cotizacion, token: vendedor);
        await ExigirNoExisteAsync(w, "cotizaciones", ajeno.Cotizacion, "/pdf", vendedor);
        await ExigirListaAsync(w, $"{Ven}/documentos?folio={await FolioAsync(e, "ven_documento", ajeno.ConUnidad)}", [ajeno.ConUnidad], token: vendedor);
        await ExigirSinCambiosAsync(e, antes);

        // Control: al pasar a ser suyas, las ve.
        await AsignarAsync(ajeno);
        await ExigirListaAsync(w, $"{Ven}/documentos", [.. propio.Documentos, .. ajeno.Documentos], token: vendedor);
        await ExigirListaAsync(w, $"{Ven}/cotizaciones", [propio.Cotizacion, ajeno.Cotizacion], token: vendedor);
        await LeerAsync(w, $"{Ven}/cotizaciones/{ajeno.Cotizacion}", vendedor);
        await ExigirPdfAsync(w, ajeno.Cotizacion, vendedor);
    }
}
