using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-541 e IT-551 (SPEC-SYN-002 §7.2, §7.3, §8.3 (5 y 6) y §13.2; SPEC-VEN-001 §6.1; SPEC-VEN-003 §5.1): el central aplica <c>ven.documento.*</c> y <c>ven.devolucion.registrada</c>. Hace de central la misma base, vaciadas sus tablas de
/// documentos: los usuarios, productos y sucursales ya están, como en el central cuando llega una sucursal. Nombres de eventos y campos, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeVentasEnElCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
    [
        "ven_documento", "ven_documento_linea", "ven_documento_linea_impuesto", "ven_documento_linea_autorizacion", "ven_documento_pago_aplicado", "ven_cancelacion",
        "ven_devolucion", "ven_devolucion_linea", "ven_devolucion_linea_impuesto",
    ];

    /// <summary>Lo que los eventos deben reconstruir. Sin lo que no viaja (ver el aplicador) ni los identificadores propios de impuestos y autorizaciones.</summary>
    private static readonly Dictionary<string, string> Consultas = new()
    {
        ["documentos"] = "SELECT id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, clase, origen_tipo, origen_id, vendedor_id, turno_id, moneda, precios_con_impuesto, "
            + "subtotal, descuento_total, impuestos, total, a_credito, importe_a_credito, importe_pagado, importe_anticipos, importe_saldo_favor, importe_devuelto, saldo_por_pagar, fecha_local, "
            + "autorizacion_credito_id, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version FROM ven_documento ORDER BY id",
        ["lineas"] = "SELECT id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, categoria_nombre, marca_nombre, cantidad, lista_precio_id, "
            + "precio_lista, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, base, importe, costo_unitario, surtida_por_origen, almacen_id, cantidad_devuelta, origen_linea_id, creado_en "
            + "FROM ven_documento_linea ORDER BY id",
        ["impuestos"] = "SELECT empresa_id, linea_id, numero, clave, nombre, tasa, monto FROM ven_documento_linea_impuesto ORDER BY linea_id, numero",
        ["autorizaciones"] = "SELECT empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada FROM ven_documento_linea_autorizacion ORDER BY linea_id, autorizacion_id",
        ["pagos"] = "SELECT id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, creado_en, creado_por, dispositivo_id FROM ven_documento_pago_aplicado ORDER BY id",
        ["cancelaciones"] = "SELECT id, empresa_id, sucursal_id, documento_id, motivo_id, autorizacion_id, importe, importe_reembolsado, saldo_favor_generado, observaciones, creado_en, creado_por, "
            + "dispositivo_id FROM ven_cancelacion ORDER BY id",
        ["devoluciones"] = "SELECT id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_saldo_pendiente, importe_credito, importe_caja, "
            + "importe_saldo_favor_aplicado, importe_anticipos, importe_reembolsado, importe_saldo_favor, saldo_favor_id, autorizacion_id, autorizacion_plazo_id, observaciones, creado_en, creado_por, "
            + "dispositivo_id FROM ven_devolucion ORDER BY id",
        ["devolucionLineas"] = "SELECT id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, almacen_id, costo_unitario, movimiento_id, "
            + "creado_en FROM ven_devolucion_linea ORDER BY id",
        ["devolucionImpuestos"] = "SELECT empresa_id, devolucion_linea_id, numero, clave, nombre, tasa, monto FROM ven_devolucion_linea_impuesto ORDER BY devolucion_linea_id, numero",
    };

    private static async Task<List<string>> LeerAsync(EscenarioDeSesion e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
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

        return filas;
    }

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        foreach (var (nombre, consulta) in Consultas)
        {
            foto[nombre] = await LeerAsync(e, consulta);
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
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'ven.documento.%' OR tipo LIKE 'ven.devolucion.%' ORDER BY secuencia",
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

    private static Guid Documento(SobreDeEvento s) => Guid.Parse((string)JsonNode.Parse(s.Datos)!["documentoId"]!);

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);

        // IT-835 (DEC-265): un cuerpo cambiado ya no coincide con las filas del evento (se rechazarían a revisión): un evento viejo o inválido no las trae.
        _ = cuerpo.AsObject().Remove("filas");
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static async Task<string> LineaAsync(EscenarioDeSesion e, string documento) =>
        await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");

    /// <summary>
    /// Una sucursal con: una venta con descuento autorizado y un servicio pagada en dos partes, otra pagada en parte, una a crédito (nace sin saldo) y una cancelada. IT-551: la pagada en
    /// parte y la de crédito tienen cada una una devolución de una pieza (la primera baja lo que se debía; la segunda, el adeudo a crédito), con observaciones.
    /// </summary>
    private async Task<(MundoDeCorrecciones Mundo, string Autorizada, string Parcial, string Credito, string Cancelada)> OperarAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var producto = await e.ProductoAsync(m.T, "CEN-541", 231.47m, existencia: 40m, costo: 147.31m);
        var servicio = await e.ProductoAsync(m.T, "SRV-541", 150m, tipo: "servicio");
        var cliente = await e.ClienteAsync(m.T, "Fletes Ficticios del Centro", new { descuentoPorcentaje = 8m, version = 0 });
        _ = await e.LineaOkAsync(m.AdminFin, cliente, 90000m, 30);

        var autorizada = EscenarioVentas.NuevoId();
        LineaDePrueba[] lineas = [new(producto, 3m, DescuentoManual: 12.5m), new(servicio, 1m)];
        var pide = await e.CalcularYVenderAsync(m.T.Admin, autorizada, lineas, cliente);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        await e.AprobarAsync(m.T, pide.Propiedad("solicitudId")!);
        var venta = await e.CalcularYVenderAsync(m.T.Admin, autorizada, lineas, cliente, autorizacionId: pide.Propiedad("solicitudId"));
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(7);
        await m.CobrarAsync(autorizada, 100.13m);
        var total = venta.Cuerpo.GetProperty("total").GetDecimal();
        await m.CobrarAsync(autorizada, total - 100.13m);

        var parcial = await m.VenderAsync([new(producto, 2m)]);
        await m.CobrarAsync(parcial, 41.07m);
        var credito = await m.VenderAsync([new(producto, 1m)], cliente, aCredito: true);

        var cancelada = await m.VenderAsync([new(producto, 1m)]);
        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(3);
        var r = await m.CancelarAutorizadaAsync(cancelada);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);

        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(2);
        var devuelta = await m.DevolverAutorizadaAsync(parcial, [EscenarioCorrecciones.Linea(await LineaAsync(e, parcial), 1m)], "reembolso");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        devuelta = await m.DevolverAutorizadaAsync(credito, [EscenarioCorrecciones.Linea(await LineaAsync(e, credito), 1m)]);
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        return (m, autorizada, parcial, credito, cancelada);
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_7_3_BR_VEN_007_el_central_reconstruye_los_documentos_con_los_eventos_y_aplicarlos_dos_veces_no_cambia_nada()
    {
        var (m, _, _, _, _) = await OperarAsync();
        using var e = m.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Equal(
            ["ven.devolucion.registrada", "ven.documento.cancelado", "ven.documento.confirmado", "ven.documento.pagado", "ven.documento.saldo_actualizado"],
            sobres.Select(s => s.Tipo).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal((4, 1, 3, 2, 2), (foto["documentos"].Count, foto["cancelaciones"].Count, foto["pagos"].Count, foto["devoluciones"].Count, foto["devolucionLineas"].Count));
        Assert.NotEmpty(foto["autorizaciones"]);
        Assert.NotEmpty(foto["devolucionImpuestos"]);
        Assert.All(foto["cancelaciones"].Concat(foto["devoluciones"]), f => Assert.Contains("|Prueba|", f, StringComparison.Ordinal));

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_7_3_el_central_copia_lo_que_dice_el_evento_y_no_recalcula()
    {
        var (m, autorizada, _, _, _) = await OperarAsync();
        using var e = m.E;
        var confirmado = (await BandejaAsync(e)).Single(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(autorizada));
        await VaciarAsync(e);

        // Importes que no salen de cantidad por precio ni de las líneas: si el central los recalculara, no quedarían así.
        var origen = Guid.CreateVersion7();
        await AplicadoAsync(e, Con(confirmado, c =>
        {
            c["subtotal"] = 2000.11m;
            c["impuestos"] = 417.52m;
            c["total"] = 2417.63m;
            c["saldoPorPagar"] = 2417.63m;
            c["origen"] = new JsonObject { ["tipo"] = "tal.orden", ["id"] = origen.ToString() };
            var linea = c["lineas"]![0]!;
            linea["precioAplicado"] = 7.7777m;
            linea["base"] = 1234.560001m;
            linea["importe"] = 9999.123456m;
            linea["impuestos"]![0]!["monto"] = 0.000007m;
        }));

        Assert.Equal(1, await e.ContarAsync("ven_documento", "subtotal = 2000.11 AND impuestos = 417.52 AND total = 2417.63 AND saldo_por_pagar = 2417.63 AND origen_tipo = 'tal.orden'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "numero = 1 AND precio_aplicado = 7.7777 AND base = 1234.560001 AND importe = 9999.123456"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "monto = 0.000007"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_la_version_solo_avanza_y_otra_empresa_no_se_toca()
    {
        var (m, autorizada, _, _, cancelada) = await OperarAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        var de = sobres.Where(s => Documento(s) == Guid.Parse(autorizada)).ToList();
        var confirmado = de.Single(s => s.Tipo == "ven.documento.confirmado");
        var parcial = de.Single(s => s.Tipo == "ven.documento.saldo_actualizado");
        var pagado = de.Single(s => s.Tipo == "ven.documento.pagado");
        var cancelado = sobres.Single(s => s.Tipo == "ven.documento.cancelado");
        await VaciarAsync(e);

        foreach (var sobre in new[] { parcial, pagado, cancelado })
        {
            var antes = await AplicarAsync(e, sobre);
            Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("ven.documento", Documento(sobre))), (antes.Tipo, antes.Referencia!));
        }

        Assert.Equal(0, await e.ContarAsync("ven_documento_pago_aplicado") + await e.ContarAsync("ven_cancelacion"));

        // El pagado llega antes que el parcial: el parcial, con versión menor, anota su pago pero no regresa el documento.
        await AplicadoAsync(e, confirmado);
        await AplicadoAsync(e, pagado);
        var despues = await LeerAsync(e, Consultas["documentos"]);
        await AplicadoAsync(e, parcial);
        Assert.Equal(despues, await LeerAsync(e, Consultas["documentos"]));
        Assert.Equal(1, await e.ContarAsync("ven_documento", "saldo_por_pagar = 0 AND version = 3"));
        Assert.Equal(2, await e.ContarAsync("ven_documento_pago_aplicado"));

        // Con otra empresa u otra sucursal, el mismo documento no se toca.
        var foto = await FotoAsync(e);
        foreach (var sobre in new[] { confirmado, Con(parcial, c => c["version"] = 9), pagado, Con(cancelado, c => c["documentoId"] = autorizada) })
        {
            foreach (var ajeno in new[] { sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId } })
            {
                var r = await AplicarAsync(e, ajeno);
                Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("ven.documento", Guid.Parse(autorizada))), (r.Tipo, r.Referencia!));
            }
        }

        AssertIguales(foto, await FotoAsync(e));

        // La cancelación llega, y repetir después el confirmado no la deshace.
        var confirmadoCancelada = sobres.Single(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(cancelada));
        await AplicadoAsync(e, confirmadoCancelada);
        await AplicadoAsync(e, cancelado);
        await AplicadoAsync(e, confirmadoCancelada);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{cancelada}') AND estado = 'cancelado' AND saldo_por_pagar = 0 AND version = 2"));
        Assert.Equal(1, await e.ContarAsync("ven_cancelacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_las_claves_son_el_documento_y_lo_que_no_se_entiende_va_a_revision()
    {
        var (m, autorizada, _, _, _) = await OperarAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        foreach (var sobre in sobres)
        {
            Assert.Equal([new ReferenciaDeEvento("ven.documento", Documento(sobre))], await ClavesAsync(e, sobre));
        }

        var confirmado = sobres.First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(autorizada));
        Assert.Empty(await ClavesAsync(e, confirmado with { Datos = "[]" }));
        await VaciarAsync(e);

        var desconocido = Guid.CreateVersion7();
        var sinProducto = await AplicarAsync(e, Con(confirmado, c => c["lineas"]![1]!["conceptoId"] = desconocido.ToString()));
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("cat.concepto", desconocido)), (sinProducto.Tipo, sinProducto.Referencia!));

        var sinUsuario = await AplicarAsync(e, Con(confirmado, c => c["vendedorId"] = Guid.CreateVersion7().ToString()));
        Assert.Equal(TipoDeAplicacion.Falta, sinUsuario.Tipo);

        foreach (var roto in new[]
        {
            confirmado with { Version = 2 },
            Con(confirmado, c => c.AsObject().Remove("total")),
            Con(confirmado, c => c["lineas"]![0]!["autorizaciones"]![0]!["accion"] = "ven.otra.cosa"),
        })
        {
            Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, roto)).Tipo);
        }

        Assert.Equal(0, await e.ContarAsync("ven_documento") + await e.ContarAsync("ven_documento_linea"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_la_devolucion_espera_al_documento_se_aplica_una_vez_no_retrocede_y_su_motivo_es_de_la_empresa()
    {
        var (m, _, parcial, _, cancelada) = await OperarAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        var foto = await FotoAsync(e);
        var de = sobres.Where(s => Documento(s) == Guid.Parse(parcial)).ToList();
        var devolucion = de.Single(s => s.Tipo == "ven.devolucion.registrada");
        var vendida = $"documento_id = UUID_TO_BIN('{parcial}') AND cantidad_devuelta = 1";
        await VaciarAsync(e);

        // Antes que el documento: espera y no escribe nada.
        var antes = await AplicarAsync(e, devolucion);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("ven.documento", Guid.Parse(parcial))), (antes.Tipo, antes.Referencia!));
        Assert.Equal(0, await e.ContarAsync("ven_devolucion") + await e.ContarAsync("ven_devolucion_linea"));

        // Llega todo; dos veces no duplica la devolución ni lo devuelto de la línea.
        foreach (var sobre in de)
        {
            await AplicadoAsync(e, sobre);
        }

        await AplicadoAsync(e, devolucion);
        Assert.Equal((1, 1), (await e.ContarAsync("ven_devolucion"), await e.ContarAsync("ven_devolucion_linea")));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", vendida));
        foreach (var (nombre, filas) in foto.Where(f => f.Key.StartsWith("devolucion", StringComparison.Ordinal)))
        {
            var escritas = await LeerAsync(e, Consultas[nombre]);
            Assert.NotEmpty(escritas);
            Assert.All(escritas, f => Assert.Contains(f, filas));
        }

        // Un cuerpo con una versión menor del documento y un acumulado menor no regresa nada.
        var documento = await LeerAsync(e, Consultas["documentos"]);
        await AplicadoAsync(e, Con(devolucion, c =>
        {
            c["documento"]!["version"] = 2;
            c["documento"]!["importeDevuelto"] = 0m;
            c["documento"]!["saldoPorPagar"] = 1.11m;
            c["lineas"]![0]!["cantidadDevuelta"] = 0.5m;
        }));
        Assert.Equal(documento, await LeerAsync(e, Consultas["documentos"]));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", vendida));

        // Otra devolución del mismo documento con un motivo de otra empresa, y la cancelación con él: revisión, sin escribir.
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'AJENO551', 'Motivo de otra empresa', 'devolucionVenta', 1, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1;");
        SobreDeEvento Otra(SobreDeEvento sobre, Action<JsonNode> cambio) => Con(sobre, c =>
        {
            c["devolucionId"] = Guid.CreateVersion7().ToString();
            c["folioNumero"] = 99551;
            c["folio"] = "DV-99551";
            c["lineas"]![0]!["devolucionLineaId"] = Guid.CreateVersion7().ToString();
            cambio(c);
        });
        var conAjeno = await AplicarAsync(e, Otra(devolucion, c => c["motivoId"] = ajeno.ToString()));
        Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("core.motivo", ajeno)), (conAjeno.Tipo, conAjeno.Referencia!));
        await AplicadoAsync(e, sobres.Single(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(cancelada)));
        var cancelacionAjena = await AplicarAsync(e, Con(sobres.Single(s => s.Tipo == "ven.documento.cancelado"), c => c["motivoId"] = ajeno.ToString()));
        Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("core.motivo", ajeno)), (cancelacionAjena.Tipo, cancelacionAjena.Referencia!));

        // Un cuerpo viejo, sin el desglose que la fila necesita para cuadrar, va a revisión.
        foreach (var campo in new[] { "aSaldoPendiente", "aSaldoFavorAplicado", "aAnticipos" })
        {
            Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Otra(devolucion, c => c.AsObject().Remove(campo)))).Tipo);
        }

        Assert.Equal((1, 1, 0), (await e.ContarAsync("ven_devolucion"), await e.ContarAsync("ven_devolucion_linea"), await e.ContarAsync("ven_cancelacion")));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", vendida));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_13_2_la_autorizacion_de_credito_y_las_observaciones_viajan_y_sin_ellas_quedan_nulas()
    {
        var (m, _, _, credito, cancelada) = await OperarAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        var deCredito = sobres.Where(s => Documento(s) == Guid.Parse(credito)).ToList();
        var confirmado = deCredito.Single(s => s.Tipo == "ven.documento.confirmado");
        var pagado = deCredito.Single(s => s.Tipo == "ven.documento.pagado");
        var cancelado = sobres.Single(s => s.Tipo == "ven.documento.cancelado");

        // La sucursal los publica (nulos cuando no hay).
        foreach (var sobre in new[] { confirmado, pagado })
        {
            Assert.True(JsonNode.Parse(sobre.Datos)!.AsObject().ContainsKey("autorizacionCreditoId"), sobre.Tipo);
        }

        Assert.Equal("Prueba", (string?)JsonNode.Parse(cancelado.Datos)!["observaciones"]);
        Assert.All(sobres.Where(s => s.Tipo == "ven.devolucion.registrada"), s => Assert.Equal("Prueba", (string?)JsonNode.Parse(s.Datos)!["observaciones"]));
        await VaciarAsync(e);

        var primera = Guid.CreateVersion7();
        var segunda = Guid.CreateVersion7();
        var conAutorizacion = $"id = UUID_TO_BIN('{credito}') AND autorizacion_credito_id = UUID_TO_BIN('{{0}}')";
        await AplicadoAsync(e, Con(confirmado, c => c["autorizacionCreditoId"] = primera.ToString()));
        Assert.Equal(1, await e.ContarAsync("ven_documento", string.Format(CultureInfo.InvariantCulture, conAutorizacion, primera)));
        await AplicadoAsync(e, Con(pagado, c =>
        {
            c["version"] = 2;
            c["autorizacionCreditoId"] = segunda.ToString();
        }));
        Assert.Equal(1, await e.ContarAsync("ven_documento", string.Format(CultureInfo.InvariantCulture, conAutorizacion, segunda)));

        // Un pagado sin el campo conserva la que había.
        await AplicadoAsync(e, Con(pagado, c =>
        {
            c["version"] = 3;
            c.AsObject().Remove("autorizacionCreditoId");
        }));
        Assert.Equal(1, await e.ContarAsync("ven_documento", string.Format(CultureInfo.InvariantCulture, conAutorizacion, segunda) + " AND version = 3"));

        // Eventos de antes de IT-551, sin los campos: se aplican y quedan nulos.
        await AplicadoAsync(e, Con(sobres.Single(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(cancelada)), c => c.AsObject().Remove("autorizacionCreditoId")));
        await AplicadoAsync(e, Con(cancelado, c => c.AsObject().Remove("observaciones")));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{cancelada}') AND autorizacion_credito_id IS NULL AND estado = 'cancelado'"));
        Assert.Equal(1, await e.ContarAsync("ven_cancelacion", "observaciones IS NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_7_2_el_central_registra_un_aplicador_para_cada_evento_de_documento()
    {
        await using var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = central.Servicios.CreateAsyncScope();
        var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();

        foreach (var tipo in new[] { "ven.documento.confirmado", "ven.documento.saldo_actualizado", "ven.documento.pagado", "ven.documento.cancelado", "ven.devolucion.registrada" })
        {
            var aplicador = Assert.Single(aplicadores, a => a.Tipos.Contains(tipo));
            Assert.Contains(1, aplicador.Versiones);
        }
    }
}
