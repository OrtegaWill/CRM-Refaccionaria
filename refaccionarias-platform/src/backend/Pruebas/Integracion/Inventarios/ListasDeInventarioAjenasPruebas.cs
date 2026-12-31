using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Aislamiento de las listas y búsquedas restantes de INV (almacenes, ubicaciones, productos por almacén, resurtido, sin movimiento y existencia en red) con recursos reales de
/// OTRA SUCURSAL y de OTRA EMPRESA (BR-CORE-001, BR-CORE-002; IT-1073). La existencia en red muestra a propósito lo de otras sucursales de la empresa (SPEC-INV-003 §5.3):
/// lo ajeno ahí es lo recibido por otra sucursal o por otra empresa. Datos ficticios.
/// </summary>
public sealed class ListasDeInventarioAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid TerceraSucursalId = Guid.Parse("00000000-0000-7000-8000-00000000f0a7");

    private sealed record Mundo(
        EscenarioDeSesion E, string Admin, string AlmacenPropio, string AlmacenAjeno, string UbicacionPropia, string UbicacionAjena, string Propio, string Ajeno);

    private static async Task<string> UbicacionAsync(EscenarioDeSesion e, string token, string almacen, string clave)
    {
        var r = await e.PublicarAsync("/api/v1/inv/ubicaciones", token, new { almacenId = almacen, nivel = "zona", clave, nombre = "Zona " + clave });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task ExistenciaAsync(EscenarioDeSesion e, string token, string concepto, string almacen, decimal cantidad, decimal costo)
    {
        var entrada = await e.EntradaAsync(token, concepto, almacen, cantidad, costo);
        Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);
        var umbral = await e.ReemplazarAsync("/api/v1/inv/productos-almacen", token, new { conceptoId = concepto, almacenId = almacen, puntoReorden = 100 });
        Assert.True(umbral.Estado == HttpStatusCode.OK, umbral.Texto);
    }

    /// <summary>El producto propio está en los dos almacenes (el segundo será ajeno) y el producto ajeno solo en el segundo.</summary>
    private async Task<Mundo> CrearAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioInventarios.Todos, PermisosDeInventarios.ExistenciaConsultarRedCantidad]);
        var unidad = await e.UnidadAsync(admin);
        var almacen = await e.AlmacenAsync(admin, "PROPIO");
        var otro = await e.AlmacenAsync(admin, "SEPARADO");
        var propio = await e.ProductoAsync(admin, unidad, "AISL-PROPIO");
        var ajeno = await e.ProductoAsync(admin, unidad, "AISL-AJENO");
        var ubicacion = await UbicacionAsync(e, admin, almacen, "ZP");
        var ubicacionAjena = await UbicacionAsync(e, admin, otro, "ZSEP");

        await ExistenciaAsync(e, admin, propio, almacen, 5m, 11.41m);
        await ExistenciaAsync(e, admin, ajeno, otro, 7m, 29.31m);
        await ExistenciaAsync(e, admin, propio, otro, 3m, 73.17m);
        e.Reloj.Avanzar(TimeSpan.FromDays(10));
        return new Mundo(e, admin, almacen, otro, ubicacion, ubicacionAjena, propio, ajeno);
    }

    private static (string Tabla, string Condicion)[] FilasAjenas(Mundo m)
    {
        var almacen = $"almacen_id = UUID_TO_BIN('{m.AlmacenAjeno}')";
        return
        [
            ("inv_almacen", $"id = UUID_TO_BIN('{m.AlmacenAjeno}')"), ("inv_ubicacion", almacen), ("inv_producto_almacen", almacen), ("inv_saldo", almacen), ("inv_movimiento", almacen),
            ("inv_costo", $"concepto_id = UUID_TO_BIN('{m.Ajeno}')"),
        ];
    }

    private static async Task MoverAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            await m.E.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE {condicion}");
        }
    }

    /// <summary>Lo ajeno existe y quedó de verdad en la empresa y sucursal dadas: sin esto, un 404 o una lista sin el dato no probaría nada.</summary>
    private static async Task ExigirAjenoAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            var total = await m.E.ContarAsync(tabla, condicion);
            var alla = await m.E.ContarAsync(tabla, $"{condicion} AND empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}')");
            Assert.True(total > 0 && alla == total, $"{tabla}: {alla} de {total} filas quedaron ajenas");
        }
    }

    private static Task RedAsync(Mundo m, Guid empresa, Guid sucursal, Guid origen, string concepto, string disponible) =>
        m.E.EjecutarAsync(
            "INSERT INTO inv_existencia_red (id, empresa_id, sucursal_id, sucursal_origen_id, concepto_id, disponible, fecha_corte, recibido_en, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{origen}'), UUID_TO_BIN('{concepto}'), {disponible}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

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

    private static async Task<RespuestaHttp> LeerAsync(Mundo m, string ruta)
    {
        var r = await m.E.ObtenerAsync(ruta, m.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {r.Numero} {r.Texto}");
        return r;
    }

    /// <summary>La lista trae exactamente <paramref name="total"/> renglones (en <c>total</c> y en <c>datos</c>) y ningún texto de <paramref name="ajenos"/>.</summary>
    private static async Task<RespuestaHttp> ExigirListaAsync(Mundo m, string ruta, int total, params string[] ajenos)
    {
        var r = await LeerAsync(m, ruta);
        Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == total, $"BR-CORE-001 {ruta}: total {r.Texto}");
        Assert.True(r.Cuerpo.GetProperty("datos").GetArrayLength() == total, $"BR-CORE-001 {ruta}: datos {r.Texto}");
        foreach (var ajeno in ajenos)
        {
            Assert.False(r.Texto.Contains(ajeno, StringComparison.OrdinalIgnoreCase), $"BR-CORE-001 {ruta} muestra {ajeno}: {r.Texto}");
        }

        return r;
    }

    /// <summary>La existencia en red del producto propio trae solo lo recibido por la sesión: una sucursal, con su cantidad.</summary>
    private static async Task ExigirRedPropiaAsync(Mundo m, string ruta)
    {
        var r = await LeerAsync(m, ruta);
        var sucursales = r.Cuerpo.GetProperty("sucursales");
        Assert.True(sucursales.GetArrayLength() == 1, $"BR-CORE-001 {ruta}: {r.Texto}");
        Assert.Equal(TerceraSucursalId, sucursales[0].GetProperty("sucursalId").GetGuid());
        Assert.Equal(4m, sucursales[0].GetProperty("disponible").GetDecimal());
    }

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_las_listas_de_inventario_no_muestran_nada_de(string variante)
    {
        var m = await CrearAsync();
        using var e = m.E;
        var otraSucursal = variante == "otra_sucursal";
        var empresa = otraSucursal ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.OtraEmpresaId;
        var sucursal = otraSucursal ? EscenarioDeSesion.OtraSucursalId : EscenarioDeSesion.SucursalId;
        await MoverAsync(m, empresa, sucursal);

        // Una tercera sucursal de la empresa, origen de lo que la sesión recibió de la red.
        await e.EjecutarAsync(
            "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES "
            + $"(UUID_TO_BIN('{TerceraSucursalId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'S7', 'Sucursal Siete', UTC_TIMESTAMP(3))");
        await RedAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, TerceraSucursalId, m.Propio, "4");

        // Lo que recibió la otra sucursal (o la otra empresa): el producto propio desde otro origen y el ajeno, que nadie más informa.
        var origenAjeno = otraSucursal ? TerceraSucursalId : EscenarioDeSesion.OtraSucursalId;
        await RedAsync(m, empresa, sucursal, origenAjeno, m.Propio, "73.17");
        await RedAsync(m, empresa, sucursal, origenAjeno, m.Ajeno, "29.31");
        if (otraSucursal)
        {
            // Un costo del producto propio en la otra sucursal (la llave única es por sucursal y producto): la lista sin movimiento no debe duplicarse con él.
            await e.EjecutarAsync(
                "INSERT INTO inv_costo (id, empresa_id, sucursal_id, concepto_id, costo_promedio, actualizado_en) VALUES "
                + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{m.Propio}'), 99.99, UTC_TIMESTAMP(3))");
        }

        await ExigirAjenoAsync(m, empresa, sucursal);
        var antes = await FotoDeTablasAsync(e);
        var inexistente = Guid.NewGuid();

        // Almacenes: lista y detalle.
        var almacenes = await ExigirListaAsync(m, "/api/v1/inv/almacenes", 1, m.AlmacenAjeno, "SEPARADO");
        Assert.Contains(m.AlmacenPropio, almacenes.Texto, StringComparison.Ordinal);
        var ajena = await e.ObtenerAsync($"/api/v1/inv/almacenes/{m.AlmacenAjeno}", m.Admin);
        var nada = await e.ObtenerAsync($"/api/v1/inv/almacenes/{inexistente}", m.Admin);
        Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 almacén ajeno: {ajena.Numero} {ajena.Texto}");
        Assert.Equal(HttpStatusCode.NotFound, nada.Estado);
        Assert.Equal("core.no_existe", ajena.Codigo);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(ajena));
        Assert.Equal(m.AlmacenPropio, (await LeerAsync(m, $"/api/v1/inv/almacenes/{m.AlmacenPropio}")).Propiedad("id"));

        // Ubicaciones y su filtro por almacén.
        var ubicaciones = await ExigirListaAsync(m, "/api/v1/inv/ubicaciones", 1, m.UbicacionAjena, m.AlmacenAjeno, "ZSEP");
        Assert.Contains(m.UbicacionPropia, ubicaciones.Texto, StringComparison.Ordinal);
        await ExigirListaAsync(m, $"/api/v1/inv/ubicaciones?almacenId={m.AlmacenAjeno}", 0, m.UbicacionAjena);

        // Productos por almacén: lista, búsqueda y el renglón vacío que solo se arma para un almacén de la sesión.
        await ExigirListaAsync(m, "/api/v1/inv/productos-almacen", 1, m.AlmacenAjeno, "AISL-AJENO");
        await ExigirListaAsync(m, "/api/v1/inv/productos-almacen?q=AISL-AJENO", 0, m.AlmacenAjeno);
        await ExigirListaAsync(m, $"/api/v1/inv/productos-almacen?conceptoId={m.Ajeno}&almacenId={m.AlmacenAjeno}", 0, m.AlmacenAjeno);
        await ExigirListaAsync(m, "/api/v1/inv/productos-almacen?q=AISL-PROPIO", 1, m.AlmacenAjeno);

        // Resurtido y sin movimiento.
        await ExigirListaAsync(m, "/api/v1/inv/resurtido", 1, m.AlmacenAjeno, "AISL-AJENO");
        await ExigirListaAsync(m, $"/api/v1/inv/resurtido?almacenId={m.AlmacenAjeno}", 0, m.AlmacenAjeno);
        await ExigirListaAsync(m, "/api/v1/inv/sin-movimiento?dias=1", 1, m.AlmacenAjeno, "AISL-AJENO", "99.99");
        await ExigirListaAsync(m, $"/api/v1/inv/sin-movimiento?dias=1&almacenId={m.AlmacenAjeno}", 0, m.AlmacenAjeno);

        // Existencia en red: por concepto y por texto.
        await ExigirRedPropiaAsync(m, $"/api/v1/inv/existencia-red?conceptoId={m.Propio}");
        var soloAjeno = await LeerAsync(m, $"/api/v1/inv/existencia-red?conceptoId={m.Ajeno}");
        Assert.True(soloAjeno.Cuerpo.GetProperty("sucursales").GetArrayLength() == 0, "BR-CORE-001 existencia en red del producto ajeno: " + soloAjeno.Texto);
        await ExigirListaAsync(m, "/api/v1/inv/existencia-red?q=AISL-AJENO", 0, "29.31");
        await ExigirListaAsync(m, "/api/v1/inv/existencia-red?q=AISL-PROPIO", 1, "73.17");

        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: las lecturas ajenas no pueden escribir nada: " + string.Join("; ", cambios));
        await ExigirAjenoAsync(m, empresa, sucursal);

        // Control: con todo de vuelta en la sesión, lo mismo responde con datos. Así, los 404 y ceros de arriba solo los explica el filtro.
        await e.EjecutarAsync("DELETE FROM inv_costo WHERE costo_promedio = 99.99");
        await e.EjecutarAsync($"DELETE FROM inv_existencia_red WHERE sucursal_origen_id = UUID_TO_BIN('{origenAjeno}') AND disponible <> 4");
        await RedAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId, m.Ajeno, "29.31");
        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirListaAsync(m, "/api/v1/inv/almacenes", 2);
        await LeerAsync(m, $"/api/v1/inv/almacenes/{m.AlmacenAjeno}");
        await ExigirListaAsync(m, "/api/v1/inv/ubicaciones", 2);
        await ExigirListaAsync(m, "/api/v1/inv/productos-almacen", 3);
        await ExigirListaAsync(m, "/api/v1/inv/productos-almacen?q=AISL-AJENO", 1);
        await ExigirListaAsync(m, "/api/v1/inv/resurtido", 3);
        await ExigirListaAsync(m, "/api/v1/inv/sin-movimiento?dias=1", 3);
        await ExigirListaAsync(m, "/api/v1/inv/existencia-red?q=AISL-AJENO", 1);
    }
}
