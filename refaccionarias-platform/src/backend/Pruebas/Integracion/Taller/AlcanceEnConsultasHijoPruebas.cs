using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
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

        // Una operación por clase: cada una abre su propio alcance de datos.
        Assert.Equal(3, await e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<AsignarOrden>(s, new ContextoFijo(sesion)).UltimoNumeroDeEventoAsync(propia, CancellationToken.None)));
        Assert.Equal(3, await e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<EditarOrden>(s, new ContextoFijo(sesion)).UltimoNumeroDeEventoAsync(propia, CancellationToken.None)));
        Assert.Equal(0, await e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<AsignarOrden>(s, new ContextoFijo(sesion)).UltimoNumeroDeEventoAsync(deOtraSucursal, CancellationToken.None)));
        Assert.Equal(0, await e.EnOperacionAsync(s => ActivatorUtilities.CreateInstance<EditarOrden>(s, new ContextoFijo(sesion)).UltimoNumeroDeEventoAsync(deOtraSucursal, CancellationToken.None)));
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
            var linea = await LigaAsync(e, usuario.Id, liga, cierre);
            return await e.EnOperacionAsync(async s =>
            {
                var contado = new DocumentosContados(s.GetRequiredService<IConsultaDeDocumentos>());
                var surtido = ActivatorUtilities.CreateInstance<SurtirRefacciones>(s, new ContextoFijo(EscenarioDeSesion.SesionDe(usuario.Id)), (IConsultaDeDocumentos)contado);
                _ = await surtido.DevueltaEnVentasAsync(actor, linea, CancellationToken.None);
                return contado.Pedidos;
            });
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
