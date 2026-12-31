using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Taller.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-578 (OC-30; SPEC-TAL-005 §5.2, PA-4, PA-5, P6 y P7; US-REP-005, CP-REP-54): los cuatro indicadores del taller por <c>IConsultasTaller</c>, sin sesión, con un conjunto conocido de órdenes.
/// Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed class IndicadoresDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private const string UnUsuario = "(SELECT id FROM core_usuario ORDER BY id LIMIT 1)";

    private static readonly Guid Principal = EscenarioDeSesion.SucursalId;
    private static readonly Guid Otra = EscenarioDeSesion.OtraSucursalId;

    private static AlcanceDeReporte Alcance(Guid? solo = null, params Guid[] sucursales) => new(EscenarioDeSesion.EmpresaId, sucursales.Length == 0 ? [Principal] : sucursales, solo, false);

    private static AlcanceDeReporte DeOtraEmpresa() => new(Guid.NewGuid(), [Principal], null, false);

    private static Task<T> ConsultarAsync<T>(EscenarioDeSesion e, Func<IConsultasTaller, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetRequiredService<IConsultasTaller>()));

    private static Task<PeriodoDeReporte> JunioAsync(EscenarioDeSesion e) => e.EnOperacionAsync(s => s.GetRequiredService<IPeriodosDeReporte>()
        .ResolverAsync(EscenarioDeSesion.EmpresaId, Principal, new DateOnly(2030, 6, 1), new DateOnly(2030, 6, 30), CancellationToken.None));

    private static Task<CumplimientoDeFechas> CumplimientoAsync(EscenarioDeSesion e, PeriodoDeReporte junio, AlcanceDeReporte alcance) =>
        ConsultarAsync(e, c => c.CumplimientoDeFechasAsync(alcance, junio, CancellationToken.None));

    private static async Task<Guid> OrdenAsync(EscenarioDeSesion e, int folio, string estado, Guid? sucursal = null, Guid? asesor = null, string? promesa = null)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, fecha_prometida, entregada_en, cancelada_en, motivo_cancelacion, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? Principal)}, 'S', {folio}, 'S{folio}', '{estado}', UTC_TIMESTAMP(3), {B(Guid.NewGuid())}, 'Cliente {folio}', {B(Guid.NewGuid())}, "
            + $"{B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {(asesor is { } a ? B(a) : UnUsuario)}, {(promesa is null ? "NULL" : $"'{promesa}'")}, "
            + $"{(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "'Ficticio'" : "NULL")}, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task RenglonAsync(EscenarioDeSesion e, Guid orden, int numero, string? estado, string momento, Guid? sucursal = null, string accion = "cambio", string? detalle = null, Guid? empresa = null) =>
        e.EjecutarAsync(
            "INSERT INTO tal_orden_evento (id, empresa_id, sucursal_id, orden_id, numero, accion, estado_nuevo, detalle, momento) VALUES ("
            + $"{B(Guid.NewGuid())}, {B(empresa ?? EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? Principal)}, {B(orden)}, {numero}, '{accion}', {(estado is null ? "NULL" : $"'{estado}'")}, "
            + $"{(detalle is null ? "NULL" : $"'{detalle}'")}, '{momento}')");

    private static async Task<Guid> VersionAsync(EscenarioDeSesion e, Guid orden, int numero, string estado, string? enviado, decimal total, bool complementario = false, Guid? sucursal = null)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, "
            + "enviado_por, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? Principal)}, {B(orden)}, {numero}, {(complementario ? 1 : 0)}, '{estado}', {(enviado is null ? "NULL" : "'2030-01-01'")}, 'MXN', 1, "
            + $"{total.ToString(CultureInfo.InvariantCulture)}, {(enviado is null ? "NULL" : "REPEAT('a', 64)")}, {(enviado is null ? "NULL" : $"'{enviado}'")}, "
            + $"{(enviado is null ? "NULL" : UnUsuario)}, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task ZonaAsync(EscenarioDeSesion e, string zona) => e.EjecutarAsync($"UPDATE core_sucursal SET zona_horaria = '{zona}'");

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_54_PA_4_PA_5_indicadores_1_y_2_con_un_conjunto_conocido()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await ZonaAsync(e, "America/Mexico_City");
        var otro = (await e.CrearUsuarioConRolAsync("otro-s", ["tal.orden.consultar"])).Item1.Id;
        var asesor = (await e.CrearUsuarioConRolAsync("propio-s", ["tal.orden.consultar"])).Item1.Id;
        var junio = await JunioAsync(e);

        _ = await OrdenAsync(e, 1, "recibida", asesor: otro);
        _ = await OrdenAsync(e, 2, "en_espera_refaccion", asesor: asesor);
        _ = await OrdenAsync(e, 3, "en_espera_refaccion", asesor: otro);
        _ = await OrdenAsync(e, 4, "entregada", asesor: otro);
        _ = await OrdenAsync(e, 5, "cancelada", asesor: otro);
        _ = await OrdenAsync(e, 6, "recibida", sucursal: Otra, asesor: otro);

        Assert.Equal([new("recibida", 1), new("enEsperaRefaccion", 2)], await ConsultarAsync(e, c => c.OrdenesAbiertasAsync(Alcance(), CancellationToken.None)));
        Assert.Equal([new("enEsperaRefaccion", 1)], await ConsultarAsync(e, c => c.OrdenesAbiertasAsync(Alcance(asesor), CancellationToken.None)));
        Assert.Equal([new("recibida", 2), new("enEsperaRefaccion", 2)], await ConsultarAsync(e, c => c.OrdenesAbiertasAsync(Alcance(null, Principal, Otra), CancellationToken.None)));
        Assert.Empty(await ConsultarAsync(e, c => c.OrdenesAbiertasAsync(DeOtraEmpresa(), CancellationToken.None)));

        // Terminadas (P6). Junio local de México (UTC-6) va del 01 06:00 al 01 de julio 06:00 en UTC.
        var vuelve = await OrdenAsync(e, 10, "lista_entrega", asesor: asesor);
        await RenglonAsync(e, vuelve, 1, "terminada", "2030-06-05 18:00:00");
        await RenglonAsync(e, vuelve, 2, "lista_entrega", "2030-06-05 18:00:00");
        await RenglonAsync(e, vuelve, 3, "terminada", "2030-06-06 18:00:00"); // fila 17: no cuenta otra vez
        var deMayo = await OrdenAsync(e, 11, "entregada", asesor: otro);
        await RenglonAsync(e, deMayo, 1, "terminada", "2030-06-01 05:59:59"); // 31 de mayo local
        await RenglonAsync(e, deMayo, 2, "terminada", "2030-06-07 18:00:00"); // ya contó en mayo
        var alBorde = await OrdenAsync(e, 12, "terminada", asesor: otro);
        await RenglonAsync(e, alBorde, 1, "terminada", "2030-07-01 05:59:59"); // 30 de junio local
        var deJulio = await OrdenAsync(e, 13, "terminada", asesor: otro);
        await RenglonAsync(e, deJulio, 1, "terminada", "2030-07-01 06:00:00");
        var ajena = await OrdenAsync(e, 14, "terminada", sucursal: Otra, asesor: otro);
        await RenglonAsync(e, ajena, 1, "terminada", "2030-06-10 18:00:00", sucursal: Otra);

        Assert.Equal(2, await ConsultarAsync(e, c => c.OrdenesTerminadasAsync(Alcance(), junio, CancellationToken.None)));
        Assert.Equal(1, await ConsultarAsync(e, c => c.OrdenesTerminadasAsync(Alcance(asesor), junio, CancellationToken.None)));
        Assert.Equal(3, await ConsultarAsync(e, c => c.OrdenesTerminadasAsync(Alcance(null, Principal, Otra), junio, CancellationToken.None)));
        Assert.Equal(0, await ConsultarAsync(e, c => c.OrdenesTerminadasAsync(new AlcanceDeReporte(EscenarioDeSesion.EmpresaId, [], null, false), junio, CancellationToken.None)));
        Assert.Equal(0, await ConsultarAsync(e, c => c.OrdenesTerminadasAsync(DeOtraEmpresa(), junio, CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_54_PA_5_indicador_10_un_renglon_por_version_pendiente_con_dias_e_importes()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await ZonaAsync(e, "America/Mexico_City");
        _ = await e.CrearUsuarioConRolAsync("alguien-s", ["tal.orden.consultar"]); // asesor de las órdenes sembradas
        e.Reloj.Ahora = new DateTimeOffset(2030, 6, 15, 3, 0, 0, TimeSpan.Zero); // 14 de junio local

        var o1 = await OrdenAsync(e, 1, "presupuestada");
        _ = await VersionAsync(e, o1, 1, "reemplazado", "2030-06-01 18:00:00", 500m);
        _ = await VersionAsync(e, o1, 2, "enviado", "2030-06-10 18:00:00", 1000.10m);
        var o2 = await OrdenAsync(e, 2, "en_proceso");
        _ = await VersionAsync(e, o2, 1, "autorizado", "2030-06-01 18:00:00", 700m);
        _ = await VersionAsync(e, o2, 2, "enviado", "2030-06-14 05:00:00", 200.25m, complementario: true); // 13 de junio local
        var o3 = await OrdenAsync(e, 3, "presupuestada");
        _ = await VersionAsync(e, o3, 1, "borrador", null, 900m);
        var o4 = await OrdenAsync(e, 4, "cancelada");
        _ = await VersionAsync(e, o4, 1, "enviado", "2030-06-10 18:00:00", 900m, complementario: true);
        var o5 = await OrdenAsync(e, 5, "presupuestada", sucursal: Otra);
        _ = await VersionAsync(e, o5, 1, "enviado", "2030-06-12 18:00:00", 900m, sucursal: Otra);
        var o6 = await OrdenAsync(e, 6, "rechazada");
        _ = await VersionAsync(e, o6, 1, "rechazado", "2030-06-10 18:00:00", 900m);

        var p = await ConsultarAsync(e, c => c.PendientesDeAutorizacionAsync(Alcance(), CancellationToken.None));
        Assert.Equal((2, 1200.35m), (p.Numero, p.Importe));
        Assert.Equal(
            [("S1 v2", "Cliente 1", 1000.10m, "MXN", 4), ("S2 v2", "Cliente 2", 200.25m, "MXN", 1)],
            p.Elementos.Select(x => (x.Folio, x.Cliente, x.Importe, x.Moneda, x.Dias)));
        Assert.Equal((o1, Principal, new DateTimeOffset(2030, 6, 10, 18, 0, 0, TimeSpan.Zero)), (p.Elementos[0].OrdenId, p.Elementos[0].SucursalId, p.Elementos[0].EnviadoEn));

        var ambas = await ConsultarAsync(e, c => c.PendientesDeAutorizacionAsync(Alcance(null, Principal, Otra), CancellationToken.None));
        Assert.Equal((3, 2100.35m), (ambas.Numero, ambas.Importe));
        var nada = await ConsultarAsync(e, c => c.PendientesDeAutorizacionAsync(Alcance(Guid.NewGuid()), CancellationToken.None));
        Assert.Equal((0, 0m, 0), (nada.Numero, nada.Importe, nada.Elementos.Count));
        var ajenas = await ConsultarAsync(e, c => c.PendientesDeAutorizacionAsync(DeOtraEmpresa(), CancellationToken.None));
        Assert.Equal((0, 0m, 0), (ajenas.Numero, ajenas.Importe, ajenas.Elementos.Count));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_54_P7_cumplimiento_por_primera_llegada_y_fecha_local_y_nulo_sin_denominador()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await ZonaAsync(e, "America/Mexico_City");
        _ = await e.CrearUsuarioConRolAsync("alguien-s", ["tal.orden.consultar"]); // asesor de las órdenes sembradas
        var junio = await JunioAsync(e);

        Assert.Equal(new CumplimientoDeFechas(0, 0, null), await CumplimientoAsync(e, junio, Alcance()));
        var sinPromesa = await OrdenAsync(e, 1, "lista_entrega");
        await RenglonAsync(e, sinPromesa, 1, "lista_entrega", "2030-06-10 18:00:00");
        Assert.Equal(new CumplimientoDeFechas(0, 0, null), await CumplimientoAsync(e, junio, Alcance()));

        // A tiempo por fecha local: llega el 10 a las 03:00 UTC (9 local) y se prometió el 9.
        var justa = await OrdenAsync(e, 2, "lista_entrega", promesa: "2030-06-09 23:00:00");
        await RenglonAsync(e, justa, 1, "lista_entrega", "2030-06-10 03:00:00");

        // Primera llegada tarde y segunda (fila 17) también: cuenta una vez, por la primera.
        var repetida = await OrdenAsync(e, 3, "lista_entrega", promesa: "2030-06-20 18:00:00");
        await RenglonAsync(e, repetida, 1, "lista_entrega", "2030-06-11 18:00:00");
        await RenglonAsync(e, repetida, 2, "terminada", "2030-06-25 18:00:00");
        await RenglonAsync(e, repetida, 3, "lista_entrega", "2030-06-26 18:00:00");

        // Primera llegada en mayo: su segunda llegada en junio no cuenta.
        var deMayo = await OrdenAsync(e, 4, "lista_entrega", promesa: "2030-06-01 18:00:00");
        await RenglonAsync(e, deMayo, 1, "lista_entrega", "2030-05-20 18:00:00");
        await RenglonAsync(e, deMayo, 2, "lista_entrega", "2030-06-26 18:00:00");

        var tarde = await OrdenAsync(e, 5, "lista_entrega", promesa: "2030-06-11 18:00:00");
        await RenglonAsync(e, tarde, 1, "lista_entrega", "2030-06-12 18:00:00");
        var ajena = await OrdenAsync(e, 6, "lista_entrega", sucursal: Otra, promesa: "2030-06-30 18:00:00");
        await RenglonAsync(e, ajena, 1, "lista_entrega", "2030-06-12 18:00:00", sucursal: Otra);

        Assert.Equal(new CumplimientoDeFechas(2, 3, 2m / 3), await CumplimientoAsync(e, junio, Alcance()));
        Assert.Equal(new CumplimientoDeFechas(3, 4, 0.75m), await CumplimientoAsync(e, junio, Alcance(null, Principal, Otra)));
        Assert.Equal(new CumplimientoDeFechas(0, 0, null), await CumplimientoAsync(e, junio, DeOtraEmpresa()));

        // Un cambio de promesa de otra empresa colgado de la orden tardía no le mueve la fecha vigente.
        var empresaAjena = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) "
            + $"SELECT {B(empresaAjena)}, organizacion_id, 'Empresa Ficticia Ajena', 'EMPAJENA', 'MXN', 'UTC', 1, UTC_TIMESTAMP(3) FROM core_empresa LIMIT 1");
        await RenglonAsync(e, tarde, 2, null, "2030-06-13 18:00:00", accion: "editar",
            detalle: "{\"cambiaPromesa\": true, \"fechaPrometidaAnterior\": \"2030-06-30T18:00:00Z\"}", empresa: empresaAjena);
        Assert.Equal(new CumplimientoDeFechas(2, 3, 2m / 3), await CumplimientoAsync(e, junio, Alcance()));
    }

    // En cada sistema, una de las dos identidades no la resuelve el sistema sin ICU (la IANA en Windows, la de Windows en Linux) y el resultado debe ser el mismo.
    [Theory(Timeout = 240_000)]
    [InlineData("America/Mexico_City")]
    [InlineData("Central Standard Time (Mexico)")]
    public async Task NFR_COM_02_los_indicadores_usan_la_zona_de_la_sucursal_aunque_el_sistema_no_la_conozca(string zona)
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await ZonaAsync(e, zona);
        _ = await e.CrearUsuarioConRolAsync("alguien-s", ["tal.orden.consultar"]); // asesor de las órdenes sembradas
        e.Reloj.Ahora = new DateTimeOffset(2030, 6, 15, 3, 0, 0, TimeSpan.Zero); // 14 de junio local
        var junio = await JunioAsync(e);

        var pendiente = await OrdenAsync(e, 1, "presupuestada");
        _ = await VersionAsync(e, pendiente, 1, "enviado", "2030-06-10 18:00:00", 1000.10m);
        var justa = await OrdenAsync(e, 2, "lista_entrega", promesa: "2030-06-09 23:00:00");
        await RenglonAsync(e, justa, 1, "lista_entrega", "2030-06-10 03:00:00"); // 9 de junio local

        var p = await ConsultarAsync(e, c => c.PendientesDeAutorizacionAsync(Alcance(), CancellationToken.None));
        Assert.Equal(4, Assert.Single(p.Elementos).Dias);
        Assert.Equal(new CumplimientoDeFechas(1, 1, 1m), await CumplimientoAsync(e, junio, Alcance()));
    }

    [Fact(Timeout = 240_000)]
    public async Task P7_rige_la_fecha_prometida_vigente_al_llegar_aunque_despues_se_cambie()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await ZonaAsync(e, "America/Mexico_City");
        var m = await EscenarioTaller.MundoAsync(e);
        var junio = await JunioAsync(e);
        var abierta = await m.AbiertaAsync();
        var id = Guid.Parse(abierta.Propiedad("id")!);
        var version = abierta.Cuerpo.GetProperty("version").GetInt32();

        async Task PrometerAsync(string? fecha)
        {
            var r = await e.ConClaveAsync(HttpMethod.Put, EscenarioTaller.Ruta + "/" + id, m.Asesor, new Dictionary<string, object?> { ["fechaPrometida"] = fecha, ["version"] = version }, EscenarioTaller.NuevoId());
            Assert.True(r.Estado == HttpStatusCode.OK, r.Estado + " " + r.Texto);
            version = r.Cuerpo.GetProperty("version").GetInt32();
        }

        // Antes de llegar se cambia: no importa. Al llegar (12 de junio) regía el 11: llegó tarde.
        await PrometerAsync("2030-06-25T18:00:00Z");
        await PrometerAsync("2030-06-11T18:00:00Z");
        var ultimo = (int)await e.ConsultarEscalarAsync<long>($"SELECT CAST(MAX(numero) AS SIGNED) FROM tal_orden_evento WHERE orden_id = {B(id)}");
        await RenglonAsync(e, id, ultimo + 1, "lista_entrega", "2030-06-12 18:00:00");
        await e.EjecutarAsync($"UPDATE tal_orden SET estado = 'lista_entrega' WHERE id = {B(id)}");
        await PrometerAsync("2030-06-28T18:00:00Z");
        await PrometerAsync("2030-06-29T18:00:00Z");

        Assert.Equal(new CumplimientoDeFechas(0, 1, 0m), await CumplimientoAsync(e, junio, Alcance()));
    }
}
