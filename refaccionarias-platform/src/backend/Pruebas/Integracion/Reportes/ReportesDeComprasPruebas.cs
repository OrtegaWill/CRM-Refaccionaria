using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-466, SPEC-REP-002 §5.1, CP-REP-55, CP-REP-56 y CP-REP-61, BR-CORE-001 y BR-CORE-002: los reportes de compras por HTTP, con cifras escritas a mano (literales propios, L4).
/// Datos ficticios sembrados por SQL en COM. Costo 7.37: proveedor 1 recibe 6 y corrige -1 (neto 5 = 36.85), devuelve 2 (14.74), compra neta 22.11. Una recepción de 100 queda fuera del periodo;
/// el proveedor 2, en la otra sucursal, recibe 7 a 9.13 (63.91) y no entra con el alcance de la sucursal de la sesión.
/// </summary>
public sealed class ReportesDeComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateTime Antes = new(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Dentro = new(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);
    private const string Periodo = "desde=2026-03-01&hasta=2026-03-31";

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string F(DateTime f) => "'" + f.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "'";

    private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private sealed class Mundo
    {
        public required MarcoDeCompras M { get; init; }
        public required string ConCosto { get; init; }
        public required string SinCosto { get; init; }
        public required string SinPermiso { get; init; }
        public required Guid P1 { get; init; }
        public required Guid P2 { get; init; }
        public required Guid Producto { get; init; }
        public required Guid Almacen { get; init; }
        public required Guid Usuario { get; init; }
        public Guid Pendiente { get; set; }
        public Guid Cancelada { get; set; }
        public Guid Cerrada { get; set; }
        public Guid Ajena { get; set; }
        public Guid Borrador { get; set; }
        public DateOnly Hoy { get; set; }
        public int Folio { get; set; }

        public EscenarioDeSesion E => M.E;

        public Task<RespuestaHttp> VerAsync(string reporte, string consulta = "", string? token = null) => E.ObtenerAsync($"/api/v1/rep/{reporte}{consulta}", token ?? ConCosto);

        public string NuevoFolio() => "T" + (++Folio).ToString("D4", CultureInfo.InvariantCulture);
    }

    private static async Task<Guid> OrdenAsync(Mundo w, Guid sucursal, Guid proveedor, string estado, decimal cantidad, DateOnly? esperada)
    {
        var id = Guid.CreateVersion7();
        var folio = w.NuevoFolio();
        await w.E.EjecutarAsync($"INSERT INTO com_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, almacen_id, fecha_entrega_esperada, importe_total, estado, huella, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {w.Folio}, '{folio}', {B(proveedor)}, {B(w.Almacen)}, {(esperada is { } f ? "'" + f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "'" : "NULL")}, {N(cantidad * 7.37m)}, '{estado}', REPEAT('d', 64), {F(Antes)})");
        await w.E.EjecutarAsync($"INSERT INTO com_orden_linea (id, empresa_id, sucursal_id, orden_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(Empresa)}, {B(sucursal)}, {B(id)}, 1, {B(w.Producto)}, {N(cantidad)}, 7.37, {N(cantidad * 7.37m)}, {F(Antes)})");
        return id;
    }

    private static async Task<Guid> CompraAsync(Mundo w, Guid sucursal, Guid proveedor, Guid? orden, decimal cantidad, decimal costo)
    {
        var id = Guid.CreateVersion7();
        var folio = w.NuevoFolio();
        await w.E.EjecutarAsync($"INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, orden_id, importe_total, huella, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {w.Folio}, '{folio}', {B(proveedor)}, 'D{folio}', {(orden is { } o ? B(o) : "NULL")}, 0, REPEAT('a', 64), {F(Antes)})");
        await w.E.EjecutarAsync($"INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(Empresa)}, {B(sucursal)}, {B(id)}, 1, {B(w.Producto)}, {N(cantidad)}, {N(costo)}, 0, {F(Antes)})");
        return id;
    }

    private static async Task<(Guid Recepcion, Guid Linea)> RecepcionAsync(Mundo w, Guid sucursal, Guid compra, decimal cantidad, decimal costo, DateTime cuando, string tipo = "recepcion", Guid? corrige = null)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var folio = w.NuevoFolio();
        var lineaDeCompra = await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM com_compra_linea WHERE compra_id = {B(compra)}");
        await w.E.EjecutarAsync($"INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, corrige_a_id, almacen_id, huella, creado_en, creado_por) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {w.Folio}, '{folio}', {B(compra)}, '{tipo}', {(corrige is { } c ? B(c) : "NULL")}, {B(w.Almacen)}, REPEAT('b', 64), {F(cuando)}, {B(w.Usuario)})");
        await w.E.EjecutarAsync($"INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, costo_unitario, creado_en) VALUES ({B(linea)}, {B(Empresa)}, {B(sucursal)}, {B(id)}, {B(Guid.Parse(lineaDeCompra))}, {N(cantidad)}, {N(costo)}, {F(cuando)})");
        return (id, linea);
    }

    private static async Task DevolucionAsync(Mundo w, Guid sucursal, Guid recepcion, Guid recepcionLinea, decimal cantidad, decimal costo, DateTime cuando)
    {
        var id = Guid.CreateVersion7();
        var folio = w.NuevoFolio();
        await w.E.EjecutarAsync($"INSERT INTO com_devolucion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, recepcion_id, motivo_id, huella, creado_en, creado_por) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {w.Folio}, '{folio}', {B(recepcion)}, {B(Guid.CreateVersion7())}, REPEAT('c', 64), {F(cuando)}, {B(w.Usuario)})");
        await w.E.EjecutarAsync($"INSERT INTO com_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, recepcion_linea_id, origen, cantidad, almacen_id, movimiento_id, costo_unitario, costo_recepcion, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(Empresa)}, {B(sucursal)}, {B(id)}, {B(recepcionLinea)}, 'vendible', {N(cantidad)}, {B(w.Almacen)}, {B(Guid.CreateVersion7())}, {N(costo)}, {N(costo)}, {F(cuando)})");
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        e.Reloj.Ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var p2 = await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Dos", "DEF010101XX2", ["proveedor"]);
        var w = new Mundo
        {
            M = m,
            ConCosto = await EscenarioCatalogo.UsuarioAsync(e, "compras-costo", "rep.compras.consultar", "cat.costo.consultar"),
            SinCosto = await EscenarioCatalogo.UsuarioAsync(e, "compras-sin", "rep.compras.consultar"),
            SinPermiso = await EscenarioCatalogo.UsuarioAsync(e, "compras-nada", "rep.inventario.consultar", "cat.costo.consultar"),
            P1 = Guid.Parse(m.Proveedor),
            P2 = Guid.Parse(p2),
            Producto = Guid.Parse(m.Producto),
            Almacen = Guid.Parse(m.Almacen),
            Usuario = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1")),
        };
        var lista = await e.ObtenerAsync("/api/v1/rep", w.ConCosto);
        w.Hoy = DateOnly.ParseExact(lista.Cuerpo.GetProperty("hoy").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Proveedor 1, sucursal 1: orden enviada de 10 (esperada hace 3 días) con su compra; recibe 6, corrige -1 y devuelve 2; otra recepción de 100 fuera del periodo.
        w.Pendiente = await OrdenAsync(w, S1, w.P1, "enviada", 10m, w.Hoy.AddDays(-3));
        var compra = await CompraAsync(w, S1, w.P1, w.Pendiente, 10m, 7.37m);
        var (r1, l1) = await RecepcionAsync(w, S1, compra, 6m, 7.37m, Dentro);
        _ = await RecepcionAsync(w, S1, compra, -1m, 7.37m, Dentro, "correccion", r1);
        await DevolucionAsync(w, S1, r1, l1, 2m, 7.37m, Dentro);
        var vieja = await CompraAsync(w, S1, w.P1, null, 100m, 7.37m);
        _ = await RecepcionAsync(w, S1, vieja, 100m, 7.37m, Antes);
        w.Cancelada = await OrdenAsync(w, S1, w.P1, "cancelada", 4m, w.Hoy.AddDays(-9));
        w.Cerrada = await OrdenAsync(w, S1, w.P1, "cerrada", 4m, w.Hoy.AddDays(-9));
        w.Borrador = await OrdenAsync(w, S1, w.P1, "borrador", 2m, null);

        // Otra sucursal, otro proveedor.
        w.Ajena = await OrdenAsync(w, S2, w.P2, "enviada", 8m, w.Hoy.AddDays(-1));
        var ajena = await CompraAsync(w, S2, w.P2, null, 7m, 9.13m);
        _ = await RecepcionAsync(w, S2, ajena, 7m, 9.13m, Dentro);
        return w;
    }

    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_55_compras_por_proveedor_es_recepciones_con_correcciones_menos_devoluciones_del_periodo_y_solo_de_la_sucursal_de_la_sesion()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("compras-proveedor", "?" + Periodo);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var fila = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal("Proveedor Ficticio Uno", fila.GetProperty("proveedor").GetString());
        Assert.Equal(5m, D(fila, "cantidadRecibida"));
        Assert.Equal(2m, D(fila, "cantidadDevuelta"));
        Assert.Equal(3m, D(fila, "cantidadNeta"));
        Assert.Equal(36.85m, D(fila, "importeRecibido"));
        Assert.Equal(14.74m, D(fila, "importeDevuelto"));
        Assert.Equal(22.11m, D(fila, "importe"));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(22.11m, D(t, "importe"));
        Assert.Equal(3m, D(t, "cantidadNeta"));
        Assert.Equal(1, r.Cuerpo.GetProperty("total").GetInt32());

        // Un proveedor que no es de la sucursal de la sesión no aparece ni con filtro (BR-CORE-002).
        var otro = await w.VerAsync("compras-proveedor", $"?{Periodo}&proveedorId={w.P2}");
        Assert.Empty(otro.Cuerpo.GetProperty("datos").EnumerateArray());
    }

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_61_sin_cat_costo_consultar_no_viaja_ningun_importe_pero_si_las_cantidades()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        foreach (var (reporte, consulta) in new[] { ("compras-proveedor", "?" + Periodo), ("ordenes-abiertas", string.Empty), ("pendientes-recibir", string.Empty) })
        {
            var r = await w.VerAsync(reporte, consulta, w.SinCosto);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.DoesNotContain("importe", r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("36.85", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("14.74", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("22.11", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("73.7", r.Texto, StringComparison.Ordinal);
        }

        var compras = await w.VerAsync("compras-proveedor", "?" + Periodo, w.SinCosto);
        Assert.Equal(3m, D(Assert.Single(compras.Cuerpo.GetProperty("datos").EnumerateArray()), "cantidadNeta"));

        // Ordenar por una columna de costo sin el permiso es 422.
        var orden = await w.VerAsync("compras-proveedor", $"?{Periodo}&orden=importe", w.SinCosto);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, orden.Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_56_pendientes_es_ordenado_menos_recibido_de_ordenes_enviadas_con_dias_de_atraso_y_sin_canceladas_cerradas_ni_ajenas()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("pendientes-recibir");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var fila = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(w.Pendiente.ToString(), fila.GetProperty("ordenId").GetString());
        Assert.Equal(10m, D(fila, "ordenada"));
        Assert.Equal(5m, D(fila, "recibida"));
        Assert.Equal(5m, D(fila, "pendiente"));
        Assert.Equal(3, fila.GetProperty("diasDeAtraso").GetInt32());
        Assert.Equal(w.Hoy.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), fila.GetProperty("fechaEsperada").GetString());
        Assert.Equal("Proveedor Ficticio Uno", fila.GetProperty("proveedor").GetString());
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(5m, D(t, "pendiente"));
        Assert.Equal(1, t.GetProperty("lineas").GetInt32());
        Assert.DoesNotContain(w.Ajena.ToString(), r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Cancelada.ToString(), r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Cerrada.ToString(), r.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_REP_001_ordenes_abiertas_son_borrador_autorizada_o_enviada_de_la_sucursal_con_antiguedad_y_el_filtro_de_tipo_se_valida()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("ordenes-abiertas");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var ids = r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToHashSet();
        Assert.Contains(w.Pendiente.ToString(), ids);
        Assert.Contains(w.Borrador.ToString(), ids);
        Assert.DoesNotContain(w.Cancelada.ToString(), ids);
        Assert.DoesNotContain(w.Cerrada.ToString(), ids);
        Assert.DoesNotContain(w.Ajena.ToString(), ids);
        Assert.Equal(2, r.Cuerpo.GetProperty("totales").GetProperty("ordenes").GetInt32());
        Assert.Equal(2, r.Cuerpo.GetProperty("totales").GetProperty("registros").GetInt32());
        Assert.Equal(88.44m, D(r.Cuerpo.GetProperty("totales"), "importe"));
        var mala = await w.VerAsync("ordenes-abiertas", "?tipo=otra");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mala.Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_CORE_003_sin_rep_compras_consultar_los_reportes_de_compras_son_403_y_no_aparecen_en_la_lista()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        foreach (var reporte in new[] { "compras-proveedor", "pendientes-recibir", "ordenes-abiertas" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await w.VerAsync(reporte, "?" + Periodo, w.SinPermiso)).Estado);
        }

        var lista = await w.E.ObtenerAsync("/api/v1/rep", w.SinPermiso);
        Assert.DoesNotContain(lista.Cuerpo.GetProperty("datos").EnumerateArray(), x => x.GetProperty("grupo").GetString() == "Compras");
        var con = await w.E.ObtenerAsync("/api/v1/rep", w.ConCosto);
        Assert.Equal(["compras-proveedor", "ordenes-abiertas", "pendientes-recibir"], con.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("reporte").GetString()!).Order(StringComparer.Ordinal));
    }
}
