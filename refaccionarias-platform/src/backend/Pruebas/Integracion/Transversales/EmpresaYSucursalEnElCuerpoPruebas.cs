using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// PS-11 (IT-1005; BR-CORE-001 y BR-CORE-002): la empresa y la sucursal salen de la sesión, nunca del cuerpo. Una escritura representativa de VEN, POS, INV, COM y FIN
/// recibe un <c>empresaId</c> ajeno, un <c>sucursalId</c> ajeno y ambos, cada uno por separado (si se cambiaran juntos, el filtro de sucursal escondería el de empresa), más un control
/// sin ellos. Comportamiento observado en todos los módulos (a diferencia de CRM, que rechaza con 400 por <c>JsonUnmappedMemberHandling.Disallow</c>): el campo se ignora, la respuesta es 201 y
/// la fila queda con la empresa y la sucursal de la sesión. En todos los casos nada cambia en lo ajeno: ni filas ni valores (conteo y huella de las filas de la empresa y de las sucursales ajenas
/// en todas las tablas; <c>core_idempotencia</c> queda fuera porque es el registro de la petición). Los recursos ajenos son reales: la sembrada de <see cref="EscenarioDeSesion"/>. Datos ficticios.
/// </summary>
public sealed class EmpresaYSucursalEnElCuerpoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly (string Nombre, Guid? Empresa, Guid? Sucursal)[] Variantes =
    [
        ("control sin empresaId ni sucursalId", null, null),
        ("solo empresaId ajeno", EscenarioDeSesion.OtraEmpresaId, null),
        ("solo sucursalId ajeno (otra sucursal de la misma empresa)", null, EscenarioDeSesion.OtraSucursalId),
        ("empresaId y sucursalId ajenos", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId),
    ];

    private sealed record Alta(string Fila, object Cuerpo, Func<JsonObject, Task<RespuestaHttp>> Enviar);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    /// <summary>Las filas de lo ajeno (empresa ajena y las dos sucursales ajenas), por tabla y por alcance: cuántas son y una huella de todos sus valores.</summary>
    private static async Task<Dictionary<string, string>> FotoDeLoAjenoAsync(EscenarioDeSesion e)
    {
        var columnas = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT c.table_name, c.column_name FROM information_schema.columns c JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name "
            + "WHERE c.table_schema = DATABASE() AND t.table_type = 'BASE TABLE' ORDER BY c.table_name, c.ordinal_position", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                var tabla = lector.GetString(0);
                if (!columnas.TryGetValue(tabla, out var lista))
                {
                    columnas[tabla] = lista = [];
                }

                lista.Add(lector.GetString(1));
            }
        }

        var foto = new Dictionary<string, string>();
        foreach (var (tabla, lista) in columnas)
        {
            if (tabla == "core_idempotencia")
            {
                continue;
            }

            var valores = string.Join(", ", lista.Select(c => $"IFNULL(HEX(`{c}`), '~')"));
            var alcances = new List<(string Nombre, string Condicion)>();
            if (lista.Contains("empresa_id"))
            {
                alcances.Add(("empresa", $"`empresa_id` = {Bin(EscenarioDeSesion.OtraEmpresaId)}"));
            }

            if (lista.Contains("sucursal_id"))
            {
                alcances.Add(("sucursal", $"`sucursal_id` IN ({Bin(EscenarioDeSesion.OtraSucursalId)}, {Bin(EscenarioDeSesion.SucursalDeOtraEmpresaId)})"));
            }

            foreach (var (nombre, condicion) in alcances)
            {
                await using var cmd = new MySqlCommand($"SELECT COUNT(*), IFNULL(BIT_XOR(CRC32(CONCAT_WS('#', {valores}))), 0) FROM `{tabla}` WHERE {condicion}", conexion);
                await using var r = await cmd.ExecuteReaderAsync();
                _ = await r.ReadAsync();
                foto[$"{tabla}|{nombre}"] = $"{r.GetInt64(0)}/{Convert.ToString(r.GetValue(1), System.Globalization.CultureInfo.InvariantCulture)}";
            }
        }

        return foto;
    }

    /// <summary>Corre las cuatro variantes contra una escritura: 201 exacto, la fila nace con la empresa y la sucursal de la sesión y lo ajeno no cambia.</summary>
    private static async Task ProbarAsync(EscenarioDeSesion e, string tabla, bool conSucursal, Func<int, Alta> alta)
    {
        for (var n = 0; n < Variantes.Length; n++)
        {
            var (nombre, empresa, sucursal) = Variantes[n];
            var a = alta(n);
            var nodo = JsonSerializer.SerializeToNode(a.Cuerpo, Web)!.AsObject();
            if (empresa is not null)
            {
                nodo["empresaId"] = empresa.ToString();
            }

            if (sucursal is not null)
            {
                nodo["sucursalId"] = sucursal.ToString();
            }

            var antes = await FotoDeLoAjenoAsync(e);
            var r = await a.Enviar(nodo);
            var despues = await FotoDeLoAjenoAsync(e);

            Assert.True(r.Estado == HttpStatusCode.Created, $"BR-CORE-001 [{tabla}, {nombre}]: se esperaba 201 y fue {(int)r.Estado}: {r.Texto}");
            Assert.True(
                antes.Keys.Order().SequenceEqual(despues.Keys.Order()), $"BR-CORE-001 [{tabla}, {nombre}]: cambió el conjunto de tablas.");
            var cambiadas = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
            Assert.True(cambiadas.Count == 0, $"BR-CORE-001 y BR-CORE-002 [{tabla}, {nombre}]: cambió lo ajeno: {string.Join("; ", cambiadas)}");

            var propia = $"{a.Fila} AND empresa_id = {Bin(EscenarioDeSesion.EmpresaId)}"
                + (conSucursal ? $" AND sucursal_id = {Bin(EscenarioDeSesion.SucursalId)}" : string.Empty);
            Assert.True(await e.ContarAsync(tabla, propia) == 1, $"BR-CORE-001 y BR-CORE-002 [{tabla}, {nombre}]: la fila no quedó con la empresa y la sucursal de la sesión.");
            Assert.Equal(0, await e.ContarAsync(tabla, $"empresa_id = {Bin(EscenarioDeSesion.OtraEmpresaId)}"));
            if (conSucursal)
            {
                Assert.Equal(
                    0, await e.ContarAsync(tabla, $"sucursal_id IN ({Bin(EscenarioDeSesion.OtraSucursalId)}, {Bin(EscenarioDeSesion.SucursalDeOtraEmpresaId)})"));
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_INV_el_alta_de_un_almacen_ignora_empresaId_y_sucursalId_del_cuerpo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();

        await ProbarAsync(e, "inv_almacen", true, n =>
        {
            return new Alta($"clave = 'PS11-{n}'", new { clave = "PS11-" + n, nombre = "Almacén PS-11 " + n, tipo = "vendible" }, nodo => e.PublicarAsync("/api/v1/inv/almacenes", admin, nodo));
        });
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_POS_el_alta_de_una_caja_ignora_empresaId_y_sucursalId_del_cuerpo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);

        await ProbarAsync(e, "pos_caja", true, n =>
            new Alta($"clave = 'PS11-{n}'", new { clave = "PS11-" + n, nombre = "Caja PS-11 " + n }, nodo => e.PublicarAsync("/api/v1/pos/cajas", admin, nodo)));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_COM_el_alta_de_una_compra_ignora_empresaId_y_sucursalId_del_cuerpo()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;

        await ProbarAsync(e, "com_compra", true, n =>
        {
            var compra = Guid.CreateVersion7();
            return new Alta($"id = {Bin(compra)}", m.CuerpoDeCompra(compra, Guid.CreateVersion7(), 2m, 15m, "FAC-PS11-" + n), nodo => e.PublicarAsync("/api/v1/com/compras", m.Admin, nodo));
        });
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_FIN_el_alta_de_una_linea_de_credito_ignora_empresaId_y_sucursalId_del_cuerpo()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var clientes = new List<string>();
        for (var n = 0; n < Variantes.Length; n++)
        {
            clientes.Add(await e.ClienteAsync(admin, "Cliente PS-11 " + n));
        }

        // La línea es de la empresa (fin_linea_credito no lleva sucursal): lo que se comprueba por sucursal es que lo ajeno no cambia.
        await ProbarAsync(e, "fin_linea_credito", false, n =>
            new Alta($"tercero_id = {Bin(Guid.Parse(clientes[n]))}", new { limite = 1000m + n, diasPlazo = 30 }, nodo => e.ReemplazarAsync($"/api/v1/fin/creditos/{clientes[n]}", admin, nodo)));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_VEN_el_alta_de_una_cotizacion_ignora_empresaId_y_sucursalId_del_cuerpo()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await EscenarioVentas.TiendaAsync(e);
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await EscenarioVentas.ParametroAsync(e, t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await EscenarioVentas.UsuarioConLimitesAsync(e, "cotizante", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await EscenarioVentas.ClienteAsync(e, t, "Cliente Ficticio PS-11");
        var producto = await EscenarioVentas.ProductoAsync(e, t, "PS11-1", 100m, existencia: 20m);

        await ProbarAsync(e, "ven_cotizacion", true, _ =>
        {
            var id = EscenarioVentas.NuevoId();
            return new Alta(
                $"id = {Bin(Guid.Parse(id))}",
                new { cotizacionId = id, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 1m } }, totalEsperado = 100m },
                nodo => e.PublicarAsync("/api/v1/ven/cotizaciones", vendedor, nodo));
        });
    }
}
