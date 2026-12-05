using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 2, SPEC-REP-001 §6.1 punto 1: <c>alcance=empresa</c> en cortes, cobros, cartera, existencias, sin movimiento y kardex sobre el conjunto completo repartido en dos sucursales
/// (se mueven filas por SQL). Los totales esperados son los de una sola sucursal, escritos a mano en <see cref="ConjuntoCompletoDeCajaCarteraEInventarioPruebas"/>: repartir no los cambia.
/// </summary>
public sealed partial class ConjuntoCompletoDeCajaCarteraEInventarioPruebas
{
    private static readonly string[] PermisosDeEmpresa = ["rep.caja.consultar", "rep.ventas.consultar", "rep.inventario.consultar", "cat.costo.consultar", "pos.corte.autorizar_diferencia"];

    private static async Task<string> TokenDeDosSucursalesAsync(EscenarioDeSesion e)
    {
        var (usuario, rol) = await e.CrearUsuarioConRolAsync("repdos", PermisosDeEmpresa, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId,
            SolicitanteDePrueba.Con(PermisosDeEmpresa), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        return await e.TokenDeAsync("repdos");
    }

    private static async Task MoverAsync(EscenarioDeSesion e, params (string Tabla, string Donde)[] cambios)
    {
        var destino = $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')";
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        foreach (var (tabla, donde) in cambios)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET {destino} WHERE {donde}");
        }

        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
    }

    private static List<JsonElement> Filas(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("datos").EnumerateArray()];

    private static List<string> Sucursales(IEnumerable<JsonElement> filas) => [.. filas.Select(f => f.GetProperty("sucursal").GetString()!).Distinct()];

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_empresa_cortes_y_cobros_con_los_turnos_en_dos_sucursales_dan_los_totales_de_una_sola()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        var turno = $"id = UUID_TO_BIN('{w.T1}')";
        var delTurno = $"turno_id = UUID_TO_BIN('{w.T1}')";
        await MoverAsync(
            e, ("pos_pago", delTurno), ("pos_movimiento_caja", delTurno), ("pos_corte_forma", $"corte_id IN (SELECT id FROM pos_corte WHERE {delTurno})"), ("pos_corte", delTurno), ("pos_turno", turno),
            ("pos_caja", $"id = UUID_TO_BIN('{w.M.Caja1}')"));
        var dos = await TokenDeDosSucursalesAsync(e);

