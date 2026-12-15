using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion.Sincronizacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-660 (SPEC-SYN-002 §7.2, §8.6 y §8.10; BR-CORE-001, BR-FIN-004; CP-SYN-71): línea base y totales de conciliación de FIN. Como en <c>AplicacionDeFinanzasPruebas</c>, la misma base
/// hace de sucursal y de central: se exporta, se vacían las tablas de FIN que viajan (terceros, usuarios y empresas ya están, como en el central) y se carga. Opera en las dos
/// sucursales de la empresa. Tablas y nombres de totales, literales propios (L4). Datos ficticios; importes con centavos distintivos. Zona de la empresa: UTC.
/// </summary>
public sealed class LineaBaseDeFinanzasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>En orden de carga.</summary>
    private static readonly string[] Tablas =
    [
        "fin_linea_credito", "fin_documento_cobrar", "fin_saldo_favor", "fin_abono", "fin_abono_aplicacion", "fin_saldo_favor_aplicacion", "fin_documento_pagar",
        "fin_saldo_favor_proveedor", "fin_pago_proveedor", "fin_pago_proveedor_aplicacion", "fin_saldo_favor_proveedor_aplicacion",
    ];

    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    private static ContextoDeCarga Contexto(Guid sucursal) => new(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, sucursal);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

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
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Reverse().Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static ExportadorDeLineaBaseDeFinanzas Exportador(IServiceProvider s) => s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeFinanzas>().Single();

    /// <summary>La sucursal: exporta y, con el mismo exportador (como <c>TomarLineaBase</c>), da los totales del historial.</summary>
    private static Task<(List<BloqueDeLineaBase> Bloques, TotalesDeModulo Totales)> ExportarAsync(EscenarioDeSesion e, Guid sucursal) =>
        e.EnOperacionAsync(async s =>
        {
            var x = Exportador(s);
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(EscenarioDeSesion.EmpresaId, sucursal, CancellationToken.None))
            {
                bloques.Add(b);
            }

            return (bloques, await x.TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        });

    /// <summary>El central: carga los bloques en UNA transacción (si uno lanza, no queda nada) y, con el mismo exportador (como <c>RecibirLineaBase</c>), da los totales.</summary>
    private static Task<TotalesDeModulo> CargarAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var x = Exportador(s);
            TotalesDeModulo? totales = null;
            var r = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var b in bloques)
                    {
                        await x.CargarAsync(b, contexto, ct);
                    }

                    totales = await x.TotalesAsync(contexto.SucursalId, DateOnly.MinValue, DateOnly.MaxValue, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            Assert.True(r.EsCorrecto);
            return totales!;
        });

    private static Task<TotalesDeModulo> DelDiaAsync(EscenarioDeSesion e, Guid sucursal, DateOnly dia) =>
        e.EnOperacionAsync(s => Exportador(s).TotalesAsync(sucursal, dia, dia, CancellationToken.None));

    private static void AssertTotalesIguales(TotalesDeModulo sucursal, TotalesDeModulo central) =>
        Assert.Empty(ComparadorDeTotales.Comparar("fin", sucursal.Totales, central.Totales));

    private sealed record Operado(EscenarioDeSesion E, string Admin, string Supervisor, string MotivoAbono, string Ana, Guid Documento1, Guid Documento3, Guid DocumentoNorte) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    /// <summary>
    /// En S1: línea de Ana, dos ventas a crédito, un abono revertido, otro con excedente a saldo a favor y una tercera venta, abierta; por pagar: dos documentos, un pago revertido y otro vigente, y un saldo a favor
    /// del proveedor aplicado. En S2: una venta a crédito, su abono y un documento por pagar.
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
        var ana = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Ana Ficticia 660"), 10_000m, 30);
        var d1 = await e.VentaConFolioAsync(admin, ana, 1_000.37m, 1);
        _ = await e.VentaConFolioAsync(admin, ana, 517.29m, 2);
        var primero = await e.AbonarAsync(admin, ana, 300.25m);
        Assert.True(primero.EsCorrecto, primero.Error?.Codigo);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var reversa = await e.ReversaAutorizadaAsync(admin, supervisor, primero.Valor.Id, motivoAbono);
        Assert.True(reversa.EsCorrecto, reversa.Error?.Codigo);
        var segundo = await e.AbonarAsync(admin, ana, 1_600.11m, excedente: ExcedenteDeAbono.SaldoFavor);
        Assert.True(segundo.EsCorrecto, segundo.Error?.Codigo);
        var d3 = await e.VentaConFolioAsync(admin, ana, 333.17m, 3);

        // Por pagar.
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio 660");
        _ = await e.DocumentoAsync(admin, proveedor, 1_160.41m, "F-6601", PorPagarEscenario.Base.AddDays(30));
        var p2 = await e.DocumentoAsync(admin, proveedor, 580.13m, "F-6602", PorPagarEscenario.Base.AddDays(40));
        object Pago(decimal importe) => new { pagoId = Guid.CreateVersion7(), proveedorId = proveedor, formaPagoId = forma.Propiedad("id"), referencia = "REF-660", importe };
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

        // S2: su venta y su abono, sobre su documento.
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", PorPagarEscenario.Todos);
        Ok(await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/core/series", norte, new { tipoDocumento = "fin.abono", prefijo = "N2-", siguiente = 1, longitud = 5 }), HttpStatusCode.Created);
        var enNorte = await e.VentaConFolioAsync(norte, ana, 250.19m, 1);
        var abonoNorte = await e.AbonarAsync(norte, ana, 100.03m, aplicaciones: [new AplicacionDeAbonoSolicitada(enNorte.DocumentoPorCobrarId, 100.03m)]);
        Assert.True(abonoNorte.EsCorrecto, abonoNorte.Error?.Codigo);
        return new Operado(e, admin, supervisor, motivoAbono, ana, d1.DocumentoPorCobrarId, d3.DocumentoPorCobrarId, enNorte.DocumentoPorCobrarId);
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_FIN_01_dos_sucursales_de_la_empresa_cargan_en_orden_igual_y_repetir_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;

        // 501 documentos más en S1: dos bloques, sin perder ni repetir uno en el borde.
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, origen_tipo, fecha_documento, importe, saldo, vence, estado, creado_en) "
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 501) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000660', LPAD(HEX(i), 5, '0'))), {Gu(EscenarioDeSesion.EmpresaId)}, {Gu(S1)}, {Gu(o.Ana)}, "
            + $"UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000661', LPAD(HEX(i), 5, '0'))), 'ven.documento', '2026-01-02', 0.13, 0.13, '2026-02-01', 'abierto', '2026-01-02 10:00:00.000' FROM n");
        var foto = await FotoAsync(e);
        var (b1, t1) = await ExportarAsync(e, S1);
        var (b2, t2) = await ExportarAsync(e, S2);

        Assert.Equal(Enumerable.Range(1, b1.Count), b1.Select(b => b.Numero));
        Assert.All(b1.Concat(b2), b => Assert.Equal("fin", b.Modulo));
        Assert.Equal(Tablas.Where(t => t != "fin_saldo_favor_aplicacion"), b1.Select(TablaDe).Distinct());
        Assert.Equal(504, b1.Where(b => TablaDe(b) == "fin_documento_cobrar").Sum(b => JsonElement.Parse(b.Contenido).GetProperty("filas").GetArrayLength()));

        // Las filas del libro que compensan van en un bloque posterior al de sus originales.
        foreach (var tabla in new[] { "fin_abono_aplicacion", "fin_pago_proveedor_aplicacion" })
        {
            var compensan = b1.Where(b => TablaDe(b) == tabla).Select(b => JsonElement.Parse(b.Contenido).GetProperty("filas").EnumerateArray()
                .Select(f => f.GetProperty("compensa_a_id").ValueKind != JsonValueKind.Null).Distinct().Single()).ToList();
            Assert.Equal([false, true], compensan);
        }

        // Nada de la otra sucursal en las tablas de sucursal; las de la empresa (línea, saldo a favor) viajan con las dos.
        Assert.All(b1, b => Assert.DoesNotContain(o.DocumentoNorte.ToString(), b.Contenido, StringComparison.Ordinal));
        Assert.Equal(["fin_linea_credito", "fin_documento_cobrar", "fin_saldo_favor", "fin_abono", "fin_abono_aplicacion"], b2.Select(TablaDe).Distinct());

        // Ninguna columna se queda atrás: cada bloque trae exactamente las columnas no calculadas de su tabla.
        foreach (var bloque in b1.Where(b => b.Numero == 1 || TablaDe(b) != TablaDe(b1[b.Numero - 2])))
        {
            var enviadas = JsonElement.Parse(bloque.Contenido).GetProperty("filas")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
            var delEsquema = await e.ConsultarEscalarAsync<string>(
                $"SELECT GROUP_CONCAT(column_name ORDER BY BINARY column_name SEPARATOR ',') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{TablaDe(bloque)}' AND extra NOT LIKE '%GENERATED%'");
            Assert.Equal(delEsquema, string.Join(',', enviadas));
        }

        await VaciarAsync(e);
        AssertTotalesIguales(t1, await CargarAsync(e, b1, Contexto(S1)));

        // Después de S1, el central ya tiene otro saldo a favor de la empresa (de S1, por sus eventos), y S2 trae su línea de Ana con otro identificador: la de S2 no se escribe, el
        // central conserva la suya, y los totales de S2 cuentan solo lo de su línea base.
        var lineaDelCentral = await e.ConsultarEscalarAsync<string>("SELECT CONCAT(HEX(id), limite, version) FROM fin_linea_credito");
        var otroSaldo = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor (id, empresa_id, tercero_id, origen_tipo, origen_id, importe, saldo, motivo, creado_en) "
            + $"VALUES ({Gu(otroSaldo)}, {Gu(EscenarioDeSesion.EmpresaId)}, {Gu(o.Ana)}, 'fin.abono', {Gu(Guid.CreateVersion7())}, 4417.63, 4417.63, 'Ficticio', '2026-01-03 10:00:00.000')");
        var lineaDeS2 = b2.Single(b => TablaDe(b) == "fin_linea_credito");
        var idDeS2 = JsonElement.Parse(lineaDeS2.Contenido).GetProperty("filas")[0].GetProperty("id").GetString()!;
        var b2ConOtraLinea = b2.Select(b => b == lineaDeS2 ? b with { Contenido = b.Contenido.Replace(idDeS2, Guid.CreateVersion7().ToString(), StringComparison.Ordinal) } : b).ToList();
        AssertTotalesIguales(t2, await CargarAsync(e, b2ConOtraLinea, Contexto(S2)));
        Assert.Equal(lineaDelCentral, await e.ConsultarEscalarAsync<string>("SELECT CONCAT(HEX(id), limite, version) FROM fin_linea_credito"));
        await e.EjecutarAsync($"DELETE FROM fin_saldo_favor WHERE id = {Gu(otroSaldo)}");
        AssertIguales(foto, await FotoAsync(e));
        await e.AssertSaldosIgualesAlLibroAsync();

        // Mutación 3: cargar todo otra vez no cambia nada.
        AssertTotalesIguales(t1, await CargarAsync(e, b1, Contexto(S1)));
        AssertTotalesIguales(t2, await CargarAsync(e, b2ConOtraLinea, Contexto(S2)));
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_sucursal_un_id_ajeno_o_un_padre_que_no_se_cargo_se_rechazan_completos()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var (b1, _) = await ExportarAsync(e, S1);
        await VaciarAsync(e);
        BloqueDeLineaBase De(string tabla) => b1.First(b => TablaDe(b) == tabla);
        var lineas = De("fin_linea_credito");
        var documentos = De("fin_documento_cobrar");
        var saldos = De("fin_saldo_favor");
        var aplicaciones = De("fin_abono_aplicacion");
        var pagar = De("fin_documento_pagar");
        var favorProveedor = De("fin_saldo_favor_proveedor");
        var aplicacionesProveedor = De("fin_saldo_favor_proveedor_aplicacion");

        async Task RechazaAsync(IEnumerable<BloqueDeLineaBase> carga, ContextoDeCarga contexto, string motivo)
        {
            var antes = await FotoAsync(e);
            var excepcion = await Record.ExceptionAsync(() => CargarAsync(e, carga, contexto));
            Assert.True(excepcion is InvalidOperationException, $"{string.Join(",", carga.Select(TablaDe))} {contexto.SucursalId}: {motivo}; {excepcion}");
            var error = (InvalidOperationException)excepcion;
            Assert.StartsWith("fin.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Assert.Equal(antes, await FotoAsync(e), new ComparadorDeFotos());
        }

        // El libro no entra antes que su documento, ni la aplicación del proveedor antes que su saldo.
        await RechazaAsync([lineas, aplicaciones], Contexto(S1), "no se ha cargado");
        await RechazaAsync([De("fin_pago_proveedor_aplicacion")], Contexto(S1), "no se ha cargado");
        await RechazaAsync([pagar, aplicacionesProveedor], Contexto(S1), "no se ha cargado");

        // Mutación 2: el bloque de S1 lo sube S2, o es de otra empresa; o trae una sola fila de S2.
        await RechazaAsync([documentos], Contexto(S2), "otra empresa o sucursal");
        await RechazaAsync([lineas], Contexto(S1) with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, "otra empresa o sucursal");
        await RechazaAsync([saldos], Contexto(S1) with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, "otra empresa o sucursal");
        var d1 = o.Documento1.ToString();
        var mezclado = documentos.Contenido.Replace(
            $"\"id\":\"{d1}\",\"empresa_id\":\"{EscenarioDeSesion.EmpresaId}\",\"sucursal_id\":\"{S1}\"", $"\"id\":\"{d1}\",\"empresa_id\":\"{EscenarioDeSesion.EmpresaId}\",\"sucursal_id\":\"{S2}\"",
            StringComparison.Ordinal);
        Assert.NotEqual(documentos.Contenido, mezclado);
        await RechazaAsync([lineas, documentos with { Contenido = mezclado }], Contexto(S1), "otra empresa o sucursal");

        // En el central el documento ya es de S2: no se toca, y la aplicación que cuelga de él tampoco entra. Lo mismo con el saldo a favor del proveedor.
        await e.EjecutarAsync(
            "INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, origen_tipo, fecha_documento, importe, saldo, vence, estado, creado_en) "
            + $"VALUES ({Gu(d1)}, {Gu(EscenarioDeSesion.EmpresaId)}, {Gu(S2)}, {Gu(o.Ana)}, {Gu(Guid.CreateVersion7())}, 'ven.documento', '2026-01-02', 9.17, 9.17, '2026-02-01', 'abierto', '2026-01-02 10:00:00.000')");
        await RechazaAsync([lineas, documentos], Contexto(S1), "un identificador ya es de otra");
        await RechazaAsync([lineas, aplicaciones], Contexto(S1), "apunta a una fila de otra empresa o sucursal");
        var favor = JsonElement.Parse(favorProveedor.Contenido).GetProperty("filas")[0];
        await e.EjecutarAsync(
            "INSERT INTO fin_saldo_favor_proveedor (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, importe, saldo, estado, creado_en) "
            + $"VALUES ({Gu(favor.GetProperty("id").GetString()!)}, {Gu(EscenarioDeSesion.EmpresaId)}, {Gu(S2)}, {Gu(favor.GetProperty("proveedor_id").GetString()!)}, 'x', {Gu(Guid.CreateVersion7())}, 1, 1, 'vigente', '2026-01-02 10:00:00.000')");
        await e.EjecutarAsync($"DELETE FROM fin_documento_cobrar WHERE id = {Gu(d1)}");
        _ = await CargarAsync(e, [pagar], Contexto(S1));
        await RechazaAsync([aplicacionesProveedor], Contexto(S1), "apunta a una fila de otra empresa o sucursal");

        // Un formato o una tabla desconocidos (la carga de saldos iniciales no viaja) no escriben nada.
        var desconocida = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(
            e, [lineas with { Contenido = lineas.Contenido.Replace("\"fin_linea_credito\"", "\"fin_saldo_inicial_carga\"", StringComparison.Ordinal) }], Contexto(S1)));
        Assert.Equal("fin.linea_base.formato_no_soportado", desconocida.Message);
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_10_los_totales_del_dia_dan_documentos_abonos_y_pagos_y_detectan_un_abono_que_falta_o_un_saldo_distinto()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var dia = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        var delDia = await DelDiaAsync(e, S1, dia);
        Assert.Equal("fin", delDia.Modulo);
        Assert.Equal(
            (3m, 1_850.83m, 2m, 1_900.36m, 2m, 1_740.54m, 2m, 1_000.18m),
            (delDia.Totales["documentosPorCobrar"], delDia.Totales["importeDocumentosPorCobrar"], delDia.Totales["abonos"], delDia.Totales["importeAbonos"],
                delDia.Totales["documentosPorPagar"], delDia.Totales["importeDocumentosPorPagar"], delDia.Totales["pagosProveedor"], delDia.Totales["importePagosProveedor"]));
        Assert.Single(delDia.Totales, t => t.Key.StartsWith("importePagosProveedor.", StringComparison.Ordinal) && t.Value == 1_000.18m);
        Assert.DoesNotContain(delDia.Totales.Keys, k => k.Contains("linea", StringComparison.Ordinal) || k.StartsWith("filas.", StringComparison.Ordinal));
        Assert.Equal(0m, (await DelDiaAsync(e, S1, dia.AddDays(1))).Totales["abonos"]);
        Assert.Equal((1m, 100.03m), ((await DelDiaAsync(e, S2, dia)).Totales["abonos"], (await DelDiaAsync(e, S2, dia)).Totales["importeAbonos"]));

        var (b1, todo) = await ExportarAsync(e, S1);
        Assert.Equal(
            (1m, 2m, 1_900.36m, 2m, 1_740.54m),
            (todo.Totales["filas.fin_linea_credito"], todo.Totales["filas.fin_abono"], todo.Totales["importe.fin_abono"], todo.Totales["filas.fin_documento_pagar"],
                todo.Totales["importe.fin_documento_pagar"]));
        Assert.DoesNotContain(todo.Totales.Keys, k => k.Contains("limite", StringComparison.Ordinal));

        // Mutación 5: el central al que le falta un abono, o con un saldo distinto, no concilia, ni ese día ni en el historial.
        await VaciarAsync(e);
        AssertTotalesIguales(todo, await CargarAsync(e, b1, Contexto(S1)));
        var abono = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM fin_abono WHERE sucursal_id = {Gu(S1)} AND estado <> 'revertido' LIMIT 1");
        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; DELETE FROM fin_abono WHERE id = {Gu(abono)}; SET FOREIGN_KEY_CHECKS = 1;");
        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET saldo = saldo + 0.01 WHERE id = {Gu(o.Documento1)}");
        Assert.Contains(ComparadorDeTotales.Comparar("fin", delDia.Totales, (await DelDiaAsync(e, S1, dia)).Totales), d => d.Total == "importeAbonos");
        var historial = ComparadorDeTotales.Comparar("fin", todo.Totales, (await CargarAsync(e, b1.Where(b => TablaDe(b) == "fin_linea_credito"), Contexto(S1))).Totales);
        Assert.Contains(historial, d => d.Total == "filas.fin_abono");
        Assert.Contains(historial, d => d.Total == "saldo.fin_documento_cobrar" && d.Central - d.Sucursal == 0.01m);
    }

    [Fact(Timeout = 400_000)]
    public async Task CP_SYN_71_un_abono_y_su_reversa_posteriores_sobre_un_documento_anterior_al_enlace_se_aplican_sin_quedar_en_falta()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var (b1, t1) = await ExportarAsync(e, S1);
        var (b2, t2) = await ExportarAsync(e, S2);
        var corte = await e.ConsultarEscalarAsync<long>($"SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida WHERE sucursal_id = {Gu(S1)}");

        // Después del corte: un abono sobre el documento anterior y su reversa.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var abono = await e.AbonarAsync(o.Admin, o.Ana, 41.07m, aplicaciones: [new AplicacionDeAbonoSolicitada(o.Documento3, 41.07m)]);
        Assert.True(abono.EsCorrecto, abono.Error?.Codigo);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var reversa = await e.ReversaAutorizadaAsync(o.Admin, o.Supervisor, abono.Valor.Id, o.MotivoAbono);
        Assert.True(reversa.EsCorrecto, reversa.Error?.Codigo);
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e, corte);
        Assert.Contains(sobres, s => s.Tipo == "fin.abono.registrado");
        Assert.Contains(sobres, s => s.Tipo == "fin.abono.revertido");

        // Mutación 4 y 1: con la línea base cargada, nada queda en Falta; lo anterior al corte no se duplica y lo posterior llega una vez.
        await VaciarAsync(e);
        AssertTotalesIguales(t1, await CargarAsync(e, b1, Contexto(S1)));
        AssertTotalesIguales(t2, await CargarAsync(e, b2, Contexto(S2)));
        foreach (var sobre in sobres)
        {
            var r = await AplicarAsync(e, sobre);
            Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Referencia}");
        }

        AssertIguales(foto, await FotoAsync(e));
    }

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e, long despuesDe)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida "
            + $"WHERE tipo LIKE 'fin.%' AND sucursal_id = UUID_TO_BIN('{S1}') AND secuencia > {despuesDe} ORDER BY secuencia",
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

    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private sealed class ComparadorDeFotos : IEqualityComparer<Dictionary<string, List<string>>>
    {
        public bool Equals(Dictionary<string, List<string>>? x, Dictionary<string, List<string>>? y) =>
            x is not null && y is not null && x.Count == y.Count && x.All(p => y.TryGetValue(p.Key, out var v) && p.Value.SequenceEqual(v));

        public int GetHashCode(Dictionary<string, List<string>> obj) => obj.Count;
    }
}
