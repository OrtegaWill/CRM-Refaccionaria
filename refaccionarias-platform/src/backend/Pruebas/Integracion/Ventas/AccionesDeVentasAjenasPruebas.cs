using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-1093: las escrituras de VEN (cotización editar, convertir, confirmar como venta y perder; anticipo aplicar y devolver; venta cancelar, aplicar saldo a favor y devolver; regla de
/// descuento) sobre recursos reales de OTRA SUCURSAL, de OTRA EMPRESA y de otro vendedor (BR-CORE-001, BR-CORE-002; BR-INV-001, BR-VEN-007; SPEC-VEN-002 y SPEC-VEN-003). Cada petición lleva
/// cuerpo válido, versión correcta y clave nueva: el filtro es la única causa del rechazo, y el control posterior (el mismo recurso devuelto) lo demuestra. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AccionesDeVentasAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ven = "/api/v1/ven";
    private const decimal Precio = 100m;

    /// <summary>Lo que se intenta tocar desde fuera. <c>Devolver</c> es una venta cobrada con una pieza ya devuelta (de ahí sale el saldo a favor del cliente).</summary>
    private sealed record Juego(
        string Cancelar, string Saldo, string Devolver, string LineaDevolver, int VersionDevolver, string Editar, string LineaEditar, string Perder, string Anticipo, string Regla);

    private sealed record Mundo(MundoDeCorrecciones M, string Actor, string Cliente, string Producto, string MotivoPerder, string MotivoAnticipo, string DocumentoPropio, string AnticipoPropio, Juego Ajeno)
    {
        public EscenarioDeSesion E => M.E;

        public Task<RespuestaHttp> Publicar(string ruta, object cuerpo, string? token = null) => E.ConClaveAsync(HttpMethod.Post, ruta, token ?? Actor, cuerpo, null);

        public Task<RespuestaHttp> Reemplazar(string ruta, object cuerpo, string? token = null) => E.ConClaveAsync(HttpMethod.Put, ruta, token ?? Actor, cuerpo, null);

        private object[] Lineas(decimal cantidad, string linea) => [new { lineaId = linea, conceptoId = Producto, cantidad }];

        public Task<RespuestaHttp> Crear(string cotizacion, decimal cantidad, string? token = null) =>
            Publicar($"{Ven}/cotizaciones", new { cotizacionId = cotizacion, clienteId = Cliente, lineas = Lineas(cantidad, EscenarioVentas.NuevoId()), totalEsperado = cantidad * Precio }, token);

        public Task<RespuestaHttp> Editar(string cotizacion, string lineaNueva, string? token = null) =>
            Reemplazar($"{Ven}/cotizaciones/{cotizacion}", new { clienteId = Cliente, lineas = Lineas(2m, lineaNueva), totalEsperado = 2m * Precio, version = 1 }, token);

        public Task<RespuestaHttp> Convertir(string cotizacion, string? token = null) => Publicar($"{Ven}/cotizaciones/{cotizacion}/convertir", new { }, token);

        public Task<RespuestaHttp> Confirmar(string cotizacion, string lineaDeLaCotizacion, string? token = null) => Publicar(
            $"{Ven}/documentos",
            new
            {
                documentoId = EscenarioVentas.NuevoId(),
                clienteId = Cliente,
                cotizacionId = cotizacion,
                lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = Producto, cantidad = 1m, cotizacionLineaId = lineaDeLaCotizacion } },
                totalEsperado = Precio,
                aCredito = false,
            },
            token);

        public Task<RespuestaHttp> Perder(string cotizacion, string? token = null, int version = 1) =>
            Publicar($"{Ven}/cotizaciones/{cotizacion}/perder", new { version, motivoId = MotivoPerder, comentario = "Prueba" }, token);

        public Task<RespuestaHttp> Aplicar(string anticipo, string documento) =>
            Publicar($"{Ven}/anticipos/{anticipo}/aplicar", new { aplicacionId = EscenarioVentas.NuevoId(), documentoId = documento, importe = 10m, version = 1 });

        public Task<RespuestaHttp> DevolverAnticipo(string anticipo, int version) => Publicar(
            $"{Ven}/anticipos/{anticipo}/devolver", new { devolucionId = EscenarioVentas.NuevoId(), importe = 5m, motivoId = MotivoAnticipo, observaciones = "Prueba", version });

        public Task<RespuestaHttp> Cancelar(string documento, string cancelacion, string? autorizacion = null) => Publicar(
            $"{Ven}/documentos/{documento}/cancelar", new { cancelacionId = cancelacion, motivoId = M.MotivoCancelar, observaciones = "Prueba", autorizacionId = autorizacion, version = 1 });

        public Task<RespuestaHttp> AplicarSaldo(string documento, int version) =>
            Publicar($"{Ven}/documentos/{documento}/aplicar-saldo-favor", new { aplicacionId = EscenarioVentas.NuevoId(), importe = 10m, version });

        public Task<RespuestaHttp> Devolver(string documento, string linea, int version, string devolucion, string[]? autorizaciones = null) => Publicar(
            $"{Ven}/devoluciones",
            new
            {
                devolucionId = devolucion,
                documentoId = documento,
                lineas = new[] { new { lineaId = linea, cantidad = 1m, destino = "vendible" } },
                resolucion = "saldoFavor",
                motivoId = M.MotivoDevolver,
                observaciones = "Prueba",
                autorizacionIds = autorizaciones,
                version,
            });

        public Task<RespuestaHttp> Regla(string regla) => Reemplazar($"{Ven}/reglas-descuento/{regla}", new { porcentaje = 5m, version = 1 });
    }

    private static string Bin(string id) => $"UUID_TO_BIN('{id}')";

    private static string Lista(params string[] ids) => string.Join(", ", ids.Select(Bin));

    private static async Task<RespuestaHttp> ExigirAsync(HttpStatusCode estado, Task<RespuestaHttp> llamada)
    {
        var r = await llamada;
        Assert.True(r.Estado == estado, $"{r.Numero} {r.Texto}");
        return r;
    }

    private static async Task<string> MotivoAsync(EscenarioDeSesion e, string clave, string tipo)
    {
        var id = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) "
            + $"VALUES ({Bin(id)}, UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{clave}', 'Motivo {clave}', '{tipo}', 1, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task<string> LineaDeAsync(EscenarioDeSesion e, string tabla, string padre, string id) =>
        e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM {tabla} WHERE {padre} = {Bin(id)}");

    private static async Task<string> AnticipoAsync(EscenarioDeSesion e, string actor, string cliente, decimal importe)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await e.EnProcesoAsync(actor, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
            new RecibirAnticipoComando(Guid.Parse(id), Guid.Parse(cliente), null, null, "Prueba", importe, null), CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        return id;
    }

    private async Task<Mundo> CrearAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        await e.SerieAsync(m.T.Admin, "ven.anticipo");
        await e.SerieAsync(m.T.Admin, "ven.cotizacion");
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var actor = await EscenarioCatalogo.UsuarioAsync(
            e, "actor", [.. EscenarioVentas.Todos, "ven.cotizacion.crear", "ven.cotizacion.consultar_todas", "ven.venta.cancelar", "ven.devolucion.registrar", "ven.anticipo.recibir"]);
        var perder = await MotivoAsync(e, "PRECIO", "perdidaCotizacion");
        var desiste = await MotivoAsync(e, "DESISTE", "devolucionAnticipo");
        var cliente = await e.ClienteAsync(m.T, "Cliente Compartido");
        var producto = await e.ProductoAsync(m.T, "AISL-1093", Precio, existencia: 50m);
        var w = new Mundo(m, actor, cliente, producto, perder, desiste, string.Empty, string.Empty, null!);

        var linea = new LineaDePrueba(producto, 2m);
        var devolver = EscenarioVentas.NuevoId();
        await ExigirAsync(HttpStatusCode.Created, w.Publicar(
            $"{Ven}/documentos", new { documentoId = devolver, clienteId = cliente, lineas = new[] { linea.Cuerpo }, totalEsperado = 2m * Precio, aCredito = false }, m.Cajero));
        await m.CobrarAsync(devolver, 2m * Precio);
        await ExigirAsync(HttpStatusCode.Created, m.DevolverAutorizadaAsync(devolver, [EscenarioCorrecciones.Linea(linea.Id, 1m)]));
        var cancelar = await m.VenderAsync([new(producto, 1m)], cliente);
        var saldo = await m.VenderAsync([new(producto, 1m)], cliente);

        var editar = EscenarioVentas.NuevoId();
        var porPerder = EscenarioVentas.NuevoId();
        await ExigirAsync(HttpStatusCode.Created, w.Crear(editar, 3m));
        await ExigirAsync(HttpStatusCode.Created, w.Crear(porPerder, 1m));

        var anticipo = await AnticipoAsync(e, actor, cliente, 50m);
        var regla = await ExigirAsync(HttpStatusCode.Created, w.Publicar(
            $"{Ven}/reglas-descuento", new { tipo = "producto", nombre = "Regla ajena", conceptoId = producto, porcentaje = 11.17m, vigenteDesde = "2099-01-01T00:00:00Z" }));

        var ajeno = new Juego(
            cancelar, saldo, devolver, linea.Id, await m.VersionAsync(devolver), editar, await LineaDeAsync(e, "ven_cotizacion_linea", "cotizacion_id", editar), porPerder, anticipo, regla.Propiedad("id")!);
        return w with
        {
            DocumentoPropio = await m.VenderAsync([new(producto, 1m)], cliente),
            AnticipoPropio = await AnticipoAsync(e, actor, cliente, 40m),
            Ajeno = ajeno,
        };
    }

    private sealed record Filas(string Tabla, string Condicion, bool ConSucursal = true);

    /// <summary>Todo lo del juego ajeno: encabezados, líneas, lo que cuelga de ellas y la regla (que es solo de empresa).</summary>
    private static Filas[] Todas(Juego j, bool deOtraEmpresa)
    {
        var documentos = Lista(j.Cancelar, j.Saldo, j.Devolver);
        var cotizaciones = Lista(j.Editar, j.Perder);
        var lineasDeVenta = $"(SELECT id FROM ven_documento_linea WHERE documento_id IN ({documentos}))";
        var lineasCotizadas = $"(SELECT id FROM ven_cotizacion_linea WHERE cotizacion_id IN ({cotizaciones}))";
        var devoluciones = $"(SELECT id FROM ven_devolucion WHERE documento_id = {Bin(j.Devolver)})";
        Filas[] filas =
        [
            new("ven_documento", $"id IN ({documentos})"), new("ven_documento_linea", $"documento_id IN ({documentos})"), new("ven_documento_pago_aplicado", $"documento_id = {Bin(j.Devolver)}"),
            new("ven_documento_linea_impuesto", $"linea_id IN {lineasDeVenta}", false), new("ven_cotizacion", $"id IN ({cotizaciones})"), new("ven_cotizacion_linea", $"cotizacion_id IN ({cotizaciones})"),
            new("ven_cotizacion_linea_impuesto", $"linea_id IN {lineasCotizadas}", false), new("ven_devolucion", $"documento_id = {Bin(j.Devolver)}"),
            new("ven_devolucion_linea", $"documento_id = {Bin(j.Devolver)}"),
            new("ven_devolucion_linea_impuesto", $"devolucion_linea_id IN (SELECT id FROM ven_devolucion_linea WHERE devolucion_id IN {devoluciones})", false),
            new("ven_anticipo", $"id = {Bin(j.Anticipo)}"),
        ];

        // La regla de descuento no tiene sucursal (ReglasDeDescuento.cs, Seleccion): solo se mueve a otra empresa.
        return deOtraEmpresa ? [.. filas, new("ven_regla_descuento", $"id = {Bin(j.Regla)}", false)] : filas;
    }

    private static async Task MoverAsync(EscenarioDeSesion e, IEnumerable<Filas> filas, Guid empresa, Guid sucursal)
    {
        foreach (var f in filas)
        {
            await e.EjecutarAsync($"UPDATE {f.Tabla} SET empresa_id = UUID_TO_BIN('{empresa}'){(f.ConSucursal ? $", sucursal_id = UUID_TO_BIN('{sucursal}')" : string.Empty)} WHERE {f.Condicion}");
        }
    }

    /// <summary>Lo ajeno existe y está donde se dijo: sin esto, un 404 no probaría nada.</summary>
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
        Assert.True(cambios.Count == 0, "BR-CORE-002: las escrituras sobre lo ajeno no pueden dejar efecto: " + string.Join(", ", cambios));
    }

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    /// <summary>404 <c>core.no_existe</c> con el mismo cuerpo que da un identificador que no existe.</summary>
    private static async Task ExigirNoExisteAsync(string caso, string ajeno, Func<string, Task<RespuestaHttp>> pedir)
    {
        var r = await pedir(ajeno);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {caso}: {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        var nada = await pedir(EscenarioVentas.NuevoId());
        Assert.True(nada.Estado == HttpStatusCode.NotFound, $"{caso} inexistente: {nada.Numero} {nada.Texto}");
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
    }

    private static Task<Plataforma.Compartido.Resultado<AnticipoRecibido>> RecibirDeNuevoAsync(Mundo w, string anticipo) =>
        w.E.EnProcesoAsync(w.Actor, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
            new RecibirAnticipoComando(Guid.Parse(anticipo), Guid.Parse(w.Cliente), null, null, "Prueba", 1m, null), CancellationToken.None));

    private static Task<Plataforma.Compartido.Resultado<PagoAplicado>> PagarAsync(Mundo w, string documento) =>
        w.E.EnProcesoAsync(w.Actor, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(documento), Guid.CreateVersion7(), 10m, CancellationToken.None));

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_002_las_escrituras_de_ventas_no_tocan_nada_de(string variante)
    {
        var w = await CrearAsync();
        using var e = w.E;
        var ajeno = w.Ajeno;
        var deOtraEmpresa = variante == "otra_empresa";
        var empresa = deOtraEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.EmpresaId;
        var sucursal = deOtraEmpresa ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId;
        var filas = Todas(ajeno, deOtraEmpresa);

        await MoverAsync(e, filas, empresa, sucursal);
        await ExigirUbicacionAsync(e, filas, empresa, sucursal);
        var antes = await FotoAsync(e);
        var lineaNueva = EscenarioVentas.NuevoId();

        // Cotizaciones.
        await ExigirNoExisteAsync("PUT cotización", ajeno.Editar, id => w.Editar(id, lineaNueva));
        await ExigirNoExisteAsync("convertir", ajeno.Editar, id => w.Convertir(id));
        await ExigirNoExisteAsync("venta desde la cotización", ajeno.Editar, id => w.Confirmar(id, ajeno.LineaEditar));
        await ExigirNoExisteAsync("perder", ajeno.Perder, id => w.Perder(id));

        // Repetir como propio el identificador de una cotización ajena: 409 sin decir su folio.
        var repetida = await w.Crear(ajeno.Editar, 1m);
        Assert.True(repetida.Estado == HttpStatusCode.Conflict, $"BR-CORE-002 crear con identificador ajeno: {repetida.Numero} {repetida.Texto}");
        Assert.Equal("ven.cotizacion.ya_creada", repetida.Codigo);
        Assert.True(repetida.Propiedad("folio") is null, $"BR-CORE-002 el 409 muestra el folio ajeno: {repetida.Texto}");

        // Anticipos: el anticipo ajeno con documento propio, y el anticipo propio con documento ajeno.
        await ExigirNoExisteAsync("aplicar anticipo ajeno", ajeno.Anticipo, id => w.Aplicar(id, w.DocumentoPropio));
        await ExigirNoExisteAsync("aplicar a documento ajeno", ajeno.Saldo, id => w.Aplicar(w.AnticipoPropio, id));
        await ExigirNoExisteAsync("devolver anticipo", ajeno.Anticipo, id => w.DevolverAnticipo(id, 1));

        // Venta: cancelar, saldo a favor y devolver.
        await ExigirNoExisteAsync("cancelar", ajeno.Cancelar, id => w.Cancelar(id, EscenarioVentas.NuevoId()));
        await ExigirNoExisteAsync("aplicar saldo a favor", ajeno.Saldo, id => w.AplicarSaldo(id, 1));
        await ExigirNoExisteAsync("devolver", ajeno.Devolver, id => w.Devolver(id, ajeno.LineaDevolver, ajeno.VersionDevolver, EscenarioVentas.NuevoId()));

        // Los contratos en proceso que usa la caja: pagar un documento ajeno y recibir un anticipo con el identificador de uno ajeno (sin mostrarlo).
        var pago = await PagarAsync(w, ajeno.Saldo);
        Assert.True(pago.Error?.Codigo == "core.no_existe", $"BR-CORE-002 pago de documento ajeno: {pago.Error?.Codigo ?? "se aplicó"}");
        var recibido = await RecibirDeNuevoAsync(w, ajeno.Anticipo);
        Assert.Equal("ven.anticipo.ya_registrado", recibido.Error?.Codigo);
        Assert.True(recibido.Error!.Datos!["anticipo"] is null, "BR-CORE-001 el anticipo ajeno sale en el error de repetido");

        // La regla de descuento es de empresa.
        if (deOtraEmpresa)
        {
            await ExigirNoExisteAsync("PUT regla de descuento", ajeno.Regla, w.Regla);
        }

        await ExigirSinCambiosAsync(e, antes);
        await ExigirUbicacionAsync(e, filas, empresa, sucursal);

        // Control: con todo de vuelta en la sesión, las mismas peticiones pasan o caen en su regla exacta. Así, los 404 solo los explica el filtro.
        await MoverAsync(e, filas, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirUbicacionAsync(e, filas, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);

        await ExigirAsync(HttpStatusCode.OK, w.Editar(ajeno.Editar, lineaNueva));
        await ExigirAsync(HttpStatusCode.OK, w.Convertir(ajeno.Editar));
        await ExigirAsync(HttpStatusCode.Created, w.Confirmar(ajeno.Editar, lineaNueva));
        await ExigirAsync(HttpStatusCode.OK, w.Perder(ajeno.Perder));
        repetida = await ExigirAsync(HttpStatusCode.Conflict, w.Crear(ajeno.Editar, 1m));
        Assert.Equal("ven.cotizacion.ya_creada", repetida.Codigo);
        Assert.NotNull(repetida.Propiedad("folio"));

        await ExigirAsync(HttpStatusCode.OK, w.Aplicar(ajeno.Anticipo, w.DocumentoPropio));
        await ExigirAsync(HttpStatusCode.OK, w.Aplicar(w.AnticipoPropio, ajeno.Saldo));
        var devuelto = await ExigirAsync(HttpStatusCode.PreconditionRequired, w.DevolverAnticipo(ajeno.Anticipo, 2));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = {Bin(devuelto.Propiedad("solicitudId")!)} AND accion = 'ven.anticipo.autorizar'"));

        await ExigirAsync(HttpStatusCode.OK, w.AplicarSaldo(ajeno.Saldo, 2));
        var propio = await PagarAsync(w, ajeno.Saldo);
        Assert.True(propio.EsCorrecto, propio.Error?.Codigo);
        var otraVez = await RecibirDeNuevoAsync(w, ajeno.Anticipo);
        Assert.Equal("ven.anticipo.ya_registrado", otraVez.Error?.Codigo);
        Assert.NotNull(otraVez.Error!.Datos!["anticipo"]);

        var cancelacion = EscenarioVentas.NuevoId();
        var autorizacion = await w.M.AprobarSolicitudAsync(await w.Cancelar(ajeno.Cancelar, cancelacion));
        await ExigirAsync(HttpStatusCode.OK, w.Cancelar(ajeno.Cancelar, cancelacion, autorizacion));
        var devolucion = EscenarioVentas.NuevoId();
        autorizacion = await w.M.AprobarSolicitudAsync(await w.Devolver(ajeno.Devolver, ajeno.LineaDevolver, ajeno.VersionDevolver, devolucion));
        await ExigirAsync(HttpStatusCode.Created, w.Devolver(ajeno.Devolver, ajeno.LineaDevolver, ajeno.VersionDevolver, devolucion, [autorizacion]));
        await ExigirAsync(HttpStatusCode.OK, w.Regla(ajeno.Regla));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_las_escrituras_de_cotizacion_no_tocan_la_de_otro_vendedor_sin_permiso_de_consultar_todas()
    {
        var w = await CrearAsync();
        using var e = w.E;
        var ajeno = w.Ajeno;
        var colega = await EscenarioCatalogo.UsuarioAsync(e, "colega", [.. EscenarioVentas.Todos, "ven.cotizacion.crear"]);
        var antes = await FotoAsync(e);
        var lineaNueva = EscenarioVentas.NuevoId();

        await ExigirNoExisteAsync("PUT cotización de otro vendedor", ajeno.Editar, id => w.Editar(id, lineaNueva, colega));
        await ExigirNoExisteAsync("convertir la de otro vendedor", ajeno.Editar, id => w.Convertir(id, colega));
        await ExigirNoExisteAsync("venta desde la de otro vendedor", ajeno.Editar, id => w.Confirmar(id, ajeno.LineaEditar, colega));
        await ExigirNoExisteAsync("perder la de otro vendedor", ajeno.Perder, id => w.Perder(id, colega));
        await ExigirSinCambiosAsync(e, antes);

        // Control: las mismas cotizaciones, ya suyas. Lo único que cambia es quién las creó.
        await e.EjecutarAsync($"UPDATE ven_cotizacion SET creado_por = (SELECT id FROM core_usuario WHERE nombre_acceso = 'colega') WHERE id IN ({Lista(ajeno.Editar, ajeno.Perder)})");
        await ExigirAsync(HttpStatusCode.OK, w.Editar(ajeno.Editar, lineaNueva, colega));
        await ExigirAsync(HttpStatusCode.OK, w.Convertir(ajeno.Editar, colega));
        await ExigirAsync(HttpStatusCode.Created, w.Confirmar(ajeno.Editar, lineaNueva, colega));
        await ExigirAsync(HttpStatusCode.OK, w.Perder(ajeno.Perder, colega));
    }
}
