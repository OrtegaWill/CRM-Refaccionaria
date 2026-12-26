using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-558 (SPEC-SYN-002 §7.3, §8.3 (5 y 6) y §13.2; SPEC-VEN-002 «Eventos publicados»; SPEC-VEN-003 «Anticipos»): el central aplica <c>ven.cotizacion.*</c> y
/// <c>ven.anticipo.aplicado|regresado</c>. Hace de central la misma base, vaciadas las tablas que los eventos deben reconstruir. <c>ven.anticipo.recibido</c> no se aplica todavía (al
/// cuerpo le falta <c>clienteNombre</c>): el encabezado del anticipo se deja como recién recibido. Nombres de eventos y campos, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeCotizacionesYAnticiposEnElCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/cotizaciones";

    /// <summary>Sin <c>precio_manual</c>, <c>descuento_regla_id</c> ni <c>huella</c>, que no viajan.</summary>
    private static readonly Dictionary<string, string> DeCotizaciones = new()
    {
        ["cotizaciones"] = "SELECT id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, unidad_id, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, "
            + "descuento_total, impuestos, total, perdida_motivo_id, perdida_comentario, observaciones, contexto_tipo, contexto_id, contexto_texto, creado_en, creado_por, dispositivo_id, actualizado_en, "
            + "actualizado_por, version FROM ven_cotizacion ORDER BY id",
        ["lineas"] = "SELECT id, empresa_id, sucursal_id, cotizacion_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, cantidad_convertida, lista_precio_id, "
            + "precio_lista, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, base, importe FROM ven_cotizacion_linea ORDER BY id",
        ["impuestos"] = "SELECT empresa_id, linea_id, numero, clave, nombre, tasa, monto FROM ven_cotizacion_linea_impuesto ORDER BY linea_id, numero",
        ["autorizaciones"] = "SELECT empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id FROM ven_cotizacion_linea_autorizacion ORDER BY linea_id, autorizacion_id",
    };

    /// <summary>Sin <c>origen_tipo</c> ni <c>origen_id</c> del movimiento, que no viajan. Los documentos van para probar que el aplicador de anticipos no los toca.</summary>
    private static readonly Dictionary<string, string> DeAnticipos = new()
    {
        ["anticipos"] = "SELECT id, empresa_id, sucursal_id, folio, cliente_id, cliente_nombre, importe, creado_en, creado_por, actualizado_en, actualizado_por, version FROM ven_anticipo ORDER BY id",
        ["movimientos"] = "SELECT id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, compensa_a_id, importe_reembolsado, saldo_favor_id, motivo_id, autorizacion_id, turno_id, "
            + "creado_en, creado_por, dispositivo_id FROM ven_anticipo_aplicacion ORDER BY id",
        ["documentos"] = "SELECT id, estado, importe_anticipos, saldo_por_pagar, actualizado_en, version FROM ven_documento ORDER BY id",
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

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e, Dictionary<string, string> consultas)
    {
        var foto = new Dictionary<string, List<string>>();
        foreach (var (nombre, consulta) in consultas)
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

    private static Task VaciarCotizacionesAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; DELETE FROM ven_cotizacion_linea_autorizacion; DELETE FROM ven_cotizacion_linea_impuesto; DELETE FROM ven_cotizacion_linea; DELETE FROM ven_cotizacion; "
            + "SET FOREIGN_KEY_CHECKS = 1;");

    /// <summary>El anticipo como quedó al recibirse: sin movimientos, en su primera versión.</summary>
    private static Task DejarRecienRecibidosAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; DELETE FROM ven_anticipo_aplicacion; SET FOREIGN_KEY_CHECKS = 1; UPDATE ven_anticipo SET version = 1, actualizado_en = NULL, actualizado_por = NULL;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e, string prefijo)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE '{prefijo}%' ORDER BY secuencia",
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

    private static async Task FaltaAsync(EscenarioDeSesion e, SobreDeEvento sobre, string tipo, Guid id)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento(tipo, id)), (r.Tipo, r.Referencia!));
    }

    private static Guid Campo(SobreDeEvento s, string propiedad) => Guid.Parse((string)JsonNode.Parse(s.Datos)![propiedad]!);

    private static Guid DelMovimiento(SobreDeEvento s, string propiedad) => Guid.Parse((string)JsonNode.Parse(s.Datos)!["aplicacion"]![propiedad]!);

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private sealed record Cotizaciones(EscenarioDeSesion E, Guid Editada, Guid Perdida);

    /// <summary>
    /// Tres cotizaciones: una con contexto, editada, convertida en parte y vencida después; otra perdida con motivo; otra que vence. La tarea de vencimiento corre al final.
    /// </summary>
    private async Task<Cotizaciones> CotizarAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(m.T.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor558", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(m.T, "Cliente de cotizaciones del central");
        var producto = await e.ProductoAsync(m.T, "COT-558", 100m, existencia: 50m, costo: 47.31m);
        var motivo = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'PRECIO', 'Precio muy alto', 'perdidaCotizacion', 1, UTC_TIMESTAMP(3))");

        async Task<(string Id, string Linea)> CrearAsync(decimal cantidad, object? contexto = null)
        {
            var id = EscenarioVentas.NuevoId();
            var linea = EscenarioVentas.NuevoId();
            var r = await e.ConClaveAsync(
                HttpMethod.Post, Ruta, vendedor,
                new
                {
                    cotizacionId = id,
                    clienteId = cliente,
                    lineas = new[] { new { lineaId = linea, conceptoId = producto, cantidad } },
                    totalEsperado = cantidad * 100m,
                    observaciones = "Para el viernes",
                    contextoDeBusqueda = contexto,
                },
                null);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            return (id, linea);
        }

        var editada = await CrearAsync(4m, new { tipo = "cat.concepto", id = producto, texto = "Balata delantera" });
        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(2);
        var cambio = await e.ReemplazarAsync(
            $"{Ruta}/{editada.Id}", vendedor,
            new { lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 5m } }, totalEsperado = 500m, version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var lineaNueva = cambio.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(2);
        var venta = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", vendedor,
            new
            {
                documentoId = EscenarioVentas.NuevoId(),
                clienteId = cliente,
                cotizacionId = editada.Id,
                lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 2m, cotizacionLineaId = lineaNueva } },
                totalEsperado = 200m,
                aCredito = false,
            },
            null);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);

        var perdida = await CrearAsync(1m);
        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(2);
        var r = await e.PublicarAsync($"{Ruta}/{perdida.Id}/perder", vendedor, new { motivoId = motivo, comentario = "Compró en otra parte", version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        _ = await CrearAsync(3m);

        e.Reloj.Ahora = e.Reloj.Ahora.AddDays(40);
        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            Assert.Equal(2, await alcance.ServiceProvider.GetRequiredService<VencerCotizaciones>().EjecutarAsync(CancellationToken.None));
        }

        return new Cotizaciones(e, Guid.Parse(editada.Id), Guid.Parse(perdida.Id));
    }

    /// <summary>Un anticipo recibido, aplicado en dos partes a una venta que después se cancela: dos aplicaciones y sus dos reversas.</summary>
    private async Task<(EscenarioDeSesion E, List<SobreDeEvento> Sobres, SobreDeEvento Recibido)> AnticiparAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var usuario = await EscenarioCatalogo.UsuarioAsync(e, "anticipos558", [.. EscenarioVentas.Todos, "ven.anticipo.recibir"]);
        await e.SerieAsync(m.T.Admin, "ven.anticipo");
        var producto = await e.ProductoAsync(m.T, "ANT-558", 100m, existencia: 10m);
        var cliente = await e.ClienteAsync(m.T, "Cliente con anticipo del central");
        var anticipo = Guid.CreateVersion7();
        var recibido = await e.EnProcesoAsync(
            usuario,
            s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(anticipo, Guid.Parse(cliente), null, null, "Prueba", 417.63m, Guid.CreateVersion7()), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Codigo);
        var documento = await m.VenderAsync([new(producto, 2m)], cliente);
        foreach (var (importe, version) in new[] { (100.25m, 1), (60.07m, 2) })
        {
            e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(2);
            var r = await e.ConClaveAsync(
                HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/aplicar", usuario, new { aplicacionId = EscenarioVentas.NuevoId(), documentoId = documento, importe, version }, null);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        }

        e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(2);
        var cancelada = await m.CancelarAutorizadaAsync(documento);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        var sobres = await BandejaAsync(e, "ven.anticipo.");
        Assert.Equal(
            ["ven.anticipo.recibido", "ven.anticipo.aplicado", "ven.anticipo.aplicado", "ven.anticipo.regresado", "ven.anticipo.regresado"], sobres.Select(s => s.Tipo));
        return (e, sobres[1..], sobres[0]);
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_7_3_el_central_reconstruye_las_cotizaciones_y_aplicarlas_dos_veces_no_cambia_nada()
    {
        var c = await CotizarAsync();
        using var e = c.E;
        var foto = await FotoAsync(e, DeCotizaciones);
        var sobres = await BandejaAsync(e, "ven.cotizacion.");
        Assert.Equal(
            ["ven.cotizacion.actualizada", "ven.cotizacion.convertida", "ven.cotizacion.creada", "ven.cotizacion.perdida", "ven.cotizacion.vencida"],
            sobres.Select(s => s.Tipo).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal((3, 3), (foto["cotizaciones"].Count, foto["lineas"].Count));

        await VaciarCotizacionesAsync(e);
        foreach (var sobre in sobres)
        {
            Assert.Equal([new ReferenciaDeEvento("ven.cotizacion", Campo(sobre, "cotizacionId"))], await ClavesAsync(e, sobre));
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e, DeCotizaciones));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e, DeCotizaciones));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_cotizacion_lo_que_no_ha_llegado_espera_la_version_solo_avanza_y_otra_empresa_no_se_toca()
    {
        var c = await CotizarAsync();
        using var e = c.E;
        var sobres = await BandejaAsync(e, "ven.cotizacion.");
        var de = sobres.Where(s => Campo(s, "cotizacionId") == c.Editada).ToDictionary(s => s.Tipo);
        var creada = de["ven.cotizacion.creada"];
        var actualizada = de["ven.cotizacion.actualizada"];
        var convertida = de["ven.cotizacion.convertida"];
        var vencida = de["ven.cotizacion.vencida"];
        var perdida = sobres.Single(s => s.Tipo == "ven.cotizacion.perdida");
        await VaciarCotizacionesAsync(e);

        foreach (var sobre in new[] { actualizada, convertida, vencida, perdida })
        {
            await FaltaAsync(e, sobre, "ven.cotizacion", Campo(sobre, "cotizacionId"));
        }

        var desconocido = Guid.CreateVersion7();
        await FaltaAsync(e, Con(creada, x => x["lineas"]![0]!["conceptoId"] = desconocido.ToString()), "cat.concepto", desconocido);
        foreach (var roto in new[] { creada with { Version = 2 }, Con(creada, x => x.AsObject().Remove("total")) })
        {
            Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, roto)).Tipo);
        }

        Assert.Equal(0, await e.ContarAsync("ven_cotizacion") + await e.ContarAsync("ven_cotizacion_linea"));

        // La vencida (versión 4) llega antes que la convertida (3): esta anota lo convertido y no regresa el estado.
        await AplicadoAsync(e, creada);
        await AplicadoAsync(e, actualizada);
        await AplicadoAsync(e, vencida);
        await AplicadoAsync(e, convertida);
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", "estado = 'vencida' AND version = 4 AND total = 500"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea", "cantidad = 5 AND cantidad_convertida = 2"));

        // Ni una convertida con menos acumulado ni una edición vieja deshacen nada.
        var foto = await FotoAsync(e, DeCotizaciones);
        await AplicadoAsync(e, Con(convertida, x => x["lineas"]![0]!["cantidadConvertida"] = 1m));
        await AplicadoAsync(e, actualizada);
        await AplicadoAsync(e, creada);
        AssertIguales(foto, await FotoAsync(e, DeCotizaciones));

        // Con otra empresa u otra sucursal, la misma cotización no se toca.
        foreach (var sobre in new[] { creada, Con(actualizada, x => x["version"] = 9), Con(convertida, x => x["version"] = 9), Con(vencida, x => x["version"] = 9) })
        {
            foreach (var ajeno in new[] { sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId } })
            {
                var r = await AplicarAsync(e, ajeno);
                Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("ven.cotizacion", c.Editada)), (r.Tipo, r.Referencia!));
            }
        }

        AssertIguales(foto, await FotoAsync(e, DeCotizaciones));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_7_3_cotizacion_el_central_copia_lo_que_dice_el_evento_y_no_recalcula()
    {
        var c = await CotizarAsync();
        using var e = c.E;
        var creada = (await BandejaAsync(e, "ven.cotizacion.")).First(s => s.Tipo == "ven.cotizacion.creada" && Campo(s, "cotizacionId") == c.Editada);
        await VaciarCotizacionesAsync(e);

        var autorizacion = Guid.CreateVersion7();
        var autorizador = Guid.Parse((await LeerAsync(e, "SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1"))[0]);
        await AplicadoAsync(e, Con(creada, x =>
        {
            x["subtotal"] = 2000.11m;
            x["impuestos"] = 417.52m;
            x["total"] = 2417.63m;
            var linea = x["lineas"]![0]!;
            linea["precioAplicado"] = 7.7777m;
            linea["base"] = 1234.560001m;
            linea["importe"] = 9999.123456m;
            linea["impuestos"]![0]!["monto"] = 0.000007m;
            linea["autorizaciones"] = new JsonArray(new JsonObject
            {
                ["accion"] = "ven.descuento.autorizar",
                ["autorizacionId"] = autorizacion.ToString(),
                ["autorizadorId"] = autorizador.ToString(),
                ["heredada"] = false,
            });
        }));

        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", "subtotal = 2000.11 AND impuestos = 417.52 AND total = 2417.63 AND estado = 'abierta' AND version = 1"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea", "precio_aplicado = 7.7777 AND base = 1234.560001 AND importe = 9999.123456"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea_impuesto", "monto = 0.000007"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea_autorizacion", $"excepcion = 'descuento' AND autorizacion_id = UUID_TO_BIN('{autorizacion}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_el_central_copia_aplicaciones_y_reversas_del_anticipo_una_sola_vez_en_orden_y_sin_tocar_el_documento()
    {
        var (escenario, sobres, _) = await AnticiparAsync();
        using var e = escenario;
        var foto = await FotoAsync(e, DeAnticipos);
        Assert.Equal((1, 4), (foto["anticipos"].Count, foto["movimientos"].Count));
        var primera = sobres[0];
        var reversa = sobres[2];
        var anticipo = Campo(primera, "anticipoId");
        await DejarRecienRecibidosAsync(e);

        // La reversa antes que lo que revierte, y lo aplicado antes que el anticipo (el encabezado se aparta).
        await FaltaAsync(e, reversa, "ven.anticipo_aplicacion", DelMovimiento(reversa, "compensaAId"));
        var ausente = Guid.CreateVersion7();
        await FaltaAsync(e, Con(primera, x => x["anticipoId"] = ausente.ToString()), "ven.anticipo", ausente);
        await FaltaAsync(e, Con(primera, x => x["aplicacion"]!["documentoId"] = ausente.ToString()), "ven.documento", ausente);
        Assert.Equal(0, await e.ContarAsync("ven_anticipo_aplicacion"));

        foreach (var sobre in sobres)
        {
            Assert.Equal(
                [new ReferenciaDeEvento("ven.anticipo", anticipo), new ReferenciaDeEvento("ven.documento", DelMovimiento(sobre, "documentoId"))], await ClavesAsync(e, sobre));
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e, DeAnticipos));

        // Repetir, incluso lo más viejo al final, no duplica ni regresa la versión.
        foreach (var sobre in sobres.AsEnumerable().Reverse())
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e, DeAnticipos));

        foreach (var ajeno in new[] { primera with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, primera with { SucursalId = EscenarioDeSesion.OtraSucursalId } })
        {
            var r = await AplicarAsync(e, Con(ajeno, x => x["version"] = 99));
            Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("ven.anticipo", anticipo)), (r.Tipo, r.Referencia!));
        }

        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Con(primera, x => x.AsObject().Remove("aplicacion")))).Tipo);
        AssertIguales(foto, await FotoAsync(e, DeAnticipos));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_13_2_la_sucursal_publica_recibido_y_devuelto_completos_el_central_los_aplica_y_sin_ello_van_a_revision()
    {
        var (escenario, _, recibido) = await AnticiparAsync();
        using var e = escenario;
        var anticipo = Campo(recibido, "anticipoId");

        // En la sucursal: devolver parte del anticipo a saldo a favor, con su autorización (límite cero).
        var usuario = await EscenarioCatalogo.UsuarioAsync(e, "devuelve551", [.. EscenarioVentas.Todos, "ven.anticipo.recibir"]);
        var autoriza = await EscenarioCatalogo.UsuarioAsync(e, "autoriza551", ["ven.anticipo.autorizar"]);
        var propio = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{propio}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE551', 'Desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        var version = (await e.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", usuario)).Cuerpo.GetProperty("version").GetInt32();
        var devolucionId = EscenarioVentas.NuevoId();
        Task<RespuestaHttp> DevolverAsync(string? autorizacion) => e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/devolver", usuario,
            new { devolucionId, importe = 47.31m, motivoId = propio, observaciones = "Desiste", autorizacionId = autorizacion, version }, null);
        var pedida = await DevolverAsync(null);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{pedida.Propiedad("solicitudId")}/aprobar", autoriza, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var devuelta = await DevolverAsync(pedida.Propiedad("solicitudId"));
        Assert.True(devuelta.Estado == HttpStatusCode.OK, devuelta.Texto);

        // Otra parte con dinero de caja, como la pide POS (en su transacción): lo reembolsado tiene que llegar igual al central.
        version = (await e.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", usuario)).Cuerpo.GetProperty("version").GetInt32();
        var conDinero = Guid.CreateVersion7();
        var turnoCaja = Guid.CreateVersion7();
        Task<Resultado<AnticipoDevuelto>> PorCajaAsync(Guid? autorizacion) => e.EnProcesoAsync(usuario, s => s.GetRequiredService<IAnticipos>().DevolverAsync(
            new DevolverAnticipoComando(anticipo, conDinero, 52.19m, Guid.Parse(propio), "Desiste", autorizacion, version, 52.19m, turnoCaja), CancellationToken.None));
        var pide = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => PorCajaAsync(null));
        aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", autoriza, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var reembolsada = await PorCajaAsync(pide.Solicitud.SolicitudId);
        Assert.True(reembolsada.EsCorrecto, reembolsada.Error?.Codigo);

        var devueltos = await BandejaAsync(e, "ven.anticipo.devuelto");
        Assert.Equal(2, devueltos.Count);
        var devuelto = devueltos[0];
        var conCaja = JsonNode.Parse(devueltos[1].Datos)!["aplicacion"]!;
        Assert.Equal((52.19m, turnoCaja.ToString()), ((decimal)conCaja["importeReembolsado"]!, (string?)conCaja["turnoId"]));
        var aplicacion = JsonNode.Parse(devuelto.Datos)!["aplicacion"]!;
        Assert.Equal(0m, (decimal)aplicacion["importeReembolsado"]!); // a saldo a favor: sin dinero de caja
        Assert.Equal(propio, (string?)aplicacion["motivoId"]);
        Assert.Equal(pedida.Propiedad("solicitudId"), (string?)aplicacion["autorizacionId"]);
        Assert.NotNull((string?)aplicacion["saldoFavorId"]);
        Assert.True(aplicacion.AsObject().ContainsKey("turnoId"));
        Assert.False(string.IsNullOrEmpty((string?)JsonNode.Parse(recibido.Datos)!["clienteNombre"]));

        Assert.NotNull((string?)JsonNode.Parse(recibido.Datos)!["turnoId"]);
        const string Viaja = "SELECT id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, origen_tipo, origen_id, importe, moneda, turno_id, creado_en, creado_por, "
            + "dispositivo_id FROM ven_anticipo ORDER BY id";
        const string Movimiento = "SELECT id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, compensa_a_id, importe_reembolsado, saldo_favor_id, motivo_id, autorizacion_id, turno_id, "
            + "creado_en, creado_por, dispositivo_id FROM ven_anticipo_aplicacion WHERE tipo = 'devolucion' ORDER BY id";
        var esperado = await LeerAsync(e, Viaja);
        var movimiento = await LeerAsync(e, Movimiento);
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; DELETE FROM ven_anticipo_aplicacion; DELETE FROM ven_anticipo; INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'AJENO551A', 'Motivo de otra empresa', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1;");

        // recibido: el cuerpo de antes (sin clienteNombre) va a revisión; el de ahora deja el anticipo como en la sucursal, una sola vez.
        Assert.Equal([new ReferenciaDeEvento("ven.anticipo", anticipo)], await ClavesAsync(e, recibido));
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Con(recibido, x => x.AsObject().Remove("clienteNombre")))).Tipo);
        await AplicadoAsync(e, recibido);
        await AplicadoAsync(e, recibido);
        Assert.Equal(esperado, await LeerAsync(e, Viaja));
        var otro = Guid.CreateVersion7();
        var conAjeno = await AplicarAsync(e, Con(recibido, x =>
        {
            x["anticipoId"] = otro.ToString();
            x["motivoId"] = ajeno.ToString();
        }));
        Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("core.motivo", ajeno)), (conAjeno.Tipo, conAjeno.Referencia!));
        var deOtra = await AplicarAsync(e, recibido with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
        Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("ven.anticipo", anticipo)), (deOtra.Tipo, deOtra.Referencia!));
        Assert.Equal(1, await e.ContarAsync("ven_anticipo"));

        // devuelto: sin documento; sin importeReembolsado (el cuerpo de antes) va a revisión; con un motivo ajeno, también.
        Assert.Equal([new ReferenciaDeEvento("ven.anticipo", anticipo)], await ClavesAsync(e, devuelto));
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Con(devuelto, x => x["aplicacion"]!.AsObject().Remove("importeReembolsado")))).Tipo);
        var motivoAjeno = await AplicarAsync(e, Con(devuelto, x => x["aplicacion"]!["motivoId"] = ajeno.ToString()));
        Assert.Equal((TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("core.motivo", ajeno)), (motivoAjeno.Tipo, motivoAjeno.Referencia!));
        Assert.Equal(0, await e.ContarAsync("ven_anticipo_aplicacion"));
        foreach (var sobre in devueltos.Concat(devueltos))
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(movimiento, await LeerAsync(e, Movimiento));
        Assert.Equal(1, await e.ContarAsync("ven_anticipo_aplicacion", "importe_reembolsado = 52.19"));
        Assert.Equal(2, await e.ContarAsync("ven_anticipo_aplicacion"));
        Assert.Equal(1, await e.ContarAsync("ven_anticipo", $"version = {(int)JsonNode.Parse(devueltos[1].Datos)!["version"]!}"));
    }
    [Fact(Timeout = 240_000)]
    public async Task SYN_002_7_2_el_central_registra_un_aplicador_para_cotizaciones_y_para_los_movimientos_de_anticipo_que_viajan_completos()
    {
        await using var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = central.Servicios.CreateAsyncScope();
        var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();

        foreach (var tipo in new[]
        {
            "ven.cotizacion.creada", "ven.cotizacion.actualizada", "ven.cotizacion.convertida", "ven.cotizacion.vencida", "ven.cotizacion.perdida", "ven.anticipo.recibido", "ven.anticipo.aplicado",
            "ven.anticipo.regresado", "ven.anticipo.devuelto",
        })
        {
            var aplicador = Assert.Single(aplicadores, a => a.Tipos.Contains(tipo));
            Assert.Contains(1, aplicador.Versiones);
        }
    }
}
