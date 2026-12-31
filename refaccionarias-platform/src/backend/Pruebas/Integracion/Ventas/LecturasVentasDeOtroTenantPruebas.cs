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
/// IT-1080 (VEN; BR-CORE-001, BR-CORE-002, BR-VEN-007; SPEC-VEN-001 y SPEC-VEN-002): las lecturas por identificador de VEN (documento, cotización y su PDF, anticipo, devolución y regla de
/// descuento) con un recurso real de OTRA EMPRESA con la MISMA sucursal o de la MISMA EMPRESA con OTRA sucursal. Responden 404 <c>core.no_existe</c> con el mismo cuerpo que un identificador que
/// no existe, sin el identificador ni el folio ni el cliente ajenos y sin escribir nada. Se prueba con la fila raíz sola movida (los hijos quedan en la sesión y delatan un filtro faltante) y con todo
/// movido. Después todo vuelve a su sitio y el control exige 200 con datos, para que el 404 solo lo explique el filtro. La regla de descuento no tiene sucursal (<c>ReglasDeDescuento.cs</c>,
/// <c>Seleccion</c>): solo se prueba con otra empresa. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class LecturasVentasDeOtroTenantPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ven = "/api/v1/ven";
    private const string Marca = "Cliente Ajeno 1080";
    private const decimal Precio = 100m;

    private sealed record Juego(string Documento, string Cotizacion, string Anticipo, string Devolucion, string Regla, string FolioDocumento, string FolioCotizacion);

    private static string Bin(string id) => $"UUID_TO_BIN('{id}')";

    private static async Task<RespuestaHttp> ExigirAsync(HttpStatusCode estado, Task<RespuestaHttp> llamada)
    {
        var r = await llamada;
        Assert.True(r.Estado == estado, $"{r.Numero} {r.Texto}");
        return r;
    }

    private static async Task<(MundoDeCorrecciones M, string Actor, Juego J)> CrearAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await EscenarioCorrecciones.CrearAsync(mysql, migraciones);
        var e = m.E;
        await e.SerieAsync(m.T.Admin, "ven.anticipo");
        await e.SerieAsync(m.T.Admin, "ven.cotizacion");
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var actor = await EscenarioCatalogo.UsuarioAsync(
            e, "actor", [.. EscenarioVentas.Todos, "ven.cotizacion.crear", "ven.cotizacion.consultar_todas", "ven.venta.cancelar", "ven.devolucion.registrar", "ven.anticipo.recibir"]);
        var cliente = await e.ClienteAsync(m.T, Marca);
        var producto = await e.ProductoAsync(m.T, "LEC-1080", Precio, existencia: 50m);

        // Documento pendiente de cobro y otro cobrado con una pieza devuelta (de ahí sale la devolución).
        var documento = await m.VenderAsync([new(producto, 1m)], cliente);
        var cobrado = EscenarioVentas.NuevoId();
        var linea = new LineaDePrueba(producto, 2m);
        _ = await ExigirAsync(HttpStatusCode.Created, e.ConClaveAsync(
            HttpMethod.Post, $"{Ven}/documentos", m.Cajero, new { documentoId = cobrado, clienteId = cliente, lineas = new[] { linea.Cuerpo }, totalEsperado = 2m * Precio, aCredito = false }, null));
        await m.CobrarAsync(cobrado, 2m * Precio);
        _ = await ExigirAsync(HttpStatusCode.Created, m.DevolverAutorizadaAsync(cobrado, [EscenarioCorrecciones.Linea(linea.Id, 1m)]));
        var devolucion = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_devolucion WHERE documento_id = {Bin(cobrado)}");

        var cotizacion = EscenarioVentas.NuevoId();
        _ = await ExigirAsync(HttpStatusCode.Created, e.ConClaveAsync(
            HttpMethod.Post, $"{Ven}/cotizaciones", actor,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new object[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 1m } }, totalEsperado = Precio }, null));

        var anticipo = EscenarioVentas.NuevoId();
        var recibido = await e.EnProcesoAsync(actor, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
            new RecibirAnticipoComando(Guid.Parse(anticipo), Guid.Parse(cliente), null, null, "Prueba", 50m, null), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Mensaje);

        var regla = await ExigirAsync(HttpStatusCode.Created, e.ConClaveAsync(
            HttpMethod.Post, $"{Ven}/reglas-descuento", actor, new { tipo = "producto", nombre = "Regla ajena 1080", conceptoId = producto, porcentaje = 11.17m, vigenteDesde = "2099-01-01T00:00:00Z" }, null));

        var folioDocumento = await e.ConsultarEscalarAsync<string>($"SELECT folio FROM ven_documento WHERE id = {Bin(documento)}");
        var folioCotizacion = await e.ConsultarEscalarAsync<string>($"SELECT folio FROM ven_cotizacion WHERE id = {Bin(cotizacion)}");
        return (m, actor, new Juego(documento, cotizacion, anticipo, devolucion, regla.Propiedad("id")!, folioDocumento, folioCotizacion));
    }

    private sealed record Lectura(string Nombre, Func<Juego, string> Id, Func<string, string> Ruta, bool SoloEmpresa, Func<RespuestaHttp, string, bool> TraeDatos);

    private static readonly Lectura[] Lecturas =
    [
        new("GET documento", j => j.Documento, id => $"{Ven}/documentos/{id}", false, (r, id) => r.Propiedad("id") == id),
        new("GET cotización", j => j.Cotizacion, id => $"{Ven}/cotizaciones/{id}", false, (r, id) => r.Propiedad("id") == id),
        new("GET cotización PDF", j => j.Cotizacion, id => $"{Ven}/cotizaciones/{id}/pdf", false, (r, _) => r.Texto.StartsWith("%PDF", StringComparison.Ordinal)),
        new("GET anticipo", j => j.Anticipo, id => $"{Ven}/anticipos/{id}", false, (r, id) => r.Propiedad("id") == id),
        new("GET devolución", j => j.Devolucion, id => $"{Ven}/devoluciones/{id}", false, (r, id) => r.Propiedad("id") == id),
        new("GET regla de descuento", j => j.Regla, id => $"{Ven}/reglas-descuento/{id}", true, (r, id) => r.Propiedad("id") == id),
    ];

    private sealed record Filas(string Tabla, string Condicion, bool ConSucursal = true);

    /// <summary>Las filas raíz (la que la lectura pide por identificador) o todo el juego (encabezados, líneas, lo que cuelga de ellas y la regla, que es solo de empresa).</summary>
    private static Filas[] Seleccion(Juego j, bool todo, bool deOtraEmpresa)
    {
        var devoluciones = $"(SELECT id FROM ven_devolucion WHERE id = {Bin(j.Devolucion)})";
        var documentoDeLaDevolucion = $"(SELECT documento_id FROM ven_devolucion WHERE id = {Bin(j.Devolucion)})";
        Filas[] raiz =
        [
            new("ven_documento", $"id IN ({Bin(j.Documento)}, {documentoDeLaDevolucion})"), new("ven_cotizacion", $"id = {Bin(j.Cotizacion)}"), new("ven_anticipo", $"id = {Bin(j.Anticipo)}"),
            new("ven_devolucion", $"id = {Bin(j.Devolucion)}"),
        ];
        if (!todo)
        {
            return deOtraEmpresa ? [.. raiz, new("ven_regla_descuento", $"id = {Bin(j.Regla)}", false)] : raiz;
        }

        var documentos = $"{Bin(j.Documento)}, {documentoDeLaDevolucion}";
        var lineasDeVenta = $"(SELECT id FROM ven_documento_linea WHERE documento_id IN ({documentos}))";
        var lineasCotizadas = $"(SELECT id FROM ven_cotizacion_linea WHERE cotizacion_id = {Bin(j.Cotizacion)})";
        Filas[] hijos =
        [
            new("ven_documento_linea", $"documento_id IN ({documentos})"), new("ven_documento_pago_aplicado", $"documento_id IN ({documentos})"),
            new("ven_documento_linea_impuesto", $"linea_id IN {lineasDeVenta}", false), new("ven_cotizacion_linea", $"cotizacion_id = {Bin(j.Cotizacion)}"),
            new("ven_cotizacion_linea_impuesto", $"linea_id IN {lineasCotizadas}", false), new("ven_devolucion_linea", $"devolucion_id IN {devoluciones}"),
            new("ven_devolucion_linea_impuesto", $"devolucion_linea_id IN (SELECT id FROM ven_devolucion_linea WHERE devolucion_id IN {devoluciones})", false),
        ];
        return [.. raiz, .. hijos, .. (deOtraEmpresa ? new[] { new Filas("ven_regla_descuento", $"id = {Bin(j.Regla)}", false) } : [])];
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
        Assert.True(cambios.Count == 0, "BR-CORE-002: leer lo ajeno no puede escribir: " + string.Join(", ", cambios));
    }

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    [Theory(Timeout = 600_000)]
    [InlineData("otra_sucursal", "solo la fila raíz")]
    [InlineData("otra_sucursal", "todo el juego")]
    [InlineData("otra_empresa", "solo la fila raíz")]
    [InlineData("otra_empresa", "todo el juego")]
    public async Task BR_CORE_001_002_las_lecturas_por_identificador_de_ventas_no_ven_lo_de(string variante, string alcance)
    {
        var (m, actor, juego) = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var deOtraEmpresa = variante == "otra_empresa";
        var empresa = deOtraEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.EmpresaId;
        var sucursal = deOtraEmpresa ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId;
        var filas = Seleccion(juego, alcance == "todo el juego", deOtraEmpresa);

        // Control previo: con todo en la sesión cada lectura da 200 con datos (si no, un 404 posterior no probaría nada).
        foreach (var l in Lecturas)
        {
            var propia = await e.ObtenerAsync(l.Ruta(l.Id(juego)), actor);
            Assert.True(propia.Estado == HttpStatusCode.OK && l.TraeDatos(propia, l.Id(juego)), $"control previo {l.Nombre}: {propia.Numero} {propia.Texto}");
        }

        await MoverAsync(e, filas, empresa, sucursal);
        await ExigirUbicacionAsync(e, filas, empresa, sucursal);
        var antes = await FotoAsync(e);

        foreach (var l in Lecturas.Where(x => deOtraEmpresa || !x.SoloEmpresa))
        {
            var ajeno = l.Id(juego);
            var r = await e.ObtenerAsync(l.Ruta(ajeno), actor);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {l.Nombre} ({variante}, {alcance}): {r.Numero} {r.Texto}");
            Assert.Equal("core.no_existe", r.Codigo);
            var nada = await e.ObtenerAsync(l.Ruta(EscenarioVentas.NuevoId()), actor);
            Assert.True(nada.Estado == HttpStatusCode.NotFound, $"{l.Nombre} inexistente: {nada.Numero} {nada.Texto}");
            Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
            foreach (var secreto in new[] { ajeno, Marca, juego.FolioDocumento, juego.FolioCotizacion })
            {
                Assert.DoesNotContain(secreto, r.Texto, StringComparison.Ordinal);
            }
        }

        await ExigirSinCambiosAsync(e, antes);
        await ExigirUbicacionAsync(e, filas, empresa, sucursal);

        // Control posterior: el mismo recurso devuelto a su dueño se lee con datos. Así el 404 solo lo explica el filtro.
        await MoverAsync(e, filas, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirUbicacionAsync(e, filas, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        foreach (var l in Lecturas)
        {
            var r = await e.ObtenerAsync(l.Ruta(l.Id(juego)), actor);
            Assert.True(r.Estado == HttpStatusCode.OK && l.TraeDatos(r, l.Id(juego)), $"control posterior {l.Nombre}: {r.Numero} {r.Texto}");
        }
    }
}
