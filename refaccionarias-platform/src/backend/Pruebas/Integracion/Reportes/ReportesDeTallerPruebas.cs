using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Taller;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-581 (REP OC-32; SPEC-TAL-005 §5.2 y PA-4, PA-5; US-REP-005, CP-REP-54; BR-REP-001, BR-CORE-001 y BR-CORE-003): <c>GET /rep/taller</c> con un conjunto conocido y cifras escritas a mano
/// (literales propios, L4). Datos ficticios. Hoy es el 15 de junio de 2030 en la sucursal (America/Mexico_City).
/// </summary>
public sealed class ReportesDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/rep/taller";

    private static readonly Guid Principal = EscenarioDeSesion.SucursalId;
    private static readonly Guid Otra = EscenarioDeSesion.OtraSucursalId;

    private const string UnUsuario = "(SELECT id FROM core_usuario ORDER BY id LIMIT 1)";

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private async Task<EscenarioDeSesion> CrearAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EjecutarAsync("UPDATE core_sucursal SET zona_horaria = 'America/Mexico_City'");
        e.Reloj.Ahora = new DateTimeOffset(2030, 6, 15, 18, 0, 0, TimeSpan.Zero);
        return e;
    }

    private static async Task<Guid> OrdenAsync(EscenarioDeSesion e, int folio, string estado, Guid? sucursal = null, string? promesa = null)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, fecha_prometida, entregada_en, cancelada_en, motivo_cancelacion, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? Principal)}, 'S', {folio}, 'S{folio}', '{estado}', UTC_TIMESTAMP(3), {B(Guid.NewGuid())}, 'Cliente {folio}', {B(Guid.NewGuid())}, "
            + $"{B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {UnUsuario}, {(promesa is null ? "NULL" : $"'{promesa}'")}, "
            + $"{(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "'Ficticio'" : "NULL")}, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task LlegadaAsync(EscenarioDeSesion e, Guid orden, int numero, string estado, string momento, Guid? sucursal = null) =>
        e.EjecutarAsync(
            "INSERT INTO tal_orden_evento (id, empresa_id, sucursal_id, orden_id, numero, accion, estado_nuevo, detalle, momento) VALUES ("
            + $"{B(Guid.NewGuid())}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? Principal)}, {B(orden)}, {numero}, 'cambio', '{estado}', NULL, '{momento}')");

    private static Task VersionAsync(EscenarioDeSesion e, Guid orden, string enviado, decimal total, string moneda = "USD", Guid? sucursal = null) =>
        e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, "
            + "enviado_por, creado_en) VALUES ("
            + $"{B(Guid.NewGuid())}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? Principal)}, {B(orden)}, 1, 0, 'enviado', '2030-07-01', '{moneda}', 1, "
            + $"{total.ToString(CultureInfo.InvariantCulture)}, REPEAT('a', 64), '{enviado}', {UnUsuario}, UTC_TIMESTAMP(3))");

    /// <summary>
    /// Sucursal principal: 2 recibidas, 1 en espera, 2 presupuestadas (una con presupuesto en otra moneda según el parámetro), 1 entregada, 1 cancelada; en junio, 2 terminadas y 3 llegadas a lista con
    /// fecha (2 a tiempo). La otra sucursal tiene de todo lo mismo para que se note si se cuela.
    /// </summary>
    private static async Task SembrarAsync(EscenarioDeSesion e, string monedaDeLaSegunda = "USD")
    {
        _ = await OrdenAsync(e, 1, "recibida");
        _ = await OrdenAsync(e, 2, "recibida");
        _ = await OrdenAsync(e, 3, "en_espera_refaccion");
        var p1 = await OrdenAsync(e, 4, "presupuestada");
        await VersionAsync(e, p1, "2030-06-10 18:00:00", 2417.63m);
        var p2 = await OrdenAsync(e, 5, "presupuestada");
        await VersionAsync(e, p2, "2030-06-14 05:00:00", 318.29m, monedaDeLaSegunda); // 13 de junio local
        _ = await OrdenAsync(e, 6, "cancelada");

        var t1 = await OrdenAsync(e, 10, "entregada", promesa: "2030-06-20 18:00:00");
        await LlegadaAsync(e, t1, 1, "terminada", "2030-06-05 18:00:00");
        await LlegadaAsync(e, t1, 2, "lista_entrega", "2030-06-06 18:00:00");
        var t2 = await OrdenAsync(e, 11, "entregada", promesa: "2030-06-20 18:00:00");
        await LlegadaAsync(e, t2, 1, "terminada", "2030-06-07 18:00:00");
        await LlegadaAsync(e, t2, 2, "lista_entrega", "2030-06-08 18:00:00");
        var tarde = await OrdenAsync(e, 12, "entregada", promesa: "2030-06-09 18:00:00");
        await LlegadaAsync(e, tarde, 1, "lista_entrega", "2030-06-11 18:00:00");

        var ajena = await OrdenAsync(e, 20, "presupuestada", sucursal: Otra, promesa: "2030-06-01 18:00:00");
        await VersionAsync(e, ajena, "2030-06-01 18:00:00", 9000.01m, sucursal: Otra);
        await LlegadaAsync(e, ajena, 1, "terminada", "2030-06-05 18:00:00", Otra);
        await LlegadaAsync(e, ajena, 2, "lista_entrega", "2030-06-06 18:00:00", Otra);
    }

    private static async Task<RespuestaHttp> PedirAsync(EscenarioDeSesion e, string token, string consulta = "")
    {
        var r = await e.ObtenerAsync(Ruta + consulta, token);
        return r;
    }

    private static JsonElement Cuerpo(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Estado + " " + r.Texto);
        return r.Cuerpo;
    }

    private static List<(string, int)> Abiertas(JsonElement c) =>
        [.. c.GetProperty("abiertas").EnumerateArray().Select(x => (x.GetProperty("estado").GetString()!, x.GetProperty("total").GetInt32()))];

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_54_los_cuatro_indicadores_de_la_sucursal_de_la_sesion_con_cifras_conocidas()
    {
        using var e = await CrearAsync();
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "rep-taller", "rep.taller.consultar", "tal.importe.consultar");
        await SembrarAsync(e);

        // La empresa y la sucursal que mande la petición se ignoran (BR-CORE-002).
        foreach (var consulta in new[] { "", $"?sucursalId={Otra}&empresaId={EscenarioDeSesion.OtraEmpresaId}" })
        {
            var c = Cuerpo(await PedirAsync(e, lector, consulta));

            Assert.Equal("2030-06-15", c.GetProperty("hoy").GetString());
            Assert.Equal(("2030-06-01", "2030-06-15"), (c.GetProperty("periodo").GetProperty("desde").GetString(), c.GetProperty("periodo").GetProperty("hasta").GetString()));
            Assert.Equal([("recibida", 2), ("presupuestada", 2), ("enEsperaRefaccion", 1)], Abiertas(c));
            Assert.Equal(2, c.GetProperty("terminadas").GetInt32());
            var p = c.GetProperty("pendientes");
            Assert.Equal((2, 2735.92m), (p.GetProperty("numero").GetInt32(), p.GetProperty("importe").GetDecimal()));
            Assert.Equal(
                [("S4 v1", "Cliente 4", 2417.63m, "USD", 5), ("S5 v1", "Cliente 5", 318.29m, "USD", 2)],
                p.GetProperty("elementos").EnumerateArray().Select(x => (x.GetProperty("folio").GetString()!, x.GetProperty("cliente").GetString()!, x.GetProperty("importe").GetDecimal(), x.GetProperty("moneda").GetString()!, x.GetProperty("dias").GetInt32())));
            var cumplimiento = c.GetProperty("cumplimiento");
            Assert.Equal((2, 3, 0.6667m), (cumplimiento.GetProperty("numerador").GetInt32(), cumplimiento.GetProperty("denominador").GetInt32(), cumplimiento.GetProperty("razon").GetDecimal()));
            Assert.Empty(c.GetProperty("avisos").EnumerateArray());
        }

        // El periodo pedido manda sobre los indicadores 2 y 12; los de al momento no cambian.
        var corto = Cuerpo(await PedirAsync(e, lector, "?desde=2030-06-07&hasta=2030-06-08"));
        Assert.Equal(1, corto.GetProperty("terminadas").GetInt32());
        Assert.Equal(1, corto.GetProperty("cumplimiento").GetProperty("denominador").GetInt32());
        Assert.Equal(2, corto.GetProperty("pendientes").GetProperty("numero").GetInt32());
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_CORE_003_sin_rep_taller_consultar_no_se_responde_y_sin_tal_importe_consultar_no_viaja_ningun_importe()
    {
        using var e = await CrearAsync();
        var sinPermiso = await EscenarioCatalogo.UsuarioAsync(e, "sin-rep", "tal.orden.consultar", "tal.importe.consultar", "rep.ventas.consultar");
        var sinImporte = await EscenarioCatalogo.UsuarioAsync(e, "sin-importe", "rep.taller.consultar");
        await SembrarAsync(e, "MXN");

        var negada = await PedirAsync(e, sinPermiso);
        Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Texto.Contains("core.permiso.denegado", StringComparison.Ordinal), negada.Texto);

        var r = await PedirAsync(e, sinImporte);
        var c = Cuerpo(r);
        Assert.Equal(2, c.GetProperty("pendientes").GetProperty("numero").GetInt32());
        Assert.False(c.GetProperty("pendientes").TryGetProperty("importe", out _), r.Texto);
        Assert.All(c.GetProperty("pendientes").GetProperty("elementos").EnumerateArray(), x =>
        {
            Assert.False(x.TryGetProperty("importe", out _));
            Assert.False(x.TryGetProperty("moneda", out _));
        });
        Assert.Empty(c.GetProperty("avisos").EnumerateArray());
        Assert.DoesNotContain("2417.63", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("318.29", r.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 280_000)]
    public async Task El_importe_no_suma_otra_moneda_y_lo_avisa_y_sin_denominador_la_razon_es_nula()
    {
        using var e = await CrearAsync();
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "rep-taller", "rep.taller.consultar", "tal.importe.consultar");

        // Sin una sola orden: todo en cero y la razón nula, no 0.
        var vacio = Cuerpo(await PedirAsync(e, lector));
        Assert.Empty(Abiertas(vacio));
        Assert.Equal((0, 0, 0m), (vacio.GetProperty("terminadas").GetInt32(), vacio.GetProperty("pendientes").GetProperty("numero").GetInt32(), vacio.GetProperty("pendientes").GetProperty("importe").GetDecimal()));
        Assert.Equal(JsonValueKind.Null, vacio.GetProperty("cumplimiento").GetProperty("razon").ValueKind);
        Assert.Equal(0, vacio.GetProperty("cumplimiento").GetProperty("denominador").GetInt32());

        await SembrarAsync(e, "MXN");
        var c = Cuerpo(await PedirAsync(e, lector));
        Assert.Equal((2, 2417.63m), (c.GetProperty("pendientes").GetProperty("numero").GetInt32(), c.GetProperty("pendientes").GetProperty("importe").GetDecimal()));
        var aviso = Assert.Single(c.GetProperty("avisos").EnumerateArray());
        Assert.Equal("rep.taller.otras_monedas", aviso.GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 280_000)]
    public async Task El_periodo_se_valida_y_sin_el_modulo_de_taller_el_panel_no_se_ofrece()
    {
        using var e = await CrearAsync();
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "rep-taller", "rep.taller.consultar");

        foreach (var (consulta, codigo) in new[]
        {
            ("?desde=2030-06-01", "rep.periodo.requerido"),
            ("?hasta=2030-06-01", "rep.periodo.requerido"),
            ("?desde=2030-06-10&hasta=2030-06-01", "rep.periodo.invertido"),
            ("?desde=2030-01-01&hasta=2030-06-15", "rep.periodo.excede_maximo"),
        })
        {
            var r = await PedirAsync(e, lector, consulta);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Texto.Contains(codigo, StringComparison.Ordinal), consulta + " " + r.Texto);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await PedirAsync(e, lector, "?desde=ayer&hasta=2030-06-01")).Estado);

        await ModulosApagados.DeshabilitarAsync(e, "tal");
        var apagado = await PedirAsync(e, lector);
        Assert.True(apagado.Estado == HttpStatusCode.Forbidden && apagado.Texto.Contains("core.modulo.deshabilitado", StringComparison.Ordinal), apagado.Texto);
    }
}
