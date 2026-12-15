using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-658 (SPEC-SYN-002 §7.3, §8.3 y §8.4; BR-CORE-001, BR-FIN-004): el central aplica los eventos <c>fin.*</c>. Hace de central la misma base, vaciadas las tablas de FIN que viajan:
/// terceros, usuarios y empresas ya están, como en el central cuando llega una sucursal. Opera en las dos sucursales de la empresa. Nombres de eventos y de campos, literales propios
/// (L4). Datos ficticios; importes con centavos distintivos.
/// </summary>
public sealed class AplicacionDeFinanzasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
    [
        "fin_saldo_favor_proveedor_aplicacion", "fin_pago_proveedor_aplicacion", "fin_pago_proveedor", "fin_saldo_favor_proveedor", "fin_documento_pagar", "fin_saldo_favor_aplicacion",
        "fin_abono_aplicacion", "fin_abono", "fin_saldo_favor", "fin_documento_cobrar", "fin_linea_credito",
    ];

    private static readonly string[] TiposDeFinanzas =
    [
        "fin.linea_credito.actualizada", "fin.documento_cobrar.registrado", "fin.aplicacion.registrada", "fin.saldo_favor.movido", "fin.abono.registrado", "fin.abono.revertido",
        "fin.credito.bloqueado", "fin.saldo_inicial.aplicado", "fin.saldo_inicial.revertido", "fin.documento_pagar.registrado", "fin.documento_pagar.cancelado",
        "fin.documento_pagar.programado", "fin.saldo_favor_proveedor.movido", "fin.pago_proveedor.registrado", "fin.pago_proveedor.revertido",
    ];

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filas = new List<string>();
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }

            foto[tabla] = filas;
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'fin.%' "
            + $"ORDER BY sucursal_id <> UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static Task<IReadOnlyList<ReferenciaDeEvento>> ClavesAsync(EscenarioDeSesion e, SobreDeEvento sobre) =>
        e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).Claves(sobre)));

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static Guid Campo(SobreDeEvento s, string nombre) => Guid.Parse((string)JsonNode.Parse(s.Datos)![nombre]!);

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private sealed record Operado(EscenarioDeSesion E, string Ana, string Proveedor, Guid Documento1, Guid AbonoRevertido, string Pago) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    /// <summary>
    /// En la sucursal: línea de Ana, dos ventas a crédito, un abono revertido, otro con excedente a saldo a favor, la línea cambiada y cancelada (bloqueo); por pagar: dos documentos, uno
    /// programado, un pago revertido y otro vigente, un saldo a favor del proveedor aplicado y un documento cancelado. En la segunda sucursal: una venta a crédito y su abono.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var supervisor = await e.UsuarioCxpAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa, PermisosDeFinanzas.CxpAutorizarReversa);
        await e.SerieDeAbonosAsync(admin);
        await e.SerieAsync(admin, "fin.pago_proveedor");
        var motivoAbono = await e.MotivoDeReversaAsync(admin);
        var forma = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Ok(forma, HttpStatusCode.Created);
        var motivoPago = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "ERR", descripcion = "Pago capturado por error", tipo = "reversaPagoProveedor" });
        Ok(motivoPago, HttpStatusCode.Created);

        // Por cobrar.
        var ana = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Ana Ficticia 658"), 10_000m, 30);
        var d1 = await e.VentaConFolioAsync(admin, ana, 1_000.37m, 1);
        var venta2 = Guid.CreateVersion7();
        _ = await e.VentaConFolioAsync(admin, ana, 517.29m, 2, venta2);
        var primero = await e.AbonarAsync(admin, ana, 300.25m);
        Assert.True(primero.EsCorrecto, primero.Error?.Codigo);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var reversa = await e.ReversaAutorizadaAsync(admin, supervisor, primero.Valor.Id, motivoAbono);
        Assert.True(reversa.EsCorrecto, reversa.Error?.Codigo);
        var devuelto = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(
            venta2, 17.29m, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None));
        Assert.True(devuelto.EsCorrecto, devuelto.Error?.Codigo);
        var segundo = await e.AbonarAsync(admin, ana, 1_600m, excedente: ExcedenteDeAbono.SaldoFavor);
        Assert.True(segundo.EsCorrecto, segundo.Error?.Codigo);
        Ok(await e.LineaAsync(admin, ana, 12_000m, 45, version: 1));

        // Por pagar.
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio 658");
        var p1 = await e.DocumentoAsync(admin, proveedor, 1_160.41m, "F-6581", PorPagarEscenario.Base.AddDays(30));
        var p2 = await e.DocumentoAsync(admin, proveedor, 580.13m, "F-6582", PorPagarEscenario.Base.AddDays(40));
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM fin_documento_pagar WHERE id = {Gu(p2)}");
        Ok(await e.ReemplazarAsync($"/api/v1/fin/por-pagar/{p2}/programacion", admin, new { fechaProgramada = "2026-02-15", version }));
        object Pago(decimal importe) => new { pagoId = Guid.CreateVersion7(), proveedorId = proveedor, formaPagoId = forma.Propiedad("id"), referencia = "REF-658", importe };
        var revertido = await e.PublicarAsync("/api/v1/fin/pagos-proveedor", admin, Pago(700.11m));
        Ok(revertido, HttpStatusCode.Created);
        var pagoRevertido = revertido.Propiedad("id")!;
        var operacion = Guid.CreateVersion7();
        var pide = await e.PublicarAsync($"/api/v1/fin/pagos-proveedor/{pagoRevertido}/revertir", admin, new { operacionId = operacion, motivoId = motivoPago.Propiedad("id"), version = 1 });
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        await e.AprobarAsync(supervisor, Guid.Parse(pide.Propiedad("solicitudId")!));
        Ok(await e.PublicarAsync(
            $"/api/v1/fin/pagos-proveedor/{pagoRevertido}/revertir", admin, new { operacionId = operacion, motivoId = motivoPago.Propiedad("id"), version = 1, autorizacionId = pide.Propiedad("solicitudId") }));
        var vigente = await e.PublicarAsync("/api/v1/fin/pagos-proveedor", admin, Pago(300.07m));
        Ok(vigente, HttpStatusCode.Created);
        var favor = await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 116.23m, CancellationToken.None));
        Assert.True(favor.EsCorrecto, favor.Error?.Codigo);
        Ok(await e.PublicarAsync("/api/v1/fin/saldos-favor-proveedor/aplicar", admin, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor.Valor.SaldoFavorId, documentoPorPagarId = p2, importe = 50.05m }), HttpStatusCode.Created);
        var origenCancelado = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        Assert.True((await e.RegistrarAsync(admin, proveedor, 90.17m, origenCancelado, "F-6583")).EsCorrecto);
        Assert.True((await e.CancelarAsync(admin, origenCancelado)).EsCorrecto);
        _ = p1;

        // La segunda sucursal: su venta y su abono, sobre su documento.
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", PorPagarEscenario.Todos);
        Ok(await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/core/series", norte, new { tipoDocumento = "fin.abono", prefijo = "N2-", siguiente = 1, longitud = 5 }), HttpStatusCode.Created);
        var enNorte = await e.VentaConFolioAsync(norte, ana, 250.19m, 1);
        var abonoNorte = await e.AbonarAsync(norte, ana, 100.03m, aplicaciones: [new AplicacionDeAbonoSolicitada(enNorte.DocumentoPorCobrarId, 100.03m)]);
        Assert.True(abonoNorte.EsCorrecto, abonoNorte.Error?.Codigo);

        // Al final, la línea cancelada: bloquea el crédito.
        Ok(await e.LineaAsync(admin, ana, 12_000m, 45, version: 2, estado: "cancelada", motivo: "Cierre ficticio"));
        return new Operado(e, ana, proveedor, d1.DocumentoPorCobrarId, primero.Valor.Id, pagoRevertido);
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_central_copia_cobranza_y_por_pagar_de_dos_sucursales_y_aplicar_dos_veces_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Equal(
            TiposDeFinanzas.Where(t => !t.StartsWith("fin.saldo_inicial.", StringComparison.Ordinal)).Order(StringComparer.Ordinal),
            sobres.Select(s => s.Tipo).Distinct().Order(StringComparer.Ordinal));
        Assert.Contains(sobres, s => s.SucursalId == EscenarioDeSesion.OtraSucursalId);
        Assert.All(sobres, s => Assert.NotNull(JsonNode.Parse(s.Datos)!["filas"]));

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        // Mutación 1 y 5: todo aplicado, sin recalcular; el saldo, las fechas y la forma de pago son los de la sucursal.
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("fin_abono", $"id = {Gu(o.AbonoRevertido)} AND estado = 'revertido'"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor", $"id = {Gu(o.Pago)} AND estado = 'revertido'"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar", "estado = 'cancelado'"));
        await EscenarioFinanzas.AssertSaldosIgualesALosMovimientosAsync(e);
        await e.AssertSaldosIgualesAlLibroAsync();

        // Mutación 2 y 3: todo otra vez, y en orden inverso (las fotos viejas llegan después): no duplica ni regresa una reversa ni una cancelación.
        foreach (var sobre in sobres.Concat(Enumerable.Reverse(sobres)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_otra_empresa_u_otra_sucursal_no_se_toca_y_sin_filas_solo_comprueba()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var registrado = sobres.First(s => s.Tipo == "fin.documento_cobrar.registrado" && Campo(s, "documentoPorCobrarId") == o.Documento1);
        var abono = sobres.First(s => s.Tipo == "fin.abono.registrado");
        await VaciarAsync(e);

        // D1: una fila del libro espera a su documento (el evento completo lo trae; aquí se quita); un tercero que no llegó, también. No queda nada escrito.
        Assert.Equal(
            (TipoDeAplicacion.Falta, new ReferenciaDeEvento("fin.documento_cobrar", o.Documento1)),
            Par(await AplicarAsync(e, Con(abono, c => c["filas"]!.AsObject().Remove("fin_documento_cobrar")))));
        await AplicadoAsync(e, abono);
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"id = {Gu(o.Documento1)} AND saldo = 700.12"));
        await VaciarAsync(e);
        var otroTercero = Guid.CreateVersion7();
        var sinTercero = Con(registrado, c => c["filas"]!["fin_documento_cobrar"]![0]!["tercero_id"] = otroTercero.ToString());
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("ter.tercero", otroTercero)), Par(await AplicarAsync(e, sinTercero)));
        Assert.Equal(0, await e.ContarAsync("fin_documento_cobrar") + await e.ContarAsync("fin_abono") + await e.ContarAsync("fin_abono_aplicacion"));

        // Sin filas (publicado antes de IT-658): falta hasta que la línea base lo trae, y entonces no escribe nada más.
        var sinFilas = Con(registrado, c => c.AsObject().Remove("filas"));
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("fin.documento_cobrar", o.Documento1)), Par(await AplicarAsync(e, sinFilas)));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);
        await AplicadoAsync(e, sinFilas);

        // Mutación 4: con otra empresa nada se toca ni se escribe; una fila de la sucursal con el sobre de la otra, tampoco.
        foreach (var sobre in sobres)
        {
            var r = await AplicarAsync(e, sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
            Assert.True(r.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {r.Tipo} {r.Detalle}");
        }

        foreach (var sobre in sobres.Where(s => s.SucursalId == EscenarioDeSesion.SucursalId && !s.Tipo.StartsWith("fin.linea_credito.", StringComparison.Ordinal)
            && s.Tipo is not ("fin.credito.bloqueado" or "fin.saldo_favor.movido")))
        {
            var r = await AplicarAsync(e, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId });
            Assert.True(r.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {r.Tipo} {r.Detalle}");
        }

        var nuevo = Con(registrado, c =>
        {
            var fila = c["filas"]!["fin_documento_cobrar"]![0]!;
            fila["id"] = Guid.CreateVersion7().ToString();
            fila["documento_venta_id"] = Guid.CreateVersion7().ToString();
        });
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, nuevo with { SucursalId = EscenarioDeSesion.OtraSucursalId })).Tipo);
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_5_la_linea_de_otra_sucursal_con_otro_id_no_choca_conserva_la_del_central_y_el_folio_repetido_va_a_revision()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);

        // La segunda sucursal dio de alta su propia línea para Ana (otro identificador): no choca con la llave única y la del central se queda.
        var linea = sobres.First(s => s.Tipo == "fin.linea_credito.actualizada");
        var otraLinea = Guid.CreateVersion7();
        var deNorte = Con(linea, c =>
        {
            c["lineaCreditoId"] = otraLinea.ToString();
            c["filas"]!["fin_linea_credito"]![0]!["id"] = otraLinea.ToString();
            c["filas"]!["fin_linea_credito"]![0]!["limite"] = 99.99m;
        }) with
        { SucursalId = EscenarioDeSesion.OtraSucursalId };
        await AplicadoAsync(e, deNorte);
        await AplicadoAsync(e, Con(deNorte, c => c["filas"]!["fin_linea_credito"]![0]!["version"] = 7));
        Assert.Equal(0, await e.ContarAsync("fin_linea_credito", $"id = {Gu(otraLinea)}"));
        AssertIguales(foto, await FotoAsync(e));

        // Un abono con el folio de otro de la misma sucursal (restauración sin declarar): revisión, sin escribir.
        var abono = sobres.First(s => s.Tipo == "fin.abono.registrado" && s.SucursalId == EscenarioDeSesion.SucursalId);
        var repetido = Con(abono, c =>
        {
            c.AsObject().Remove("aplicaciones");
            c["filas"]!.AsObject().Remove("fin_abono_aplicacion");
            c["filas"]!["fin_abono"]![0]!["id"] = Guid.CreateVersion7().ToString();
            c["filas"]!["fin_abono"]![0]!["reversa_id"] = null;
        });
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, repetido)).Tipo);
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_claves_tercero_y_documentos()
    {
        using var o = await OperarAsync();
        var sobres = await BandejaAsync(o.E);
        var ana = new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.Ana));
        var abono = sobres.First(s => s.Tipo == "fin.abono.registrado");
        var claves = await ClavesAsync(o.E, abono);
        Assert.Equal(ana, claves[0]);
        Assert.Contains(new ReferenciaDeEvento("fin.documento_cobrar", o.Documento1), claves);
        var pago = sobres.First(s => s.Tipo == "fin.pago_proveedor.registrado");
        var dePago = await ClavesAsync(o.E, pago);
        Assert.Equal(new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.Proveedor)), dePago[0]);
        Assert.Contains(dePago, c => c.Tipo == "fin.documento_pagar");
        Assert.Equal([ana], await ClavesAsync(o.E, sobres.First(s => s.Tipo == "fin.linea_credito.actualizada")));
        Assert.Empty(await ClavesAsync(o.E, abono with { Datos = "no es json" }));
    }

    [Fact(Timeout = 180_000)]
    public async Task SYN_002_8_3_el_anfitrion_central_real_registra_el_aplicador_de_finanzas()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = c.Servicios.CreateAsyncScope();
        var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
        var sinAplicador = TiposDeFinanzas.Where(t => !aplicadores.Any(a => a.Tipos.Contains(t, StringComparer.Ordinal))).ToList();
        Assert.Empty(sinAplicador);
    }

    private static (TipoDeAplicacion, ReferenciaDeEvento) Par(ResultadoDeAplicacion r) => (r.Tipo, r.Referencia!);
}
