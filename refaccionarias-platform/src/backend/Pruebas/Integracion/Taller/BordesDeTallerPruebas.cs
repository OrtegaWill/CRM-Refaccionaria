using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-764 (menores de IT-575, IT-523 e IT-526; SPEC-TAL-001 §6.1, SPEC-TAL-002 corrección de autorización, SPEC-TAL-003 surtido pendiente; BR-CORE-001, BR-CORE-002, BR-TER-004): bordes de acceso y
/// aislamiento del expediente y la vista única, volumen del surtido pendiente y recomendación citada por dos líneas. Solo pruebas; literales propios (L4); datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class BordesDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string RutaTablero = "/api/v1/tal/tablero";
    private const string RutaSurtido = "/api/v1/tal/surtido-pendiente";

    private static string Expediente(string unidad) => $"/api/v1/tal/unidades/{unidad}/expediente";

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string B(string id) => $"UUID_TO_BIN('{id}')";

    // ---------- 1. Expediente de una unidad real de otra empresa ----------

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_el_expediente_de_una_unidad_real_de_otra_empresa_responde_404_core_no_existe_sin_datos_de_ella()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        Guid tipoB = Guid.NewGuid(), unidadB = Guid.NewGuid(), clienteB = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES "
            + $"({B(tipoB)}, {B(EscenarioDeSesion.OtraEmpresaId)}, 'T764B', 'Tipo ficticio de la otra empresa', 'kilometros', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, creado_en, version) VALUES "
            + $"({B(unidadB)}, {B(EscenarioDeSesion.OtraEmpresaId)}, {B(tipoB)}, 'UNIDAD-AJENA-764', 'Descripción ajena 764', 'kilometros', 10.5000, UTC_TIMESTAMP(3), 1)");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, motivo, creado_en, version) "
            + $"VALUES (UUID_TO_BIN(UUID()), {B(EscenarioDeSesion.OtraEmpresaId)}, {B(unidadB)}, {B(clienteB)}, UTC_DATE() - INTERVAL 1 DAY, 'Alta ficticia', UTC_TIMESTAMP(3), 1); SET FOREIGN_KEY_CHECKS = 1");
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, creado_en) VALUES "
            + $"({B(Guid.NewGuid())}, {B(EscenarioDeSesion.OtraEmpresaId)}, {B(EscenarioDeSesion.SucursalDeOtraEmpresaId)}, 'T', 764, 'T764', 'recibida', UTC_TIMESTAMP(3), {B(clienteB)}, 'Cliente ajeno 764', "
            + $"{B(unidadB)}, {B(tipoB)}, 'UNIDAD-AJENA-764', 'Descripción ajena 764', 'Motivo ajeno 764', (SELECT id FROM core_usuario LIMIT 1), UTC_TIMESTAMP(3))");

        var propia = await e.ObtenerAsync(Expediente(m.Unidad), m.Lector); // control: la unidad propia sí responde
        Assert.True(propia.Estado == HttpStatusCode.OK, propia.Texto);
        var ajena = await e.ObtenerAsync(Expediente(unidadB.ToString()), m.Lector);

        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (ajena.Estado, ajena.Codigo));
        foreach (var dato in new[] { "UNIDAD-AJENA-764", "Descripción ajena 764", "Cliente ajeno 764", "T764", "Motivo ajeno 764", clienteB.ToString() })
        {
            Assert.DoesNotContain(dato, ajena.Texto, StringComparison.Ordinal);
        }
    }

    // ---------- 2. Expediente y tablero sin consultar_todas ----------

    [Fact(Timeout = 240_000)]
    public async Task DEC_265_D1_sin_tal_orden_consultar_todas_el_expediente_y_el_tablero_responden_403_y_con_el_permiso_200()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var mecanico = await e.TokenDeAsync("mecanico");

        var expediente = await e.ObtenerAsync(Expediente(m.Unidad), mecanico);
        var tablero = await e.ObtenerAsync(RutaTablero, mecanico);

        Assert.True(expediente.Estado == HttpStatusCode.Forbidden, expediente.Estado + " " + expediente.Texto);
        Assert.True(tablero.Estado == HttpStatusCode.Forbidden, tablero.Estado + " " + tablero.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Expediente(m.Unidad), m.Lector)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(RutaTablero, m.Lector)).Estado);
    }

    // ---------- 3. Vista única sin permiso ----------

    [Fact(Timeout = 240_000)]
    public async Task BR_TER_004_la_vista_unica_omite_la_seccion_ordenes_de_servicio_sin_consultar_todas_y_la_incluye_con_el_permiso()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        _ = await e.CrearUsuarioConRolAsync("sin_todas", [.. EscenarioTerceros.Todos, "tal.orden.consultar"]);
        var sinPermiso = await e.TokenDeAsync("sin_todas");
        var ruta = $"/api/v1/ter/terceros/{m.Cliente}/historial?modulo=tal";

        var sin = await e.ObtenerAsync(ruta, sinPermiso);
        var con = await e.ObtenerAsync(ruta, m.Asesor);

        Assert.True(sin.Estado == HttpStatusCode.OK, sin.Estado + " " + sin.Texto);
        Assert.DoesNotContain(sin.Cuerpo.GetProperty("secciones").EnumerateArray(), s => s.GetProperty("titulo").GetString() == "Órdenes de servicio");
        Assert.True(con.Estado == HttpStatusCode.OK, con.Estado + " " + con.Texto);
        var seccion = con.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("titulo").GetString() == "Órdenes de servicio");
        Assert.Equal(1, seccion.GetProperty("total").GetInt32());
        Assert.Equal(orden, seccion.GetProperty("elementos")[0].GetProperty("id").GetString());
    }

    // ---------- 4. Volumen del surtido pendiente ----------

    private static readonly string Digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    private static string Numeros(int desde, int hasta) =>
        $"(SELECT a.d + 10 * b.d + 100 * c.d AS n FROM {Digitos} a, {Digitos} b, {Digitos} c WHERE a.d + 10 * b.d + 100 * c.d >= {desde} AND a.d + 10 * b.d + 100 * c.d < {hasta}) x";

    /// <summary>Siembra por SQL las órdenes n en [desde, hasta) con 10 refacciones autorizadas por surtir cada una.</summary>
    private static Task SembrarOrdenesAsync(EscenarioDeSesion e, int desde, int hasta)
    {
        var emp = B(EscenarioDeSesion.EmpresaId);
        var suc = B(EscenarioDeSesion.SucursalId);
        var numeros = Numeros(desde, hasta);
        var idOrden = "UNHEX(LPAD(HEX(100000 + n), 32, '0'))";
        return e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, motivo_ingreso, asesor_id, creado_en) "
            + $"SELECT {idOrden}, {emp}, {suc}, 'W', 3000 + n, CONCAT('W', 3000 + n), 'autorizada', UTC_TIMESTAMP(3), UNHEX(REPLACE(UUID(), '-', '')), CONCAT('Cliente de volumen ', n), UNHEX(REPLACE(UUID(), '-', '')), "
            + "UNHEX(REPLACE(UUID(), '-', '')), CONCAT('SUR-', n), 'Unidad de volumen', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), UTC_TIMESTAMP(3) "
            + $"FROM {numeros}; "
            + "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, cantidad_presupuestada, cantidad_autorizada, estado, creado_en) "
            + $"SELECT UNHEX(LPAD(HEX((100000 + n) * 100 + k), 32, '0')), {emp}, {suc}, {idOrden}, k + 1, UNHEX(REPLACE(UUID(), '-', '')), 'refaccion', UNHEX(REPLACE(UUID(), '-', '')), CONCAT('REF-', n, '-', k), "
            + "CONCAT('Refacción ficticia ', n, '-', k), 'H87', 'Pieza', 0, 2, 2, 'autorizada', UTC_TIMESTAMP(3) "
            + $"FROM {numeros} JOIN (SELECT d AS k FROM {Digitos} dd) kk ON 1 = 1; "
            + "SET FOREIGN_KEY_CHECKS = 1");
    }

    [Fact(Timeout = 280_000)]
    public async Task NFR_PRO_04_el_surtido_pendiente_con_300_ordenes_de_10_lineas_responde_en_1_s_y_con_las_mismas_consultas_que_con_30()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await EscenarioTaller.MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar"]);
        var token = await e.TokenDeAsync("almacenista");
        var ruta = RutaSurtido + "?pagina=1&tamano=50";
        Task<int> ConsultasAsync() => OrdenesDeLaPeticion.ContarAsync(e.Cadena, async () => Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, token)).Estado));

        await SembrarOrdenesAsync(e, 0, 30);
        var con30 = await ConsultasAsync();
        await SembrarOrdenesAsync(e, 30, 300);
        Assert.Equal(300 * 10, await e.ContarAsync("tal_orden_linea"));
        var primera = await e.ObtenerAsync(ruta, token);
        Assert.True(primera.Estado == HttpStatusCode.OK, primera.Texto);
        Assert.Equal(3000, primera.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(50, primera.Cuerpo.GetProperty("datos").GetArrayLength());
        var con300 = await ConsultasAsync();

        // Tiempo: la primera ya calentó; la mejor de tres debe quedar en 1 s (SPEC-TAL-003; la CI es más lenta que local, por eso se toma la mejor y no la peor).
        var mejor = TimeSpan.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var reloj = Stopwatch.StartNew();
            Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, token)).Estado);
            reloj.Stop();
            mejor = reloj.Elapsed < mejor ? reloj.Elapsed : mejor;
        }

        Assert.True(mejor <= TimeSpan.FromSeconds(1), $"La primera página tardó {mejor.TotalMilliseconds:0} ms.");
        Assert.True(con300 <= con30, $"Con 300 órdenes hizo {con300} consultas y con 30, {con30}.");
        Assert.True(con300 < 20, $"Hizo {con300} consultas por página.");
    }

    // ---------- 5. Recomendación citada por dos líneas ----------

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar",
    ];

    private static async Task<RespuestaHttp> CorregirOAutorizarAsync(
        EscenarioDeSesion e, string jefe, string orden, int version, string huella, string resultado, string[] autorizadas, string[] rechazadas, string? corrige) =>
        await e.ConClaveAsync(
            HttpMethod.Post, $"{EscenarioTaller.Ruta}/{orden}/autorizaciones", jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = huella,
                resultado,
                lineasAutorizadas = autorizadas,
                lineasRechazadas = rechazadas,
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Por llamada",
                corrigeId = corrige,
                motivoCorreccion = corrige is null ? null : "El cliente cambió de opinión",
                version = await VersionDeOrdenAsync(e, jefe, orden),
            }, EscenarioTaller.NuevoId());

    private static async Task<int> VersionDeOrdenAsync(EscenarioDeSesion e, string token, string orden) =>
        (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden}", token)).Cuerpo.GetProperty("version").GetInt32();

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_una_recomendacion_citada_por_dos_lineas_rechazadas_vuelve_a_necesario_solo_cuando_ninguna_sigue_rechazada()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var ruta = $"{EscenarioTaller.Ruta}/{orden}";
        var aceptacion = await e.PublicarAsync($"{ruta}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionDeOrdenAsync(e, m.Asesor, orden) });
        Assert.True(aceptacion.Estado == HttpStatusCode.OK, aceptacion.Texto);

        // Tres mano de obra: A y B citan la misma recomendación; C no.
        var crear = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/presupuestos", jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionDeOrdenAsync(e, jefe, orden) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (codigo, precio) in new[] { ("TAL-BRD-A", 417.31m), ("TAL-BRD-B", 289.47m), ("TAL-BRD-C", 133.59m) })
        {
            var servicio = await e.ProductoAsync(t, codigo, precio, tipo: "servicio");
            var l = await e.ConClaveAsync(
                HttpMethod.Post, $"{ruta}/lineas", jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = servicio, cantidad = 1m, version = await VersionDeOrdenAsync(e, jefe, orden) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await e.ObtenerAsync($"{ruta}/presupuestos/{version}", jefe);
        var enviado = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/presupuestos/{version}/enviar", jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionDeOrdenAsync(e, jefe, orden) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        var huella = enviado.Propiedad("huella")!;
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var (a, b, c) = (ids[0], ids[1], ids[2]);

        // Una sola recomendación («necesario») citada por A y B.
        var hallazgo = Guid.NewGuid();
        var es = $"{B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}";
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, motivo_descarte, registro_id, creado_en) VALUES "
            + $"({B(hallazgo)}, {es}, {B(orden)}, 1, 'Pastillas gastadas 764', 'alta', 'necesario', 'diagnostico', 'abierto', NULL, (SELECT id FROM core_usuario LIMIT 1), UTC_TIMESTAMP(3))");
        await e.EjecutarAsync($"UPDATE tal_orden_linea SET hallazgo_id = {B(hallazgo)} WHERE id IN ({B(a)}, {B(b)})");
        Task<string> ClaseAsync() => e.ConsultarEscalarAsync<string>($"SELECT clase FROM tal_hallazgo WHERE id = {B(hallazgo)}");
        static string IdDe(RespuestaHttp r) => r.Cuerpo.GetProperty("autorizacion").GetProperty("id").GetString()!;

        // Se rechazan A y B: la recomendación se vuelve «recomendacion» (una sola vez).
        var primera = await CorregirOAutorizarAsync(e, jefe, orden, version, huella, "parcial", [c], [a, b], null);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.Equal("recomendacion", await ClaseAsync());

        // La corrección vuelve a autorizar solo A: B sigue rechazada y la cita, así que no vuelve a «necesario».
        var soloA = await CorregirOAutorizarAsync(e, jefe, orden, version, huella, "parcial", [a, c], [b], IdDe(primera));
        Assert.True(soloA.Estado == HttpStatusCode.Created, soloA.Texto);
        Assert.Equal("recomendacion", await ClaseAsync());

        // Autorizar también B: ninguna rechazada la cita, vuelve a «necesario»; siempre una sola fila.
        var ambas = await CorregirOAutorizarAsync(e, jefe, orden, version, huella, "total", [a, b, c], [], IdDe(soloA));
        Assert.True(ambas.Estado == HttpStatusCode.Created, ambas.Texto);
        Assert.Equal("necesario", await ClaseAsync());
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo"));
    }
}
