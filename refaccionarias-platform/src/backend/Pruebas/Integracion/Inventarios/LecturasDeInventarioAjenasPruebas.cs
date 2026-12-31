using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Aislamiento de las lecturas y búsquedas de INV (saldos, kardex, reservas, negativos y valuación) con recursos reales de OTRA SUCURSAL y de OTRA EMPRESA
/// (BR-CORE-001, BR-CORE-002; IT-1068). Cada variante prueba un solo filtro: la de empresa deja la sucursal de la sesión en las filas ajenas. Datos ficticios.
/// </summary>
public sealed class LecturasDeInventarioAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(
        EscenarioDeSesion E, string Admin, string AlmacenPropio, string AlmacenAjeno, string Propio, string Ajeno,
        string MovimientoPropio, string MovimientoAjeno, string ReservaPropia, string ReservaAjena, string NegativoPropio, string NegativoAjeno);

    private static async Task<string> ReservarAsync(EscenarioDeSesion e, string token, string concepto, string almacen)
    {
        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        var r = await e.ComoAsync(token, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(concepto), Guid.Parse(almacen), 1m, null, false, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        return await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM inv_reserva WHERE origen_id = UUID_TO_BIN('{origen.DocumentoId}')");
    }

    private static async Task<string> EntrarAsync(EscenarioDeSesion e, string token, string concepto, string almacen, decimal cantidad, decimal costo)
    {
        var origen = EscenarioInventarios.Linea();
        var r = await e.EntradaAsync(token, concepto, almacen, cantidad, costo, origen);
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        return await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM inv_movimiento WHERE origen_id = UUID_TO_BIN('{origen.DocumentoId}')");
    }

    private static async Task<string> NegativoAsync(EscenarioDeSesion e, string movimiento)
    {
        var id = Guid.NewGuid().ToString();
        await e.EjecutarAsync(
            "INSERT INTO inv_negativo_pendiente (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, movimiento_id, estado, creado_en) "
            + $"SELECT UUID_TO_BIN('{id}'), empresa_id, sucursal_id, concepto_id, almacen_id, 1, id, 'pendiente', creado_en FROM inv_movimiento WHERE id = UUID_TO_BIN('{movimiento}')");
        return id;
    }

    /// <summary>
    /// Sesión en (empresa, sucursal). El producto propio tiene 5 piezas a 11.41 en el almacén propio y 3 a 73.17 en el que después será ajeno; el producto ajeno solo está en este.
    /// </summary>
    private async Task<Mundo> CrearAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var unidad = await e.UnidadAsync(admin);
        var almacen = await e.AlmacenAsync(admin, "PROPIO");
        var otro = await e.AlmacenAsync(admin, "SEPARADO");
        var propio = await e.ProductoAsync(admin, unidad, "AISL-PROPIO");
        var ajeno = await e.ProductoAsync(admin, unidad, "AISL-AJENO");

        var movimiento = await EntrarAsync(e, admin, propio, almacen, 5m, 11.41m);
        var movimientoAjeno = await EntrarAsync(e, admin, ajeno, otro, 7m, 29.31m);
        _ = await EntrarAsync(e, admin, propio, otro, 3m, 73.17m);
        var reserva = await ReservarAsync(e, admin, propio, almacen);
        var reservaAjena = await ReservarAsync(e, admin, ajeno, otro);
        var negativo = await NegativoAsync(e, movimiento);
        var negativoAjeno = await NegativoAsync(e, movimientoAjeno);
        return new Mundo(e, admin, almacen, otro, propio, ajeno, movimiento, movimientoAjeno, reserva, reservaAjena, negativo, negativoAjeno);
    }

    /// <summary>Pasa todo lo del segundo almacén (y el costo del producto ajeno) a la empresa y sucursal dadas, con las llaves foráneas activas.</summary>
    private static async Task MoverAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            await MoverFilasAsync(m, tabla, empresa, sucursal, condicion);
        }
    }

    private static (string Tabla, string Condicion)[] FilasAjenas(Mundo m)
    {
        var almacen = $"almacen_id = UUID_TO_BIN('{m.AlmacenAjeno}')";
        return
        [
            ("inv_almacen", $"id = UUID_TO_BIN('{m.AlmacenAjeno}')"), ("inv_saldo", almacen), ("inv_movimiento", almacen), ("inv_reserva", almacen),
            ("inv_negativo_pendiente", almacen), ("inv_costo", $"concepto_id = UUID_TO_BIN('{m.Ajeno}')"),
        ];
    }

    /// <summary>Lo ajeno existe y quedó de verdad en la empresa y sucursal dadas: sin esto, un 404 o una lista sin el dato no probaría nada.</summary>
    private static async Task ExigirAjenoAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            var total = await m.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {condicion}");
            var alla = await m.E.ConsultarEscalarAsync<long>(
                $"SELECT COUNT(*) FROM {tabla} WHERE {condicion} AND empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}')");
            Assert.True(total > 0 && alla == total, $"{tabla}: {alla} de {total} filas quedaron ajenas");
        }
    }

    private static Task MoverFilasAsync(Mundo m, string tabla, Guid empresa, Guid sucursal, string condicion) =>
        m.E.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE {condicion}");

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

    /// <summary>404 <c>core.no_existe</c>, con el mismo título y detalle que un identificador que no existe.</summary>
    private static async Task ExigirNoExisteAsync(Mundo m, string ruta, string rutaInexistente)
    {
        var r = await m.E.ObtenerAsync(ruta, m.Admin);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {ruta}: {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        var nada = await m.E.ObtenerAsync(rutaInexistente, m.Admin);
        Assert.Equal(HttpStatusCode.NotFound, nada.Estado);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
    }

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_las_lecturas_de_inventario_no_muestran_nada_de(string variante)
    {
        var m = await CrearAsync();
        using var e = m.E;
        var otraSucursal = variante == "otra_sucursal";
        var empresa = otraSucursal ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.OtraEmpresaId;
        var sucursal = otraSucursal ? EscenarioDeSesion.OtraSucursalId : EscenarioDeSesion.SucursalId;
        await MoverAsync(m, empresa, sucursal);
        if (otraSucursal)
        {
            // Un costo del producto propio en la otra sucursal (la llave única es por sucursal y producto): los saldos no deben duplicarse con él.
            await e.EjecutarAsync(
                "INSERT INTO inv_costo (id, empresa_id, sucursal_id, concepto_id, costo_promedio, actualizado_en) VALUES "
                + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{m.Propio}'), 99.99, UTC_TIMESTAMP(3))");
        }

        await ExigirAjenoAsync(m, empresa, sucursal);
        var antes = await FotoDeTablasAsync(e);
        var fecha = Uri.EscapeDataString(e.Reloj.Ahora.ToString("O", CultureInfo.InvariantCulture));
        var inexistente = Guid.NewGuid();

        // Existencias: lista y búsquedas.
        await ExigirListaAsync(m, "/api/v1/inv/saldos", 1, m.AlmacenAjeno, m.Ajeno, "AISL-AJENO", "99.99");
        await ExigirListaAsync(m, "/api/v1/inv/saldos?q=AISL-AJENO", 0, m.AlmacenAjeno);
        await ExigirListaAsync(m, $"/api/v1/inv/saldos?conceptoId={m.Ajeno}", 0, m.AlmacenAjeno);
        await ExigirListaAsync(m, $"/api/v1/inv/saldos?almacenId={m.AlmacenAjeno}", 0, "AISL-");
        await ExigirListaAsync(m, "/api/v1/inv/saldos?q=AISL-PROPIO", 1, m.AlmacenAjeno);

        // Kardex con almacén ajeno y detalle de un movimiento ajeno.
        var kardexInexistente = $"/api/v1/inv/movimientos?conceptoId={m.Propio}&almacenId={inexistente}";
        await ExigirNoExisteAsync(m, $"/api/v1/inv/movimientos?conceptoId={m.Ajeno}&almacenId={m.AlmacenAjeno}", kardexInexistente);
        await ExigirNoExisteAsync(m, $"/api/v1/inv/movimientos?conceptoId={m.Propio}&almacenId={m.AlmacenAjeno}", kardexInexistente);
        await ExigirNoExisteAsync(m, $"/api/v1/inv/movimientos/{m.MovimientoAjeno}", $"/api/v1/inv/movimientos/{inexistente}");
        await ExigirListaAsync(m, $"/api/v1/inv/movimientos?conceptoId={m.Propio}&almacenId={m.AlmacenPropio}", 1, m.AlmacenAjeno);
        Assert.Equal(m.MovimientoPropio, (await LeerAsync(m, $"/api/v1/inv/movimientos/{m.MovimientoPropio}")).Propiedad("id"));

        // Reservas y negativos.
        await ExigirListaAsync(m, "/api/v1/inv/reservas", 1, m.ReservaAjena, m.AlmacenAjeno, "AISL-AJENO");
        await ExigirListaAsync(m, $"/api/v1/inv/reservas?conceptoId={m.Ajeno}", 0, m.ReservaAjena);
        await ExigirNoExisteAsync(m, $"/api/v1/inv/reservas/{m.ReservaAjena}", $"/api/v1/inv/reservas/{inexistente}");
        Assert.Equal(m.ReservaPropia, (await LeerAsync(m, $"/api/v1/inv/reservas/{m.ReservaPropia}")).Propiedad("id"));
        var negativos = await ExigirListaAsync(m, "/api/v1/inv/negativos", 1, m.NegativoAjeno, m.AlmacenAjeno, "AISL-AJENO");
        Assert.Contains(m.NegativoPropio, negativos.Texto, StringComparison.Ordinal);
        await ExigirListaAsync(m, $"/api/v1/inv/negativos?almacenId={m.AlmacenAjeno}", 0, m.NegativoAjeno);

        // Valuación: ni renglones ajenos ni el costo de un movimiento ajeno más reciente del mismo producto (5 × 11.41).
        var valuada = await ExigirListaAsync(m, $"/api/v1/inv/valuacion?fecha={fecha}", 1, m.AlmacenAjeno, m.Ajeno);
        Assert.Equal(57.05m, valuada.Cuerpo.GetProperty("valorTotal").GetDecimal());
        await ExigirListaAsync(m, $"/api/v1/inv/valuacion?fecha={fecha}&conceptoId={m.Ajeno}", 0, m.AlmacenAjeno);

        // core_idempotencia queda fuera de la foto por la plantilla; todo lo demás, filas y valores, sigue igual tras las lecturas ajenas.
        await ExigirSinCambiosAsync(e, antes);
        await ExigirAjenoAsync(m, empresa, sucursal);

        // Segunda barrera del kardex: el almacén es propio pero sus movimientos siguen siendo ajenos.
        await MoverFilasAsync(m, "inv_almacen", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, $"id = UUID_TO_BIN('{m.AlmacenAjeno}')");
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"almacen_id = UUID_TO_BIN('{m.AlmacenAjeno}') AND concepto_id = UUID_TO_BIN('{m.Propio}') AND empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}')"));
        antes = await FotoDeTablasAsync(e);
        await ExigirListaAsync(m, $"/api/v1/inv/movimientos?conceptoId={m.Propio}&almacenId={m.AlmacenAjeno}", 0, "entrada_compra");
        await ExigirSinCambiosAsync(e, antes);

        // Control: con todo de vuelta en la sesión, lo mismo responde con datos. Así, los 404 y ceros de arriba solo los explica el filtro.
        await e.EjecutarAsync($"DELETE FROM inv_costo WHERE concepto_id = UUID_TO_BIN('{m.Propio}') AND costo_promedio = 99.99");
        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirListaAsync(m, "/api/v1/inv/saldos", 3);
        await ExigirListaAsync(m, $"/api/v1/inv/movimientos?conceptoId={m.Propio}&almacenId={m.AlmacenAjeno}", 1);
        await LeerAsync(m, $"/api/v1/inv/movimientos/{m.MovimientoAjeno}");
        await LeerAsync(m, $"/api/v1/inv/reservas/{m.ReservaAjena}");
        await ExigirListaAsync(m, "/api/v1/inv/reservas", 2);
        await ExigirListaAsync(m, "/api/v1/inv/negativos", 2);
        await ExigirListaAsync(m, "/api/v1/inv/saldos?q=AISL-AJENO", 1);
        await ExigirListaAsync(m, "/api/v1/inv/saldos?q=AISL-PROPIO", 2);
        var completa = await ExigirListaAsync(m, $"/api/v1/inv/valuacion?fecha={fecha}", 3);
        Assert.Equal((5m * 11.41m) + (3m * 73.17m) + (7m * 29.31m), completa.Cuerpo.GetProperty("valorTotal").GetDecimal());
    }
}
