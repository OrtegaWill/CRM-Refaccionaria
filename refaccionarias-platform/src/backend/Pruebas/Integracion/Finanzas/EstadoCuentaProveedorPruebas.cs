using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-002 §5.2 (IT-407, US-FIN-011c): el estado de cuenta del proveedor sale del libro de por pagar, por HTTP y con literales propios. Datos ficticios.</summary>
public sealed class EstadoCuentaProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/fin/por-pagar/estado-cuenta";

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static string[] Nombres(JsonElement objeto) => [.. objeto.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_17_el_estado_de_cuenta_muestra_el_cargo_el_abono_de_saldo_a_favor_y_el_saldo_final_que_suma_el_libro()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio de Estado");
        var documento = await e.DocumentoAsync(admin, proveedor, 1160m, "F-1160", PorPagarEscenario.Base.AddDays(5));
        var favor = (await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 116m, CancellationToken.None))).Valor.SaldoFavorId;

        // Antes de aplicar: el saldo a favor esta disponible y el saldo final es el cargo.
        var antes = await e.ObtenerAsync($"{Ruta}/{proveedor}", admin);
        Assert.Equal(HttpStatusCode.OK, antes.Estado);
        Assert.Equal(1160m, antes.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(116m, antes.Cuerpo.GetProperty("saldosFavor").GetProperty("saldo").GetDecimal());

        var aplicada = await e.PublicarAsync("/api/v1/fin/saldos-favor-proveedor/aplicar", admin, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = documento, importe = 116m });
        Assert.Equal(HttpStatusCode.Created, aplicada.Estado);

        var r = await e.ObtenerAsync($"{Ruta}/{proveedor}", admin);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(["desde", "documentosAbiertos", "hasta", "moneda", "movimientos", "proveedor", "saldoFinal", "saldoInicial", "saldosFavor"], Nombres(r.Cuerpo));
        Assert.Equal("Proveedor Ficticio de Estado", r.Cuerpo.GetProperty("proveedor").GetProperty("nombre").GetString());
        Assert.Equal("MXN", r.Propiedad("moneda"));
        Assert.Equal(0m, r.Cuerpo.GetProperty("saldoInicial").GetDecimal());
        var movimientos = r.Cuerpo.GetProperty("movimientos").EnumerateArray().ToList();
        Assert.Equal(["cargo", "saldoFavor"], movimientos.Select(m => m.GetProperty("tipo").GetString()));
        Assert.Equal(["abono", "cargo", "documento", "fecha", "referencia", "saldo", "tipo"], Nombres(movimientos[0]));
        Assert.Equal([1160m, 0m], movimientos.Select(m => m.GetProperty("cargo").GetDecimal()));
        Assert.Equal([0m, 116m], movimientos.Select(m => m.GetProperty("abono").GetDecimal()));
        Assert.Equal([1160m, 1044m], movimientos.Select(m => m.GetProperty("saldo").GetDecimal()));
        Assert.Equal("F-1160", movimientos[1].GetProperty("documento").GetProperty("folio").GetString());
        Assert.Equal(1044m, r.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(0m, r.Cuerpo.GetProperty("saldosFavor").GetProperty("saldo").GetDecimal());
        var abierto = r.Cuerpo.GetProperty("documentosAbiertos").EnumerateArray().Single();
        Assert.Equal(["diasVencido", "fechaDocumento", "fechaProgramada", "folioProveedor", "id", "importe", "saldo", "vence"], Nombres(abierto));
        Assert.Equal(1044m, abierto.GetProperty("saldo").GetDecimal());
        Assert.Equal(1160m, abierto.GetProperty("importe").GetDecimal());

        // La suma de documentos menos aplicaciones es igual al saldo final.
        var libro = await e.ConsultarEscalarAsync<decimal>(
            "SELECT (SELECT SUM(importe) FROM fin_documento_pagar) - (SELECT SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END) FROM fin_pago_proveedor_aplicacion)");
        Assert.Equal(libro, r.Cuerpo.GetProperty("saldoFinal").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_004_la_reversa_cancelacion_y_pago_entran_con_su_signo_y_el_periodo_trae_el_saldo_inicial()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio de Periodo");
        var documento = await e.DocumentoAsync(admin, proveedor, 1000m, "A", PorPagarEscenario.Base.AddDays(5));
        var cancelable = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        _ = await e.RegistrarAsync(admin, proveedor, 70m, cancelable, "C", PorPagarEscenario.Base, PorPagarEscenario.Base.AddDays(5));
        await e.AplicarComoPagoAsync(documento, 300m);
        await e.EjecutarAsync($"UPDATE fin_pago_proveedor_aplicacion SET creado_en = '2030-01-02 10:00:00.000' WHERE documento_pagar_id = {Gu(documento)}");
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET creado_en = '2030-01-01 10:00:00.000'");
        Assert.True((await e.CancelarAsync(admin, cancelable)).EsCorrecto);
        await e.EjecutarAsync("UPDATE fin_pago_proveedor_aplicacion SET creado_en = '2030-01-03 10:00:00.000' WHERE tipo = 'cancelacion'");
        await e.RevertirComoReversaAsync(documento);
        await e.EjecutarAsync("UPDATE fin_pago_proveedor_aplicacion SET creado_en = '2030-01-04 10:00:00.000' WHERE tipo = 'reversa'");

        var todo = await e.ObtenerAsync($"{Ruta}/{proveedor}", admin);
        var m = todo.Cuerpo.GetProperty("movimientos").EnumerateArray().ToList();
        Assert.Equal(["cargo", "cargo", "pago", "cancelacion", "reversa"], m.Select(x => x.GetProperty("tipo").GetString()));
        Assert.Equal(1000m, todo.Cuerpo.GetProperty("saldoFinal").GetDecimal());

        // Periodo: del dia 3 en adelante; todo lo anterior es saldo inicial (1070 - 300 = 770) y el dia 4 es el ultimo (hasta excluye).
        var periodo = await e.ObtenerAsync($"{Ruta}/{proveedor}?desde=2030-01-03T00:00:00Z&hasta=2030-01-04T00:00:00Z", admin);
        Assert.Equal(770m, periodo.Cuerpo.GetProperty("saldoInicial").GetDecimal());
        var enPeriodo = periodo.Cuerpo.GetProperty("movimientos").EnumerateArray().ToList();
        Assert.Equal(["cancelacion"], enPeriodo.Select(x => x.GetProperty("tipo").GetString()));
        Assert.Equal(70m, enPeriodo[0].GetProperty("abono").GetDecimal());
        Assert.Equal(700m, enPeriodo[0].GetProperty("saldo").GetDecimal());
        Assert.Equal(700m, periodo.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        var despues = await e.ObtenerAsync($"{Ruta}/{proveedor}?desde=2030-01-04T00:00:00Z", admin);
        Assert.Equal(700m, despues.Cuerpo.GetProperty("saldoInicial").GetDecimal());
        Assert.Equal(["reversa"], despues.Cuerpo.GetProperty("movimientos").EnumerateArray().Select(x => x.GetProperty("tipo").GetString()));
        Assert.Equal(1000m, despues.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(1000m, despues.Cuerpo.GetProperty("movimientos")[0].GetProperty("saldo").GetDecimal());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Ruta}/{proveedor}?desde=ayer", admin)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_el_estado_de_cuenta_exige_permiso_y_solo_muestra_lo_de_la_sucursal_de_la_sesion()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var lector = await e.UsuarioCxpAsync("lector", PermisosDeFinanzas.CxpConsultar);
        var nadie = await e.UsuarioCxpAsync("nadie", PermisosDeFinanzas.AbonoRegistrar);
        var otra = await e.UsuarioEnLaSegundaSucursalAsync("otra", PorPagarEscenario.Todos);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Acotado");
        _ = await e.DocumentoAsync(admin, proveedor, 80m, "A", PorPagarEscenario.Base.AddDays(5));
        var ajeno = await e.DocumentoAsync(admin, proveedor, 20m, "B", PorPagarEscenario.Base.AddDays(6));
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)} WHERE id = {Gu(ajeno)}");

        var propio = await e.ObtenerAsync($"{Ruta}/{proveedor}", lector);
        Assert.Equal(HttpStatusCode.OK, propio.Estado);
        Assert.Equal(80m, propio.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(1, propio.Cuerpo.GetProperty("documentosAbiertos").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Ruta}/{proveedor}", nadie)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Get, $"{Ruta}/{proveedor}", null)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{Guid.CreateVersion7()}", admin)).Estado);
        var deLaOtra = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{Ruta}/{proveedor}", otra);
        Assert.Equal(20m, deLaOtra.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        foreach (var metodo in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(metodo, $"{Ruta}/{proveedor}", admin, new { saldoFinal = 0 })).Estado);
        }
    }
}
