using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-970 (O1 de IT-967; BR-CORE-001 y BR-CORE-002): las consultas de TAL por identificador de un hijo de la orden llevan <c>empresa_id</c> y <c>sucursal_id</c> de la sesión, aunque el
/// identificador venga de una orden ya cargada. Cada prueba siembra filas de otra sucursal o de otra empresa con el mismo identificador de orden y comprueba por aserción que no se ven.
/// Los literales van escritos aquí (L4); los datos son ficticios. Las filas ajenas se siembran por SQL: ninguna ruta las produciría.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class AlcanceEnConsultasHijoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid SucursalA = EscenarioDeSesion.SucursalId;
    private static readonly Guid OtraSucursal = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OtraEmpresa = EscenarioDeSesion.OtraEmpresaId;

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static int _folio = 500;

    private sealed class ContextoFijo(SesionActual sesion) : IContextoOperacion
    {
        public SesionActual? Sesion { get; } = sesion;
    }

    private sealed class SinPermisos : IPermisos
    {
        public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => Task.FromResult(false);
    }

    private sealed class DocumentosContados(IConsultaDeDocumentos real) : IConsultaDeDocumentos
    {
        public List<Guid> Pedidos { get; } = [];

        public Task<DocumentoVentaDetalle?> ObtenerAsync(Guid documentoId, CancellationToken cancelacion)
        {
            Pedidos.Add(documentoId);
            return Task.FromResult<DocumentoVentaDetalle?>(null); // sin sesión de VEN: solo importa qué documentos se pidieron
        }

        public Task<PaginaDe<PendienteDeCobro>> PendientesDeCobroAsync(FiltroDePendientes filtros, int pagina, int tamano, CancellationToken cancelacion) =>
            real.PendientesDeCobroAsync(filtros, pagina, tamano, cancelacion);

        public Task<IReadOnlyDictionary<Guid, int>> ContarPendientesDeCobroAsync(IReadOnlyCollection<Guid> capturadosPor, CancellationToken cancelacion) =>
            real.ContarPendientesDeCobroAsync(capturadosPor, cancelacion);
    }

    // ---- siembra por SQL ----

    private static async Task<Guid> OrdenAsync(EscenarioDeSesion e, Guid asesor, Guid empresa, Guid sucursal)
    {
        var id = Guid.NewGuid();
        var folio = Interlocked.Increment(ref _folio);
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + "unidad_descripcion, motivo_ingreso, asesor_id, entregada_en, cancelada_en, motivo_cancelacion, creado_en) VALUES ("
            + $"{B(id)}, {B(empresa)}, {B(sucursal)}, 'S', {folio}, 'S{folio}', 'recibida', UTC_TIMESTAMP(3), {B(Guid.NewGuid())}, 'Cliente {folio}', {B(Guid.NewGuid())}, {B(Guid.NewGuid())}, "
            + $"'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {B(asesor)}, NULL, NULL, NULL, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task EventoAsync(EscenarioDeSesion e, Guid orden, int numero, Guid empresa, Guid sucursal) =>
        e.EjecutarAsync(
            "INSERT INTO tal_orden_evento (id, empresa_id, sucursal_id, orden_id, numero, accion, estado_nuevo, momento) VALUES ("
            + $"{B(Guid.NewGuid())}, {B(empresa)}, {B(sucursal)}, {B(orden)}, {numero}, 'ficticio', 'recibida', UTC_TIMESTAMP(3))");

    private static async Task<Guid> TecnicoAsync(EscenarioDeSesion e, Guid usuario, Guid empresa, Guid sucursal)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_tecnico (id, empresa_id, sucursal_id, usuario_id, activo, creado_en) VALUES "
            + $"({B(id)}, {B(empresa)}, {B(sucursal)}, {B(usuario)}, 1, UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task AsignacionAsync(EscenarioDeSesion e, Guid orden, Guid tecnico, string papel, Guid empresa, Guid sucursal) =>
        e.EjecutarAsync(
            "INSERT INTO tal_asignacion (id, empresa_id, sucursal_id, orden_id, papel, tecnico_id, desde, creado_en) VALUES "
            + $"({B(Guid.NewGuid())}, {B(empresa)}, {B(sucursal)}, {B(orden)}, '{papel}', {B(tecnico)}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

    private static async Task<Guid> PresupuestoAsync(EscenarioDeSesion e, Guid orden, int numero, string estado, Guid enviadoPor, Guid empresa, Guid sucursal, string vigente = "2030-06-30")
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, "
            + "enviado_por, motivo_descarte, actualizado_en, creado_en) VALUES ("
            + $"{B(id)}, {B(empresa)}, {B(sucursal)}, {B(orden)}, {numero}, 0, '{estado}', '{vigente}', 'MXN', 1, 100, REPEAT('a', 64), UTC_TIMESTAMP(3), {B(enviadoPor)}, NULL, NULL, UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<Guid> AutorizacionAsync(
        EscenarioDeSesion e, Guid orden, Guid presupuesto, Guid registro, string cuando, Guid empresa, Guid sucursal, Guid? corrige = null)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_autorizacion (id, empresa_id, sucursal_id, orden_id, presupuesto_id, presupuesto_huella, resultado, autorizo_nombre, medio, registro_id, autorizada_en, total_autorizado, "
            + "corrige_id, motivo_correccion, creado_en) VALUES ("
            + $"{B(id)}, {B(empresa)}, {B(sucursal)}, {B(orden)}, {B(presupuesto)}, REPEAT('a', 64), 'total', 'Chofer ficticio', 'telefono', {B(registro)}, '{cuando}', 0, "
            + $"{(corrige is { } c ? B(c) : "NULL")}, {(corrige is null ? "NULL" : "'Ficticio'")}, UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<Guid> LineaAsync(EscenarioDeSesion e, Guid orden, Guid presupuesto, int numero)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
            + $"hallazgo_id, cantidad_presupuestada, cantidad_autorizada, estado, creado_en) VALUES ({B(id)}, {B(EmpresaA)}, {B(SucursalA)}, {B(orden)}, {numero}, {B(presupuesto)}, 'mano_obra', "
            + $"{B(Guid.NewGuid())}, 'MO', 'Mano de obra', 'H', 'Hora', 0, NULL, 1, 0, 'rechazada', UTC_TIMESTAMP(3))");
        return id;
    }

    /// <summary>Una línea ligada a un documento por un cierre vigente: la liga (<c>tal_cierre_linea</c>) y el cierre llevan cada uno su empresa y su sucursal.</summary>
    private static async Task<Guid> LigaAsync(EscenarioDeSesion e, Guid usuario, (Guid Empresa, Guid Sucursal) liga, (Guid Empresa, Guid Sucursal) cierre)
    {
        var orden = await OrdenAsync(e, usuario, EmpresaA, SucursalA);
        var presupuesto = await PresupuestoAsync(e, orden, 1, "autorizado", usuario, EmpresaA, SucursalA);
        var linea = await LineaAsync(e, orden, presupuesto, 1);
        var cierreId = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_cierre (id, empresa_id, sucursal_id, orden_id, numero, clase, estado, documento_id, documento_folio, total, cerro_id, momento, creado_en) VALUES ("
            + $"{B(cierreId)}, {B(cierre.Empresa)}, {B(cierre.Sucursal)}, {B(orden)}, 1, 'principal', 'vigente', {B(Guid.NewGuid())}, 'F-1', 0, {B(usuario)}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO tal_cierre_linea (id, empresa_id, sucursal_id, cierre_id, orden_linea_id, documento_linea_id, cantidad, creado_en) VALUES ("
            + $"{B(Guid.NewGuid())}, {B(liga.Empresa)}, {B(liga.Sucursal)}, {B(cierreId)}, {B(linea)}, {B(Guid.NewGuid())}, 1, UTC_TIMESTAMP(3))");
        return linea;
    }

    // ---- pruebas ----

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_BR_CORE_002_el_ultimo_numero_de_la_bitacora_de_la_orden_no_ve_eventos_de_otra_empresa_ni_de_otra_sucursal()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("asesor-970", ["tal.orden.consultar"]);
        var sesion = EscenarioDeSesion.SesionDe(usuario.Id);

        var propia = await OrdenAsync(e, usuario.Id, EmpresaA, SucursalA);
        await EventoAsync(e, propia, 1, EmpresaA, SucursalA);
        await EventoAsync(e, propia, 2, EmpresaA, SucursalA);
        await EventoAsync(e, propia, 3, EmpresaA, SucursalA);
        await EventoAsync(e, propia, 7, EmpresaA, OtraSucursal); // misma empresa, otra sucursal
        await EventoAsync(e, propia, 8, OtraEmpresa, SucursalA); // otra empresa, misma sucursal (solo un SQL lo siembra)
        var deOtraSucursal = await OrdenAsync(e, usuario.Id, EmpresaA, OtraSucursal);
        await EventoAsync(e, deOtraSucursal, 1, EmpresaA, OtraSucursal);
        await EventoAsync(e, deOtraSucursal, 2, EmpresaA, OtraSucursal);

        // El único método, con el actor de la sesión.
        var actor = new Actor(EmpresaA, SucursalA, usuario.Id, null);
        Task<int> UltimoAsync(Guid orden) => e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<RegistroDeTaller>(s).UltimoNumeroDeEventoAsync(actor, orden, CancellationToken.None));

        Assert.Equal(3, await UltimoAsync(propia));
        Assert.Equal(0, await UltimoAsync(deOtraSucursal));
    }

    // ---- numeración por las rutas: la orden es de la sesión y tiene hijos ajenos con el mismo identificador de orden ----

    private sealed record Ajenos(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Orden);

    private static async Task<int> VersionAsync(Ajenos x) =>
        (await x.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}", x.M.Asesor)).Cuerpo.GetProperty("version").GetInt32();

    private static Task<RespuestaHttp> EnviarAsync(Ajenos x, string ruta, object cuerpo) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{EscenarioTaller.Ruta}/{x.Orden}/{ruta}", x.Jefe, cuerpo, EscenarioTaller.NuevoId());

    private static void Exigir(HttpStatusCode esperado, RespuestaHttp r) => Assert.True(r.Estado == esperado, $"esperado {(int)esperado}; real {(int)r.Estado} {r.Texto}");

    private static Task<long> MayorAsync(EscenarioDeSesion e, string tabla, string orden) =>
        e.ContarAsync(tabla, $"orden_id = UUID_TO_BIN('{orden}') AND empresa_id = {B(EmpresaA)} AND sucursal_id = {B(SucursalA)}");

    private static async Task ExigirNumeroAsync(EscenarioDeSesion e, string tabla, string orden, string filtro, int numero) =>
        Assert.Equal(1, await e.ContarAsync(tabla, $"orden_id = UUID_TO_BIN('{orden}') AND empresa_id = {B(EmpresaA)} AND sucursal_id = {B(SucursalA)} AND {filtro} AND numero = {numero}"));

    private async Task<Ajenos> AjenosAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync(
            "jefe",
            [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.diagnostico.registrar"]);
        var x = new Ajenos(e, t, m, jefe, (await m.AbiertaAsync()).Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        Exigir(HttpStatusCode.OK, await e.PublicarAsync($"{EscenarioTaller.Ruta}/{x.Orden}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) }));
        return x;
    }

    /// <summary>Hijos de otra sucursal (números 7 y 70) y de otra empresa (9 y 90; el 8 queda libre para que un MAX sin alcance falle por aserción y no por llave repetida) con el identificador de la orden propia; ninguna ruta los produciría.</summary>
    private static async Task SembrarAjenosAsync(EscenarioDeSesion e, Guid orden)
    {
        var (registro, _) = await e.CrearUsuarioConRolAsync("ajeno-1012", ["tal.orden.consultar"]);
        foreach (var (empresa, sucursal, numero) in new[] { (EmpresaA, OtraSucursal, 7), (OtraEmpresa, SucursalA, 9) })
        {
            await EventoAsync(e, orden, numero * 10, empresa, sucursal);
            var presupuesto = await PresupuestoAsync(e, orden, numero * 10, "rechazado", registro.Id, empresa, sucursal);
            await e.EjecutarAsync(
                "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) VALUES ("
                + $"{B(Guid.NewGuid())}, {B(empresa)}, {B(sucursal)}, {B(orden)}, {numero}, 'Hallazgo ajeno ficticio', 'baja', 'necesario', 'diagnostico', 'abierto', {B(registro.Id)}, UTC_TIMESTAMP(3))");
            await e.EjecutarAsync(
                "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
                + $"cantidad_presupuestada, cantidad_autorizada, estado, creado_en) VALUES ({B(Guid.NewGuid())}, {B(empresa)}, {B(sucursal)}, {B(orden)}, {numero}, {B(presupuesto)}, 'mano_obra', "
                + $"{B(Guid.NewGuid())}, 'MO', 'Mano de obra ajena', 'H', 'Hora', 0, 1, 0, 'rechazada', UTC_TIMESTAMP(3))");
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_BR_CORE_002_asignar_editar_y_registrar_hallazgo_numeran_la_bitacora_sin_contar_eventos_ajenos()
    {
        var x = await AjenosAsync();
        using var e = x.E;
        var (usuario, _) = await e.CrearUsuarioConRolAsync("tecnico-1012", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", x.M.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        Exigir(HttpStatusCode.Created, tecnico);
        await SembrarAjenosAsync(e, Guid.Parse(x.Orden));

        // Los renglones propios son consecutivos desde 1: tras cada ruta, el número nuevo es la cuenta de propios.
        async Task ExigirSiguienteAsync(string accionDeRuta, HttpStatusCode esperado, Func<Task<RespuestaHttp>> llamada)
        {
            var antes = (int)await MayorAsync(e, "tal_orden_evento", x.Orden);
            Exigir(esperado, await llamada());
            Assert.True(await MayorAsync(e, "tal_orden_evento", x.Orden) > antes, accionDeRuta);
            await ExigirNumeroAsync(e, "tal_orden_evento", x.Orden, "1 = 1", antes + 1);
        }

        await ExigirSiguienteAsync("asignar", HttpStatusCode.Created, async () => await x.E.ConClaveAsync(
            HttpMethod.Post, $"{EscenarioTaller.Ruta}/{x.Orden}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "diagnostico", tecnicoId = tecnico.Propiedad("id"), version = await VersionAsync(x) }, EscenarioTaller.NuevoId()));
        await ExigirSiguienteAsync("editar", HttpStatusCode.OK, async () => await e.ReemplazarAsync(
            $"{EscenarioTaller.Ruta}/{x.Orden}", x.M.Asesor, new { motivoIngreso = "Motivo editado ficticio", version = await VersionAsync(x) }));
        await ExigirSiguienteAsync("hallazgo", HttpStatusCode.Created, async () => await EnviarAsync(
            x, "hallazgos", new { hallazgoId = EscenarioTaller.NuevoId(), descripcion = "Balata gastada ficticia", gravedad = "alta", clase = "necesario", version = await VersionAsync(x) }));

        // El hallazgo propio es el 1, no el 8 ni el 10.
        await ExigirNumeroAsync(e, "tal_hallazgo", x.Orden, "origen = 'diagnostico'", 1);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_BR_CORE_002_presupuestar_autorizar_y_sustituir_numeran_versiones_y_bitacora_sin_contar_lo_ajeno()
    {
        var x = await AjenosAsync();
        using var e = x.E;
        var cara = await e.ProductoAsync(x.T, "TAL-1012-CARA", 987.65m, existencia: 5m);
        var barata = await e.ProductoAsync(x.T, "TAL-1012-REF", 123.45m, existencia: 5m);
        await SembrarAjenosAsync(e, Guid.Parse(x.Orden)); // versiones ajenas 70 y 90, eventos 70 y 90
        var propios = (int)await MayorAsync(e, "tal_orden_evento", x.Orden);

        var crear = await EnviarAsync(x, "presupuestos", new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) });
        Exigir(HttpStatusCode.Created, crear);
        Assert.Equal(1, crear.Cuerpo.GetProperty("version").GetInt32());
        Exigir(HttpStatusCode.Created, await EnviarAsync(x, "lineas", new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = barata, cantidad = 1m, version = await VersionAsync(x) }));
        var borrador = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}/presupuestos/1", x.Jefe);
        var enviado = await EnviarAsync(x, "presupuestos/1/enviar", new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) });
        Exigir(HttpStatusCode.OK, enviado);
        var linea = enviado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Exigir(HttpStatusCode.Created, await EnviarAsync(x, "autorizaciones", new
        {
            autorizacionId = EscenarioTaller.NuevoId(),
            presupuestoVersion = 1,
            presupuestoHuella = enviado.Propiedad("huella"),
            resultado = "total",
            lineasAutorizadas = new[] { linea },
            lineasRechazadas = Array.Empty<string>(),
            autorizo = "Chofer Ficticio",
            medio = "telefono",
            observaciones = "Autoriza por llamada",
            version = await VersionAsync(x),
        }));

        // La bitácora propia sigue consecutiva: el último número es la cuenta de renglones propios (no 71 ni 91).
        var despues = (int)await MayorAsync(e, "tal_orden_evento", x.Orden);
        Assert.True(despues > propios);
        await ExigirNumeroAsync(e, "tal_orden_evento", x.Orden, "1 = 1", despues);

        Exigir(HttpStatusCode.Created, await EnviarAsync(x, $"lineas/{linea}/sustituir", new { sustitucionId = EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = cara, cantidad = 1m, motivo = "Llegó otra marca", version = await VersionAsync(x) }));
        await ExigirNumeroAsync(e, "tal_orden_evento", x.Orden, "1 = 1", (int)await MayorAsync(e, "tal_orden_evento", x.Orden));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", $"orden_id = UUID_TO_BIN('{x.Orden}') AND empresa_id = {B(EmpresaA)} AND sucursal_id = {B(SucursalA)} AND es_complementario = 1 AND version_numero = 2"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_BR_CORE_002_la_recomendacion_y_el_cargo_del_rechazo_no_cuentan_hallazgos_ni_lineas_ajenas()
    {
        var x = await AjenosAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-1012-MO", 251.37m, tipo: "servicio");
        var diagnostico = await e.ProductoAsync(x.T, "TAL-1012-DIAG", 350.37m, tipo: "concepto");
        await e.ParametroAsync(x.T.Admin, "tal.diagnostico_cobrar_al_rechazar", "empresa", true);
        await e.ParametroAsync(x.T.Admin, "tal.concepto_diagnostico", "empresa", diagnostico);

        var crear = await EnviarAsync(x, "presupuestos", new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) });
        Exigir(HttpStatusCode.Created, crear);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        Exigir(HttpStatusCode.Created, await EnviarAsync(x, "lineas", new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = servicio, cantidad = 1m, version = await VersionAsync(x) }));
        var borrador = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}/presupuestos/{version}", x.Jefe);
        var enviado = await EnviarAsync(x, $"presupuestos/{version}/enviar", new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) });
        Exigir(HttpStatusCode.OK, enviado);
        await SembrarAjenosAsync(e, Guid.Parse(x.Orden));

        var lineas = enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).ToArray();
        Exigir(HttpStatusCode.Created, await EnviarAsync(x, "autorizaciones", new
        {
            autorizacionId = EscenarioTaller.NuevoId(),
            presupuestoVersion = version,
            presupuestoHuella = enviado.Propiedad("huella"),
            resultado = "rechazo",
            lineasAutorizadas = Array.Empty<string>(),
            lineasRechazadas = lineas,
            autorizo = "Chofer Ficticio",
            medio = "telefono",
            observaciones = "Rechaza por llamada",
            version = await VersionAsync(x),
        }));

        await ExigirNumeroAsync(e, "tal_hallazgo", x.Orden, "origen = 'rechazo'", 1); // sin contar los ajenos (7 y 9)
        await ExigirNumeroAsync(e, "tal_orden_linea", x.Orden, "tipo = 'concepto'", 2); // sin contar los ajenos (7 y 9)
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_BR_CORE_002_el_alcance_del_mecanico_no_cuenta_ordenes_ni_asignaciones_de_otra_empresa_ni_de_otra_sucursal()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("mecanico-970", ["tal.orden.consultar"]);
        var sesion = EscenarioDeSesion.SesionDe(usuario.Id);
        var tecnico = await TecnicoAsync(e, usuario.Id, EmpresaA, SucursalA);

        // Control: la orden y la asignación son de la sesión.
        var propia = await OrdenAsync(e, usuario.Id, EmpresaA, SucursalA);
        await AsignacionAsync(e, propia, tecnico, "responsable", EmpresaA, SucursalA);

        // La orden es de otra sucursal y la asignación dice la sucursal de la sesión.
        var ordenAjena = await OrdenAsync(e, usuario.Id, EmpresaA, OtraSucursal);
        await AsignacionAsync(e, ordenAjena, tecnico, "apoyo", EmpresaA, SucursalA);

        // La orden es de la sucursal pero de otra empresa (solo un SQL lo siembra).
        var ordenDeOtraEmpresa = await OrdenAsync(e, usuario.Id, OtraEmpresa, SucursalA);
        await AsignacionAsync(e, ordenDeOtraEmpresa, tecnico, "apoyo", EmpresaA, SucursalA);

        // La orden es de la sesión y la asignación es de otra sucursal / de otra empresa.
        var asignadaEnOtraSucursal = await OrdenAsync(e, usuario.Id, EmpresaA, SucursalA);
        await AsignacionAsync(e, asignadaEnOtraSucursal, tecnico, "responsable", EmpresaA, OtraSucursal);
        var asignadaEnOtraEmpresa = await OrdenAsync(e, usuario.Id, EmpresaA, SucursalA);
        await AsignacionAsync(e, asignadaEnOtraEmpresa, tecnico, "responsable", OtraEmpresa, SucursalA);

        Task<bool> Puede(Guid orden) => e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<AlcanceDelTecnico>(s, new ContextoFijo(sesion), new SinPermisos()).PuedeAsync(orden, CancellationToken.None));
        Task<bool> Termina(Guid orden) => e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<AlcanceDelTecnico>(s, new ContextoFijo(sesion), new SinPermisos()).PuedeTerminarTrabajoAsync(orden, CancellationToken.None));

        Assert.True(await Puede(propia));
        Assert.False(await Puede(ordenAjena));
        Assert.False(await Puede(ordenDeOtraEmpresa));
        Assert.False(await Puede(asignadaEnOtraSucursal));
        Assert.False(await Puede(asignadaEnOtraEmpresa));

        Assert.True(await Termina(propia));
        Assert.False(await Termina(asignadaEnOtraSucursal));
        Assert.False(await Termina(asignadaEnOtraEmpresa));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_BR_CORE_002_BR_INV_001_lo_devuelto_en_ventas_de_una_linea_solo_lee_cierres_y_ligas_de_la_empresa_y_la_sucursal_de_la_sesion()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("almacen-970", ["tal.orden.consultar"]);
        var propio = (EmpresaA, SucursalA);
        var actor = new Actor(EmpresaA, SucursalA, usuario.Id, null);

        async Task<IReadOnlyList<Guid>> DocumentosPedidosAsync((Guid Empresa, Guid Sucursal) liga, (Guid Empresa, Guid Sucursal) cierre)
        {
            var linea = await LigaAsync(e, usuario.Id, liga, cierre).WaitAsync(TimeSpan.FromSeconds(40));
            return await e.EnOperacionAsync(async s =>
            {
                var contado = new DocumentosContados(s.GetRequiredService<IConsultaDeDocumentos>());
                var surtido = ActivatorUtilities.CreateInstance<SurtirRefacciones>(s, new ContextoFijo(EscenarioDeSesion.SesionDe(usuario.Id)), (IConsultaDeDocumentos)contado);
                _ = await surtido.DevueltaEnVentasAsync(actor, linea, CancellationToken.None);
                return contado.Pedidos;
            }).WaitAsync(TimeSpan.FromSeconds(40));
        }

        Assert.Single(await DocumentosPedidosAsync(propio, propio)); // control: la liga y el cierre son de la sesión
        Assert.Empty(await DocumentosPedidosAsync((EmpresaA, OtraSucursal), propio)); // liga de otra sucursal
        Assert.Empty(await DocumentosPedidosAsync(propio, (EmpresaA, OtraSucursal))); // cierre de otra sucursal
        Assert.Empty(await DocumentosPedidosAsync((OtraEmpresa, SucursalA), propio)); // liga de otra empresa
        Assert.Empty(await DocumentosPedidosAsync(propio, (OtraEmpresa, SucursalA))); // cierre de otra empresa
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_BR_CORE_002_los_cierres_de_documentos_por_seguir_no_cuentan_autorizaciones_ni_presupuestos_de_otra_empresa_con_la_misma_sucursal()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (asesor, _) = await e.CrearUsuarioConRolAsync("asesor-970b", ["tal.orden.consultar"]);
        var orden = await OrdenAsync(e, asesor.Id, EmpresaA, SucursalA);
        var version = await PresupuestoAsync(e, orden, 1, "autorizado", asesor.Id, EmpresaA, SucursalA);
        var buena = await AutorizacionAsync(e, orden, version, asesor.Id, "2030-06-10 12:00:00", EmpresaA, SucursalA);

        // Una autorización tardía de otra empresa sobre la misma versión: no es convertida de esta.
        _ = await AutorizacionAsync(e, orden, version, asesor.Id, "2030-06-11 12:00:00", OtraEmpresa, SucursalA);

        // Una anterior de otra empresa que dice corregir a la buena: ni la corrige ni es su primera vez.
        _ = await AutorizacionAsync(e, orden, version, asesor.Id, "2030-05-01 12:00:00", OtraEmpresa, SucursalA, corrige: buena);

        // Lo mismo, de otra sucursal de la misma empresa: una tardía sobre la misma versión y una anterior que dice corregir a la tardía de esa sucursal.
        var tardiaOtraSucursal = await AutorizacionAsync(e, orden, version, asesor.Id, "2030-06-11 12:00:00", EmpresaA, OtraSucursal);
        var ordenOtraSucursal = await OrdenAsync(e, asesor.Id, EmpresaA, OtraSucursal);
        var versionOtraSucursal = await PresupuestoAsync(e, ordenOtraSucursal, 1, "autorizado", asesor.Id, EmpresaA, OtraSucursal);
        _ = await AutorizacionAsync(e, orden, version, asesor.Id, "2030-05-01 12:00:00", EmpresaA, OtraSucursal, corrige: tardiaOtraSucursal); // la llave única admite una sola corrección por autorización

        // Una autorización de esta sucursal sobre un presupuesto de otra sucursal, y un presupuesto enviado y vencido de otra sucursal.
        _ = await AutorizacionAsync(e, ordenOtraSucursal, versionOtraSucursal, asesor.Id, "2030-06-13 12:00:00", EmpresaA, SucursalA);
        var ordenVencidaOtraSucursal = await OrdenAsync(e, asesor.Id, EmpresaA, OtraSucursal);
        _ = await PresupuestoAsync(e, ordenVencidaOtraSucursal, 1, "enviado", asesor.Id, EmpresaA, OtraSucursal, vigente: "2030-06-05");

        // Una autorización de esta sucursal sobre un presupuesto de otra empresa: la versión no es de aquí.
        var ordenAjena = await OrdenAsync(e, asesor.Id, OtraEmpresa, SucursalA);
        var versionAjena = await PresupuestoAsync(e, ordenAjena, 1, "autorizado", asesor.Id, OtraEmpresa, SucursalA);
        _ = await AutorizacionAsync(e, ordenAjena, versionAjena, asesor.Id, "2030-06-12 12:00:00", EmpresaA, SucursalA);

        // Un presupuesto enviado y vencido de otra empresa: no es vencido de esta.
        var ordenVencida = await OrdenAsync(e, asesor.Id, OtraEmpresa, SucursalA);
        _ = await PresupuestoAsync(e, ordenVencida, 1, "enviado", asesor.Id, OtraEmpresa, SucursalA, vigente: "2030-06-05");

        var junio = new PeriodoDeCierres(
            new DateOnly(2030, 6, 1), new DateOnly(2030, 6, 30), new DateTimeOffset(2030, 6, 1, 6, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 7, 1, 6, 0, 0, TimeSpan.Zero), new DateOnly(2030, 7, 5));
        var cierres = await e.EnOperacionAsync(s => s.GetServices<IDocumentosPorSeguir>().Single(f => f.Tipo == "tal.presupuesto").CierresAsync(new AlcanceDeSeguimiento(EmpresaA, SucursalA, null), junio, CancellationToken.None));

        Assert.Equal(new CierresDeDocumentos(1, 0, 0), cierres);
    }
}

