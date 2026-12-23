using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Transversales;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Taller.Contratos;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-803 (REP-002 indicadores 7 y 8, <c>taller-7</c> y <c>taller-8</c>; SPEC-REP-002 §5.3; DEC-160, DEC-161, BR-CORE-001, BR-CORE-003): ingresos por mano de obra (líneas de servicio) y por refacciones (líneas
/// de producto) de los documentos nacidos de órdenes. Los documentos se crean por <see cref="IDocumentosPorOrigen"/> como lo hace TAL; las cifras van escritas a mano (literales propios, L4) con decimales
/// distintivos. Hoy es el 15 de junio de 2030 en la sucursal (America/Mexico_City). Datos ficticios.
/// </summary>
public sealed class IngresosDelTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Orden = "tal.orden";
    private const string Otro = "otro.modulo";
    private const string Mano = "/api/v1/rep/taller-7";
    private const string Piezas = "/api/v1/rep/taller-8";
    private const string Junio = "?desde=2030-06-01&hasta=2030-06-15";

    private static readonly ImpuestoFirme[] Iva = [new("IVA16", "IVA 16 %", 16m)];

    private sealed record Mundo(MundoDeCorrecciones M, string Refaccion, string Servicio, string Cliente, CopiaFirme Firme, string Lector, string SinImporte, string SinPermiso);

    private async Task<Mundo> CrearAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await m.E.EjecutarAsync("UPDATE core_sucursal SET zona_horaria = 'America/Mexico_City'");
        var refaccion = await m.E.ProductoAsync(m.T, "ING-R", 116m, existencia: 5m, costo: 47.31m);
        var servicio = await m.E.ProductoAsync(m.T, "ING-S", 80m, tipo: "servicio");
        var cliente = await m.E.ClienteAsync(m.T, "Cliente Ficticio de Ingresos");
        // Los tokens vencen con el reloj: al llevarlo a 2030 se vuelve a entrar con cada usuario del escenario.
        m.E.Reloj.Ahora = new DateTimeOffset(2030, 6, 15, 18, 0, 0, TimeSpan.Zero);
        m = m with
        {
            T = m.T with { Admin = await m.E.TokenDeAsync("admin"), Supervisor = await m.E.TokenDeAsync("supervisor") },
            Cajero = await m.E.TokenDeAsync("cajero"),
            Gerente = await m.E.TokenDeAsync("gerente"),
            AdminFin = await m.E.TokenDeAsync("adminfin"),
        };
        var lector = await EscenarioCatalogo.UsuarioAsync(m.E, "ing-lector", "rep.taller.consultar", "tal.importe.consultar", "rep.ventas.consultar");
        var sinImporte = await EscenarioCatalogo.UsuarioAsync(m.E, "ing-sin-importe", "rep.taller.consultar");
        var sinPermiso = await EscenarioCatalogo.UsuarioAsync(m.E, "ing-sin-rep", "tal.importe.consultar", "rep.ventas.consultar");
        return new Mundo(m, refaccion, servicio, cliente, new CopiaFirme(Guid.Parse(m.T.Lista), 116m, null, "ninguno", 0m, true, Iva), lector, sinImporte, sinPermiso);
    }

    private static Guid LineaDeOrigen(Guid origen, int n) => new(origen.ToByteArray()[..12].Concat(BitConverter.GetBytes(n)).ToArray());

    /// <summary>Una refacción de 116.00 con impuesto (base 100.00) y un servicio de <paramref name="servicio"/> sin impuesto; el total es 116.00 + servicio × 1.16.</summary>
    private static async Task<Guid> DocumentoAsync(Mundo w, string tipo, decimal servicio, string creado, decimal? cantidadRefaccion = null)
    {
        var origen = Guid.CreateVersion7();
        var total = Math.Round((116m * (cantidadRefaccion ?? 1m)) + (servicio * 1.16m), 2, MidpointRounding.AwayFromZero);
        var comando = new CrearDocumentoPorOrigenComando(
            Guid.CreateVersion7(), Guid.Parse(w.Cliente), new OrigenDeDocumento(tipo, origen), ClaseDeDocumento.Principal,
            [
                new LineaPorOrigen(Guid.CreateVersion7(), Guid.Parse(w.Refaccion), null, cantidadRefaccion ?? 1m, 116m, null, true, LineaDeOrigen(origen, 1), w.Firme, 73.17m),
                new LineaPorOrigen(Guid.CreateVersion7(), Guid.Parse(w.Servicio), "Mano de obra ficticia", 1m, servicio, null, false, LineaDeOrigen(origen, 2)),
            ],
            null, total, $"{tipo}:{origen}:principal");
        var r = await w.M.E.EnProcesoAsync(w.M.Cajero, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(comando, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        var id = r.Valor.DocumentoId;
        await w.M.E.EjecutarAsync($"UPDATE ven_documento SET creado_en = '{creado}' WHERE id = UUID_TO_BIN('{id}')");
        return id;
    }

    private static async Task CancelarAsync(Mundo w, Guid documento, string dia)
    {
        var r = await w.M.CancelarAutorizadaAsync(documento.ToString());
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        await w.M.E.EjecutarAsync($"UPDATE ven_cancelacion SET creado_en = '{dia}' WHERE documento_id = UUID_TO_BIN('{documento}')");
    }

    /// <summary>Devuelve la línea de servicio completa y fecha la devolución en <paramref name="dia"/>.</summary>
    private static async Task DevolverServicioAsync(Mundo w, Guid documento, string dia)
    {
        var linea = await w.M.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}') AND tipo_concepto = 'servicio'");
        await w.M.CobrarAsync(documento.ToString(), await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')"));
        var r = await w.M.DevolverAutorizadaAsync(documento.ToString(), [EscenarioCorrecciones.Linea(linea, 1m, destino: null)]);
        Assert.True(r.Estado == HttpStatusCode.Created || r.Estado == HttpStatusCode.OK, r.Texto);
        await w.M.E.EjecutarAsync($"UPDATE ven_devolucion SET creado_en = '{dia}' WHERE documento_id = UUID_TO_BIN('{documento}')");
    }

    private static async Task<JsonElement> PedirAsync(Mundo w, string ruta, string consulta, string? token = null)
    {
        var r = await w.M.E.ObtenerAsync(ruta + consulta, token ?? w.Lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Estado + " " + r.Texto);
        return r.Cuerpo;
    }

    private static (decimal Importe, int Documentos) Cifras(JsonElement c)
    {
        var t = c.GetProperty("totales");
        var fila = Assert.Single(c.GetProperty("datos").EnumerateArray());
        Assert.Equal(t.GetProperty("importe").GetDecimal(), fila.GetProperty("importe").GetDecimal());
        return (t.GetProperty("importe").GetDecimal(), t.GetProperty("documentos").GetInt32());
    }

    private static async Task<(decimal, int)> ManoAsync(Mundo w, string consulta) => Cifras(await PedirAsync(w, Mano, consulta));

    private static async Task<(decimal, int)> PiezasAsync(Mundo w, string consulta) => Cifras(await PedirAsync(w, Piezas, consulta));

    [Fact(Timeout = 300_000)]
    public async Task IT803_1_mano_de_obra_suma_solo_lineas_de_servicio_de_documentos_de_orden()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        Assert.Equal((0m, 0), await ManoAsync(w, Junio));

        _ = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");
        _ = await DocumentoAsync(w, Orden, 241.03m, "2030-06-11 18:00:00");
        _ = await DocumentoAsync(w, Otro, 777.77m, "2030-06-12 18:00:00"); // de mostrador u otro origen: no cuenta

        Assert.Equal((574.20m, 2), await ManoAsync(w, Junio));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_2_refacciones_suma_solo_lineas_de_producto_de_documentos_de_orden()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        _ = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");
        _ = await DocumentoAsync(w, Orden, 241.03m, "2030-06-11 18:00:00", cantidadRefaccion: 2m);
        _ = await DocumentoAsync(w, Otro, 777.77m, "2030-06-12 18:00:00", cantidadRefaccion: 3m);

        // Base de la refacción: 100.00 por pieza sin el impuesto de 16 %.
        Assert.Equal((300.00m, 2), await PiezasAsync(w, Junio));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_3_devolucion_de_otro_mes_resta_en_su_mes_y_no_en_el_de_la_venta()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        var doc = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");
        await DevolverServicioAsync(w, doc, "2030-07-05 18:00:00");

        Assert.Equal((333.17m, 1), await ManoAsync(w, Junio));
        Assert.Equal((100.00m, 1), await PiezasAsync(w, Junio));
        var julio = "?desde=2030-07-01&hasta=2030-07-15";
        Assert.Equal((-333.17m, 0), await ManoAsync(w, julio));
        Assert.Equal((0m, 0), await PiezasAsync(w, julio));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_4_documento_cancelado_otro_dia_resta_el_dia_de_la_cancelacion()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        var doc = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");
        _ = await DocumentoAsync(w, Orden, 241.03m, "2030-06-10 19:00:00");
        await CancelarAsync(w, doc, "2030-06-20 18:00:00");

        Assert.Equal((574.20m, 2), await ManoAsync(w, "?desde=2030-06-01&hasta=2030-06-15"));
        Assert.Equal((200.00m, 2), await PiezasAsync(w, "?desde=2030-06-01&hasta=2030-06-15"));
        var despues = "?desde=2030-06-16&hasta=2030-06-30";
        Assert.Equal((-333.17m, 0), await ManoAsync(w, despues));
        Assert.Equal((-100.00m, 0), await PiezasAsync(w, despues));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_5_otra_empresa_y_otra_sucursal_no_cuentan()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        _ = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");
        var deOtraSucursal = await DocumentoAsync(w, Orden, 241.03m, "2030-06-10 18:00:00");
        var deOtraEmpresa = await DocumentoAsync(w, Orden, 119.11m, "2030-06-10 18:00:00");
        await w.M.E.EjecutarAsync($"UPDATE ven_documento SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{deOtraSucursal}')");
        await w.M.E.EjecutarAsync($"UPDATE ven_documento SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{deOtraEmpresa}')");

        // Por la ruta: la empresa y la sucursal que mande la petición se ignoran.
        var consulta = Junio + $"&sucursalId={EscenarioDeSesion.OtraSucursalId}&empresaId={EscenarioDeSesion.OtraEmpresaId}";
        Assert.Equal((333.17m, 1), await ManoAsync(w, consulta));
        Assert.Equal((100.00m, 1), await PiezasAsync(w, consulta));

        // Por el contrato: solo lo del alcance.
        var ingresos = await w.M.E.EnOperacionAsync(async s =>
        {
            var periodo = await s.GetRequiredService<IPeriodosDeReporte>().ResolverAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, new(2030, 6, 1), new(2030, 6, 15), CancellationToken.None);
            var propia = await s.GetRequiredService<IConsultasTaller>().IngresosAsync(new AlcanceDeReporte(EscenarioDeSesion.EmpresaId, [EscenarioDeSesion.SucursalId], null, false), periodo, CancellationToken.None);
            var ajena = await s.GetRequiredService<IConsultasTaller>().IngresosAsync(new AlcanceDeReporte(EscenarioDeSesion.EmpresaId, [EscenarioDeSesion.OtraSucursalId], null, false), periodo, CancellationToken.None);
            return (propia, ajena);
        });
        Assert.Equal(new IngresosDelTaller(333.17m, 1, 100.00m, 1), ingresos.propia);
        Assert.Equal(new IngresosDelTaller(241.03m, 1, 100.00m, 1), ingresos.ajena);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_6_sin_rep_taller_consultar_403_y_sin_tal_importe_consultar_sin_importe()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        _ = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");

        foreach (var ruta in new[] { Mano, Piezas })
        {
            var negada = await w.M.E.ObtenerAsync(ruta + Junio, w.SinPermiso);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Texto.Contains("core.permiso.denegado", StringComparison.Ordinal), negada.Texto);

            var r = await w.M.E.ObtenerAsync(ruta + Junio, w.SinImporte);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            var fila = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
            Assert.Equal(1, fila.GetProperty("documentos").GetInt32());
            Assert.False(fila.TryGetProperty("importe", out _), r.Texto);
            Assert.False(r.Cuerpo.GetProperty("totales").TryGetProperty("importe", out _), r.Texto);
            Assert.DoesNotContain("importe", string.Join(",", r.Cuerpo.GetProperty("columnas").EnumerateArray().Select(c => c.GetProperty("clave").GetString())), StringComparison.Ordinal);
            Assert.DoesNotContain("333.17", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("100.00", r.Texto, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_7_sin_modulo_tal_403_modulo_deshabilitado_y_no_aparece_en_GET_rep()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        async Task<List<string>> ClavesAsync() =>
            [.. (await PedirAsync(w, "/api/v1/rep", string.Empty)).GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("reporte").GetString()!)];

        var antes = await ClavesAsync();
        Assert.Contains("taller-7", antes);
        Assert.Contains("taller-8", antes);

        await ModulosApagados.DeshabilitarAsync(w.M.E, "tal");
        foreach (var ruta in new[] { Mano, Piezas })
        {
            var r = await w.M.E.ObtenerAsync(ruta + Junio, w.Lector);
            Assert.True(r.Estado == HttpStatusCode.Forbidden && r.Texto.Contains("core.modulo.deshabilitado", StringComparison.Ordinal), r.Texto);
        }

        var despues = await ClavesAsync();
        Assert.DoesNotContain("taller-7", despues);
        Assert.DoesNotContain("taller-8", despues);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_8_sin_periodo_422_y_periodo_sin_ventas_da_cero_no_null()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        _ = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");

        foreach (var ruta in new[] { Mano, Piezas })
        {
            foreach (var consulta in new[] { string.Empty, "?desde=2030-06-01", "?hasta=2030-06-01" })
            {
                var r = await w.M.E.ObtenerAsync(ruta + consulta, w.Lector);
                Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Texto.Contains("rep.periodo.requerido", StringComparison.Ordinal), consulta + " " + r.Texto);
            }
        }

        var vacio = await PedirAsync(w, Mano, "?desde=2030-05-01&hasta=2030-05-15");
        var fila = Assert.Single(vacio.GetProperty("datos").EnumerateArray());
        Assert.Equal(JsonValueKind.Number, fila.GetProperty("importe").ValueKind);
        Assert.Equal((0m, 0), (fila.GetProperty("importe").GetDecimal(), fila.GetProperty("documentos").GetInt32()));
        Assert.Equal((0m, 0), await PiezasAsync(w, "?desde=2030-05-01&hasta=2030-05-15"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT803_9_la_venta_neta_de_mano_de_obra_mas_refacciones_cuadra_con_el_reporte_ventas_filtrado_a_esos_documentos()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        var primero = await DocumentoAsync(w, Orden, 333.17m, "2030-06-10 18:00:00");
        _ = await DocumentoAsync(w, Orden, 241.03m, "2030-06-11 18:00:00", cantidadRefaccion: 2m);
        var devuelto = await DocumentoAsync(w, Orden, 119.11m, "2030-06-12 18:00:00");
        await DevolverServicioAsync(w, devuelto, "2030-06-13 18:00:00");
        await CancelarAsync(w, primero, "2030-06-14 18:00:00");

        // Solo hay documentos de orden: el reporte de ventas del mismo periodo es el de «esos documentos».
        var ventas = await PedirAsync(w, "/api/v1/rep/ventas", Junio);
        var sinImpuesto = ventas.GetProperty("totales").GetProperty("ventaNetaSinImpuesto").GetDecimal();
        var (mano, _) = await ManoAsync(w, Junio);
        var (piezas, _) = await PiezasAsync(w, Junio);
        Assert.Equal(sinImpuesto, mano + piezas);
        Assert.Equal((241.03m, 300.00m), (mano, piezas)); // la devolución y la cancelación restan en su día, dentro del mismo periodo
    }
}
