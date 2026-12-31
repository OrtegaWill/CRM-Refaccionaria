using System.Globalization;
using System.Net;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Aislamiento de las lecturas de documentos de INV (conteos, ajustes, traspasos, traspasos por recibir y solicitudes entre sucursales) con documentos reales de
/// OTRA SUCURSAL y de OTRA EMPRESA (BR-CORE-001, BR-CORE-002; IT-1074). Cada documento propio lleva además una línea colgada con otra empresa o sucursal, para probar el
/// filtro de las líneas. En ajustes, quien solo solicita ve los suyos (SPEC-INV-002 §5.1). Las copias recibidas (SPEC-INV-003 §5.1) son de la sucursal que las recibe. Datos ficticios.
/// </summary>
public sealed class DocumentosDeInventarioAjenosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid TerceraSucursalId = Guid.Parse("00000000-0000-7000-8000-00000000f0a7");

    private sealed record Juego(string Almacen, string Destino, string Producto, string Conteo, string Ajuste, string Traspaso, string Entrante, string Enviada, string Recibida);

    private sealed record Mundo(EscenarioDeSesion E, string Admin, string Solicitante, Juego Propio, Juego Ajeno, string Colgado, string AjusteDelSolicitante);

    private sealed record Documento(string Tabla, string Lineas, string Columna, Func<Juego, string> Id);

    private static readonly Documento[] Documentos =
    [
        new("inv_conteo", "inv_conteo_linea", "conteo_id", j => j.Conteo),
        new("inv_ajuste", "inv_ajuste_linea", "ajuste_id", j => j.Ajuste),
        new("inv_traspaso", "inv_traspaso_linea", "traspaso_id", j => j.Traspaso),
        new("inv_traspaso_entrante", "inv_traspaso_entrante_linea", "traspaso_entrante_id", j => j.Entrante),
        new("inv_solicitud_red", "inv_solicitud_red_linea", "solicitud_id", j => j.Enviada),
        new("inv_solicitud_red_recibida", "inv_solicitud_red_recibida_linea", "solicitud_recibida_id", j => j.Recibida),
    ];

    private static string B(object id) => $"UUID_TO_BIN('{id}')";

    private static async Task<string> CreadoAsync(EscenarioDeSesion e, string ruta, string token, object cuerpo)
    {
        var r = await e.PublicarAsync(ruta, token, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, $"{ruta}: {r.Numero} {r.Texto}");
        return r.Propiedad("id")!;
    }

    private static Task<string> AjusteAsync(EscenarioDeSesion e, string token, string motivo, string almacen, string producto) =>
        CreadoAsync(e, "/api/v1/inv/ajustes", token, new { clase = "ajuste", almacenId = almacen, motivoId = motivo, lineas = new[] { new { conceptoId = producto, sentido = 1, cantidad = 2 } } });

    /// <summary>Los documentos que llegan de otra sucursal (y la solicitud hacia otra) se siembran por SQL, con las llaves foráneas activas; el otro extremo es una tercera sucursal.</summary>
    private static async Task<(string Entrante, string Enviada, string Recibida)> SembrarRedAsync(EscenarioDeSesion e, string almacen, string producto, string clave)
    {
        var (entrante, enviada, recibida) = (Guid.CreateVersion7().ToString(), Guid.CreateVersion7().ToString(), Guid.CreateVersion7().ToString());
        var (empresa, sucursal, otra, ahora) = (B(EscenarioDeSesion.EmpresaId), B(EscenarioDeSesion.SucursalId), B(TerceraSucursalId), "UTC_TIMESTAMP(3)");
        var usuario = $"(SELECT id FROM core_usuario ORDER BY creado_en LIMIT 1)";
        await e.EjecutarAsync(
            "INSERT INTO inv_traspaso_entrante (id, empresa_id, sucursal_id, sucursal_origen_id, folio_origen, estado, enviado_en, recibido_en, creado_en) "
            + $"VALUES ({B(entrante)}, {empresa}, {sucursal}, {otra}, 'TE-{clave}', 'enviado', {ahora}, {ahora}, {ahora})");
        await e.EjecutarAsync(
            "INSERT INTO inv_traspaso_entrante_linea (id, empresa_id, sucursal_id, traspaso_entrante_id, concepto_id, cantidad_enviada, costo_envio, creado_en) "
            + $"VALUES ({B(Guid.CreateVersion7())}, {empresa}, {sucursal}, {B(entrante)}, {B(producto)}, 4, 12.34, {ahora})");
        await e.EjecutarAsync(
            "INSERT INTO inv_solicitud_red (id, empresa_id, sucursal_id, folio, sucursal_origen_id, almacen_destino_id, solicitado_por, solicitado_en, creado_en) "
            + $"VALUES ({B(enviada)}, {empresa}, {sucursal}, 'SE-{clave}', {otra}, {B(almacen)}, {usuario}, {ahora}, {ahora})");
        await e.EjecutarAsync(
            "INSERT INTO inv_solicitud_red_linea (id, empresa_id, sucursal_id, solicitud_id, concepto_id, cantidad, creado_en) "
            + $"VALUES ({B(Guid.CreateVersion7())}, {empresa}, {sucursal}, {B(enviada)}, {B(producto)}, 6, {ahora})");
        await e.EjecutarAsync(
            "INSERT INTO inv_solicitud_red_recibida (id, empresa_id, sucursal_id, sucursal_destino_id, folio_destino, solicitada_en, recibido_en, creado_en) "
            + $"VALUES ({B(recibida)}, {empresa}, {sucursal}, {otra}, 'SR-{clave}', {ahora}, {ahora}, {ahora})");
        await e.EjecutarAsync(
            "INSERT INTO inv_solicitud_red_recibida_linea (id, empresa_id, sucursal_id, solicitud_recibida_id, concepto_id, cantidad, creado_en) "
            + $"VALUES ({B(Guid.CreateVersion7())}, {empresa}, {sucursal}, {B(recibida)}, {B(producto)}, 8, {ahora})");
        return (entrante, enviada, recibida);
    }

    private static async Task<Juego> JuegoAsync(EscenarioDeSesion e, string admin, string solicitaAjuste, string unidad, string motivo, string clave)
    {
        var almacen = await e.AlmacenAsync(admin, clave + "-A");
        var destino = await e.AlmacenAsync(admin, clave + "-B");
        var producto = await e.ProductoAsync(admin, unidad, "AISL-" + clave);
        var entrada = await e.EntradaAsync(admin, producto, almacen, 9m, 11.41m);
        Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);
        var ajuste = await AjusteAsync(e, solicitaAjuste, motivo, almacen, producto);
        var traspaso = await CreadoAsync(e, "/api/v1/inv/traspasos", admin, new { almacenOrigenId = almacen, almacenDestinoId = destino, lineas = new[] { new { conceptoId = producto, cantidad = 3 } } });
        var conteo = await CreadoAsync(e, "/api/v1/inv/conteos", admin, new { almacenId = almacen, tipo = "ciclico", conceptoIds = new[] { producto } });
        var (entrante, enviada, recibida) = await SembrarRedAsync(e, almacen, producto, clave);
        return new Juego(almacen, destino, producto, conteo, ajuste, traspaso, entrante, enviada, recibida);
    }

    private async Task<Mundo> CrearAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var solicitante = await e.UsuarioAsync("solicita", [PermisosDeInventarios.AjusteSolicitar]);
        foreach (var serie in new[] { "inv.conteo", "inv.ajuste", "inv.traspaso" })
        {
            await e.SerieAsync(admin, serie);
        }

        await e.EjecutarAsync(
            "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES "
            + $"({B(TerceraSucursalId)}, {B(EscenarioDeSesion.EmpresaId)}, 'S7', 'Sucursal Siete', UTC_TIMESTAMP(3))");
        var unidad = await e.UnidadAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        var propio = await JuegoAsync(e, admin, admin, unidad, motivo, "PROPIO");

        // El ajuste ajeno lo pide quien solo solicita: así su consulta lo deja fuera solo por empresa o sucursal, no por la persona.
        var ajeno = await JuegoAsync(e, admin, solicitante, unidad, motivo, "SEPARADO");
        var colgado = await e.ProductoAsync(admin, unidad, "AISL-COLGADA");
        var delSolicitante = await AjusteAsync(e, solicitante, motivo, propio.Almacen, propio.Producto);
        return new Mundo(e, admin, solicitante, propio, ajeno, colgado, delSolicitante);
    }

    /// <summary>Una línea más en cada documento propio, del producto colgado, con la empresa y sucursal dadas.</summary>
    private static async Task ColgarLineasAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        var (e, s, ahora) = (B(empresa), B(sucursal), "UTC_TIMESTAMP(3)");
        foreach (var d in Documentos)
        {
            var (columnas, valores) = d.Lineas switch
            {
                "inv_conteo_linea" => ("existencia_foto", "0"),
                "inv_ajuste_linea" => ("sentido, cantidad", "1, 5"),
                "inv_traspaso_linea" => ("cantidad_solicitada", "5"),
                "inv_traspaso_entrante_linea" => ("cantidad_enviada, costo_envio", "5, 1"),
                _ => ("cantidad", "5"),
            };
            await m.E.EjecutarAsync(
                $"INSERT INTO {d.Lineas} (id, empresa_id, sucursal_id, {d.Columna}, concepto_id, {columnas}, creado_en) VALUES "
                + $"({B(Guid.CreateVersion7())}, {e}, {s}, {B(d.Id(m.Propio))}, {B(m.Colgado)}, {valores}, {ahora})");
        }
    }

    private static (string Tabla, string Condicion)[] FilasAjenas(Mundo m) =>
    [
        ("inv_almacen", $"id IN ({B(m.Ajeno.Almacen)}, {B(m.Ajeno.Destino)})"),
        .. Documentos.Select(d => (d.Tabla, $"id = {B(d.Id(m.Ajeno))}")),
        .. Documentos.Select(d => (d.Lineas, $"{d.Columna} = {B(d.Id(m.Ajeno))}")),
        .. Documentos.Select(d => (d.Lineas, $"concepto_id = {B(m.Colgado)}")),
    ];

    private static async Task MoverAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            await m.E.EjecutarAsync($"UPDATE {tabla} SET empresa_id = {B(empresa)}, sucursal_id = {B(sucursal)} WHERE {condicion}");
        }
    }

    /// <summary>Lo ajeno existe y quedó de verdad en la empresa y sucursal dadas: sin esto, un 404 o una lista sin el dato no probaría nada.</summary>
    private static async Task ExigirAjenoAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            var total = await m.E.ContarAsync(tabla, condicion);
            var alla = await m.E.ContarAsync(tabla, $"{condicion} AND empresa_id = {B(empresa)} AND sucursal_id = {B(sucursal)}");
            Assert.True(total > 0 && alla == total, $"{tabla}: {alla} de {total} filas quedaron ajenas");
        }
    }

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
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

    private static async Task<RespuestaHttp> LeerAsync(Mundo m, string ruta, string? token = null)
    {
        var r = await m.E.ObtenerAsync(ruta, token ?? m.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {r.Numero} {r.Texto}");
        return r;
    }

    /// <summary>La lista trae exactamente los documentos <paramref name="esperados"/>, en <c>total</c> y en <c>datos</c>.</summary>
    private static async Task<JsonElement> ExigirListaAsync(Mundo m, string ruta, string? token, params string[] esperados)
    {
        var r = await LeerAsync(m, ruta, token);
        var datos = r.Cuerpo.GetProperty("datos");
        Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == esperados.Length, $"BR-CORE-001 {ruta}: total {r.Texto}");
        var ids = datos.EnumerateArray().Select(d => d.GetProperty("id").GetString()!).Order(StringComparer.Ordinal);
        Assert.True(esperados.Order(StringComparer.Ordinal).SequenceEqual(ids), $"BR-CORE-001 {ruta}: datos {r.Texto}");
        return datos;
    }

    /// <summary>El documento trae exactamente las líneas de los productos dados, con la cantidad esperada en la primera.</summary>
    private static void ExigirLineas(string que, JsonElement documento, string? campo, decimal cantidad, params string[] productos)
    {
        var lineas = documento.GetProperty("lineas");
        var conceptos = lineas.EnumerateArray().Select(l => l.GetProperty("conceptoId").GetString()!).Order(StringComparer.Ordinal);
        Assert.True(productos.Order(StringComparer.Ordinal).SequenceEqual(conceptos), $"BR-CORE-001 líneas de {que}: {documento.GetRawText()}");
        if (campo is not null && productos.Length == 1)
        {
            Assert.Equal(cantidad, lineas[0].GetProperty(campo).GetDecimal());
        }
    }

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    private static async Task ExigirNoExisteAsync(Mundo m, string ruta, string ajeno, string? token = null)
    {
        var r = await m.E.ObtenerAsync($"{ruta}/{ajeno}", token ?? m.Admin);
        var nada = await m.E.ObtenerAsync($"{ruta}/{Guid.NewGuid()}", token ?? m.Admin);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {ruta} ajeno: {r.Numero} {r.Texto}");
        Assert.Equal(HttpStatusCode.NotFound, nada.Estado);
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
    }

    /// <summary>Detalle y lista de cada documento propio, con sus líneas: solo las de los productos dados.</summary>
    private static async Task ExigirLineasDeLoPropioAsync(Mundo m, params string[] productos)
    {
        var p = m.Propio;
        var una = productos.Length == 1;

        // Conteos: la lista no trae líneas, solo cuántas son; el detalle, con y sin búsqueda.
        var conteo = (await LeerAsync(m, $"/api/v1/inv/conteos/{p.Conteo}")).Cuerpo;
        Assert.True(conteo.GetProperty("totalLineas").GetInt32() == productos.Length, $"BR-CORE-001 total de líneas del conteo: {conteo.GetRawText()}");
        ExigirLineas("conteo", conteo, null, 0m, productos);
        var listado = (await LeerAsync(m, $"/api/v1/inv/conteos?almacenId={p.Almacen}")).Cuerpo.GetProperty("datos")[0];
        Assert.True(listado.GetProperty("totalLineas").GetInt32() == productos.Length, $"BR-CORE-001 total de líneas en la lista de conteos: {listado.GetRawText()}");
        var buscado = (await LeerAsync(m, $"/api/v1/inv/conteos/{p.Conteo}?q=AISL-COLGADA")).Cuerpo;
        Assert.True(buscado.GetProperty("totalLineas").GetInt32() == (una ? 0 : 1), $"BR-CORE-001 búsqueda en el conteo: {buscado.GetRawText()}");
        ExigirLineas("conteo buscado", buscado, null, 0m, una ? [] : [m.Colgado]);

        ExigirLineas("ajuste", (await LeerAsync(m, $"/api/v1/inv/ajustes/{p.Ajuste}")).Cuerpo, "cantidad", 2m, productos);
        ExigirLineas("traspaso", (await LeerAsync(m, $"/api/v1/inv/traspasos/{p.Traspaso}")).Cuerpo, "cantidadSolicitada", 3m, productos);
        ExigirLineas("traspaso entrante", (await LeerAsync(m, $"/api/v1/inv/traspasos-entrantes/{p.Entrante}")).Cuerpo, "cantidadEnviada", 4m, productos);

        foreach (var (direccion, id, cantidad) in new[] { ("enviadas", p.Enviada, 6m), ("recibidas", p.Recibida, 8m) })
        {
            var datos = (await LeerAsync(m, $"/api/v1/inv/solicitudes-red?direccion={direccion}")).Cuerpo.GetProperty("datos");
            var solicitud = datos.EnumerateArray().Single(d => d.GetProperty("id").GetString() == id);
            ExigirLineas("solicitud " + direccion, solicitud, "cantidad", cantidad, productos);
        }
    }

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_los_documentos_de_inventario_no_muestran_nada_de(string variante)
    {
        var m = await CrearAsync();
        using var e = m.E;
        var otraSucursal = variante == "otra_sucursal";
        var empresa = otraSucursal ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.OtraEmpresaId;
        var sucursal = otraSucursal ? EscenarioDeSesion.OtraSucursalId : EscenarioDeSesion.SucursalId;
        await ColgarLineasAsync(m, empresa, sucursal);
        await MoverAsync(m, empresa, sucursal);
        await ExigirAjenoAsync(m, empresa, sucursal);
        var antes = await FotoDeTablasAsync(e);
        var (p, a) = (m.Propio, m.Ajeno);

        // Detalles ajenos: igual que un identificador inexistente.
        await ExigirNoExisteAsync(m, "/api/v1/inv/conteos", a.Conteo);
        await ExigirNoExisteAsync(m, "/api/v1/inv/ajustes", a.Ajuste);
        await ExigirNoExisteAsync(m, "/api/v1/inv/ajustes", a.Ajuste, m.Solicitante);
        await ExigirNoExisteAsync(m, "/api/v1/inv/traspasos", a.Traspaso);
        await ExigirNoExisteAsync(m, "/api/v1/inv/traspasos-entrantes", a.Entrante);

        // Listas: solo lo de la sesión, en renglones y en total.
        await ExigirListaAsync(m, "/api/v1/inv/conteos", null, p.Conteo);
        await ExigirListaAsync(m, $"/api/v1/inv/conteos?almacenId={a.Almacen}", null);
        await ExigirListaAsync(m, "/api/v1/inv/ajustes", null, p.Ajuste, m.AjusteDelSolicitante);
        await ExigirListaAsync(m, $"/api/v1/inv/ajustes?almacenId={a.Almacen}", null);
        await ExigirListaAsync(m, $"/api/v1/inv/ajustes?conceptoId={a.Producto}", null);
        await ExigirListaAsync(m, "/api/v1/inv/traspasos", null, p.Traspaso);
        await ExigirListaAsync(m, $"/api/v1/inv/traspasos?almacenOrigenId={a.Almacen}", null);
        await ExigirListaAsync(m, "/api/v1/inv/traspasos-entrantes", null, p.Entrante);
        await ExigirListaAsync(m, "/api/v1/inv/solicitudes-red", null, p.Enviada);
        await ExigirListaAsync(m, "/api/v1/inv/solicitudes-red?direccion=recibidas", null, p.Recibida);

        // Quien solo solicita ajustes ve el suyo, no el de otra persona de la misma sucursal.
        await ExigirListaAsync(m, "/api/v1/inv/ajustes", m.Solicitante, m.AjusteDelSolicitante);
        await ExigirNoExisteAsync(m, "/api/v1/inv/ajustes", p.Ajuste, m.Solicitante);
        ExigirLineas("ajuste del solicitante", (await LeerAsync(m, $"/api/v1/inv/ajustes/{m.AjusteDelSolicitante}", m.Solicitante)).Cuerpo, "cantidad", 2m, p.Producto);

        // Lo propio, con valores y sin la línea colgada de otra empresa o sucursal.
        await ExigirLineasDeLoPropioAsync(m, p.Producto);

        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Where(x => despues[x.Key] != x.Value).Select(x => $"{x.Key}: {x.Value} -> {despues[x.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: las lecturas ajenas no pueden escribir nada: " + string.Join("; ", cambios));
        await ExigirAjenoAsync(m, empresa, sucursal);

        // Control: con todo de vuelta en la sesión, lo mismo responde con datos. Así, los 404 y las ausencias de arriba solo los explica el filtro.
        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirListaAsync(m, "/api/v1/inv/conteos", null, p.Conteo, a.Conteo);
        await ExigirListaAsync(m, $"/api/v1/inv/conteos?almacenId={a.Almacen}", null, a.Conteo);
        await ExigirListaAsync(m, "/api/v1/inv/ajustes", null, p.Ajuste, m.AjusteDelSolicitante, a.Ajuste);
        await ExigirListaAsync(m, "/api/v1/inv/ajustes", m.Solicitante, m.AjusteDelSolicitante, a.Ajuste);
        await ExigirListaAsync(m, $"/api/v1/inv/ajustes?almacenId={a.Almacen}", null, a.Ajuste);
        await ExigirListaAsync(m, $"/api/v1/inv/ajustes?conceptoId={a.Producto}", null, a.Ajuste);
        await ExigirListaAsync(m, "/api/v1/inv/traspasos", null, p.Traspaso, a.Traspaso);
        await ExigirListaAsync(m, $"/api/v1/inv/traspasos?almacenOrigenId={a.Almacen}", null, a.Traspaso);
        await ExigirListaAsync(m, "/api/v1/inv/traspasos-entrantes", null, p.Entrante, a.Entrante);
        await ExigirListaAsync(m, "/api/v1/inv/solicitudes-red", null, p.Enviada, a.Enviada);
        await ExigirListaAsync(m, "/api/v1/inv/solicitudes-red?direccion=recibidas", null, p.Recibida, a.Recibida);
        foreach (var (ruta, id, token) in new[]
        {
            ("conteos", a.Conteo, m.Admin), ("ajustes", a.Ajuste, m.Admin), ("ajustes", a.Ajuste, m.Solicitante), ("traspasos", a.Traspaso, m.Admin), ("traspasos-entrantes", a.Entrante, m.Admin),
        })
        {
            Assert.Equal(id, (await LeerAsync(m, $"/api/v1/inv/{ruta}/{id}", token)).Propiedad("id"));
        }

        Assert.Equal(p.Ajuste, (await LeerAsync(m, $"/api/v1/inv/ajustes/{p.Ajuste}")).Propiedad("id"));
        await ExigirLineasDeLoPropioAsync(m, p.Producto, m.Colgado);
    }
}
