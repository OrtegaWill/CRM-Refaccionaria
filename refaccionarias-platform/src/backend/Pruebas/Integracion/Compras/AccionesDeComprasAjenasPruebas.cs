using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Compras.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-1091, BR-CORE-001, BR-CORE-002 y BR-INV-001: las escrituras por ruta de COM sobre un documento real de OTRA SUCURSAL (misma empresa) y de OTRA EMPRESA (misma sucursal),
/// por separado, responden 404 <c>core.no_existe</c> igual que un identificador inexistente y no dejan efecto. El producto por proveedor es de la empresa, no de la sucursal: solo
/// se prueba con la otra empresa. Ninguna de estas rutas filtra por persona. El proveedor, el concepto y el almacén son propios en las dos partes, para que solo el filtro de
/// empresa o sucursal deje fuera lo ajeno. Cada petición se manda también con una versión vencida: sobre lo ajeno tampoco responde 409, que revelaría que existe. Datos ficticios.
/// </summary>
public sealed class AccionesDeComprasAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Com = "/api/v1/com";

    /// <summary>Una escritura sobre un documento: la ruta según su identificador y el cuerpo según cuánto se desvía la versión de la vigente.</summary>
    private sealed record Caso(string Nombre, HttpMethod Metodo, Func<string, string> Ruta, string Id, Func<int, object> Cuerpo, bool ConVersion = true);

    private sealed class Ajenos
    {
        public List<string> Requisiciones { get; } = [];

        public List<string> Ordenes { get; } = [];

        public List<string> Cotizaciones { get; } = [];

        public List<string> Compras { get; } = [];

        public List<string> Documentos { get; } = [];

        public string Producto { get; set; } = string.Empty;
    }

    private sealed record Mundo(MarcoDeCompras C, string Usuario, Ajenos Ajeno, IReadOnlyList<Caso> Casos, Caso DeProducto)
    {
        public EscenarioDeSesion E => C.E;
    }

    private static string B(object id) => $"UUID_TO_BIN('{id}')";

    private static string Lista(IEnumerable<string> ids) => string.Join(',', ids.Select(B));

    private static async Task<RespuestaHttp> EnviarAsync(EscenarioDeSesion e, string token, HttpMethod metodo, string ruta, object cuerpo) =>
        await e.ConClaveAsync(metodo, ruta, token, cuerpo, Guid.NewGuid().ToString());

    private static async Task<RespuestaHttp> OkAsync(EscenarioDeSesion e, string token, string ruta, object cuerpo, HttpStatusCode esperado)
    {
        var r = await EnviarAsync(e, token, HttpMethod.Post, ruta, cuerpo);
        Assert.True(r.Estado == esperado, $"{ruta}: {r.Numero} {r.Texto}");
        return r;
    }

    private static Task<int> VersionAsync(EscenarioDeSesion e, string tabla, string id) => e.ConsultarEscalarAsync<int>($"SELECT version FROM {tabla} WHERE id = {B(id)}");

    private static async Task<string> MotivoAsync(EscenarioDeSesion e, string token, string clave, string tipo)
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave, descripcion = "Motivo " + clave, tipo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private async Task<Mundo> CrearAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        await e.SerieAsync(c.Admin, "com.orden");
        var serie = await e.PublicarAsync("/api/v1/core/series", c.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        _ = await e.CrearUsuarioConRolAsync(
            "todo",
            [.. MarcoDeCompras.PermisosDeCom, PermisosDeCompras.RequisicionRegistrar, PermisosDeCompras.DocumentoProveedorRegistrar, PermisosDeCompras.CompraAutorizar, "cat.costo.consultar"]);
        var u = await e.TokenDeAsync("todo");
        var cancelarRequisicion = await MotivoAsync(e, c.Admin, "CRQ", "cancelacionRequisicion");
        var rechazar = await MotivoAsync(e, c.Admin, "RRQ", "rechazoRequisicion");
        var cancelarOrden = await MotivoAsync(e, c.Admin, "COR1", "cancelacionOrden");
        var cerrarOrden = await MotivoAsync(e, c.Admin, "CIE", "cierreOrden");
        var cancelarDocumento = await MotivoAsync(e, c.Admin, "CDP", "cancelacionDocumentoProveedor");
        var a = new Ajenos();
        var casos = new List<Caso>();

        // Requisiciones: una para cada acción.
        async Task<(string Id, int Version)> RequisicionAsync()
        {
            var id = Guid.CreateVersion7().ToString();
            _ = await OkAsync(e, u, $"{Com}/requisiciones", new { requisicionId = id, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = c.Producto, cantidad = 10m } } }, HttpStatusCode.Created);
            a.Requisiciones.Add(id);
            return (id, await VersionAsync(e, "com_requisicion", id));
        }

        var r1 = await RequisicionAsync();
        casos.Add(new Caso("cambiar requisición", HttpMethod.Put, id => $"{Com}/requisiciones/{id}", r1.Id, d => new { area = "Mostrador", version = r1.Version + d }));
        var r2 = await RequisicionAsync();
        casos.Add(new Caso("cancelar requisición", HttpMethod.Post, id => $"{Com}/requisiciones/{id}/cancelar", r2.Id, d => new { motivoId = cancelarRequisicion, version = r2.Version + d }));
        var r3 = await RequisicionAsync();
        casos.Add(new Caso("rechazar requisición", HttpMethod.Post, id => $"{Com}/requisiciones/{id}/rechazar", r3.Id, d => new { motivoId = rechazar, version = r3.Version + d }));

        // Órdenes: cada una en el estado que su acción admite.
        async Task<(string Id, int Version)> OrdenAsync(params string[] pasos)
        {
            var id = Guid.CreateVersion7().ToString();
            var cuerpo = new { ordenId = id, proveedorId = c.Proveedor, almacenId = c.Almacen, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = c.Producto, cantidad = 4m, costoUnitario = 100m } } };
            _ = await OkAsync(e, u, $"{Com}/ordenes", cuerpo, HttpStatusCode.Created);
            foreach (var paso in pasos)
            {
                _ = await OkAsync(e, u, $"{Com}/ordenes/{id}/{paso}", new { version = await VersionAsync(e, "com_orden", id) }, HttpStatusCode.OK);
            }

            a.Ordenes.Add(id);
            return (id, await VersionAsync(e, "com_orden", id));
        }

        async Task<string> CompraDeOrdenAsync(string orden)
        {
            var compra = (await e.ObtenerAsync($"{Com}/ordenes/{orden}", u)).Propiedad("compraId")!;
            a.Compras.Add(compra);
            return compra;
        }

        var o1 = await OrdenAsync();
        casos.Add(new Caso("cambiar orden", HttpMethod.Put, id => $"{Com}/ordenes/{id}", o1.Id, d => new { observaciones = "Otra nota", version = o1.Version + d }));
        var o2 = await OrdenAsync();
        casos.Add(new Caso("confirmar orden", HttpMethod.Post, id => $"{Com}/ordenes/{id}/confirmar", o2.Id, d => new { version = o2.Version + d }));
        var o3 = await OrdenAsync("confirmar");
        casos.Add(new Caso("enviar orden", HttpMethod.Post, id => $"{Com}/ordenes/{id}/enviar", o3.Id, d => new { version = o3.Version + d }));
        var o4 = await OrdenAsync("confirmar", "enviar");
        _ = await CompraDeOrdenAsync(o4.Id);
        casos.Add(new Caso("cancelar orden", HttpMethod.Post, id => $"{Com}/ordenes/{id}/cancelar", o4.Id, d => new { motivoId = cancelarOrden, version = o4.Version + d }));
        var o5 = await OrdenAsync("confirmar", "enviar");
        var compraDeO5 = await CompraDeOrdenAsync(o5.Id);
        var lineaDeO5 = (await e.ObtenerAsync($"{Com}/compras/{compraDeO5}", u)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        _ = await OkAsync(e, u, $"{Com}/compras/{compraDeO5}/recepciones", MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaDeO5, 1m, almacen: c.Almacen), HttpStatusCode.Created);
        casos.Add(new Caso("cerrar orden", HttpMethod.Post, id => $"{Com}/ordenes/{id}/cerrar", o5.Id, d => new { motivoId = cerrarOrden, version = o5.Version + d }));

        // Cotización del proveedor.
        var cotizacion = Guid.CreateVersion7().ToString();
        _ = await OkAsync(
            e, u, $"{Com}/cotizaciones-proveedor",
            new { cotizacionId = cotizacion, proveedorId = c.Proveedor, fecha = "2026-01-10", lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = c.Producto, cantidad = 3m, costoUnitario = 90m } } },
            HttpStatusCode.Created);
        a.Cotizaciones.Add(cotizacion);
        var versionDeCotizacion = await VersionAsync(e, "com_cotizacion_proveedor", cotizacion);
        casos.Add(new Caso("descartar cotización", HttpMethod.Post, id => $"{Com}/cotizaciones-proveedor/{id}/descartar", cotizacion, d => new { version = versionDeCotizacion + d }));

        // Compras directas.
        var cambiable = await c.CompraAsync(5m, 100m, "FAC-CAMBIA");
        a.Compras.Add(cambiable.Id);
        var v1 = await VersionAsync(e, "com_compra", cambiable.Id);
        casos.Add(new Caso("cambiar compra", HttpMethod.Put, id => $"{Com}/compras/{id}", cambiable.Id, d => new { observaciones = "Otra nota", version = v1 + d }));
        var cancelable = await c.CompraAsync(5m, 100m, "FAC-CANCELA");
        a.Compras.Add(cancelable.Id);
        var v2 = await VersionAsync(e, "com_compra", cancelable.Id);
        casos.Add(new Caso("cancelar compra", HttpMethod.Post, id => $"{Com}/compras/{id}/cancelar", cancelable.Id, d => new { motivo = "Ya no se pide", version = v2 + d }));
        var cerrable = await c.CompraAsync(5m, 100m, "FAC-CIERRA");
        a.Compras.Add(cerrable.Id);
        _ = await OkAsync(e, u, $"{Com}/compras/{cerrable.Id}/recepciones", MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), cerrable.LineaId, 2m), HttpStatusCode.Created);
        var v3 = await VersionAsync(e, "com_compra", cerrable.Id);
        casos.Add(new Caso("cerrar compra", HttpMethod.Post, id => $"{Com}/compras/{id}/cerrar", cerrable.Id, d => new { motivo = "No llega el resto", version = v3 + d }));
        var recibible = await c.CompraAsync(5m, 100m, "FAC-RECIBE");
        a.Compras.Add(recibible.Id);
        var recepcion = MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), recibible.LineaId, 5m);
        casos.Add(new Caso("recibir", HttpMethod.Post, id => $"{Com}/compras/{id}/recepciones", recibible.Id, _ => recepcion, ConVersion: false));

        // Corrección de una recepción: queda autorizada por otra persona antes de mover lo ajeno, para que el filtro sea la única causa del rechazo (BR-CORE-004).
        var recibida = await c.RecibidaAsync(5m, 100m, "FAC-CORRIGE");
        a.Compras.Add(recibida.Compra);
        var v4 = await VersionAsync(e, "com_compra", recibida.Compra);
        var correccion = Guid.CreateVersion7();
        var pide = await c.CorregirAsync(u, recibida.Recepcion, c.CuerpoDeCorreccion(correccion, recibida.RecepcionLinea, 3m, 0m, v4));
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var autorizacion = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{autorizacion}/aprobar", c.Autoriza, new { motivo = "Error de captura" })).Estado);
        casos.Add(new Caso(
            "corregir recepción", HttpMethod.Post, id => $"{Com}/recepciones/{id}/corregir", recibida.Recepcion,
            d => c.CuerpoDeCorreccion(correccion, recibida.RecepcionLinea, 3m, 0m, v4 + d, autorizacion)));

        // Documento del proveedor con su adeudo en FIN.
        var documentada = await c.RecibidaAsync(2m, 100m, "FAC-DOCUMENTA");
        a.Compras.Add(documentada.Compra);
        var documento = Guid.CreateVersion7().ToString();
        _ = await OkAsync(
            e, u, $"{Com}/documentos-proveedor",
            new
            {
                documentoId = documento,
                tipo = "factura",
                proveedorId = c.Proveedor,
                folioProveedor = "F-900",
                fechaDocumento = "2026-01-10",
                vence = "2026-02-09",
                subtotal = 200m,
                impuestos = 32m,
                origenes = new[] { new { tipo = "com.recepcion", id = documentada.Recepcion } },
            },
            HttpStatusCode.Created);
        a.Documentos.Add(documento);
        var versionDeDocumento = await VersionAsync(e, "com_documento_proveedor", documento);
        casos.Add(new Caso("cancelar documento", HttpMethod.Post, id => $"{Com}/documentos-proveedor/{id}/cancelar", documento, d => new { motivoId = cancelarDocumento, version = versionDeDocumento + d }));

        // Producto por proveedor: es de la empresa.
        var producto = await OkAsync(e, u, $"{Com}/productos-proveedor", new { proveedorId = c.Proveedor, conceptoId = c.Producto, codigoProveedor = "PP-1", esPrincipal = false }, HttpStatusCode.Created);
        a.Producto = producto.Propiedad("id")!;
        var versionDeProducto = await VersionAsync(e, "com_producto_proveedor", a.Producto);
        var deProducto = new Caso("cambiar producto por proveedor", HttpMethod.Put, id => $"{Com}/productos-proveedor/{id}", a.Producto, d => new { codigoProveedor = "PP-2", version = versionDeProducto + d });

        return new Mundo(c, u, a, casos, deProducto);
    }

    private static List<(string Tabla, string Condicion)> FilasDeSucursal(Ajenos a)
    {
        var recepciones = $"SELECT id FROM com_recepcion WHERE compra_id IN ({Lista(a.Compras)})";
        var lineasDeRecepcion = $"SELECT id FROM com_recepcion_linea WHERE recepcion_id IN ({recepciones})";

        // El orden importa: cada condición se apoya en tablas que ya se movieron, nunca en la empresa o la sucursal.
        return
        [
            ("com_requisicion", $"id IN ({Lista(a.Requisiciones)})"),
            ("com_requisicion_linea", $"requisicion_id IN ({Lista(a.Requisiciones)})"),
            ("com_orden", $"id IN ({Lista(a.Ordenes)})"),
            ("com_orden_linea", $"orden_id IN ({Lista(a.Ordenes)})"),
            ("com_cotizacion_proveedor", $"id IN ({Lista(a.Cotizaciones)})"),
            ("com_cotizacion_proveedor_linea", $"cotizacion_id IN ({Lista(a.Cotizaciones)})"),
            ("com_compra", $"id IN ({Lista(a.Compras)})"),
            ("com_compra_linea", $"compra_id IN ({Lista(a.Compras)})"),
            ("com_recepcion", $"compra_id IN ({Lista(a.Compras)})"),
            ("com_recepcion_linea", $"recepcion_id IN ({recepciones})"),
            ("com_costo_historial", $"recepcion_linea_id IN ({lineasDeRecepcion})"),
            ("com_documento_proveedor", $"id IN ({Lista(a.Documentos)})"),
            ("com_documento_proveedor_origen", $"documento_id IN ({Lista(a.Documentos)})"),
            ("fin_documento_pagar", $"id IN (SELECT por_pagar_id FROM com_documento_proveedor WHERE id IN ({Lista(a.Documentos)}))"),
        ];
    }

    /// <summary>Mueve lo ajeno y comprueba que quedó de verdad allá: sin esto, un 404 no probaría nada.</summary>
    private static async Task MoverAsync(Mundo m, string variante, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasDeSucursal(m.Ajeno))
        {
            await m.E.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = {B(empresa)}, sucursal_id = {B(sucursal)} WHERE {condicion}; SET foreign_key_checks = 1");
            var total = await m.E.ContarAsync(tabla, condicion);
            var alla = await m.E.ContarAsync(tabla, $"{condicion} AND empresa_id = {B(empresa)} AND sucursal_id = {B(sucursal)}");
            Assert.True(total > 0 && alla == total, $"{variante} {tabla}: {alla} de {total} filas quedaron en el destino");
        }

        var deProducto = $"id = {B(m.Ajeno.Producto)}";
        await m.E.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE com_producto_proveedor SET empresa_id = {B(empresa)} WHERE {deProducto}; SET foreign_key_checks = 1");
        Assert.Equal(1, await m.E.ContarAsync("com_producto_proveedor", $"{deProducto} AND empresa_id = {B(empresa)}"));
    }

    /// <summary>Filas y suma de verificación de todas las tablas. <c>core_idempotencia</c> se excluye: guarda la clave de cada petición de escritura, también la rechazada.</summary>
    private static async Task<SortedDictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    private static async Task ExigirNoExisteAsync(Mundo m, Caso caso, int desvio)
    {
        var que = $"BR-CORE-001 {caso.Nombre}, versión desviada {desvio}";
        var ajeno = await EnviarAsync(m.E, m.Usuario, caso.Metodo, caso.Ruta(caso.Id), caso.Cuerpo(desvio));
        Assert.True(ajeno.Estado == HttpStatusCode.NotFound, $"{que}: {ajeno.Numero} {ajeno.Texto}");
        Assert.Equal("core.no_existe", ajeno.Codigo);
        var inexistente = await EnviarAsync(m.E, m.Usuario, caso.Metodo, caso.Ruta(Guid.CreateVersion7().ToString()), caso.Cuerpo(desvio));
        Assert.True(inexistente.Estado == HttpStatusCode.NotFound, $"{que} (inexistente): {inexistente.Numero} {inexistente.Texto}");
        Assert.Equal(CuerpoEstable(inexistente), CuerpoEstable(ajeno));
    }

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_las_escrituras_de_compras_sobre_un_documento_ajeno_no_existen_ni_dejan_efecto(string variante)
    {
        var m = await CrearAsync();
        using var e = m.E;
        var otraEmpresa = variante == "otra_empresa";
        var (empresa, sucursal) = otraEmpresa
            ? (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId)
            : (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(m, variante, empresa, sucursal);
        var antes = await FotoDeTablasAsync(e);

        foreach (var caso in otraEmpresa ? [.. m.Casos, m.DeProducto] : m.Casos)
        {
            if (caso.ConVersion)
            {
                await ExigirNoExisteAsync(m, caso, 50);
            }

            await ExigirNoExisteAsync(m, caso, 0);
        }

        Assert.Equal(antes, await FotoDeTablasAsync(e));

        // Control: los mismos documentos, devueltos, con las mismas peticiones y la misma autorización.
        await MoverAsync(m, variante, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        var movimientos = await e.ContarAsync("inv_movimiento");
        foreach (var caso in m.Casos.Append(m.DeProducto))
        {
            var r = await EnviarAsync(e, m.Usuario, caso.Metodo, caso.Ruta(caso.Id), caso.Cuerpo(0));
            Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, $"control {caso.Nombre}: {r.Numero} {r.Texto}");
        }

        // La recepción de 5 y la corrección de 2 son los dos movimientos que faltaban (BR-INV-001).
        Assert.Equal(movimientos + 2, await e.ContarAsync("inv_movimiento"));
    }
}
