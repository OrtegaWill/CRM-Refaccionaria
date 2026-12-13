using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-575 (OC-20; SPEC-TAL-001 §6.1 punto 4, pruebas 8, 9 y 10; SPEC-TAL-004 §6.1 punto 10; BR-TER-004, BR-CORE-001 y 002): tablero, expediente de la unidad y sección «Órdenes de servicio» de
/// la vista única del cliente, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class TableroYExpedientePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tablero = "/api/v1/tal/tablero";

    private static string Expediente(string unidad) => $"/api/v1/tal/unidades/{unidad}/expediente";

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string B(string id) => $"UUID_TO_BIN('{id}')";

    /// <summary>Siembra una orden por SQL: el estado, las fechas y las banderas que la prueba necesita; lo demás, ficticio.</summary>
    private static Task OrdenAsync(
        EscenarioDeSesion e, Guid id, string estado, int folio, string? unidad = null, string? cliente = null, string clienteNombre = "Cliente Tablero", string fechaPrometida = "NULL",
        string estadoDesde = "UTC_TIMESTAMP(3)", bool sinAceptacion = false, bool complementario = false, Guid? sucursal = null, Guid? empresa = null, string creadoEn = "UTC_TIMESTAMP(3)",
        string? motivoCancelacion = null) =>
        e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, fecha_prometida, complementario_pendiente, sin_aceptacion, entregada_en, cancelada_en, motivo_cancelacion, creado_en) VALUES ("
            + $"{B(id)}, {B(empresa ?? EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, 'T', {folio}, 'T{folio}', '{estado}', {estadoDesde}, "
            + $"{(cliente is null ? B(Guid.NewGuid()) : B(cliente))}, '{clienteNombre}', {(unidad is null ? B(Guid.NewGuid()) : B(unidad))}, {B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', "
            + $"'Motivo ficticio {folio}', (SELECT id FROM core_usuario LIMIT 1), {fechaPrometida}, {(complementario ? 1 : 0)}, {(sinAceptacion ? 1 : 0)}, "
            + $"{(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(motivoCancelacion is null ? "NULL" : $"'{motivoCancelacion}'")}, {creadoEn})");

    private static List<JsonElement> Columnas(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("columnas").EnumerateArray()];

    private static JsonElement Columna(RespuestaHttp r, string estado) => Columnas(r).Single(c => c.GetProperty("estado").GetString() == estado);

    private static List<string> Folios(JsonElement columna) => [.. columna.GetProperty("tarjetas").EnumerateArray().Select(t => t.GetProperty("folio").GetString()!)];

    private static List<string> Alertas(JsonElement tarjeta) => [.. tarjeta.GetProperty("alertas").EnumerateArray().Select(a => a.GetString()!)];

    private static JsonElement Tarjeta(RespuestaHttp r, string folio) =>
        Columnas(r).SelectMany(c => c.GetProperty("tarjetas").EnumerateArray()).Single(t => t.GetProperty("folio").GetString() == folio);

    private static void Ok(RespuestaHttp r) => Assert.True(r.Estado == HttpStatusCode.OK, r.Estado + " " + r.Texto);

    [Fact(Timeout = 240_000)]
    public async Task SPEC_TAL_001_tablero_columnas_orden_alertas_filtros_aislamiento_por_sucursal_y_403_sin_consultar_todas()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var ahora = $"'{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'"; // el reloj de la prueba, no el del servidor de base
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tokenMecanico = await e.TokenDeAsync("mecanico");
        Guid tecnico = Guid.NewGuid(), bahia = Guid.NewGuid();
        await e.EjecutarAsync($"INSERT INTO tal_tecnico (id, empresa_id, sucursal_id, usuario_id, creado_en) VALUES ({B(tecnico)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, {B(mecanico.Id.ToString())}, {ahora})");
        await e.EjecutarAsync($"INSERT INTO tal_bahia (id, empresa_id, sucursal_id, codigo, nombre, creado_en) VALUES ({B(bahia)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, 'B-01', 'Bahía ficticia', {ahora})");

        Guid a = Guid.NewGuid(), bb = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid(), en = Guid.NewGuid(), en2 = Guid.NewGuid();
        await OrdenAsync(e, a, "recibida", 1, fechaPrometida: $"{ahora} - INTERVAL 1 DAY", estadoDesde: $"{ahora} - INTERVAL 73 HOUR", sinAceptacion: true);
        await OrdenAsync(e, bb, "recibida", 2);
        await OrdenAsync(e, c, "recibida", 3, fechaPrometida: $"{ahora} + INTERVAL 2 DAY");
        await OrdenAsync(e, d, "presupuestada", 4, complementario: true);
        await OrdenAsync(e, en, "en_proceso", 5, estadoDesde: $"{ahora} - INTERVAL 2 HOUR"); // sin fecha prometida: las separa estadoDesde
        await OrdenAsync(e, en2, "en_proceso", 6, estadoDesde: $"{ahora} - INTERVAL 1 HOUR");
        await OrdenAsync(e, Guid.NewGuid(), "en_proceso", 7, sucursal: EscenarioDeSesion.OtraSucursalId); // otra sucursal: no aparece
        await OrdenAsync(e, Guid.NewGuid(), "entregada", 8);
        await OrdenAsync(e, Guid.NewGuid(), "cancelada", 9, motivoCancelacion: "Desistió");
        var es = $"{B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}";
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, estado, vigente_hasta, moneda, precios_con_impuesto, huella, enviado_en, creado_en) VALUES "
            + $"({B(Guid.NewGuid())}, {es}, {B(d)}, 1, 'enviado', DATE({ahora}) - INTERVAL 2 DAY, 'MXN', 1, REPEAT('a', 64), {ahora}, {ahora})");
        await e.EjecutarAsync($"INSERT INTO tal_asignacion (id, empresa_id, sucursal_id, orden_id, papel, tecnico_id, bahia_id, desde, creado_en) VALUES ({B(Guid.NewGuid())}, {es}, {B(en)}, 'responsable', {B(tecnico)}, {B(bahia)}, {ahora}, {ahora})");
        Guid incidencia = Guid.NewGuid(), trabajo = Guid.NewGuid(), trabajo2 = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_actividad (id, empresa_id, sucursal_id, orden_id, clase, descripcion, tecnico_id, estado, inicio, creado_en) VALUES "
            + $"({B(incidencia)}, {es}, {B(en)}, 'incidencia', 'Falta una herramienta', {B(tecnico)}, 'terminada', NULL, {ahora}), "
            + $"({B(trabajo)}, {es}, {B(en)}, 'trabajo', 'Cambio de balatas', {B(tecnico)}, 'en_curso', {ahora} - INTERVAL 13 HOUR, {ahora}), "
            + $"({B(trabajo2)}, {es}, {B(en2)}, 'trabajo', 'Afinación', {B(tecnico)}, 'pausada', {ahora} - INTERVAL 2 HOUR, {ahora})");
        await e.EjecutarAsync(
            "INSERT INTO tal_actividad_tramo (id, empresa_id, sucursal_id, actividad_id, tecnico_id, inicio, creado_en) VALUES "
            + $"({B(Guid.NewGuid())}, {es}, {B(trabajo)}, {B(tecnico)}, {ahora} - INTERVAL 13 HOUR, {ahora}), "
            + $"({B(Guid.NewGuid())}, {es}, {B(trabajo2)}, {B(tecnico)}, {ahora} - INTERVAL 2 HOUR, {ahora})");

        var r = await e.ObtenerAsync(Tablero, m.Lector);
        Ok(r);
        Assert.False(r.Cuerpo.GetProperty("truncado").GetBoolean());
        Assert.Equal(
            ["recibida", "enDiagnostico", "presupuestada", "autorizada", "enProceso", "enEsperaRefaccion", "enControlCalidad", "listaEntrega"],
            Columnas(r).Select(x => x.GetProperty("estado").GetString()!));
        Assert.Equal(["T1", "T3", "T2"], Folios(Columna(r, "recibida"))); // por fecha prometida; sin fecha, al final
        Assert.Equal(3, Columna(r, "recibida").GetProperty("total").GetInt32());
        Assert.Equal(["T5", "T6"], Folios(Columna(r, "enProceso"))); // la de otra sucursal no aparece
        Assert.Equal(["retraso", "sinAceptacion"], Alertas(Tarjeta(r, "T1")));
        Assert.Equal(3, Tarjeta(r, "T1").GetProperty("diasEnEstado").GetInt32());
        Assert.Empty(Alertas(Tarjeta(r, "T3")));
        Assert.Equal(["complementarioPendiente", "presupuestoVencido"], Alertas(Tarjeta(r, "T4")));
        Assert.Equal(["incidencia", "tramoAbierto"], Alertas(Tarjeta(r, "T5")));
        Assert.Empty(Alertas(Tarjeta(r, "T6")));
        var t5 = Tarjeta(r, "T5");
        Assert.Equal(tecnico.ToString(), t5.GetProperty("tecnico").GetProperty("id").GetString());
        Assert.False(string.IsNullOrEmpty(t5.GetProperty("tecnico").GetProperty("nombre").GetString()));
        Assert.Equal("B-01", t5.GetProperty("bahia").GetProperty("codigo").GetString());
        Assert.Equal("Cliente Tablero", t5.GetProperty("cliente").GetProperty("nombre").GetString());
        Assert.Equal("U-5", t5.GetProperty("unidad").GetProperty("identificador").GetString());

        // Filtros.
        var porTecnico = await e.ObtenerAsync($"{Tablero}?tecnicoId={tecnico}", m.Lector);
        var porBahia = await e.ObtenerAsync($"{Tablero}?bahiaId={bahia}", m.Lector);
        var retrasadas = await e.ObtenerAsync($"{Tablero}?soloRetrasadas=true", m.Lector);
        foreach (var (respuesta, folios) in new[] { (porTecnico, new[] { "T5" }), (porBahia, ["T5"]), (retrasadas, ["T1"]) })
        {
            Ok(respuesta);
            Assert.Equal(folios, Columnas(respuesta).SelectMany(Folios));
            Assert.Equal(folios.Length, Columnas(respuesta).Sum(x => x.GetProperty("total").GetInt32()));
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Tablero}?tecnicoId=no-es-guid", m.Lector)).Estado);

        // rechazada y terminada salen solo con órdenes: terminada antes de listaEntrega.
        await OrdenAsync(e, Guid.NewGuid(), "terminada", 10);
        var conTerminada = await e.ObtenerAsync(Tablero, m.Lector);
        Assert.Equal(
            ["recibida", "enDiagnostico", "presupuestada", "autorizada", "enProceso", "enEsperaRefaccion", "enControlCalidad", "terminada", "listaEntrega"],
            Columnas(conTerminada).Select(x => x.GetProperty("estado").GetString()!));

        // DEC-265 D1: tablero y expediente piden tal.orden.consultar_todas; el mecánico recibe 403.
        var tablero403 = await e.ObtenerAsync(Tablero, tokenMecanico);
        var expediente403 = await e.ObtenerAsync(Expediente(m.Unidad), tokenMecanico);
        Assert.Equal(HttpStatusCode.Forbidden, tablero403.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, expediente403.Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task NFR_REN_05_tablero_con_100_abiertas_sobre_20000_historicas_en_2_segundos_y_tope_de_300()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";
        string Insertar(string estado, string numeros, int desde) =>
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, fecha_prometida, entregada_en, creado_en) "
            + $"SELECT UNHEX(REPLACE(UUID(), '-', '')), {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, 'V', {desde} + n, CONCAT('V', {desde} + n), "
            + $"{(estado == "abiertas" ? "ELT(1 + MOD(n, 8), 'recibida', 'en_diagnostico', 'presupuestada', 'autorizada', 'en_proceso', 'en_espera_refaccion', 'en_control_calidad', 'lista_entrega')" : $"'{estado}'")}, "
            + "UTC_TIMESTAMP(3) - INTERVAL n MINUTE, UNHEX(REPLACE(UUID(), '-', '')), CONCAT('Cliente de volumen ', n), UNHEX(REPLACE(UUID(), '-', '')), UNHEX(REPLACE(UUID(), '-', '')), "
            + "CONCAT('VOL-', n), 'Unidad de volumen', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), "
            + $"IF(MOD(n, 3) = 0, NULL, UTC_TIMESTAMP(3) + INTERVAL (n - 50) HOUR), {(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, UTC_TIMESTAMP(3) - INTERVAL n MINUTE FROM {numeros}";
        await e.EjecutarAsync(Insertar(
            "entregada", $"(SELECT a.d + 10 * b.d + 100 * c.d + 1000 * d.d + 10000 * f.d AS n FROM {digitos} a, {digitos} b, {digitos} c, {digitos} d, (SELECT 0 AS d UNION ALL SELECT 1) f) x", 100_000));
        await e.EjecutarAsync(Insertar("abiertas", $"(SELECT a.d + 10 * b.d AS n FROM {digitos} a, {digitos} b) x", 1));
        Assert.Equal(20_100, await e.ContarAsync("tal_orden"));

        // La primera llamada calienta; se mide la mejor de tres.
        Ok(await e.ObtenerAsync(Tablero, m.Lector));
        var mejor = TimeSpan.MaxValue;
        RespuestaHttp? r = null;
        for (var i = 0; i < 3; i++)
        {
            var reloj = Stopwatch.StartNew();
            r = await e.ObtenerAsync(Tablero, m.Lector);
            reloj.Stop();
            Ok(r);
            mejor = reloj.Elapsed < mejor ? reloj.Elapsed : mejor;
        }

        Assert.True(mejor <= TimeSpan.FromSeconds(2), $"El tablero tardó {mejor.TotalMilliseconds} ms.");
        Assert.False(r!.Cuerpo.GetProperty("truncado").GetBoolean());
        Assert.Equal(100, Columnas(r).Sum(c => c.GetProperty("tarjetas").GetArrayLength()));
        Assert.Equal(100, Columnas(r).Sum(c => c.GetProperty("total").GetInt32()));

        // Con 350 abiertas: 300 tarjetas, truncado, y cada columna conserva su total.
        await e.EjecutarAsync(Insertar("recibida", $"(SELECT a.d + 10 * b.d + 100 * c.d AS n FROM {digitos} a, {digitos} b, {digitos} c WHERE a.d + 10 * b.d + 100 * c.d < 250) x", 200_000));
        var tope = await e.ObtenerAsync(Tablero, m.Lector);
        Ok(tope);
        Assert.True(tope.Cuerpo.GetProperty("truncado").GetBoolean());
        Assert.Equal(300, Columnas(tope).Sum(c => c.GetProperty("tarjetas").GetArrayLength()));
        Assert.Equal(350, Columnas(tope).Sum(c => c.GetProperty("total").GetInt32()));
        Assert.Equal(263, Columna(tope, "recibida").GetProperty("total").GetInt32());
        Assert.Equal(12, Columna(tope, "listaEntrega").GetProperty("total").GetInt32());
    }

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar", "tal.refaccion.entregar",
    ];

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_22_BR_TER_004_expediente_por_empresa_con_lo_consumido_recomendaciones_garantias_y_cancelada_sin_detalle_y_vista_unica()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var ruta = $"{EscenarioTaller.Ruta}/{orden}";
        async Task<int> VersionAsync() => (await e.ObtenerAsync(ruta, m.Asesor)).Cuerpo.GetProperty("version").GetInt32();
        Ok(await e.PublicarAsync($"{ruta}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync() }));

        // Presupuesto con una refacción de 4 (hay 3) y mano de obra; se autoriza todo y se entregan 2 piezas.
        var pieza = await e.ProductoAsync(t, "TAL-EXP-PZA", 500m, existencia: 3m, costo: 200m);
        var servicio = await e.ProductoAsync(t, "TAL-EXP-MO", 350m, tipo: "servicio");
        var crear = await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/presupuestos", jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync() }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (tipo, concepto, cantidad) in new[] { ("refaccion", pieza, 4m), ("manoObra", servicio, 1m) })
        {
            var l = await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/lineas", jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await VersionAsync() }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await e.ObtenerAsync($"{ruta}/presupuestos/{version}", jefe);
        var enviado = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/presupuestos/{version}/enviar", jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync() }, EscenarioTaller.NuevoId());
        Ok(enviado);
        var lineas = enviado.Cuerpo.GetProperty("lineas").EnumerateArray().ToList();
        string[] ids = [.. lineas.Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/autorizaciones", jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = enviado.Propiedad("huella"),
                resultado = "total",
                lineasAutorizadas = ids,
                lineasRechazadas = Array.Empty<string>(),
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Autoriza por llamada",
                version = await VersionAsync(),
            }, EscenarioTaller.NuevoId());
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var asignada = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/asignaciones", m.Asesor, new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = tecnico.Propiedad("id"), version = await VersionAsync() },
            EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        var lineaPieza = lineas.Single(l => l.GetProperty("tipo").GetString() == "refaccion").GetProperty("id").GetString()!;
        var lineaMo = lineas.Single(l => l.GetProperty("tipo").GetString() == "manoObra").GetProperty("id").GetString()!;
        var entrega = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/lineas/{lineaPieza}/entregas", jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad = 2m, tecnicoId = tecnico.Propiedad("id") }, EscenarioTaller.NuevoId());
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);

        // Tablero: la refacción por surtir sale de INV (K2).
        var tablero = await e.ObtenerAsync(Tablero, jefe);
        Ok(tablero);
        var folio = (await e.ObtenerAsync(ruta, jefe)).Propiedad("folio")!;
        Assert.Equal([folio], Folios(Columna(tablero, "enEsperaRefaccion")));
        Assert.Contains("refaccionFaltante", Alertas(Tarjeta(tablero, folio)));
        Assert.Contains("sinAceptacion", Alertas(Tarjeta(tablero, folio)));

        // Otras órdenes de la misma unidad: de otra sucursal y otro propietario (aparece) y de otra empresa (no aparece).
        var dueno = Guid.NewGuid();
        await OrdenAsync(e, Guid.NewGuid(), "entregada", 901, unidad: m.Unidad, cliente: dueno.ToString(), clienteNombre: "Dueño anterior", sucursal: EscenarioDeSesion.OtraSucursalId, creadoEn: "UTC_TIMESTAMP(3) - INTERVAL 400 DAY");
        await OrdenAsync(e, Guid.NewGuid(), "entregada", 902, unidad: m.Unidad, cliente: m.Cliente, empresa: EscenarioDeSesion.OtraEmpresaId, sucursal: EscenarioDeSesion.SucursalDeOtraEmpresaId);
        var registro = $"(SELECT id FROM core_usuario LIMIT 1)";
        var es = $"{B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}";
        Guid recomendacion = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, motivo_descarte, registro_id, creado_en) VALUES "
            + $"({B(recomendacion)}, {es}, {B(orden)}, 1, 'Amortiguadores con fuga', 'media', 'recomendacion', 'diagnostico', 'abierto', NULL, {registro}, UTC_TIMESTAMP(3)), "
            + $"({B(Guid.NewGuid())}, {es}, {B(orden)}, 2, 'Descartada', 'baja', 'recomendacion', 'diagnostico', 'descartado', 'Ya no aplica', {registro}, UTC_TIMESTAMP(3)), "
            + $"({B(Guid.NewGuid())}, {es}, {B(orden)}, 3, 'Necesario', 'alta', 'necesario', 'diagnostico', 'abierto', NULL, {registro}, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO tal_garantia (id, empresa_id, sucursal_id, orden_id, orden_linea_id, unidad_id, tipo, desde, vigente_hasta_fecha, creado_en) VALUES "
            + $"({B(Guid.NewGuid())}, {es}, {B(orden)}, {B(lineaMo)}, {B(m.Unidad)}, 'mano_obra', UTC_DATE(), UTC_DATE() + INTERVAL 30 DAY, UTC_TIMESTAMP(3))");

        var exp = await e.ObtenerAsync(Expediente(m.Unidad), jefe);
        Ok(exp);
        var ordenes = exp.Cuerpo.GetProperty("ordenes");
        Assert.Equal(2, ordenes.GetProperty("total").GetInt32()); // la de otra empresa no cuenta
        var datos = ordenes.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal([folio, "T901"], datos.Select(x => x.GetProperty("folio").GetString()));
        Assert.Equal("Dueño anterior", datos[1].GetProperty("cliente").GetProperty("nombre").GetString());
        Assert.Equal(m.Cliente, exp.Cuerpo.GetProperty("propietarioActual").GetProperty("id").GetString());
        var refacciones = datos[0].GetProperty("refacciones").EnumerateArray().ToList();
        Assert.Equal(("TAL-EXP-PZA", 2m), (refacciones.Single().GetProperty("codigo").GetString(), refacciones.Single().GetProperty("cantidad").GetDecimal())); // lo consumido, no lo presupuestado
        Assert.Equal(["TAL-EXP-MO"], datos[0].GetProperty("trabajos").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()));
        var autorizaciones = await e.ObtenerAsync($"{ruta}/autorizaciones", jefe);
        var esperado = autorizaciones.Cuerpo.GetProperty("elementos")[0].GetProperty("totalAutorizado").GetDecimal();
        Assert.True(esperado > 0m);
        Assert.Equal(esperado, datos[0].GetProperty("totalAutorizado").GetDecimal());
        Assert.Equal([recomendacion.ToString()], exp.Cuerpo.GetProperty("recomendaciones").EnumerateArray().Select(x => x.GetProperty("hallazgoId").GetString()));
        Assert.Equal([lineaMo], exp.Cuerpo.GetProperty("garantias").EnumerateArray().Select(x => x.GetProperty("lineaId").GetString()));

        // Sin tal.importe.consultar no viaja el total autorizado.
        var sinImporte = await e.ObtenerAsync(Expediente(m.Unidad), m.Lector);
        Ok(sinImporte);
        Assert.False(sinImporte.Cuerpo.GetProperty("ordenes").GetProperty("datos")[0].TryGetProperty("totalAutorizado", out _));
        Assert.Equal(2, sinImporte.Cuerpo.GetProperty("ordenes").GetProperty("datos")[0].GetProperty("refacciones")[0].GetProperty("cantidad").GetDecimal());

        // Paginación (DEC-265 D4): de la más reciente a la más antigua.
        var segunda = await e.ObtenerAsync(Expediente(m.Unidad) + "?pagina=2&tamano=1", jefe);
        Ok(segunda);
        Assert.Equal(["T901"], segunda.Cuerpo.GetProperty("ordenes").GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("folio").GetString()));

        // Vista única del cliente: la sección «Órdenes de servicio», con importe solo con permiso.
        var vista = await e.ObtenerAsync($"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=tal", jefe);
        Ok(vista);
        var seccion = vista.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("titulo").GetString() == "Órdenes de servicio");
        Assert.Equal(1, seccion.GetProperty("total").GetInt32());
        Assert.Equal(orden, seccion.GetProperty("elementos")[0].GetProperty("id").GetString());
        Assert.Equal(esperado, seccion.GetProperty("elementos")[0].GetProperty("importe").GetDecimal());
        var vistaSinImporte = await e.ObtenerAsync($"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=tal", m.Asesor);
        Ok(vistaSinImporte);
        var elemento = vistaSinImporte.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("titulo").GetString() == "Órdenes de servicio").GetProperty("elementos")[0];
        Assert.True(!elemento.TryGetProperty("importe", out var importe) || importe.ValueKind == JsonValueKind.Null, elemento.ToString());

        // Cancelada: solo folio, fecha, estado y motivo; ni trabajos ni refacciones.
        await e.EjecutarAsync($"UPDATE tal_orden SET estado = 'cancelada', cancelada_en = UTC_TIMESTAMP(3), motivo_cancelacion = 'Cliente desistió' WHERE id = {B(orden)}");
        var cancelada = (await e.ObtenerAsync(Expediente(m.Unidad), jefe)).Cuerpo.GetProperty("ordenes").GetProperty("datos")[0];
        foreach (var campo in new[] { "trabajos", "refacciones", "cliente", "totalAutorizado", "motivoIngreso" })
        {
            Assert.False(cancelada.TryGetProperty(campo, out _), campo);
        }

        Assert.Equal(("cancelada", "Cliente desistió"), (cancelada.GetProperty("estado").GetString(), cancelada.GetProperty("motivo").GetString()));

        // Unidad inexistente o de otra empresa: 404.
        var noExiste = await e.ObtenerAsync(Expediente(Guid.NewGuid().ToString()), jefe);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (noExiste.Estado, noExiste.Codigo));
    }
}
