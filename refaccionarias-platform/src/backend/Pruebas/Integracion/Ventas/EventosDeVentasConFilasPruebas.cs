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
using Plataforma.Ventas.Aplicacion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-835 (SPEC-SYN-002 §7.3 «regla del evento completo»; DEC-304; BR-VEN-007): los eventos <c>ven.documento.*</c> llevan <c>filas</c> y el central copia la fila de la sucursal sin recalcular,
/// con lo que antes se perdía: <c>observaciones</c>, <c>precio_manual</c>, <c>descuento_regla_id</c>, la <c>huella</c> y los ids de impuestos y autorizaciones. Un evento anterior, sin <c>filas</c>,
/// se aplica por la ruta de siempre. Hace de central la misma base, vaciadas sus tablas de documentos. Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class EventosDeVentasConFilasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
    [
        "ven_documento", "ven_documento_linea", "ven_documento_linea_impuesto", "ven_documento_linea_autorizacion", "ven_documento_pago_aplicado", "ven_cancelacion",
        "ven_devolucion", "ven_devolucion_linea", "ven_devolucion_linea_impuesto",
    ];

    private static readonly Dictionary<string, string> Consultas = new()
    {
        ["documentos"] = "SELECT id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, unidad_id, unidad_identificador, unidad_descripcion, estado, clase, origen_tipo, origen_id, "
            + "vendedor_id, turno_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, a_credito, importe_a_credito, importe_pagado, importe_anticipos, importe_saldo_favor, "
            + "importe_devuelto, saldo_por_pagar, fecha_local, autorizacion_credito_id, observaciones, huella, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version "
            + "FROM ven_documento ORDER BY id",
        ["lineas"] = "SELECT id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, categoria_nombre, marca_nombre, cantidad, lista_precio_id, "
            + "precio_lista, precio_origen, precio_manual, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, descuento_regla_id, base, importe, costo_unitario, surtida_por_origen, almacen_id, "
            + "cantidad_devuelta, origen_linea_id, creado_en FROM ven_documento_linea ORDER BY id",
        ["impuestos"] = "SELECT id, empresa_id, linea_id, numero, clave, nombre, tasa, monto FROM ven_documento_linea_impuesto ORDER BY id",
        ["autorizaciones"] = "SELECT id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada FROM ven_documento_linea_autorizacion ORDER BY id",
        ["pagos"] = "SELECT id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, creado_en, creado_por, dispositivo_id FROM ven_documento_pago_aplicado ORDER BY id",
        ["cancelaciones"] = "SELECT id, empresa_id, sucursal_id, documento_id, motivo_id, autorizacion_id, importe, importe_reembolsado, saldo_favor_generado, observaciones, creado_en, creado_por, "
            + "dispositivo_id FROM ven_cancelacion ORDER BY id",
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
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'ven.documento.%' ORDER BY secuencia",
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
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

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

    private static SobreDeEvento SinFilas(SobreDeEvento sobre) => Con(sobre, c => c.AsObject().Remove("filas"));

    private static Guid Documento(SobreDeEvento s) => Guid.Parse((string)JsonNode.Parse(s.Datos)!["documentoId"]!);

    /// <summary>
    /// Una sucursal con una venta de dos líneas (una con la promoción, otra con precio a mano autorizado), con observaciones, pagada en dos partes, y otra cancelada.
    /// </summary>
    private async Task<(MundoDeCorrecciones Mundo, string Principal, string Cancelada)> OperarAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var promocionado = await e.ProductoAsync(m.T, "FIL-835", 200m, existencia: 40m, costo: 120m);
        var manual = await e.ProductoAsync(m.T, "FIL-836", 310.45m, existencia: 40m, costo: 200m);
        var r = await e.PublicarAsync("/api/v1/ven/reglas-descuento", m.T.Admin, new { tipo = "promocion", nombre = "Promoción ficticia", conceptoId = promocionado, porcentaje = 12m, vigenteDesde = "2026-11-01T00:00:00Z" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        var principal = EscenarioVentas.NuevoId();
        LineaDePrueba[] lineas = [new(promocionado, 3m), new(manual, 2m, PrecioManual: 299.99m)];
        var calculo = await e.CalcularAsync(m.T.Admin, lineas, null);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var total = calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal();
        var venta = await e.VenderAsync(m.T.Admin, principal, lineas, total, observaciones: "Observación ficticia de la venta");
        string? autorizacion = null;
        if (venta.Estado == HttpStatusCode.PreconditionRequired)
        {
            autorizacion = venta.Propiedad("solicitudId");
            await e.AprobarAsync(m.T, autorizacion!);
            venta = await e.VenderAsync(m.T.Admin, principal, lineas, total, autorizacionId: autorizacion, observaciones: "Observación ficticia de la venta");
        }

        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(5);
        await m.CobrarAsync(principal, 100.13m);
        await m.CobrarAsync(principal, total - 100.13m);

        var cancelada = await m.VenderAsync([new(promocionado, 1m)]);
        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(3);
        var c = await m.CancelarAutorizadaAsync(cancelada);
        Assert.True(c.Estado == HttpStatusCode.OK, c.Texto);
        return (m, principal, cancelada);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_BR_VEN_007_la_fila_que_aplica_el_central_es_identica_a_la_de_la_sucursal_con_lo_que_antes_se_perdia()
    {
        var (m, principal, _) = await OperarAsync();
        using var e = m.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);

        // Lo que antes se perdía existe en la sucursal y viaja: si no, la igualdad de abajo no probaría nada.
        Assert.Contains(foto["documentos"], f => f.Contains("|Observación ficticia de la venta|", StringComparison.Ordinal) && !f.Contains(new string('0', 64), StringComparison.Ordinal));
        Assert.Contains(foto["lineas"], f => f.Contains("|299.9900|", StringComparison.Ordinal));
        Assert.True(await e.ContarAsync("ven_documento_linea", "descuento_regla_id IS NOT NULL") > 0);
        Assert.True(await e.ContarAsync("ven_documento_linea", "precio_manual IS NOT NULL") > 0);
        Assert.NotEmpty(foto["impuestos"]);
        Assert.NotEmpty(foto["autorizaciones"]);
        Assert.Equal(["ven.documento.cancelado", "ven.documento.confirmado", "ven.documento.pagado", "ven.documento.saldo_actualizado"], sobres.Select(s => s.Tipo).Distinct().Order(StringComparer.Ordinal));
        Assert.All(sobres, s => Assert.NotNull(JsonNode.Parse(s.Datos)!["filas"]));
        var filasDelConfirmado = JsonNode.Parse(sobres.First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(principal)).Datos)!["filas"]!.AsObject();
        Assert.Equal(["ven_documento", "ven_documento_linea", "ven_documento_linea_autorizacion", "ven_documento_linea_impuesto"], filasDelConfirmado.Select(p => p.Key).Order(StringComparer.Ordinal));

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
    public async Task IT_835_BR_VEN_007_el_evento_confirmado_solo_restaura_la_huella_original_y_los_ids_de_los_hijos()
    {
        var (m, _, _) = await OperarAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        const string huellas = "SELECT id, huella FROM ven_documento ORDER BY id";
        const string hijos = "SELECT id, linea_id FROM ven_documento_linea_impuesto ORDER BY id";
        var huellasDeLaSucursal = await LeerAsync(e, huellas);
        var hijosDeLaSucursal = await LeerAsync(e, hijos);
        Assert.DoesNotContain(huellasDeLaSucursal, f => f.EndsWith(new string('0', 64), StringComparison.Ordinal));

        // Solo los confirmados: los eventos de saldo y de pago posteriores reescriben la huella, y ocultarían una restauración equivocada.
        await VaciarAsync(e);
        foreach (var sobre in sobres.Where(s => s.Tipo == "ven.documento.confirmado"))
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(huellasDeLaSucursal, await LeerAsync(e, huellas));
        Assert.Equal(hijosDeLaSucursal, await LeerAsync(e, hijos));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_SYN_002_7_3_un_evento_anterior_sin_filas_se_sigue_aplicando_por_la_ruta_de_siempre()
    {
        var (m, _, _) = await OperarAsync();
        using var e = m.E;
        var sobres = await BandejaAsync(e);
        var foto = await FotoAsync(e);
        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, SinFilas(sobre));
        }

        // Misma foto en lo que el cuerpo lleva; lo que el cuerpo no lleva queda como antes (huella en ceros, sin observaciones ni precio manual).
        Assert.Equal(foto["documentos"].Count, (await FotoAsync(e))["documentos"].Count);
        Assert.Equal(0, await e.ContarAsync("ven_documento", "observaciones IS NOT NULL"));
        Assert.Equal(0, await e.ContarAsync("ven_documento_linea", "precio_manual IS NOT NULL OR descuento_regla_id IS NOT NULL"));
        Assert.Equal(await e.ContarAsync("ven_documento"), await e.ContarAsync("ven_documento", $"huella = '{new string('0', 64)}'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_BR_VEN_007_el_central_copia_el_importe_de_las_filas_y_no_lo_recalcula()
    {
        var (m, principal, _) = await OperarAsync();
        using var e = m.E;
        var confirmado = (await BandejaAsync(e)).First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(principal));
        await VaciarAsync(e);

        // Importes que no salen de cantidad por precio: si el central los recalculara, no quedarían así.
        await AplicadoAsync(e, Con(confirmado, c =>
        {
            var filas = c["filas"]!;
            var documento = filas["ven_documento"]![0]!;
            documento["subtotal"] = 2000.11m;
            documento["impuestos"] = 417.52m;
            documento["total"] = 2417.63m;
            documento["saldo_por_pagar"] = 2417.63m;
            c["subtotal"] = 2000.11m;
            c["impuestos"] = 417.52m;
            c["total"] = 2417.63m;
            c["saldoPorPagar"] = 2417.63m;
            var linea = filas["ven_documento_linea"]![0]!;
            linea["importe"] = 9999.123456m;
            linea["base"] = 1234.560001m;
            var impuesto = filas["ven_documento_linea_impuesto"]!.AsArray().First(i => (string)i!["linea_id"]! == (string)linea["id"]! && (int)i["numero"]! == 1)!;
            impuesto["monto"] = 0.000007m;

            // El cuerpo dice lo mismo: las filas solo se usan si coinciden con él.
            c["lineas"]![0]!["importe"] = 9999.123456m;
            c["lineas"]![0]!["base"] = 1234.560001m;
            c["lineas"]![0]!["impuestos"]![0]!["monto"] = 0.000007m;
        }));

        Assert.Equal(1, await e.ContarAsync("ven_documento", "total = 2417.63"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "numero = 1 AND importe = 9999.123456 AND base = 1234.560001"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "monto = 0.000007"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_BR_VEN_007_unas_filas_que_no_dicen_lo_mismo_que_el_cuerpo_rechazan_el_evento_a_revision_sin_aplicarlo()
    {
        var (m, principal, _) = await OperarAsync();
        using var e = m.E;
        var confirmado = (await BandejaAsync(e)).First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(principal));
        await VaciarAsync(e);

        // El cuerpo conserva su total; la fila dice otro (literal propio): no se ignora la fila ni se cae a la ruta vieja, que perdería la huella y el precio manual.
        var resultado = await AplicarAsync(e, Con(confirmado, c => c["filas"]!["ven_documento"]![0]!["total"] = 4321.09m));

        Assert.Equal(TipoDeAplicacion.Error, resultado.Tipo);
        Assert.Contains("no coinciden", resultado.Detalle, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("ven_documento_linea"));

        // Las mismas filas, coherentes, sí se aplican: el rechazo no viene de otra causa.
        await AplicadoAsync(e, confirmado);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{principal}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_BR_CORE_001_el_central_escribe_con_la_empresa_y_la_sucursal_del_sobre_no_con_las_de_la_fila()
    {
        var (m, principal, _) = await OperarAsync();
        using var e = m.E;
        var confirmado = (await BandejaAsync(e)).First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(principal));
        await VaciarAsync(e);
        var otra = Guid.CreateVersion7().ToString();
        await AplicadoAsync(e, Con(confirmado, c =>
        {
            c["filas"]!["ven_documento"]![0]!["sucursal_id"] = otra;
            c["filas"]!["ven_documento_linea"]![0]!["sucursal_id"] = otra;
        }));
        Assert.Equal(0, await e.ContarAsync("ven_documento", $"sucursal_id = UUID_TO_BIN('{otra}')"));
        Assert.Equal(0, await e.ContarAsync("ven_documento_linea", $"sucursal_id = UUID_TO_BIN('{otra}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"sucursal_id = UUID_TO_BIN('{confirmado.SucursalId}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_las_filas_se_leen_en_la_misma_transaccion_del_hecho()
    {
        var (m, principal, _) = await OperarAsync();
        using var e = m.E;
        var confirmado = (await BandejaAsync(e)).First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(principal));
        var cuerpo = JsonNode.Parse(confirmado.Datos)!;
        cuerpo.AsObject().Remove("filas");
        var publicado = new List<string>();

        // Un cambio sin confirmar, en la transacción de la operación: la lectura lo ve solo si es la misma transacción. Se revierte al terminar.
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sql = s.GetRequiredService<ComandosSql>();
                _ = await sql.EjecutarAsync("UPDATE ven_documento SET observaciones = 'Cambio dentro de la transacción' WHERE id = @id", ct, ("@id", Documento(confirmado)));
                var decorador = new EventosConFilasDeVentas(new Captura(publicado), sql);
                _ = await decorador.PublicarAsync(new EventoNuevo(confirmado.EmpresaId, confirmado.SucursalId, confirmado.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow), ct);
                return Resultado.Fallo(new ErrorRegla("prueba.revertir", "Revertir"));
            },
            CancellationToken.None));

        Assert.Equal("Cambio dentro de la transacción", (string)JsonNode.Parse(Assert.Single(publicado))!["filas"]!["ven_documento"]![0]!["observaciones"]!);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_835_BR_SYN_002_el_evento_que_excede_el_tope_da_error_claro_y_no_se_trunca()
    {
        var (m, principal, _) = await OperarAsync();
        using var e = m.E;
        var confirmado = (await BandejaAsync(e)).First(s => s.Tipo == "ven.documento.confirmado" && Documento(s) == Guid.Parse(principal));
        var cuerpo = JsonNode.Parse(confirmado.Datos)!;
        cuerpo.AsObject().Remove("filas");
        var evento = new EventoNuevo(confirmado.EmpresaId, confirmado.SucursalId, confirmado.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow);

        var publicado = new List<string>();
        Exception? error = null;
        Exception? errorDeFilas = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sql = s.GetRequiredService<ComandosSql>();
                try
                {
                    _ = await new EventosConFilasDeVentas(new Captura(publicado), sql, maximoDeBytes: 1_000).PublicarAsync(evento, ct);
                }
                catch (InvalidOperationException ex)
                {
                    error = ex;
                }

                try
                {
                    _ = await new EventosConFilasDeVentas(new Captura(publicado), sql, maximoDeFilas: 2).PublicarAsync(evento, ct);
                }
                catch (InvalidOperationException ex)
                {
                    errorDeFilas = ex;
                }

                _ = await new EventosConFilasDeVentas(new Captura(publicado), sql).PublicarAsync(evento, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));

        Assert.NotNull(error);
        Assert.NotNull(errorDeFilas);
        Assert.Contains("ven.evento.filas_excede_el_tope", error.Message, StringComparison.Ordinal);
        Assert.Contains("ven.evento.filas_excede_el_tope", errorDeFilas.Message, StringComparison.Ordinal);
        var unico = Assert.Single(publicado);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(JsonNode.Parse(unico)!["filas"]!.ToJsonString()) <= 1024 * 1024);
    }

    private sealed class Captura(List<string> publicados) : IEventos
    {
        public Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
        {
            publicados.Add(evento.Cuerpo);
            return Task.FromResult(1L);
        }
    }
}
