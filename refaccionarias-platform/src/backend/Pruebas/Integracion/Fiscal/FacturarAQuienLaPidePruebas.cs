using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// D-06 (IT-183; SPEC-FIS-001 F15 y §6.1 puntos 6 y 13; BR-FIS-001 a BR-FIS-003, BR-TER-005): la venta a «público en general» se factura a quien la pide; la venta nominal solo a su cliente.
/// Rutas, campos y códigos escritos aquí (L4). Todos los datos son inventados.
/// </summary>
public sealed class FacturarAQuienLaPidePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Comprobantes = "/api/v1/fis/comprobantes";
    private const string Revisar = "/api/v1/fis/comprobantes/revisar";
    private const string RfcElegido = "CCC010101CCA";
    private const string RfcOtro = "DDD010101DDA";

    private static async Task<string> PublicoAsync(MundoDeTimbrado m) =>
        (await m.E.EnOperacionAsync(s => s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None))).Id.ToString();

    private static async Task<string> ReceptorAsync(MundoDeTimbrado m, string nombre, string rfc, int version = 3)
    {
        var id = await m.E.ClienteAsync(m.T, nombre);
        await m.E.EjecutarAsync(
            "INSERT INTO fis_receptor (id, empresa_id, tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, creado_en, version) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{id}'), '{rfc}', '{nombre.ToUpperInvariant()}', '601', '06000', UTC_TIMESTAMP(3), {version})");
        return id;
    }

    /// <summary>Vende sin cliente (queda a «público en general») y cobra completo.</summary>
    private static async Task<string> VentaAlPublicoAsync(MundoDeTimbrado m, decimal piezas = 1m)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await m.E.CalcularYVenderAsync(m.T.Admin, id, [new(m.Producto, piezas)]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(await PublicoAsync(m), await m.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(cliente_id) FROM ven_documento WHERE id = UUID_TO_BIN('{id}')"));
        var total = await m.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{id}')");
        var pago = await m.E.EnProcesoAsync(m.T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(id), Guid.CreateVersion7(), total, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
        return id;
    }

    private static async Task<RespuestaHttp> FacturarAsync(MundoDeTimbrado m, string documento, string? receptor, int versionReceptor, Guid? comprobanteId = null) =>
        await m.E.ConClaveAsync(
            HttpMethod.Post, Comprobantes, m.F.Admin,
            new { comprobanteId = comprobanteId ?? Guid.CreateVersion7(), documentoId = documento, receptorTerceroId = receptor, usoCfdi = "G03", formaPago = "01", versionDocumento = await m.VersionAsync(documento), versionReceptor },
            Guid.NewGuid().ToString());

    private static Task<RespuestaHttp> RevisarAsync(MundoDeTimbrado m, string documento, string? receptor) =>
        m.E.PublicarAsync(Revisar, m.F.Admin, new { documentoId = documento, receptorTerceroId = receptor, usoCfdi = "G03", formaPago = "01" });

    private static Task<string> ReceptorGuardadoAsync(MundoDeTimbrado m, Guid comprobante) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(BIN_TO_UUID(receptor_tercero_id), '|', receptor_rfc) FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    private static IEnumerable<string?> Impedimentos(RespuestaHttp r) => r.Cuerpo.GetProperty("impedimentos").EnumerateArray().Select(i => i.GetProperty("codigo").GetString());

    [Fact(Timeout = 300_000)]
    public async Task F15_la_venta_a_publico_en_general_se_factura_a_quien_la_pide_con_sus_datos_y_su_version_y_ya_no_entra_a_la_global()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var e = m.E;
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var elegido = await ReceptorAsync(m, "Receptor Elegido Ficticio", RfcElegido);
        var otro = await ReceptorAsync(m, "Otro Receptor Ficticio", RfcOtro);
        var venta = await VentaAlPublicoAsync(m);
        _ = await VentaAlPublicoAsync(m);

        // Sin elegir receptor, como hoy: el público no tiene datos fiscales.
        var sin = await RevisarAsync(m, venta, null);
        Assert.True(sin.Estado == HttpStatusCode.OK, sin.Texto);
        Assert.Contains("BR-FIS-001", Impedimentos(sin));

        var con = await RevisarAsync(m, venta, elegido);
        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.True(con.Cuerpo.GetProperty("puedeFacturar").GetBoolean(), con.Texto);
        Assert.Equal(elegido, con.Cuerpo.GetProperty("receptor").GetProperty("terceroId").GetString());
        Assert.Equal(RfcElegido, con.Cuerpo.GetProperty("receptor").GetProperty("rfc").GetString());
        Assert.Equal(3, con.Cuerpo.GetProperty("receptor").GetProperty("version").GetInt32());

        var vieja = await FacturarAsync(m, venta, elegido, versionReceptor: 2);
        Assert.True(vieja.Estado == HttpStatusCode.Conflict, vieja.Texto);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(0, await e.ContarAsync("fis_comprobante"));

        var id = Guid.CreateVersion7();
        var r = await FacturarAsync(m, venta, elegido, 3, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal($"{elegido}|{RfcElegido}", await ReceptorGuardadoAsync(m, id));
        Assert.Equal(elegido, r.Cuerpo.GetProperty("receptor").GetProperty("terceroId").GetString());

        // AC-FIS-01 y BR-FIS-002: repetir con el mismo receptor (o sin decirlo) devuelve lo que hay; con otro, ya está amparada.
        foreach (var mismo in new[] { elegido, null })
        {
            var repetida = await FacturarAsync(m, venta, mismo, 3);
            Assert.True(repetida.Estado == HttpStatusCode.OK, repetida.Texto);
        }

        foreach (var comprobanteId in new[] { Guid.CreateVersion7(), id })
        {
            var distinta = await FacturarAsync(m, venta, otro, 3, comprobanteId);
            Assert.True(distinta.Estado == HttpStatusCode.Conflict, distinta.Texto);
            Assert.Equal("BR-FIS-002", distinta.Codigo);
        }

        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));

        // La ya facturada no entra a la global; la otra venta al público sí.
        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        var quien = await EscenarioFiscal.UsuarioAsync(e, "global-183", "fis.global.emitir", "fis.comprobante.consultar");
        var propuesta = await e.ObtenerAsync("/api/v1/fis/globales/propuesta?desde=2026-11-30&hasta=2026-11-30", quien);
        Assert.True(propuesta.Estado == HttpStatusCode.OK, propuesta.Texto);
        Assert.Equal(1, propuesta.Cuerpo.GetProperty("documentos").GetInt32());
        Assert.Equal(116.00m, propuesta.Cuerpo.GetProperty("total").GetDecimal());
    }

    [Fact(Timeout = 300_000)]
    public async Task F15_la_venta_nominal_no_admite_otro_receptor_y_el_de_otra_empresa_o_sin_datos_no_factura()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var elegido = await ReceptorAsync(m, "Receptor Elegido Ficticio", RfcElegido, version: 1);
        var sinDatos = await e.ClienteAsync(m.T, "Cliente Sin Datos Ficticio");
        var ajeno = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en, version) VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Tercero ajeno', 'tercero ajeno', UTC_TIMESTAMP(3), 1)");

        var nominal = await m.VentaCobradaAsync();
        var revisada = await RevisarAsync(m, nominal, elegido);
        Assert.True(revisada.Estado == HttpStatusCode.OK, revisada.Texto);
        Assert.False(revisada.Cuerpo.GetProperty("puedeFacturar").GetBoolean());
        Assert.Contains("fis.receptor.no_es_el_cliente", Impedimentos(revisada));
        Assert.Equal(m.Cliente, revisada.Cuerpo.GetProperty("receptor").GetProperty("terceroId").GetString());
        var rechazada = await FacturarAsync(m, nominal, elegido, 1);
        Assert.True(rechazada.Estado == HttpStatusCode.UnprocessableEntity, rechazada.Texto);
        Assert.Equal("fis.receptor.no_es_el_cliente", rechazada.Codigo);

        var publica = await VentaAlPublicoAsync(m);
        foreach (var inexistente in new[] { ajeno, Guid.NewGuid().ToString() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await RevisarAsync(m, publica, inexistente)).Estado);
            var r = await FacturarAsync(m, publica, inexistente, 1);
            Assert.True(r.Estado == HttpStatusCode.NotFound, r.Texto);
        }

        var revisadaSinDatos = await RevisarAsync(m, publica, sinDatos);
        Assert.Contains("BR-FIS-001", Impedimentos(revisadaSinDatos));
        var facturadaSinDatos = await FacturarAsync(m, publica, sinDatos, 1);
        Assert.True(facturadaSinDatos.Estado == HttpStatusCode.UnprocessableEntity, facturadaSinDatos.Texto);
        Assert.Equal("BR-FIS-001", facturadaSinDatos.Codigo);
        Assert.Equal(0, await e.ContarAsync("fis_comprobante"));

        // Nombrar al propio cliente en la venta nominal sigue valiendo.
        var propia = await FacturarAsync(m, nominal, m.Cliente, 1);
        Assert.True(propia.Estado == HttpStatusCode.Created, propia.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_002_dos_receptores_a_la_vez_para_la_misma_venta_dejan_un_solo_comprobante()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var elegido = await ReceptorAsync(m, "Receptor Elegido Ficticio", RfcElegido, version: 1);
        var otro = await ReceptorAsync(m, "Otro Receptor Ficticio", RfcOtro, version: 1);
        var venta = await VentaAlPublicoAsync(m);

        var respuestas = await Task.WhenAll(FacturarAsync(m, venta, elegido, 1), FacturarAsync(m, venta, otro, 1));

        _ = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        var perdio = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Conflict);
        Assert.Equal("BR-FIS-002", perdio.Codigo);
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante"));
    }

    [Fact(Timeout = 300_000)]
    public async Task F15_sustituir_conserva_el_receptor_del_original_si_no_se_pide_otro_y_cambia_al_pedido()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var elegido = await ReceptorAsync(m, "Receptor Elegido Ficticio", RfcElegido, version: 1);
        var otro = await ReceptorAsync(m, "Otro Receptor Ficticio", RfcOtro, version: 1);
        var quien = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        var venta = await VentaAlPublicoAsync(m);
        var original = Guid.CreateVersion7();
        var r = await FacturarAsync(m, venta, elegido, 1, original);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        async Task<RespuestaHttp> SustituirAsync(Guid de, Guid nuevo, string? receptor) =>
            await e.ConClaveAsync(
                HttpMethod.Post, $"{Comprobantes}/{de}/sustituir", quien,
                new { comprobanteId = nuevo, receptorTerceroId = receptor, usoCfdi = "G03", formaPago = "01", observaciones = "Corregida en la prueba", version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{de}')") },
                Guid.NewGuid().ToString());

        async Task TimbrarYCancelarAsync()
        {
            Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
            await e.EjecutarAsync("UPDATE fis_cola SET proximo_en = '2000-01-01' WHERE operacion = 'cancelar' AND estado = 'pendiente'");
            Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        }

        var primero = Guid.CreateVersion7();
        var sinPedir = await SustituirAsync(original, primero, null);
        Assert.True(sinPedir.Estado == HttpStatusCode.Created, sinPedir.Texto);
        Assert.Equal($"{elegido}|{RfcElegido}", await ReceptorGuardadoAsync(m, primero));
        await TimbrarYCancelarAsync();
        Assert.Equal("cancelado", await m.EstadoAsync(original));

        var segundo = Guid.CreateVersion7();
        var pidiendo = await SustituirAsync(primero, segundo, otro);
        Assert.True(pidiendo.Estado == HttpStatusCode.Created, pidiendo.Texto);
        Assert.Equal($"{otro}|{RfcOtro}", await ReceptorGuardadoAsync(m, segundo));
        await TimbrarYCancelarAsync();

        // En la venta nominal el sustituto tampoco admite otro receptor.
        var nominal = await m.ComprobanteAsync();
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        var ajenoALaVenta = await SustituirAsync(nominal, Guid.CreateVersion7(), elegido);
        Assert.True(ajenoALaVenta.Estado == HttpStatusCode.UnprocessableEntity, ajenoALaVenta.Texto);
        Assert.Equal("fis.receptor.no_es_el_cliente", ajenoALaVenta.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_la_devolucion_de_la_venta_al_publico_facturada_da_un_egreso_al_mismo_receptor()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        var correcciones = new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), motivo);
        var elegido = await ReceptorAsync(m, "Receptor Elegido Ficticio", RfcElegido, version: 1);
        var venta = await VentaAlPublicoAsync(m, 3m);
        var factura = Guid.CreateVersion7();
        var r = await FacturarAsync(m, venta, elegido, 1, factura);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        var linea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{venta}')");
        // El público no tiene saldo a favor: el dinero sale por caja. Se registra por el contrato de VEN, como lo hace POS.
        var comando = new RegistrarDevolucionComando(
            Guid.CreateVersion7(), Guid.Parse(venta), [new LineaADevolver(Guid.Parse(linea), 1m, DestinoDeDevolucion.Vendible, null)], ResolucionDeDevolucion.Reembolso, Guid.Parse(motivo), null, null,
            await correcciones.VersionAsync(venta), 116.00m, null);
        Task<Resultado<DevolucionRegistrada>> DevolverAsync(RegistrarDevolucionComando c) => e.EnProcesoAsync(cajero, s => s.GetRequiredService<IDevolucionDeVentas>().RegistrarAsync(c, CancellationToken.None));
        var pedida = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => DevolverAsync(comando));
        var solicitud = pedida.Solicitud.SolicitudId;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var devolucion = await DevolverAsync(comando with { AutorizacionIds = [solicitud] });
        Assert.True(devolucion.EsCorrecto, devolucion.Error?.Codigo);
        var vuelta = await e.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(false, CancellationToken.None));

        Assert.Equal(1, vuelta.Emitidas);
        var egreso = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'"));
        Assert.Equal($"{elegido}|{RfcElegido}", await ReceptorGuardadoAsync(m, egreso));
    }

    private const string RfcDeFilaVieja = "EEE010101EEA";

    private static object DatosDeReceptor() => new { rfc = RfcElegido, nombre = "Nombre Inventado", regimenFiscal = "601", codigoPostal = "06000" };

    /// <summary>La fila que pudo quedar guardada en el «público en general» antes de la corrección: solo se puede sembrar directo en la base.</summary>
    private static Task FilaViejaEnElPublicoAsync(MundoDeTimbrado m, string publico) =>
        m.E.EjecutarAsync(
            "INSERT INTO fis_receptor (id, empresa_id, tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, creado_en, version) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{publico}'), '{RfcDeFilaVieja}', 'FILA VIEJA FICTICIA', '601', '06000', UTC_TIMESTAMP(3), 5)");

    [Fact(Timeout = 300_000)]
    public async Task A_P3_guardar_datos_fiscales_en_el_publico_en_general_es_422_y_no_escribe_ni_deja_bitacora()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var publico = await PublicoAsync(m);
        var filas = await m.E.ContarAsync("fis_receptor");
        var bitacora = await m.E.ContarAsync("fis_bitacora");

        var alta = await m.E.ReemplazarAsync($"/api/v1/fis/receptores/{publico}", m.F.Admin, DatosDeReceptor());

        Assert.True(alta.Estado == HttpStatusCode.UnprocessableEntity, alta.Texto);
        Assert.Equal("fis.receptor.publico_en_general", alta.Codigo);
        Assert.Contains("BR-FIS-001", alta.Texto, StringComparison.Ordinal);
        Assert.Equal(filas, await m.E.ContarAsync("fis_receptor"));
        Assert.Equal(bitacora, await m.E.ContarAsync("fis_bitacora"));

        await FilaViejaEnElPublicoAsync(m, publico);
        var cambio = await m.E.ReemplazarAsync($"/api/v1/fis/receptores/{publico}", m.F.Admin, new { rfc = RfcElegido, nombre = "Nombre Inventado", regimenFiscal = "601", codigoPostal = "06000", version = 5 });

        Assert.True(cambio.Estado == HttpStatusCode.UnprocessableEntity, cambio.Texto);
        Assert.Equal("fis.receptor.publico_en_general", cambio.Codigo);
        Assert.Equal($"{RfcDeFilaVieja}|5", await m.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(rfc, '|', version) FROM fis_receptor WHERE tercero_id = UUID_TO_BIN('{publico}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task A_P3_BR_FIS_001_una_fila_vieja_del_publico_cuenta_como_sin_datos_al_revisar_facturar_y_sustituir_y_se_puede_buscar_sin_borrarla()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var publico = await PublicoAsync(m);
        await FilaViejaEnElPublicoAsync(m, publico);
        var elegido = await ReceptorAsync(m, "Receptor Elegido Ficticio", RfcElegido, version: 1);
        var quien = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        var venta = await VentaAlPublicoAsync(m);

        // Revisar: sin elegir y nombrando al propio público.
        foreach (var pedido in new[] { null, publico })
        {
            var revision = await RevisarAsync(m, venta, pedido);
            Assert.True(revision.Estado == HttpStatusCode.OK, revision.Texto);
            Assert.False(revision.Cuerpo.GetProperty("puedeFacturar").GetBoolean());
            Assert.Contains("BR-FIS-001", Impedimentos(revision));
            Assert.Equal(System.Text.Json.JsonValueKind.Null, revision.Cuerpo.GetProperty("receptor").ValueKind);
            Assert.DoesNotContain(RfcDeFilaVieja, revision.Texto, StringComparison.Ordinal);

            var facturar = await FacturarAsync(m, venta, pedido, 5);
            Assert.True(facturar.Estado == HttpStatusCode.UnprocessableEntity, facturar.Texto);
            Assert.Equal("BR-FIS-001", facturar.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("fis_comprobante"));

        // Un comprobante que quedó a nombre del público (anterior a la corrección): sustituirlo sin elegir receptor tampoco usa la fila.
        var original = Guid.CreateVersion7();
        var r = await FacturarAsync(m, venta, elegido, 1, original);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        await e.EjecutarAsync($"UPDATE fis_comprobante SET receptor_tercero_id = UUID_TO_BIN('{publico}') WHERE id = UUID_TO_BIN('{original}')");
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{original}')");
        var sustituto = await e.ConClaveAsync(
            HttpMethod.Post, $"{Comprobantes}/{original}/sustituir", quien, new { comprobanteId = Guid.CreateVersion7(), usoCfdi = "G03", formaPago = "01", observaciones = "Corrección ficticia", version },
            Guid.NewGuid().ToString());
        Assert.True(sustituto.Estado == HttpStatusCode.UnprocessableEntity, sustituto.Texto);
        Assert.Equal("BR-FIS-001", sustituto.Codigo);
        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));

        // Buscar sin borrar: la fila sigue, se lee por la ruta de siempre y sus comprobantes salen por tercero.
        var fila = await e.ObtenerAsync($"/api/v1/fis/receptores/{publico}", m.F.Admin);
        Assert.True(fila.Estado == HttpStatusCode.OK, fila.Texto);
        Assert.Equal(RfcDeFilaVieja, fila.Cuerpo.GetProperty("rfc").GetString());
        Assert.Equal(5, fila.Cuerpo.GetProperty("version").GetInt32());
        var suyos = await e.ObtenerAsync($"{Comprobantes}?terceroId={publico}", quien);
        Assert.True(suyos.Estado == HttpStatusCode.OK, suyos.Texto);
        Assert.Equal(original, Assert.Single(suyos.Cuerpo.GetProperty("datos").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(1, await e.ContarAsync("fis_receptor", $"tercero_id = UUID_TO_BIN('{publico}')"));
    }
}
