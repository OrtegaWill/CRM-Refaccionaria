using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-1080 (POS; BR-CORE-001, BR-CORE-002; SPEC-POS-001): <c>GET /pos/ventas-espera/{id}</c> con una venta en espera real de OTRA EMPRESA (misma sucursal) o de OTRA SUCURSAL (misma empresa)
/// responde 404 <c>core.no_existe</c> con el mismo cuerpo que un identificador inexistente, sin su etiqueta ni su identificador y sin escribir nada. Se mueve primero solo la fila de la venta (sus
/// líneas quedan en la sesión) y luego todo lo que cuelga de ella. Con la fila devuelta el control exige 200 con sus líneas. Literales propios (L4); datos ficticios. Las demás lecturas de POS
/// por identificador (caja, turno, movimientos, pago, comprobante) ya las prueban IT-1094 y <c>LecturaHistoricaCajaPruebas</c>.
/// </summary>
public sealed class LecturaDeVentaEnEsperaAjenaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Etiqueta = "Etiqueta ajena 1080";

    private static string Bin(string id) => $"UUID_TO_BIN('{id}')";

    private static async Task<List<string>> TablasAsync(EscenarioDeSesion e, string patron)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND {patron}", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    /// <summary>Filas y <c>CHECKSUM TABLE</c> de todas las tablas, salvo <c>core_idempotencia</c> (el registro de la petición, no un efecto).</summary>
    private static async Task<Dictionary<string, (long Filas, long Suma)>> FotoAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var foto = new Dictionary<string, (long, long)>();
        foreach (var tabla in await TablasAsync(e, "table_name <> 'core_idempotencia'"))
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = (filas, suma.IsDBNull(1) ? 0 : suma.GetInt64(1));
        }

        return foto;
    }

    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    [Theory(Timeout = 600_000)]
    [InlineData("otra_sucursal", "solo la fila de la venta")]
    [InlineData("otra_sucursal", "la venta y lo que cuelga de ella")]
    [InlineData("otra_empresa", "solo la fila de la venta")]
    [InlineData("otra_empresa", "la venta y lo que cuelga de ella")]
    public async Task BR_CORE_001_002_la_lectura_de_una_venta_en_espera_no_ve_la_de(string variante, string alcance)
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var id = Guid.CreateVersion7().ToString();
        var creada = await e.PublicarAsync(
            "/api/v1/pos/ventas-espera", m.Cajero,
            new { id, etiqueta = Etiqueta, lineas = new object[] { new { lineaId = Guid.CreateVersion7(), conceptoId = Guid.Parse(m.Producto), codigo = "ATO-1", nombre = "Pieza ficticia", cantidad = 2m } } });
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);

        // Control previo: en su sitio se lee con su etiqueta y sus líneas.
        var propia = await e.ObtenerAsync($"/api/v1/pos/ventas-espera/{id}", m.Cajero);
        Assert.True(propia.Estado == HttpStatusCode.OK && propia.Propiedad("etiqueta") == Etiqueta && propia.Cuerpo.GetProperty("lineas").GetArrayLength() == 1, $"control previo: {propia.Numero} {propia.Texto}");

        var deOtraEmpresa = variante == "otra_empresa";
        var columna = deOtraEmpresa ? "empresa_id" : "sucursal_id";
        var propio = deOtraEmpresa ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.SucursalId;
        var ajeno = deOtraEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
        var tablas = alcance == "solo la fila de la venta"
            ? ["pos_venta_espera"]
            : await TablasAsync(e, "table_name LIKE 'pos\\_venta\\_espera%' AND table_name IN (SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = '" + columna + "')");
        Assert.Contains("pos_venta_espera", tablas);

        async Task MoverAsync(Guid desde, Guid hacia)
        {
            foreach (var tabla in tablas)
            {
                await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = {Bin(hacia.ToString())} WHERE {columna} = {Bin(desde.ToString())}");
            }
        }

        await MoverAsync(propio, ajeno);
        Assert.Equal(1, await e.ContarAsync("pos_venta_espera", $"id = {Bin(id)} AND {columna} = {Bin(ajeno.ToString())}"));
        var antes = await FotoAsync(e);

        var r = await e.ObtenerAsync($"/api/v1/pos/ventas-espera/{id}", m.Cajero);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 ({variante}, {alcance}): {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        var nada = await e.ObtenerAsync($"/api/v1/pos/ventas-espera/{Guid.CreateVersion7()}", m.Cajero);
        Assert.True(nada.Estado == HttpStatusCode.NotFound, $"inexistente: {nada.Numero} {nada.Texto}");
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
        Assert.DoesNotContain(Etiqueta, r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(id, r.Texto, StringComparison.Ordinal);

        var despues = await FotoAsync(e);
        var cambios = antes.Keys.Union(despues.Keys).Where(t => antes.GetValueOrDefault(t) != despues.GetValueOrDefault(t)).ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: leer lo ajeno no puede escribir: " + string.Join(", ", cambios));

        // Control posterior: la venta devuelta a su dueño se lee otra vez. Así el 404 solo lo explica el filtro.
        await MoverAsync(ajeno, propio);
        var devuelta = await e.ObtenerAsync($"/api/v1/pos/ventas-espera/{id}", m.Cajero);
        Assert.True(devuelta.Estado == HttpStatusCode.OK && devuelta.Propiedad("etiqueta") == Etiqueta && devuelta.Cuerpo.GetProperty("lineas").GetArrayLength() == 1, $"control posterior: {devuelta.Numero} {devuelta.Texto}");
    }
}
