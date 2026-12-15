using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Fiscal;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-664 (SPEC-SYN-002 §5, §7.3 y §8.3; BR-CORE-001, BR-FIS-002): el central aplica los eventos <c>fis.comprobante.*</c>. Hace de central la misma base, vaciadas las tablas de FIS que
/// viajan, la cola y la bitácora fiscal: ventas, terceros, certificado y catálogo ya están. La última prueba usa el anfitrión central real con una sucursal enlazada. Nombres de eventos,
/// tablas y columnas, literales propios (L4). Datos ficticios; nada sale al proveedor: timbra el simulador de las pruebas.
/// </summary>
public sealed class AplicacionDeFiscalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Copiadas =
        ["fis_comprobante", "fis_comprobante_concepto", "fis_comprobante_impuesto", "fis_comprobante_documento", "fis_comprobante_relacion"];

    private static readonly string[] TiposDeFiscal =
    [
        "fis.comprobante.registrado", "fis.comprobante.timbrado", "fis.comprobante.rechazado", "fis.comprobante.descartado", "fis.comprobante.cancelacion_solicitada",
        "fis.comprobante.cancelacion_rechazada", "fis.comprobante.cancelado",
    ];

    private sealed record Operado(MundoDeTimbrado M, Guid Cancelada, Guid Original, Guid Sustituto, Guid Factura, Guid Egreso, Guid Rechazada, Guid Descartada, Guid Global) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public void Dispose() => M.Dispose();
    }

    private static string Gu(Guid id) => $"UUID_TO_BIN('{id}')";

    /// <summary>Las filas de las tablas copiadas y, del XML, solo el timbrado y el acuse (D1), sin columnas generadas.</summary>
    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var (nombre, consulta) in Copiadas.Select(t => (t, $"SELECT * FROM {t} ORDER BY id"))
            .Append(("fis_comprobante_xml", "SELECT * FROM fis_comprobante_xml WHERE tipo IN ('timbrado', 'acuse') ORDER BY id")))
        {
            var filas = new List<string>();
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

            foto[nombre] = filas;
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

    private static Task VaciarAsync(EscenarioDeSesion e) => e.EjecutarAsync(
        "SET FOREIGN_KEY_CHECKS = 0; DELETE FROM fis_cola; DELETE FROM fis_bitacora; DELETE FROM fis_comprobante_xml; DELETE FROM fis_comprobante_relacion; "
        + "DELETE FROM fis_comprobante_documento; DELETE FROM fis_comprobante_impuesto; DELETE FROM fis_comprobante_concepto; DELETE FROM fis_comprobante; SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'fis.%' "
            + "ORDER BY secuencia", conexion).ExecuteReaderAsync();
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

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static Guid Del(SobreDeEvento s) => Guid.Parse(JsonNode.Parse(s.Datos)!["comprobanteId"]!.GetValue<string>());

    /// <summary>
    /// Una global de una venta; una factura cancelada con 02 (acuse); una sustituida (el sustituto timbrado y el original cancelado con 01); una factura con devolución y su egreso
    /// relacionado; una rechazada por el proveedor y una descartada. Todo timbra el simulador.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero664", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente664", ["ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin664");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        foreach (var (tipo, prefijo) in new[] { ("fis.egreso", "S1H-"), ("fis.global", "S1G-") })
        {
            var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = tipo, prefijo, siguiente = 1, longitud = 6 });
            Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        }

        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{devolver}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEV664', 'Motivo DEV664', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        await e.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var cancela = await EscenarioFiscal.UsuarioAsync(e, "cancela664", "fis.factura.cancelar", "fis.comprobante.consultar", "fis.global.emitir");
        var c = new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), devolver);

        // La global de una venta del 30 de noviembre (el reloj de la prueba arranca ese día a las 12:00 UTC), ya cerrado el día en la sucursal.
        _ = await m.VentaCobradaAsync();
        e.Reloj.Avanzar(TimeSpan.FromHours(20));
        const string dia = "2026-11-30";
        var propuesta = await e.ObtenerAsync($"/api/v1/fis/globales/propuesta?desde={dia}&hasta={dia}", cancela);
        Assert.True(propuesta.Estado == HttpStatusCode.OK, propuesta.Texto);
        var global = Guid.CreateVersion7();
        var emitida = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", cancela,
            new
            {
                globalId = global,
                desde = dia,
                hasta = dia,
                totalEsperado = propuesta.Cuerpo.GetProperty("total").GetDecimal(),
                documentosEsperados = propuesta.Cuerpo.GetProperty("documentos").GetInt32(),
            },
            Guid.NewGuid().ToString());
        Assert.True(emitida.Estado is HttpStatusCode.Created or HttpStatusCode.OK, emitida.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        async Task<(string Documento, Guid Id)> TimbradaAsync(decimal piezas = 1m)
        {
            var documento = EscenarioVentas.NuevoId();
            var venta = await e.CalcularYVenderAsync(m.T.Admin, documento, [new(m.Producto, piezas)], m.Cliente);
            Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
            await c.CobrarAsync(documento, await e.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')"));
            var id = Guid.CreateVersion7();
            var r = await m.FacturarAsync(documento, id);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
            Assert.Equal("timbrado", await m.EstadoAsync(id));
            return (documento, id);
        }

        Task<int> VersionAsync(Guid id) => e.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

        // Cancelada con 02: solicitud y acuse.
        var (_, cancelada) = await TimbradaAsync();
        var r = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{cancelada}/cancelar", cancela,
            new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "Cancelada en la prueba 664", version = await VersionAsync(cancelada) }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        // Sustituida: el sustituto se timbra, el original se cancela con 01 y al acuse el sustituto ampara la venta.
        var (_, original) = await TimbradaAsync();
        var sustituto = Guid.CreateVersion7();
        r = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{original}/sustituir", cancela,
            new { comprobanteId = sustituto, usoCfdi = "G03", formaPago = "01", observaciones = "Corregida en la prueba 664", version = await VersionAsync(original) },
            Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        // Factura con devolución de una de tres piezas: egreso relacionado, timbrado.
        var (vendida, factura) = await TimbradaAsync(3m);
        var linea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{vendida}')");
        var devuelta = await c.DevolverAutorizadaAsync(vendida, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: EscenarioVentas.NuevoId());
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var notas = await e.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(false, CancellationToken.None));
        Assert.Equal(1, notas.Emitidas);
        var egreso = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'"));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        // Rechazada por el proveedor y descartada antes de enviar.
        var rechazada = Guid.CreateVersion7();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(rechazada), GuionDeTimbrado.Rechaza);
        Assert.Equal(HttpStatusCode.Created, (await m.FacturarAsync(await m.VentaCobradaAsync(), rechazada)).Estado);
        _ = await m.ProcesarAsync();
        var descartada = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await m.FacturarAsync(await m.VentaCobradaAsync(), descartada)).Estado);
        r = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{descartada}/descartar", m.F.Admin, new { motivo = "Datos equivocados 664.", version = await VersionAsync(descartada) },
            Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);

        Assert.Equal(
            "cancelado|cancelado|timbrado|timbrado|timbrado|rechazado|descartado|timbrado",
            string.Join('|', await Task.WhenAll(new[] { cancelada, original, sustituto, factura, egreso, rechazada, descartada, global }.Select(m.EstadoAsync))));
        return new Operado(m, cancelada, original, sustituto, factura, egreso, rechazada, descartada, global);
    }

    [Fact(Timeout = 500_000)]
    public async Task SYN_002_8_3_el_central_copia_factura_nota_de_credito_y_global_sin_encolar_y_aplicar_dos_veces_o_al_reves_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Empty(TiposDeFiscal.Where(t => t != "fis.comprobante.cancelacion_rechazada").Except(sobres.Select(s => s.Tipo)));
        Assert.All(sobres, s => Assert.NotNull(JsonNode.Parse(s.Datos)!["filas"]));
        Assert.All(Copiadas.Append("fis_comprobante_xml"), t => Assert.NotEmpty(foto[t]));
        Assert.Equal(8, foto["fis_comprobante"].Count);

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        // Mutaciones 1 y 4: factura, nota de crédito y global completas, sin recalcular, y nada en la cola ni en la bitácora fiscal del central.
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal((0L, 0L), (await e.ContarAsync("fis_cola"), await e.ContarAsync("fis_bitacora")));
        Assert.Equal(0, await e.ContarAsync("fis_comprobante_xml", "tipo NOT IN ('timbrado', 'acuse')"));
        Assert.Equal("ampara|0", await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(papel, '|', activo) FROM fis_comprobante_documento WHERE comprobante_id = {Gu(o.Original)}"));
        Assert.Equal("ampara|1", await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(papel, '|', activo) FROM fis_comprobante_documento WHERE comprobante_id = {Gu(o.Sustituto)}"));
        Assert.Equal(1, await e.ContarAsync("fis_comprobante_relacion", $"comprobante_id = {Gu(o.Egreso)} AND relacionado_id = {Gu(o.Factura)}"));
        Assert.Equal(1, await e.ContarAsync("fis_comprobante_xml", $"comprobante_id = {Gu(o.Cancelada)} AND tipo = 'acuse'"));

        // Mutaciones 2 y 3: todo otra vez y en orden inverso (las fotos viejas llegan después): no duplica nada ni regresa un cancelado a vigente.
        foreach (var sobre in sobres.Concat(Enumerable.Reverse(sobres)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(0, await e.ContarAsync("fis_cola"));
        Assert.Equal(2, await e.ContarAsync("fis_comprobante", "estado = 'cancelado'"));
    }

    [Fact(Timeout = 500_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_y_otra_empresa_u_otra_sucursal_no_se_toca()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var registroDelEgreso = sobres.Single(s => s.Tipo == "fis.comprobante.registrado" && Del(s) == o.Egreso);
        var timbrado = sobres.First(s => s.Tipo == "fis.comprobante.timbrado" && Del(s) == o.Factura);
        await VaciarAsync(e);

        // D2: un cambio de estado de un comprobante que el central no tiene espera; el egreso espera a su factura relacionada. Ninguno deja nada escrito.
        var r = await AplicarAsync(e, timbrado);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("fis.comprobante", o.Factura)), (r.Tipo, r.Referencia!));
        r = await AplicarAsync(e, registroDelEgreso);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("fis.comprobante", o.Factura)), (r.Tipo, r.Referencia!));
        foreach (var tabla in Copiadas.Append("fis_comprobante_xml"))
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);

        // Mutación 5: con otra empresa o con el sobre de otra sucursal nada se toca ni se escribe.
        foreach (var sobre in sobres)
        {
            var otra = await AplicarAsync(e, sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
            Assert.True(otra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {otra.Tipo} {otra.Detalle}");
            var deOtra = await AplicarAsync(e, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId });
            Assert.True(deOtra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {deOtra.Tipo} {deOtra.Detalle}");
        }

        // Un comprobante nuevo de la otra sucursal que dice sustituir a uno de esta: ajeno.
        var registro = sobres.Single(s => s.Tipo == "fis.comprobante.registrado" && Del(s) == o.Sustituto);
        var cuerpo = JsonNode.Parse(registro.Datos)!;
        var nuevo = Guid.CreateVersion7().ToString();
        cuerpo["comprobanteId"] = nuevo;
        var filas = cuerpo["filas"]!.AsObject();
        foreach (var tabla in filas.Select(p => p.Key).Where(k => k != "fis_comprobante").ToList())
        {
            filas.Remove(tabla);
        }

        var fila = filas["fis_comprobante"]![0]!;
        fila["id"] = nuevo;
        fila["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
        fila["folio"] = "664999";
        fila["uuid"] = null;
        fila["estado"] = "pendiente";
        Assert.Equal(
            (TipoDeAplicacion.OtraEmpresa, new ReferenciaDeEvento("fis.comprobante", o.Original)),
            await AplicarAsync(e, registro with { SucursalId = EscenarioDeSesion.OtraSucursalId, Datos = cuerpo.ToJsonString() }) is var ajeno ? (ajeno.Tipo, ajeno.Referencia!) : default);
        AssertIguales(foto, await FotoAsync(e));

        // DEC-265: la otra sucursal cargó el mismo archivo de catálogo (mismo sha256) con otro identificador. Su factura entra apuntando a la versión que el central ya tiene, sin otra
        // fila; con el mismo sha256 y otro contenido, a revisión.
        var deLaFactura = sobres.Single(s => s.Tipo == "fis.comprobante.registrado" && Del(s) == o.Factura);
        var versiones = await e.ContarAsync("fis_catalogo_version");
        var existente = Guid.Parse(JsonNode.Parse(deLaFactura.Datos)!["filas"]!["fis_catalogo_version"]![0]!["id"]!.GetValue<string>());
        var (otraFactura, otraVersion) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        r = await AplicarAsync(e, EnLaOtraSucursal(deLaFactura, otraFactura, otraVersion, null));
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{r.Tipo} {r.Detalle} {r.Referencia}");
        Assert.Equal(versiones, await e.ContarAsync("fis_catalogo_version"));
        Assert.Equal(1, await e.ContarAsync("fis_comprobante", $"id = {Gu(otraFactura)} AND catalogo_version_id = {Gu(existente)} AND sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)}"));
        Assert.Equal(0, await e.ContarAsync("fis_comprobante", $"catalogo_version_id = {Gu(otraVersion)}"));
        var tercera = Guid.CreateVersion7();
        r = await AplicarAsync(e, EnLaOtraSucursal(deLaFactura, tercera, Guid.CreateVersion7(), "2020-01-01"));
        Assert.Equal(TipoDeAplicacion.Error, r.Tipo);
        Assert.Equal((versiones, 0L), (await e.ContarAsync("fis_catalogo_version"), await e.ContarAsync("fis_comprobante", $"id = {Gu(tercera)}")));
    }

    /// <summary>El registro de la factura hecho en la otra sucursal: otros identificadores y folio, sin documentos ni relaciones, y su propia versión del mismo archivo.</summary>
    private static SobreDeEvento EnLaOtraSucursal(SobreDeEvento registro, Guid comprobante, Guid version, string? publicadoEn)
    {
        var texto = registro.Datos;
        var cuerpo = JsonNode.Parse(texto)!;
        var filas = cuerpo["filas"]!.AsObject();
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [cuerpo["comprobanteId"]!.GetValue<string>()] = comprobante.ToString(),
            [filas["fis_catalogo_version"]![0]!["id"]!.GetValue<string>()] = version.ToString(),
            [EscenarioDeSesion.SucursalId.ToString()] = EscenarioDeSesion.OtraSucursalId.ToString(),
        };
        foreach (var tabla in new[] { "fis_comprobante_concepto", "fis_comprobante_impuesto" })
        {
            foreach (var fila in filas[tabla]!.AsArray())
            {
                mapa[fila!["id"]!.GetValue<string>()] = Guid.CreateVersion7().ToString();
            }
        }

        cuerpo = JsonNode.Parse(mapa.Aggregate(texto, (t, par) => t.Replace(par.Key, par.Value, StringComparison.Ordinal)))!;
        filas = cuerpo["filas"]!.AsObject();
        _ = filas.Remove("fis_comprobante_documento");
        _ = filas.Remove("fis_comprobante_relacion");
        _ = cuerpo.AsObject().Remove("documentos");
        filas["fis_comprobante"]![0]!["folio"] = "664" + comprobante.ToString("N")[^6..];
        if (publicadoEn is not null)
        {
            filas["fis_catalogo_version"]![0]!["publicado_en"] = publicadoEn;
        }

        return registro with { Id = Guid.NewGuid(), SucursalId = EscenarioDeSesion.OtraSucursalId, Datos = cuerpo.ToJsonString() };
    }

    [Fact(Timeout = 500_000)]
    public async Task SYN_002_8_3_claves_comprobante_relacionados_y_documentos()
    {
        using var o = await OperarAsync();
        var sobres = await BandejaAsync(o.E);
        IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento s) =>
            o.E.EnOperacionAsync(p => Task.FromResult(p.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(s.Tipo)).Claves(s))).GetAwaiter().GetResult();

        var egreso = Claves(sobres.Single(s => s.Tipo == "fis.comprobante.registrado" && Del(s) == o.Egreso));
        Assert.Equal(new ReferenciaDeEvento("fis.comprobante", o.Egreso), egreso[0]);
        Assert.Contains(new ReferenciaDeEvento("fis.comprobante", o.Factura), egreso);
        var documento = Guid.Parse(await o.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(documento_venta_id) FROM fis_comprobante_documento WHERE comprobante_id = {Gu(o.Factura)}"));
        Assert.Contains(new ReferenciaDeEvento("ven.documento", documento), egreso);
        var cancelado = Claves(sobres.Single(s => s.Tipo == "fis.comprobante.cancelado" && Del(s) == o.Original));
        Assert.Contains(new ReferenciaDeEvento("fis.comprobante", o.Sustituto), cancelado);
        Assert.Empty(Claves(sobres[0] with { Datos = "no es json" }));
    }

    /// <summary>
    /// El anfitrión central real con una sucursal enlazada: aplica los siete tipos (sin <c>sinAplicador</c>), no carga la cola fiscal y aplica un registro, su timbrado y su cancelación
    /// publicados por la sucursal, sin poner nada a mano en el central. DEC-265: la versión de catálogo viaja como referencia y el central la inserta; el certificado nunca viaja y el
    /// central guarda la referencia nula con el número copiado. Nada queda en <c>fis_cola</c>.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_anfitrion_central_real_aplica_fiscal_sin_encolar_con_la_version_de_catalogo_y_sin_el_certificado()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
            Assert.All(TiposDeFiscal, t => Assert.Single(aplicadores, a => a.Tipos.Contains(t, StringComparer.Ordinal)));
            Assert.Null(alcance.ServiceProvider.GetService<ProcesadorDeCola>());
            Assert.DoesNotContain(e.Central.Servicios.GetServices<Microsoft.Extensions.Hosting.IHostedService>(), h => h.GetType().Namespace!.StartsWith("Plataforma.Fiscal", StringComparison.Ordinal));
        }

        var s = e.Sucursal;
        var catalogo = Guid.CreateVersion7();
        await s.EjecutarAsync(
            $"INSERT INTO fis_catalogo_version (id, nombre_archivo, sha256, publicado_en, estado, creado_en) VALUES ({Gu(catalogo)}, 'catalogo-664.zip', UNHEX(SHA2('664', 256)), '2026-11-01', 'vigente', UTC_TIMESTAMP(3))");
        var certificado = Guid.CreateVersion7();
        await s.EjecutarAsync(
            "INSERT INTO fis_certificado (id, empresa_id, numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, version_llave, estado, creado_en) VALUES "
            + $"({Gu(certificado)}, UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '30001000000500000664', 'AAA010101AAA', 'EMPRESA INVENTADA', '2026-01-01', '2030-01-01', "
            + "X'00', 1, 'retirado', UTC_TIMESTAMP(3))");
        var id = Guid.CreateVersion7();
        var x = Guid.CreateVersion7();
        const string Uuid = "6640a000-0000-4000-8000-000000000664";
        var comunes = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";

        // Lo que harían el registro, el timbrado y la cancelación en la sucursal, cada uno en su operación con su evento (sin proveedor: datos ficticios escritos aquí).
        async Task PublicarAsync(string tipo, string sql)
        {
            await s.EjecutarAsync(sql);
            var r = await e.EnAlcanceAsync(p => p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    var cuerpo = await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
                        p.GetRequiredService<ComandosSql>(), EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, id, tipo, $"{{\"comprobanteId\":\"{id}\"}}", ct);
                    _ = await p.GetRequiredService<IEventos>().PublicarAsync(new EventoNuevo(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, tipo, 1, cuerpo, DateTimeOffset.UtcNow), ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None));
            Assert.True(r.EsCorrecto, r.Error?.Codigo);
        }

        await PublicarAsync(
            "fis.comprobante.registrado",
            "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, "
            + "lugar_expedicion, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, "
            + "certificado_id, certificado_numero, catalogo_version_id, creado_en) VALUES "
            + $"({Gu(id)}, {comunes}, 'ingreso', 'pendiente', 'simulado', 'simulado', 'S6F-', '000664', '2026-11-30 10:15:00', 'America/Mexico_City', 'AAA010101AAA', 'EMPRESA INVENTADA', "
            + $"'601', '06600', 'BBB010101BBA', 'RECEPTOR INVENTADO', '601', '06600', 'G03', '01', 'PUE', 'MXN', 2081.53, 0, 333.04, 2414.57, {Gu(certificado)}, '30001000000500000664', "
            + $"{Gu(catalogo)}, UTC_TIMESTAMP(3)); "
            + $"INSERT INTO fis_comprobante_concepto (id, empresa_id, sucursal_id, comprobante_id, numero, clave_producto, no_identificacion, cantidad, clave_unidad, descripcion, valor_unitario, "
            + $"importe, descuento, base, objeto_impuesto, creado_en) VALUES ({Gu(x)}, {comunes}, {Gu(id)}, 1, '01010101', 'FIS-664', 1.5, 'H87', 'Pieza ficticia', 1387.686667, 2081.53, 0, "
            + "2081.53, '02', UTC_TIMESTAMP(3)); "
            + $"INSERT INTO fis_comprobante_impuesto (id, empresa_id, sucursal_id, concepto_id, numero, base, impuesto_sat, tipo_factor, tasa_o_cuota, importe, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {comunes}, {Gu(x)}, 1, 2081.53, '002', 'Tasa', 0.160000, 333.0448, UTC_TIMESTAMP(3))");
        await PublicarAsync(
            "fis.comprobante.timbrado",
            $"UPDATE fis_comprobante SET estado = 'timbrado', uuid = '{Uuid}', timbrado_en = UTC_TIMESTAMP(3), version = 2 WHERE id = {Gu(id)}; "
            + $"INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {comunes}, {Gu(id)}, 'timbrado', 1, '<cfdi664/>', UNHEX(SHA2('<cfdi664/>', 256)), UTC_TIMESTAMP(3))");
        await PublicarAsync(
            "fis.comprobante.cancelado",
            $"UPDATE fis_comprobante SET estado = 'cancelado', cancelacion_motivo = '02', cancelado_en = UTC_TIMESTAMP(3), version = 3 WHERE id = {Gu(id)}; "
            + $"INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {comunes}, {Gu(id)}, 'acuse', 1, '<acuse664/>', UNHEX(SHA2('<acuse664/>', 256)), UTC_TIMESTAMP(3))");

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo LIKE 'fis.%' AND estado <> 'aplicado'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM fis_comprobante WHERE estado = 'cancelado' AND version = 3", "SELECT COUNT(*) FROM fis_comprobante_concepto",
            "SELECT COUNT(*) FROM fis_comprobante_impuesto", "SELECT COUNT(*) FROM fis_comprobante_xml", "SELECT CAST(SUM(total) * 100 AS SIGNED) FROM fis_comprobante",
            "SELECT CAST(SUM(valor_unitario) * 1000000 AS SIGNED) FROM fis_comprobante_concepto",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM fis_cola"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM fis_catalogo_version WHERE id = {Gu(catalogo)} AND sha256 = UNHEX(SHA2('664', 256))"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM fis_certificado"));
        Assert.Equal(
            1, await e.EnCentralAsync($"SELECT COUNT(*) FROM fis_comprobante WHERE id = {Gu(id)} AND certificado_id IS NULL AND certificado_numero = '30001000000500000664'"));
    }
}
