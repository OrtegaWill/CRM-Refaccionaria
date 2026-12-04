using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Ventas y devoluciones en la vista única del cliente (FR-TER-009, US-TER-004, CP-TER-52; IT-115). Datos ficticios; rutas y literales propios (L4).</summary>
public sealed class HistorialDeDocumentosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Titulo = "Ventas y devoluciones";

    private static JsonElement? Seccion(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("secciones").EnumerateArray().Where(s => s.GetProperty("titulo").GetString() == Titulo).Select(s => (JsonElement?)s).SingleOrDefault();
    }

    private static List<string?> Ids(JsonElement seccion) => [.. seccion.GetProperty("elementos").EnumerateArray().Select(x => x.GetProperty("id").GetString())];

    [Fact(Timeout = 300_000)]
    public async Task CP_TER_52_BR_CORE_002_la_ficha_trae_ventas_y_devoluciones_en_orden_cronologico_con_aislamiento_alcance_propio_y_permisos()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var p = await e.ProductoAsync(m.T, "HIS-1", 100m, existencia: 50m);
        var cliente = await e.ClienteAsync(m.T, "Cliente con ficha");
        var otroCliente = await e.ClienteAsync(m.T, "Otro cliente");

        var antigua = await m.VenderAsync([new(p, 1m)], cliente);
        var reciente = await m.VenderAsync([new(p, 5m)], cliente);
        var otraSucursal = await m.VenderAsync([new(p, 1m)], cliente);
        var otraEmpresa = await m.VenderAsync([new(p, 1m)], cliente);
        _ = await m.VenderAsync([new(p, 1m)], otroCliente);
        var vendedor = await EscenarioCatalogo.UsuarioAsync(e, "otro_vendedor", [.. EscenarioVentas.Todos]);
        var ajena = EscenarioVentas.NuevoId();
        var vendida = await e.CalcularYVenderAsync(vendedor, ajena, [new(p, 1m)], cliente, false);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);

        var linea = (await e.ObtenerAsync($"/api/v1/ven/documentos/{reciente}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var devoluciones = new[] { EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId() };
        foreach (var id in devoluciones)
        {
            var r = await m.DevolverAutorizadaAsync(reciente, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: id);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        }

        var (devolucion, devolucionOtraSucursal, devolucionOtraEmpresa) = (devoluciones[0], devoluciones[1], devoluciones[2]);
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2025-01-10' WHERE id = UUID_TO_BIN('{antigua}')");
        await e.EjecutarAsync($"UPDATE ven_devolucion SET creado_en = '2025-02-10' WHERE id = UUID_TO_BIN('{devolucion}')");
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2025-03-10' WHERE id = UUID_TO_BIN('{reciente}')");
        await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '2025-04-10' WHERE id = UUID_TO_BIN('{ajena}')");
        foreach (var (tabla, columna, id) in new[]
        {
            ("ven_documento", "sucursal_id", otraSucursal), ("ven_documento", "empresa_id", otraEmpresa),
            ("ven_devolucion", "sucursal_id", devolucionOtraSucursal), ("ven_devolucion", "empresa_id", devolucionOtraEmpresa),
        })
        {
            await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET {columna} = UUID_TO_BIN('{EscenarioVentas.NuevoId()}') WHERE id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");
        }

        var ruta = $"/api/v1/ter/terceros/{cliente}/historial?modulo=ven";

        // Alcance propio: ventas del cajero y devoluciones (tiene ven.devolucion.registrar), intercaladas por fecha.
        var propia = Seccion(await e.ObtenerAsync(ruta, m.Cajero))!.Value;
        Assert.Equal(3, propia.GetProperty("total").GetInt32());
        Assert.Equal([reciente, devolucion, antigua], Ids(propia));
        var elementos = propia.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal(["venta", "devolucion", "venta"], elementos.Select(x => x.GetProperty("tipo").GetString()));
        var folio = (await e.ObtenerAsync($"/api/v1/ven/documentos/{reciente}", m.Cajero)).Propiedad("folio");
        var detalle = await e.ObtenerAsync($"/api/v1/ven/devoluciones/{devolucion}", m.Cajero);
        Assert.Equal(
            (detalle.Propiedad("folio"), detalle.Cuerpo.GetProperty("importeDevolucion").GetDecimal(), $"De la venta {folio}", "registrada"),
            (elementos[1].GetProperty("folio").GetString(), elementos[1].GetProperty("importe").GetDecimal(), elementos[1].GetProperty("resumen").GetString(), elementos[1].GetProperty("estado").GetString()));
        Assert.Equal((folio, "confirmado"), (elementos[0].GetProperty("folio").GetString(), elementos[0].GetProperty("estado").GetString()));

        // Paginado y fechas sobre la mezcla.
        var segunda = Seccion(await e.ObtenerAsync($"{ruta}&pagina=2&tamano=1", m.Cajero))!.Value;
        Assert.Equal((3, devolucion), (segunda.GetProperty("total").GetInt32(), Assert.Single(Ids(segunda))));
        var enFebrero = Seccion(await e.ObtenerAsync($"{ruta}&desde=2025-02-01&hasta=2025-03-01", m.Cajero))!.Value;
        Assert.Equal([devolucion], Ids(enFebrero));

        // Sin permiso de devoluciones: solo sus ventas. Con rep.ventas.consultar: las de todos, siempre de su sucursal.
        Assert.Equal([ajena], Ids(Seccion(await e.ObtenerAsync(ruta, vendedor))!.Value));
        var jefe = await EscenarioCatalogo.UsuarioAsync(e, "jefe_ventas", [.. EscenarioVentas.Todos, "rep.ventas.consultar"]);
        Assert.Equal([ajena, reciente, devolucion, antigua], Ids(Seccion(await e.ObtenerAsync(ruta, jefe))!.Value));

        // Sin ven.venta.crear la sección no viaja.
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "lector", ["ter.tercero.consultar", "ter.tercero.crear"]);
        Assert.Null(Seccion(await e.ObtenerAsync(ruta, lector)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_TER_52_BR_CORE_002_IT_173_cada_pagina_es_la_misma_que_la_de_la_union_completa()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var cliente = await e.ClienteAsync(m.T, "Cliente con muchas paginas");
        var otroCliente = await e.ClienteAsync(m.T, "Otro cliente de paginas");
        var vendedor = await EscenarioCatalogo.UsuarioAsync(e, "otro_vendedor", [.. EscenarioVentas.Todos]);
        var jefe = await EscenarioCatalogo.UsuarioAsync(e, "jefe_ventas", [.. EscenarioVentas.Todos, "rep.ventas.consultar"]);
        var cajero = await IdDeUsuarioAsync(e, "cajero");
        var otro = await IdDeUsuarioAsync(e, "otro_vendedor");
        var (empresa, sucursal) = (EscenarioDeSesion.EmpresaId.ToString(), EscenarioDeSesion.SucursalId.ToString());
        var (ajenaEmpresa, ajenaSucursal) = (EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId());

        // 60 ventas con las fechas desordenadas respecto del alta y de tres en tres con la misma: empates entre ventas, y las devoluciones caen en las mismas fechas.
        var numero = 0;
        var propias = new List<string>();
        for (var i = 0; i < 60; i++)
        {
            var id = EscenarioVentas.NuevoId();
            await VentaAsync(id, empresa, sucursal, cliente, i % 3 == 0 ? otro : cajero, Dia(i * 7 % 20));
            propias.Add(id);
        }

        // 25 devoluciones intercaladas, también de ventas de otro vendedor: más que una página, para que su rama tenga que ordenar antes de recortar.
        for (var i = 0; i < 25; i++)
        {
            await DevolucionAsync(empresa, sucursal, propias[i * 2], Dia(i * 11 % 20));
        }

        // Lo que no debe salir, en las fechas más recientes para que ocupe la primera página si un filtro se pierde: otra empresa, otra sucursal y otro cliente.
        foreach (var (emp, suc, cli) in new[] { (ajenaEmpresa, sucursal, cliente), (empresa, ajenaSucursal, cliente), (empresa, sucursal, otroCliente) })
        {
            var id = EscenarioVentas.NuevoId();
            await VentaAsync(id, emp, suc, cli, cajero, Dia(25));
            await DevolucionAsync(emp, suc, cli == cliente ? propias[0] : id, Dia(26));
        }

        var casos = new (string Token, string? Propio, bool Devoluciones, int Total)[]
        {
            (m.Cajero, cajero, true, 65),
            (jefe, null, true, 85),
            (vendedor, otro, false, 20),
        };
        var rangos = new (DateTimeOffset? Desde, DateTimeOffset? Hasta)[] { (null, null), (Momento(5), null), (null, Momento(12)), (Momento(5), Momento(12)), (Momento(40), null) };
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var (token, propio, devoluciones, total) in casos)
        {
            foreach (var (desde, hasta) in rangos)
            {
                var esperado = await UnionCompletaAsync(conexion, empresa, sucursal, cliente, propio, devoluciones, desde, hasta);
                if (desde is null && hasta is null)
                {
                    Assert.Equal(total, esperado.Count);
                }

                foreach (var tamano in new[] { 1, 7, 20, 100 })
                {
                    // Todas las páginas, la última y una más allá; de una en una solo las primeras y las del final.
                    var ultima = (esperado.Count + tamano - 1) / tamano;
                    foreach (var pagina in Enumerable.Range(1, ultima + 1).Where(p => tamano > 1 || p <= 8 || p >= ultima - 2))
                    {
                        var obtenida = await SeccionAsync(e, token, cliente, desde, hasta, pagina, tamano);
                        var caso = $"propio={propio is not null} devoluciones={devoluciones} desde={desde:d} hasta={hasta:d} pagina={pagina} tamano={tamano}";
                        Assert.True(esperado.Count == obtenida.Total, $"{caso}: total {obtenida.Total}, se esperaba {esperado.Count}");
                        Assert.Equal(
                            esperado.Skip((pagina - 1) * tamano).Take(tamano),
                            obtenida.Elementos.Select(x => new Fila(x.Tipo, x.Id.ToString(), x.Folio, x.Importe, x.Estado, x.Resumen)));
                    }
                }
            }
        }

        // Una página absurdamente lejana: vacía y con el total, sin desbordar el recorte.
        var lejana = await SeccionAsync(e, jefe, cliente, null, null, int.MaxValue, 100);
        Assert.Equal((85, 0), (lejana.Total, lejana.Elementos.Count));

        async Task VentaAsync(string id, string emp, string suc, string cli, string quien, string fecha)
        {
            numero++;
            await e.EjecutarAsync(FormattableString.Invariant(
                $"SET foreign_key_checks = 0; INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{emp}'), UUID_TO_BIN('{suc}'), 'PAG-', {numero}, 'PAG-{numero:0000}', UUID_TO_BIN('{cli}'), 'Cliente ficticio', UUID_TO_BIN('{quien}'), 'USD', 1, {numero}.25, 0, 0, {numero}.25, 0, {numero}.25, '2025-05-01', REPEAT('a', 64), '{fecha}'); SET foreign_key_checks = 1"));
        }

        async Task DevolucionAsync(string emp, string suc, string venta, string fecha)
        {
            numero++;
            await e.EjecutarAsync(FormattableString.Invariant(
                $"SET foreign_key_checks = 0; INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, creado_en) VALUES (UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{emp}'), UUID_TO_BIN('{suc}'), UUID_TO_BIN('{venta}'), 'PDV-', {numero}, 'PDV-{numero:0000}', 'saldoFavor', UUID_TO_BIN('{m.MotivoDevolver}'), {numero}.75, {numero}.75, '{fecha}'); SET foreign_key_checks = 1"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_TER_009_IT_173_el_indice_del_historial_cubre_empresa_sucursal_cliente_fecha_identificador_y_vendedor()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var columnas = await e.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(column_name ORDER BY seq_in_index) FROM information_schema.statistics "
            + "WHERE table_schema = DATABASE() AND table_name = 'ven_documento' AND index_name = 'ix_ven_documento_empresa_id_sucursal_id_cliente_id_creado_en'");
        Assert.Equal("empresa_id,sucursal_id,cliente_id,creado_en,id,vendedor_id", columnas);
    }

    private sealed record Fila(string Tipo, string Id, string? Folio, decimal? Importe, string? Estado, string? Resumen);

    private static DateTimeOffset Momento(int dia) => new DateTimeOffset(2025, 5, 1, 12, 0, 0, TimeSpan.Zero).AddDays(dia);

    private static string Dia(int dia) => Momento(dia).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static Task<string> IdDeUsuarioAsync(EscenarioDeSesion e, string nombre) =>
        e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(id)) FROM core_usuario WHERE nombre_acceso = '{nombre}'");

    /// <summary>La referencia, con literales propios (L4): la consulta de IT-115, que unía todo el historial y lo ordenaba entero; la página se corta aquí.</summary>
    private static async Task<List<Fila>> UnionCompletaAsync(MySqlConnection conexion, string empresa, string sucursal, string cliente, string? propio, bool devoluciones, DateTimeOffset? desde, DateTimeOffset? hasta)
    {
        var union = "SELECT 'venta' AS tipo, v.id, v.folio, v.creado_en, v.total AS importe, v.estado, v.saldo_por_pagar AS saldo, '' AS venta_folio FROM ven_documento v "
            + "WHERE v.empresa_id = UUID_TO_BIN(@e) AND v.sucursal_id = UUID_TO_BIN(@s) AND v.cliente_id = UUID_TO_BIN(@t) AND (@desde IS NULL OR v.creado_en >= @desde) AND (@hasta IS NULL OR v.creado_en < @hasta)"
            + (propio is null ? string.Empty : " AND v.vendedor_id = UUID_TO_BIN(@propio)");
        if (devoluciones)
        {
            union += " UNION ALL SELECT 'devolucion', d.id, d.folio, d.creado_en, d.importe, 'registrada', 0, o.folio FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id "
                + "WHERE d.empresa_id = UUID_TO_BIN(@e) AND d.sucursal_id = UUID_TO_BIN(@s) AND o.cliente_id = UUID_TO_BIN(@t) AND (@desde IS NULL OR d.creado_en >= @desde) AND (@hasta IS NULL OR d.creado_en < @hasta)";
        }

        await using var orden = new MySqlCommand($"SELECT h.tipo, LOWER(BIN_TO_UUID(h.id)), h.folio, h.importe, h.estado, h.saldo, h.venta_folio FROM ({union}) h ORDER BY h.creado_en DESC, h.id DESC", conexion);
        foreach (var (nombre, valor) in new (string, object?)[] { ("@e", empresa), ("@s", sucursal), ("@t", cliente), ("@propio", propio), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime) })
        {
            orden.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        }

        await using var lector = await orden.ExecuteReaderAsync();
        var filas = new List<Fila>();
        while (await lector.ReadAsync())
        {
            var tipo = lector.GetString(0);
            var resumen = tipo == "venta" ? string.Create(CultureInfo.InvariantCulture, $"Saldo por pagar {lector.GetDecimal(5):0.00}") : $"De la venta {lector.GetString(6)}";
            filas.Add(new Fila(tipo, lector.GetString(1), lector.GetString(2), lector.GetDecimal(3), lector.GetString(4), resumen));
        }

        return filas;
    }

    private static async Task<PaginaDeSeccion> SeccionAsync(EscenarioDeSesion e, string token, string cliente, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano)
    {
        var r = await e.ComoAsync(token, async s => Resultado.Correcto(await s.GetServices<ISeccionHistorialTercero>().Single(x => x.Titulo == Titulo)
            .ObtenerAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(cliente), desde, hasta, pagina, tamano, CancellationToken.None)));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor;
    }
}