        var cortes = await w.VerAsync("cortes", dos, "&alcance=empresa&tamano=2&pagina=1&orden=-esperado");
        var segunda = await w.VerAsync("cortes", dos, "&alcance=empresa&tamano=2&pagina=2&orden=-esperado");
        Assert.True(cortes.Estado == HttpStatusCode.OK, cortes.Texto);
        var tot = cortes.Cuerpo.GetProperty("totales");
        Assert.Equal((3, 1, 663.95m, 0m), (tot.GetProperty("turnos").GetInt32(), tot.GetProperty("turnosAbiertos").GetInt32(), D(tot, "esperado"), D(tot, "diferencia")));   // 590.85 + 73.10; el abierto no aporta
        Assert.Equal(3, cortes.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["Sucursal Dos", "Sucursal Uno"], Filas(cortes).Concat(Filas(segunda)).Select(f => f.GetProperty("sucursal").GetString()!).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(590.85m, D(Filas(cortes)[0], "esperado"));                     // el orden es global: el mayor es el de la sucursal dos
        Assert.Equal("Sucursal Dos", Filas(cortes)[0].GetProperty("sucursal").GetString());
        Assert.Equal(73.10m, D(Filas(cortes)[1], "esperado"));
        Assert.Single(Filas(segunda));

        var cobros = await w.VerAsync("cobros", dos, "&alcance=empresa&tamano=200");
        Assert.True(cobros.Estado == HttpStatusCode.OK, cobros.Texto);
        var t = cobros.Cuerpo.GetProperty("totales");
        Assert.Equal((660.85m, 510.40m, 150.45m), (D(t, "neto"), D(t, "deVentas"), D(t, "deAbonos")));
        Assert.Equal((788.45m, 127.60m), (D(t, "cobrado"), D(t, "devuelto")));
        Assert.Equal(2, Sucursales(Filas(cobros)).Count);
        Assert.Equal(Filas(cobros).Sum(f => D(f, "neto")), D(t, "neto"));
        var pagina = await w.VerAsync("cobros", dos, "&alcance=empresa&tamano=1&pagina=2&orden=-neto");
        var todas = Filas(cobros).Select(f => D(f, "neto")).OrderByDescending(x => x).ToList();
        Assert.Equal(todas[1], D(Filas(pagina)[0], "neto"));
        Assert.Equal(cobros.Cuerpo.GetProperty("total").GetInt32(), pagina.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_empresa_cartera_cuenta_una_vez_al_cliente_con_saldo_en_las_dos_sucursales()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        // D2 (255.20, saldo 154.90) del cliente uno pasa a la sucursal dos: el cliente uno debe en las dos.
        var d2 = "importe = 255.20";
        await MoverAsync(e, ("fin_abono_aplicacion", $"documento_cobrar_id IN (SELECT id FROM fin_documento_cobrar WHERE {d2})"), ("fin_documento_cobrar", d2));
        var dos = await TokenDeDosSucursalesAsync(e);

        var r = await w.VerAhoraAsync("cartera", dos, "&alcance=empresa&tamano=2&pagina=1&orden=-saldo");
        var s = await w.VerAhoraAsync("cartera", dos, "&alcance=empresa&tamano=2&pagina=2&orden=-saldo");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(2, t.GetProperty("clientes").GetInt32());                       // dos personas, aunque el cliente uno sale en dos filas
        Assert.Equal((615.15m, 3L, 615.15m, 0m), (D(t, "saldo"), t.GetProperty("documentos").GetInt64(), D(t, "porVencer"), D(t, "vencido")));
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        var saldos = Filas(r).Concat(Filas(s)).Select(f => D(f, "saldo")).ToList();
        Assert.Equal([332.65m, 154.90m, 127.60m], saldos);                         // orden global por saldo, paginado de dos en dos
        Assert.Equal(["Cliente Ficticio Uno", "Cliente Ficticio Uno", "Cliente Ficticio Dos"], Filas(r).Concat(Filas(s)).Select(f => f.GetProperty("cliente").GetString()!));
        Assert.Equal(2, Sucursales(Filas(r).Concat(Filas(s))).Count);
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_empresa_cartera_cuenta_una_vez_el_saldo_a_favor_del_cliente_que_debe_en_las_dos_sucursales()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        var d2 = "importe = 255.20";
        await MoverAsync(e, ("fin_abono_aplicacion", $"documento_cobrar_id IN (SELECT id FROM fin_documento_cobrar WHERE {d2})"), ("fin_documento_cobrar", d2));
        // El saldo a favor es de la empresa (sin sucursal): 2,417.63 del cliente uno, que debe en las dos.
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor (id, empresa_id, tercero_id, origen_tipo, origen_id, importe, saldo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{w.C1}'), 'prueba.ficticia', UUID_TO_BIN('{Guid.NewGuid()}'), 2417.63, 2417.63, UTC_TIMESTAMP(3))");
        var dos = await TokenDeDosSucursalesAsync(e);

        var r = await w.VerAhoraAsync("cartera", dos, "&alcance=empresa&tamano=200");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var delUno = Filas(r).Where(f => f.GetProperty("cliente").GetString() == "Cliente Ficticio Uno").ToList();
        Assert.Equal([2417.63m, 2417.63m], delUno.Select(f => D(f, "saldoAFavor")));   // cada fila repite la cifra de la empresa
        Assert.Equal(2417.63m, D(r.Cuerpo.GetProperty("totales"), "saldoAFavor"));
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_sinCosto_de_existencias_cuenta_productos_y_no_saldos_tambien_entre_sucursales()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        var dos = await TokenDeDosSucursalesAsync(e);
        static int SinCosto(RespuestaHttp r) => r.Cuerpo.GetProperty("totales").GetProperty("sinCosto").GetInt32();
        var antes = await w.VerAhoraAsync("existencias", dos, "&q=REP-T");
        Assert.True(antes.Estado == HttpStatusCode.OK, antes.Texto);
        Assert.Equal(2, Filas(antes).Count);                                        // REP-T tiene existencia en dos almacenes
        Assert.Equal(0, SinCosto(antes));

        var producto = $"concepto_id = UUID_TO_BIN('{w.PT}')";
        await e.EjecutarAsync($"UPDATE inv_costo SET costo_promedio = 0 WHERE {producto}");
        Assert.Equal(1, SinCosto(await w.VerAhoraAsync("existencias", dos, "&q=REP-T")));

        // El almacén de bodega pasa a la sucursal dos, que no tiene costo del producto: sigue siendo un producto.
        var enBodega = $"{producto} AND almacen_id = UUID_TO_BIN('{w.Bodega}')";
        await MoverAsync(e, ("inv_saldo", enBodega), ("inv_movimiento", enBodega));
        var empresa = await w.VerAhoraAsync("existencias", dos, "&alcance=empresa&q=REP-T&tamano=200");
        Assert.True(empresa.Estado == HttpStatusCode.OK, empresa.Texto);
        Assert.Equal(2, Sucursales(Filas(empresa)).Count);
        Assert.Equal(1, SinCosto(empresa));
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_empresa_existencias_sin_movimiento_y_kardex_suman_los_pares_producto_almacen_de_las_dos_sucursales()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        // Los productos REP-R, REP-N y REP-M pasan a la sucursal dos con su costo, saldos, movimientos, reservas y negativos.
        var productos = $"concepto_id IN (UUID_TO_BIN('{w.PR}'), UUID_TO_BIN('{w.PN}'), UUID_TO_BIN('{w.PM}'))";
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await e.EjecutarAsync($"UPDATE inv_costo SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE {productos}");
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
        await MoverAsync(e, ("inv_producto_almacen", productos), ("inv_saldo", productos), ("inv_movimiento", productos), ("inv_reserva", productos), ("inv_negativo_pendiente", productos));
        var dos = await TokenDeDosSucursalesAsync(e);

        var ex = await w.VerAhoraAsync("existencias", dos, "&alcance=empresa&tamano=200");
        Assert.True(ex.Estado == HttpStatusCode.OK, ex.Texto);
        var t = ex.Cuerpo.GetProperty("totales");
        var filas = Filas(ex);
        Assert.Equal(filas.Count, t.GetProperty("productos").GetInt32());            // pares producto-almacén de las dos sucursales
        Assert.Equal(filas.Sum(f => D(f, "valor")), D(t, "valor"));
        Assert.Equal(-4.44m, D(t, "valorNegativo"));
        Assert.Equal(D(t, "valor"), D(t, "valorPositivo") + D(t, "valorNegativo"));
        Assert.Equal(1, t.GetProperty("negativas").GetInt32());
        Assert.Equal(2, Sucursales(filas).Count);
        var primera = await w.VerAhoraAsync("existencias", dos, "&alcance=empresa&tamano=3&pagina=1&orden=-valor");
        var cuarta = await w.VerAhoraAsync("existencias", dos, "&alcance=empresa&tamano=3&pagina=2&orden=-valor");
        Assert.Equal(filas.Select(f => D(f, "valor")).OrderByDescending(x => x).Take(6), Filas(primera).Concat(Filas(cuarta)).Select(f => D(f, "valor")));
        Assert.Equal(filas.Count, primera.Cuerpo.GetProperty("total").GetInt32());

        var kardex = await w.VerAsync("kardex-resumido", dos, "&alcance=empresa&tamano=200");
        Assert.Equal(Filas(kardex).Count, kardex.Cuerpo.GetProperty("totales").GetProperty("productos").GetInt32());
        Assert.Equal(2, Sucursales(Filas(kardex)).Count);
        foreach (var f in Filas(kardex))
        {
            Assert.Equal(D(f, "inicial") + D(f, "entradas") - D(f, "salidas"), D(f, "final"));
        }

        var sin = await w.VerAhoraAsync("sin-movimiento", dos, "&alcance=empresa&dias=1&tamano=200");
        Assert.True(sin.Estado == HttpStatusCode.OK, sin.Texto);
        Assert.Equal(Filas(sin).Count, sin.Cuerpo.GetProperty("totales").GetProperty("productos").GetInt32());
        Assert.Equal(Filas(sin).Sum(f => D(f, "valor")), D(sin.Cuerpo.GetProperty("totales"), "valor"));
        Assert.DoesNotContain(Filas(sin), f => f.GetProperty("codigo").GetString() == "REP-X");
        Assert.Equal(JsonValueKind.Null, Filas(sin).Single(f => f.GetProperty("codigo").GetString() == "REP-T" && f.GetProperty("almacen").GetString() == "Almacén PRINCIPAL").GetProperty("diasSinSalida").ValueKind);
    }
}