/// <summary>
/// IT-970, criterio 1 por la ruta real (BR-CORE-001 y BR-CORE-002): asignar un técnico y editar una orden cuya orden es REAL pero de otra sucursal, o de otra empresa, responde 404 «core.no_existe» con el mismo cuerpo que un
/// identificador inexistente, sin cambiar filas ni valores (CHECKSUM, salvo el registro de idempotencia) y con control posterior: la misma llamada con la orden de vuelta en su alcance responde 201 o 200. Las variantes de empresa y de
/// sucursal van separadas. Reingresar ya lo cubren las pruebas de la fila 37 de IT-1007 (otra sucursal y otra empresa). La orden se carga con su alcance antes de llegar a las consultas de sus hijos, así que por esta ruta quitar el
/// filtro de esas consultas no cambia la respuesta (equivalente declarado en la ficha); esas consultas las matan las pruebas directas de la clase anterior. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AlcanceEnRutasDeAsignarYEditarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tecnicos = "/api/v1/tal/tecnicos";

    private static async Task<List<string>> TablasDeLaOrdenAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string> { "tal_orden" };
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = 'orden_id' AND table_name LIKE 'tal\\_%'", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    /// <summary>Mueve la orden y sus hijos (no el técnico) a otra sucursal o a otra empresa, y comprueba que de verdad quedó fuera del alcance de la sesión.</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, Guid orden, string columna, Guid de, Guid a)
    {
        foreach (var tabla in await TablasDeLaOrdenAsync(e))
        {
            var clave = tabla == "tal_orden" ? "id" : "orden_id";
            await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = UUID_TO_BIN('{a}') WHERE {clave} = UUID_TO_BIN('{orden}') AND {columna} = UUID_TO_BIN('{de}')");
        }

        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND {columna} = UUID_TO_BIN('{a}')"));
    }

    private static async Task<Dictionary<string, long>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas.Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal)))
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    /// <summary>El cuerpo sin identificadores: el de correlación y los de recursos cambian en cada llamada; lo demás (código, título, detalle) debe ser idéntico.</summary>
    private static string SinIds(string texto) => Regex.Replace(texto, "([0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12})|[0-9a-f]{32}", "ID");

    private static void NoExiste(RespuestaHttp r, string contexto) =>
        Assert.True(r.Estado == HttpStatusCode.NotFound && r.Codigo == "core.no_existe", $"{contexto}: esperado 404 core.no_existe; real {(int)r.Estado} {r.Codigo} {r.Texto}");

    private sealed record Marco(EscenarioDeSesion E, MundoDeTaller M, Guid Orden, string Tecnico);

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("tecnico-a", ["tal.orden.consultar"]);
        var alta = await e.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var abierta = await m.AbiertaAsync();
        var id = abierta.Propiedad("id")!;
        var r = await e.PublicarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return new Marco(e, m, Guid.Parse(id), alta.Propiedad("id")!);
    }

    private static async Task<int> VersionAsync(Marco x) =>
        (await x.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}", x.M.Asesor)).Cuerpo.GetProperty("version").GetInt32();

    private static Task<RespuestaHttp> AsignarAsync(Marco x, Guid orden, int version, string clave) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, $"{EscenarioTaller.Ruta}/{orden}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.Tecnico, version }, clave);

    private static Task<RespuestaHttp> EditarAsync(Marco x, Guid orden, int version, string motivo) =>
        x.E.ReemplazarAsync($"{EscenarioTaller.Ruta}/{orden}", x.M.Asesor, new { motivoIngreso = motivo, version });

    /// <summary>Con la orden fuera del alcance: 404 core.no_existe, cuerpo igual al de un identificador inexistente y sin cambio de filas ni de valores; la orden vuelve a su alcance.</summary>
    private static async Task ExigirAjenaAsync(Marco x, string columna, Guid ajeno, Func<Guid, Task<RespuestaHttp>> llamada)
    {
        var inexistente = await llamada(Guid.NewGuid());
        NoExiste(inexistente, "inexistente");
        var propio = columna == "empresa_id" ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.SucursalId;
        await MoverAsync(x.E, x.Orden, columna, propio, ajeno);
        var antes = await FotoAsync(x.E);
        var r = await llamada(x.Orden);
        var despues = await FotoAsync(x.E);
        await MoverAsync(x.E, x.Orden, columna, ajeno, propio);
        NoExiste(r, "ajena por " + columna);
        Assert.Equal(SinIds(inexistente.Texto), SinIds(r.Texto));
        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
    }

    [Theory(Timeout = 300_000)]
    [InlineData("sucursal_id")]
    [InlineData("empresa_id")]
    public async Task BR_CORE_001_BR_CORE_002_asignar_con_una_orden_real_de_otra_sucursal_o_de_otra_empresa_responde_404_sin_efecto_y_la_propia_asigna(string columna)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var version = await VersionAsync(x);
        var ajeno = columna == "empresa_id" ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
        var clave = EscenarioTaller.NuevoId();

        await ExigirAjenaAsync(x, columna, ajeno, id => AsignarAsync(x, id, version, EscenarioTaller.NuevoId()));

        Assert.Equal(0, await e.ContarAsync("tal_asignacion"));
        var control = await AsignarAsync(x, x.Orden, version, clave);
        Assert.True(control.Estado == HttpStatusCode.Created, "control: esperado 201; real " + control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{x.Orden}')"));
    }

    [Theory(Timeout = 300_000)]
    [InlineData("sucursal_id")]
    [InlineData("empresa_id")]
    public async Task BR_CORE_001_BR_CORE_002_editar_con_una_orden_real_de_otra_sucursal_o_de_otra_empresa_responde_404_sin_efecto_y_la_propia_edita(string columna)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var version = await VersionAsync(x);
        var ajeno = columna == "empresa_id" ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;

        await ExigirAjenaAsync(x, columna, ajeno, id => EditarAsync(x, id, version, "Motivo editado ficticio"));

        Assert.Equal(0, await e.ContarAsync("tal_orden", "motivo_ingreso = 'Motivo editado ficticio'"));
        var control = await EditarAsync(x, x.Orden, version, "Motivo editado ficticio");
        Assert.True(control.Estado == HttpStatusCode.OK, "control: esperado 200; real " + control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden", "motivo_ingreso = 'Motivo editado ficticio'"));
    }
}
