using System.Diagnostics;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-577 (OC-29; SPEC-TAL-005 §5.1, PA-1, PA-2, PA-3, PA-5 y P5; US-CRM-004, BR-CRM-004): presupuestos y recomendaciones de taller por el puerto <c>IDocumentosPorSeguir</c>, sin sesión.
/// Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class DocumentosPorSeguirDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateOnly Hoy = new(2030, 6, 15);

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static void Ok(RespuestaHttp r) => Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Estado + " " + r.Texto);

    private static Task<T> FuenteAsync<T>(EscenarioDeSesion e, string tipo, Func<IDocumentosPorSeguir, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IDocumentosPorSeguir>().Single(f => f.Tipo == tipo)));

    private static AlcanceDeSeguimiento Alcance(Guid? solo = null) => new(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, solo);

    private static FiltroDeSeguimiento Filtro(VistaDeSeguimiento vista, DateOnly? hoy = null, Guid? responsable = null, Guid? tercero = null) =>
        new(vista, hoy ?? Hoy, 2, 30, responsable, tercero);

    private static Task<PaginaDeDocumentosPorSeguir> ListarAsync(EscenarioDeSesion e, string tipo, FiltroDeSeguimiento filtro, Guid? solo = null, int saltar = 0, int tomar = 50) =>
        FuenteAsync(e, tipo, f => f.ListarAsync(Alcance(solo), filtro, saltar, tomar, CancellationToken.None));

    private static string[] Folios(PaginaDeDocumentosPorSeguir p) => [.. p.Elementos.Select(d => d.Folio)];

    // ---- siembra por SQL ----

    private sealed record Siembra(EscenarioDeSesion E, Guid Asesor, Guid Otro)
    {
        private int _folio = 100;

        public async Task<Guid> OrdenAsync(string estado, Guid? sucursal = null, Guid? cliente = null, Guid? asesor = null, Guid? empresa = null)
        {
            var id = Guid.NewGuid();
            var folio = ++_folio;
            await E.EjecutarAsync(
                "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
                + "unidad_descripcion, motivo_ingreso, asesor_id, entregada_en, cancelada_en, motivo_cancelacion, creado_en) VALUES ("
                + $"{B(id)}, {B(empresa ?? EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, 'S', {folio}, 'S{folio}', '{estado}', UTC_TIMESTAMP(3), {B(cliente ?? Guid.NewGuid())}, "
                + $"'Cliente {folio}', {B(Guid.NewGuid())}, {B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {B(asesor ?? Asesor)}, "
                + $"{(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {(estado == "cancelada" ? "'Ficticio'" : "NULL")}, UTC_TIMESTAMP(3))");
            return id;
        }

        public async Task<Guid> VersionAsync(
            Guid orden, int numero, string estado, string vigente, decimal total = 100m, Guid? enviadoPor = null, bool complementario = false, Guid? sucursal = null, string? actualizado = null, Guid? empresa = null)
        {
            var id = Guid.NewGuid();
            var enviado = estado != "borrador";
            await E.EjecutarAsync(
                "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, "
                + "enviado_por, motivo_descarte, actualizado_en, creado_en) VALUES ("
                + $"{B(id)}, {B(empresa ?? EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, {B(orden)}, {numero}, {(complementario ? 1 : 0)}, '{estado}', "
                + $"{(enviado ? $"'{vigente}'" : "NULL")}, 'MXN', 1, {total.ToString(CultureInfo.InvariantCulture)}, {(enviado ? "REPEAT('a', 64)" : "NULL")}, {(enviado ? "UTC_TIMESTAMP(3)" : "NULL")}, "
                + $"{(enviado ? B(enviadoPor ?? Asesor) : "NULL")}, {(estado == "descartado" ? "'Ficticio'" : "NULL")}, {(actualizado is null ? "NULL" : $"'{actualizado}'")}, UTC_TIMESTAMP(3))");
            return id;
        }

        public async Task<Guid> AutorizacionAsync(Guid orden, Guid version, string resultado, string cuando, Guid? corrige = null, Guid? sucursal = null)
        {
            var id = Guid.NewGuid();
            await E.EjecutarAsync(
                "INSERT INTO tal_autorizacion (id, empresa_id, sucursal_id, orden_id, presupuesto_id, presupuesto_huella, resultado, autorizo_nombre, medio, registro_id, autorizada_en, total_autorizado, "
                + "corrige_id, motivo_correccion, creado_en) VALUES ("
                + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, {B(orden)}, {B(version)}, REPEAT('a', 64), '{resultado}', 'Chofer ficticio', 'telefono', "
                + $"{B(Asesor)}, '{cuando}', 0, {(corrige is { } c ? B(c) : "NULL")}, {(corrige is null ? "NULL" : "'Ficticio'")}, UTC_TIMESTAMP(3))");
            return id;
        }

        public async Task<Guid> HallazgoAsync(Guid orden, int numero, string clase = "recomendacion", string estado = "abierto", Guid? sucursal = null, string creado = "2030-01-01", Guid? destino = null, Guid? empresa = null)
        {
            var id = Guid.NewGuid();
            await E.EjecutarAsync(
                "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, motivo_descarte, registro_id, atendido_orden_id, creado_en) VALUES ("
                + $"{B(id)}, {B(empresa ?? EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, {B(orden)}, {numero}, 'Trabajo ficticio', 'baja', '{clase}', 'diagnostico', '{estado}', "
                + $"{(estado == "descartado" ? "'Ficticio'" : "NULL")}, {B(Asesor)}, {(estado == "atendido" ? B(destino!.Value) : "NULL")}, '{creado}')");
            return id;
        }
    }

    /// <summary>Una línea de la orden con su copia en la versión y la decisión de la autorización: rechazada o autorizada.</summary>
    private static async Task LineaDecididaAsync(EscenarioDeSesion e, Guid orden, Guid version, Guid autorizacion, int numero, Guid? hallazgo, decimal importe, bool rechazada = true)
    {
        var (linea, copia, concepto) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var es = $"{B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}";
        var monto = importe.ToString(CultureInfo.InvariantCulture);
        await e.EjecutarAsync(
            "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
            + $"hallazgo_id, cantidad_presupuestada, cantidad_autorizada, estado, creado_en) VALUES ({B(linea)}, {es}, {B(orden)}, {numero}, {B(version)}, 'mano_obra', {B(concepto)}, 'MO', 'Mano de obra', "
            + $"'H', 'Hora', 0, {(hallazgo is { } h ? B(h) : "NULL")}, 1, {(rechazada ? 0 : 1)}, '{(rechazada ? "rechazada" : "autorizada")}', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto_linea (id, empresa_id, sucursal_id, presupuesto_id, orden_linea_id, numero, cantidad, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, unidad_nombre, "
            + "maneja_existencias, precio_lista, descuento_tipo, descuento_porcentaje, descuento_monto, precio_aplicado, base, impuestos, importe, creado_en) VALUES ("
            + $"{B(copia)}, {es}, {B(version)}, {B(linea)}, {numero}, 1, 'mano_obra', {B(concepto)}, 0, 'MO', 'Mano de obra', 'H', 'Hora', 0, {monto}, 'ninguno', 0, 0, {monto}, {monto}, 0, {monto}, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO tal_autorizacion_linea (id, empresa_id, sucursal_id, autorizacion_id, orden_linea_id, presupuesto_linea_id, decision, cantidad_autorizada, creado_en) VALUES ("
            + $"{B(Guid.NewGuid())}, {es}, {B(autorizacion)}, {B(linea)}, {B(copia)}, '{(rechazada ? "rechazada" : "autorizada")}', {(rechazada ? 0 : 1)}, UTC_TIMESTAMP(3))");
    }

    private static async Task<Siembra> SiembraAsync(EscenarioDeSesion e)
    {
        var (asesor, _) = await e.CrearUsuarioConRolAsync("asesor-s", ["tal.orden.consultar"]);
        var (otro, _) = await e.CrearUsuarioConRolAsync("otro-s", ["tal.orden.consultar"]);
        return new Siembra(e, asesor.Id, otro.Id);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CRM_004_las_dos_fuentes_declaran_el_contrato_de_la_tabla_5_1()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var fuentes = await e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IDocumentosPorSeguir>().Where(f => f.Modulo == "tal")
            .Select(f => (f.Tipo, f.Titulo, f.PermisoRequerido, f.PermisoVerTodos)).OrderBy(f => f.Tipo, StringComparer.Ordinal).ToList()));

        Assert.Equal(
            [
                ("tal.presupuesto", "Presupuestos de taller", "tal.presupuesto.elaborar", "tal.orden.consultar_todas"),
                ("tal.recomendacion", "Trabajos recomendados", "tal.presupuesto.elaborar", "tal.orden.consultar_todas"),
            ],
            fuentes);
    }

    [Fact(Timeout = 240_000)]
    public async Task PA_5_BR_CORE_002_US_CRM_004_presupuestos_por_vista_alcance_filtros_y_estados()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = await SiembraAsync(e);
        var cliente = Guid.NewGuid();

        var o1 = await s.OrdenAsync("presupuestada"); // S101
        var reemplazada = await s.VersionAsync(o1, 1, "reemplazado", "2030-06-25");
        _ = await s.VersionAsync(o1, 2, "enviado", "2030-06-20", 1234.56m);
        var o2 = await s.OrdenAsync("presupuestada", cliente: cliente); // S102
        var porVencer = await s.VersionAsync(o2, 1, "enviado", "2030-06-16");
        var o3 = await s.OrdenAsync("presupuestada"); // S103
        _ = await s.VersionAsync(o3, 1, "enviado", "2030-06-10");
        var o4 = await s.OrdenAsync("en_proceso"); // S104
        _ = await s.VersionAsync(o4, 1, "autorizado", "2030-06-25");
        _ = await s.VersionAsync(o4, 2, "enviado", "2030-06-30", complementario: true);
        var o5 = await s.OrdenAsync("rechazada"); // S105
        _ = await s.VersionAsync(o5, 1, "rechazado", "2030-06-01");
        var ultimaRechazada = await s.VersionAsync(o5, 2, "rechazado", "2030-06-02");
        var borrador = await s.VersionAsync(o5, 3, "borrador", "2030-06-02");
        var o6 = await s.OrdenAsync("cancelada"); // S106: ni siquiera una «enviada» de una cancelada (DEC-265 D2)
        _ = await s.VersionAsync(o6, 1, "enviado", "2030-06-20", complementario: true);
        var o7 = await s.OrdenAsync("autorizada"); // S107
        _ = await s.VersionAsync(o7, 1, "autorizado", "2030-06-20");
        var o8 = await s.OrdenAsync("presupuestada", sucursal: EscenarioDeSesion.OtraSucursalId); // S108
        var ajena = await s.VersionAsync(o8, 1, "enviado", "2030-06-16", sucursal: EscenarioDeSesion.OtraSucursalId);
        var o9 = await s.OrdenAsync("presupuestada"); // S109: la envió otro
        var deOtro = await s.VersionAsync(o9, 1, "enviado", "2030-06-21", enviadoPor: s.Otro);
        var o10 = await s.OrdenAsync("presupuestada"); // S110: vencida hace años
        var antigua = await s.VersionAsync(o10, 1, "enviado", "2020-01-01");
        var o11 = await s.OrdenAsync("presupuestada", empresa: EscenarioDeSesion.OtraEmpresaId); // S111: de otra empresa
        var deOtraEmpresa = await s.VersionAsync(o11, 1, "enviado", "2030-06-16", empresa: EscenarioDeSesion.OtraEmpresaId);

        var abiertos = await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos));
        Assert.Equal(["S105 v2", "S102 v1", "S101 v2", "S109 v1", "S104 v2"], Folios(abiertos));
        Assert.Equal(5, abiertos.Total);
        var dos = abiertos.Elementos.Single(d => d.Folio == "S101 v2");
        Assert.Equal((1234.56m, "MXN", "presupuestada", (Guid?)s.Asesor, (DateOnly?)new DateOnly(2030, 6, 20), "Cliente 101"), (dos.Importe, dos.Moneda, dos.Estado, dos.ResponsableId, dos.VigenteHasta, dos.TerceroNombre));
        Assert.Equal("rechazada", abiertos.Elementos[0].Estado);

        Assert.Equal(["S102 v1"], Folios(await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.PorVencer))));
        var vencidos = await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Vencidos));
        Assert.Equal(["S103 v1"], Folios(vencidos));
        Assert.Equal("vencida", vencidos.Elementos[0].Estado);

        // Quien solo ve lo suyo, el filtro de responsable y el de tercero.
        Assert.DoesNotContain("S109 v1", Folios(await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos), s.Asesor)));
        Assert.Equal(["S109 v1"], Folios(await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos), s.Otro)));
        Assert.Equal(["S109 v1"], Folios(await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos, responsable: s.Otro))));
        Assert.Equal(["S102 v1"], Folios(await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos, tercero: cliente))));

        // Paginación y «solo el total».
        Assert.Equal(["S102 v1", "S101 v2"], Folios(await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos), saltar: 1, tomar: 2)));
        var soloTotal = await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos), tomar: 0);
        Assert.Equal((5, 0), (soloTotal.Total, soloTotal.Elementos.Count));

        // Los pedidos, en cualquier estado; ni el borrador ni lo de otra sucursal ni, con alcance propio, lo de otro.
        Guid[] pedidos = [reemplazada, porVencer, ultimaRechazada, borrador, ajena, deOtro, antigua, deOtraEmpresa];
        var todos = await FuenteAsync(e, "tal.presupuesto", f => f.ObtenerAsync(Alcance(), pedidos, CancellationToken.None));
        Assert.Equal(["presupuestada", "presupuestada", "rechazada", "reemplazada", "vencida"], todos.Values.Select(d => d.Estado).Order(StringComparer.Ordinal));
        Assert.False(todos.ContainsKey(borrador));
        Assert.False(todos.ContainsKey(ajena));
        Assert.False(todos.ContainsKey(deOtraEmpresa));
        var propios = await FuenteAsync(e, "tal.presupuesto", f => f.ObtenerAsync(Alcance(s.Asesor), pedidos, CancellationToken.None));
        Assert.False(propios.ContainsKey(deOtro));
        Assert.Equal(4, propios.Count);
    }

    [Fact(Timeout = 240_000)]
    public async Task P5_los_cierres_cuentan_convertidas_perdidas_y_vencidas_sin_mezclar_el_vencido_con_el_perdido()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = await SiembraAsync(e);

        async Task<(Guid Orden, Guid Version)> CasoAsync(string estado, string vigente, Guid? sucursal = null, Guid? enviadoPor = null, string? actualizado = null, string estadoOrden = "entregada")
        {
            var orden = await s.OrdenAsync(estadoOrden, sucursal: sucursal);
            return (orden, await s.VersionAsync(orden, 1, estado, vigente, sucursal: sucursal, enviadoPor: enviadoPor, actualizado: actualizado));
        }

        // Autorizadas y rechazadas en junio.
        foreach (var (resultado, estado, cuando, quien) in new[]
        {
            ("total", "autorizado", "2030-06-10 18:00:00", s.Asesor), ("parcial", "autorizado", "2030-06-11 18:00:00", s.Otro), ("rechazo", "rechazado", "2030-06-12 18:00:00", s.Asesor),
        })
        {
            var (o, v) = await CasoAsync(estado, "2030-06-30", enviadoPor: quien);
            _ = await s.AutorizacionAsync(o, v, resultado, cuando);
        }

        // Rechazo corregido a autorizado en junio: solo convertida. Autorizada en mayo y corregida en junio: no vuelve a contar.
        var (o10, v10) = await CasoAsync("autorizado", "2030-06-30");
        var primera = await s.AutorizacionAsync(o10, v10, "rechazo", "2030-06-12 18:00:00");
        _ = await s.AutorizacionAsync(o10, v10, "total", "2030-06-13 18:00:00", primera);
        var (o11, v11) = await CasoAsync("autorizado", "2030-06-30");
        var mayo = await s.AutorizacionAsync(o11, v11, "total", "2030-05-20 18:00:00");
        _ = await s.AutorizacionAsync(o11, v11, "parcial", "2030-06-02 18:00:00", mayo);

        // Vencidas sin respuesta: enviada, descartada ya vencida y reemplazada a las 01:00 locales del día siguiente (07:00 universal; la zona desfasa 6 horas).
        _ = await CasoAsync("enviado", "2030-06-05");
        _ = await CasoAsync("descartado", "2030-06-05", actualizado: "2030-06-20 12:00:00");
        _ = await CasoAsync("reemplazado", "2030-06-05", actualizado: "2030-06-06 07:00:00");

        // No vencidas: reemplazada antes de vencer, reemplazada a las 23:00 locales de su último día, con vigencia en julio o en mayo.
        _ = await CasoAsync("reemplazado", "2030-06-20", actualizado: "2030-06-10 12:00:00");
        _ = await CasoAsync("reemplazado", "2030-06-05", actualizado: "2030-06-06 05:00:00");
        _ = await CasoAsync("enviado", "2030-07-20");
        _ = await CasoAsync("enviado", "2030-05-20");

        // De otra sucursal, nada.
        var (oa, va) = await CasoAsync("rechazado", "2030-06-30", EscenarioDeSesion.OtraSucursalId);
        _ = await s.AutorizacionAsync(oa, va, "rechazo", "2030-06-12 18:00:00", sucursal: EscenarioDeSesion.OtraSucursalId);
        _ = await CasoAsync("enviado", "2030-06-05", EscenarioDeSesion.OtraSucursalId);

        var junio = new PeriodoDeCierres(
            new DateOnly(2030, 6, 1), new DateOnly(2030, 6, 30), new DateTimeOffset(2030, 6, 1, 6, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 7, 1, 6, 0, 0, TimeSpan.Zero), new DateOnly(2030, 7, 5));
        var cierres = await FuenteAsync(e, "tal.presupuesto", f => f.CierresAsync(Alcance(), junio, CancellationToken.None));
        Assert.Equal(new CierresDeDocumentos(3, 3, 1), cierres);
        var propios = await FuenteAsync(e, "tal.presupuesto", f => f.CierresAsync(Alcance(s.Otro), junio, CancellationToken.None));
        Assert.Equal(new CierresDeDocumentos(1, 0, 0), propios);
        var recomendaciones = await FuenteAsync(e, "tal.recomendacion", f => f.CierresAsync(Alcance(), junio, CancellationToken.None));
        Assert.Equal(new CierresDeDocumentos(0, 0, 0), recomendaciones);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_BR_CORE_002_los_cierres_no_cuentan_autorizaciones_ni_presupuestos_de_otra_sucursal()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = await SiembraAsync(e);
        var orden = await s.OrdenAsync("entregada");
        var version = await s.VersionAsync(orden, 1, "autorizado", "2030-06-30");
        _ = await s.AutorizacionAsync(orden, version, "total", "2030-06-10 18:00:00");

        // Una autorización de otra sucursal sobre la versión propia no es una conversión más.
        _ = await s.AutorizacionAsync(orden, version, "total", "2030-06-11 18:00:00", sucursal: EscenarioDeSesion.OtraSucursalId);

        // Una autorización de la sucursal sobre una versión de otra sucursal no se cuenta: la versión no es de aquí.
        var ajena = await s.OrdenAsync("entregada", sucursal: EscenarioDeSesion.OtraSucursalId);
        var versionAjena = await s.VersionAsync(ajena, 1, "rechazado", "2030-06-30", sucursal: EscenarioDeSesion.OtraSucursalId);
        _ = await s.AutorizacionAsync(ajena, versionAjena, "rechazo", "2030-06-12 18:00:00");

        var junio = new PeriodoDeCierres(
            new DateOnly(2030, 6, 1), new DateOnly(2030, 6, 30), new DateTimeOffset(2030, 6, 1, 6, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 7, 1, 6, 0, 0, TimeSpan.Zero), new DateOnly(2030, 7, 5));
        Assert.Equal(new CierresDeDocumentos(1, 0, 0), await FuenteAsync(e, "tal.presupuesto", f => f.CierresAsync(Alcance(), junio, CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task PA_5_US_CRM_004_recomendaciones_pendientes_de_cualquier_estado_de_orden_sin_las_atendidas_ni_descartadas()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = await SiembraAsync(e);
        var cliente = Guid.NewGuid();
        var entregada = await s.OrdenAsync("entregada", cliente: cliente); // S101
        var cancelada = await s.OrdenAsync("cancelada", asesor: s.Otro); // S102
        var destino = await s.OrdenAsync("recibida"); // S103
        var ajena = await s.OrdenAsync("entregada", sucursal: EscenarioDeSesion.OtraSucursalId); // S104

        var pendiente = await s.HallazgoAsync(entregada, 1, creado: "2030-01-02");
        _ = await s.HallazgoAsync(cancelada, 1, creado: "2030-01-03");
        var atendido = await s.HallazgoAsync(entregada, 2, estado: "atendido", destino: destino);
        var descartado = await s.HallazgoAsync(entregada, 3, estado: "descartado");
        var necesario = await s.HallazgoAsync(entregada, 4, clase: "necesario");
        var deOtraSucursal = await s.HallazgoAsync(ajena, 1, sucursal: EscenarioDeSesion.OtraSucursalId);
        var otraEmpresa = await s.OrdenAsync("entregada", empresa: EscenarioDeSesion.OtraEmpresaId); // S105
        var deOtraEmpresa = await s.HallazgoAsync(otraEmpresa, 1, empresa: EscenarioDeSesion.OtraEmpresaId);

        var todas = await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos));
        Assert.Equal(["S102 h1", "S101 h1"], Folios(todas));
        Assert.Equal(2, todas.Total);
        var una = todas.Elementos[1];
        Assert.Equal((0.00m, "pendiente", (DateOnly?)null, (Guid?)s.Asesor, cliente), (una.Importe, una.Estado, una.VigenteHasta, una.ResponsableId, una.TerceroId));
        Assert.NotEqual(string.Empty, una.Moneda);

        Assert.Equal(["S101 h1"], Folios(await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos), s.Asesor)));
        Assert.Equal(["S102 h1"], Folios(await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos, responsable: s.Otro))));
        Assert.Equal(["S101 h1"], Folios(await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos, tercero: cliente))));
        Assert.Equal(0, (await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.PorVencer))).Total);
        Assert.Equal(0, (await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Vencidos))).Total);

        var pedidas = await FuenteAsync(e, "tal.recomendacion", f => f.ObtenerAsync(Alcance(), [pendiente, atendido, descartado, necesario, deOtraSucursal, deOtraEmpresa], CancellationToken.None));
        Assert.Equal(["atendida", "descartada", "pendiente"], pedidas.Values.Select(d => d.Estado).Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 240_000)]
    public async Task P4_DEC_265_el_importe_es_el_de_la_ultima_version_que_rechazo_lineas_del_hallazgo()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = await SiembraAsync(e);
        var orden = await s.OrdenAsync("en_proceso");
        var hallazgo = await s.HallazgoAsync(orden, 1);

        async Task<(Guid Version, Guid Autorizacion)> VersionDecididaAsync(int numero, string resultado)
        {
            var version = await s.VersionAsync(orden, numero, resultado == "rechazo" ? "rechazado" : "autorizado", "2030-06-30", complementario: numero > 1);
            return (version, await s.AutorizacionAsync(orden, version, resultado, $"2030-06-0{numero} 18:00:00"));
        }

        var (v1, a1) = await VersionDecididaAsync(1, "rechazo");
        await LineaDecididaAsync(e, orden, v1, a1, 1, hallazgo, 100m);
        var (v2, a2) = await VersionDecididaAsync(2, "rechazo");
        await LineaDecididaAsync(e, orden, v2, a2, 2, hallazgo, 250m);

        async Task<decimal> ImporteAsync() => Assert.Single((await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos))).Elementos).Importe;
        Assert.Equal(250m, await ImporteAsync());

        // Un complementario posterior ajeno (autoriza una línea sin hallazgo y rechaza otra de otro origen) no lo pone en cero.
        var (v3, a3) = await VersionDecididaAsync(3, "parcial");
        await LineaDecididaAsync(e, orden, v3, a3, 3, null, 900m, rechazada: false);
        await LineaDecididaAsync(e, orden, v3, a3, 4, null, 800m);
        Assert.Equal(250m, await ImporteAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task PA_1_PA_2_PA_3_CP_CRM_51_del_envio_al_rechazo_y_a_la_atencion_de_la_recomendacion()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync(
            "jefe",
            [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "crm.actividad.registrar"]);
        var soloSuyo = await e.UsuarioConLimitesAsync("propio", ["tal.presupuesto.elaborar", "tal.orden.consultar", "crm.actividad.registrar"]);
        var sinElaborar = await e.UsuarioConLimitesAsync("sinelaborar", ["tal.orden.consultar", "tal.orden.consultar_todas", "crm.actividad.registrar"]);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var frenos = await e.ProductoAsync(t, "TAL-SEG-MO1", 350m, tipo: "servicio");
        var ajuste = await e.ProductoAsync(t, "TAL-SEG-MO2", 200m, tipo: "servicio");

        async Task<(string Ruta, string Orden, string Folio)> AbrirYRecibirAsync(bool confirmar)
        {
            var abierta = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, confirmar: confirmar ? true : null));
            var orden = abierta.Propiedad("id")!;
            var ruta = $"{EscenarioTaller.Ruta}/{orden}";
            Ok(await e.PublicarAsync($"{ruta}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(ruta) }));
            return (ruta, orden, abierta.Propiedad("folio")!);
        }

        async Task<int> VersionAsync(string ruta) => (await e.ObtenerAsync(ruta, m.Asesor)).Cuerpo.GetProperty("version").GetInt32();
        Task<RespuestaHttp> EnviarAsync(HttpMethod metodo, string ruta, string token, object cuerpo) => e.ConClaveAsync(metodo, ruta, token, cuerpo, EscenarioTaller.NuevoId());

        var (ruta, _, folio) = await AbrirYRecibirAsync(false);
        var crear = await EnviarAsync(HttpMethod.Post, $"{ruta}/presupuestos", jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(ruta) });
        Ok(crear);
        var numero = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var concepto in new[] { frenos, ajuste })
        {
            Ok(await EnviarAsync(HttpMethod.Post, $"{ruta}/lineas", jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = concepto, cantidad = 1m, version = await VersionAsync(ruta) }));
        }

        var borrador = await e.ObtenerAsync($"{ruta}/presupuestos/{numero}", jefe);
        var enviado = await EnviarAsync(HttpMethod.Post, $"{ruta}/presupuestos/{numero}/enviar", jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(ruta) });
        Ok(enviado);
        var total = enviado.Cuerpo.GetProperty("total").GetDecimal();
        Assert.Equal(550m, total);

        // PA-1: aparece en «Presupuestos de taller» de quien lo envió, y solo en la suya.
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime.AddHours(-6));
        var abiertos = await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos, hoy));
        var doc = Assert.Single(abiertos.Elementos);
        Assert.Equal(($"{folio} v1", 550m, "presupuestada", Guid.Parse(m.Cliente)), (doc.Folio, doc.Importe, doc.Estado, doc.TerceroId));

        async Task<string[]> FuentesDeAsync(string token)
        {
            var r = await e.ObtenerAsync("/api/v1/crm/seguimiento", token);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Estado + " " + r.Texto);
            return [.. r.Cuerpo.GetProperty("fuentes").EnumerateArray().Select(f => f.GetProperty("tipo").GetString()!).Where(x => x.StartsWith("tal.", StringComparison.Ordinal))];
        }

        // PA-3: sin elaborar no se ofrece; sin ver a todos, solo lo suyo (nada).
        Assert.Equal(["tal.presupuesto", "tal.recomendacion"], await FuentesDeAsync(jefe));
        Assert.Empty(await FuentesDeAsync(sinElaborar));
        var propio = await e.ObtenerAsync("/api/v1/crm/seguimiento?tipo=tal.presupuesto", soloSuyo);
        Ok(propio);
        Assert.Equal(0, propio.Cuerpo.GetProperty("total").GetInt32());

        // PA-2: rechazo total de dos líneas sin hallazgo común: dos recomendaciones con el importe de su línea; el presupuesto queda como rechazado.
        var lineas = enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).ToArray();
        Ok(await EnviarAsync(HttpMethod.Post, $"{ruta}/autorizaciones", jefe, new
        {
            autorizacionId = EscenarioTaller.NuevoId(),
            presupuestoVersion = numero,
            presupuestoHuella = enviado.Propiedad("huella"),
            resultado = "rechazo",
            lineasAutorizadas = Array.Empty<string>(),
            lineasRechazadas = lineas,
            autorizo = "Chofer Ficticio",
            medio = "telefono",
            observaciones = "Rechaza por llamada",
            version = await VersionAsync(ruta),
        }));
        var recomendaciones = await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos));
        Assert.Equal(2, recomendaciones.Total);
        Assert.Equal([200m, 350m], recomendaciones.Elementos.Select(d => d.Importe).Order());
        Assert.Equal([$"{folio} h1", $"{folio} h2"], Folios(recomendaciones).Order(StringComparer.Ordinal));
        var rechazado = Assert.Single((await ListarAsync(e, "tal.presupuesto", Filtro(VistaDeSeguimiento.Abiertos, hoy))).Elementos);
        Assert.Equal("rechazada", rechazado.Estado);

        var zona = TimeSpan.FromHours(6);
        var periodo = new PeriodoDeCierres(
            hoy.AddDays(-1), hoy.AddDays(1), new DateTimeOffset(hoy.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) + zona,
            new DateTimeOffset(hoy.AddDays(2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) + zona, hoy);
        Assert.Equal(new CierresDeDocumentos(0, 0, 1), await FuenteAsync(e, "tal.presupuesto", f => f.CierresAsync(Alcance(), periodo, CancellationToken.None)));

        // Atender una la quita (CP-CRM-51).
        var (_, otraOrden, _) = await AbrirYRecibirAsync(true);
        var atendida = recomendaciones.Elementos.Single(d => d.Importe == 350m).Id;
        Ok(await EnviarAsync(HttpMethod.Post, $"/api/v1/tal/hallazgos/{atendida}/atender", jefe, new { ordenId = otraOrden }));
        var quedan = await ListarAsync(e, "tal.recomendacion", Filtro(VistaDeSeguimiento.Abiertos));
        Assert.Equal((1, 200m), (quedan.Total, quedan.Elementos[0].Importe));
    }

    [Fact(Timeout = 280_000)]
    public async Task NFR_REN_05_las_fuentes_responden_en_500_ms_sobre_20000_ordenes()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = await SiembraAsync(e);
        const string Digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";
        var numeros = $"(SELECT a.d + 10 * b.d + 100 * c.d + 1000 * d.d + 10000 * f.d AS n FROM {Digitos} a, {Digitos} b, {Digitos} c, {Digitos} d, (SELECT 0 AS d UNION ALL SELECT 1) f) x";
        static string Id(char letra) => $"UNHEX(MD5(CONCAT('{letra}', n)))";
        var es = $"{B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}";
        var u = B(s.Asesor);

        // De cada 20: una presupuestada (enviado), una rechazada (con su línea rechazada y hallazgo), una en proceso con complementario enviado y el resto entregadas y autorizadas; la cuarta parte deja hallazgo.
        const string Clase = "ELT(1 + MOD(n, 20), 'presupuestada', 'rechazada', 'en_proceso')";
        var estadoOrden = $"COALESCE({Clase}, 'entregada')";
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + $"unidad_descripcion, motivo_ingreso, asesor_id, entregada_en, creado_en) SELECT {Id('o')}, {es}, 'W', n + 1, CONCAT('W', n + 1), {estadoOrden}, UTC_TIMESTAMP(3), {Id('c')}, "
            + $"CONCAT('Cliente ', n), {Id('n')}, {Id('t')}, CONCAT('VOL-', n), 'Unidad de volumen', 'Motivo ficticio', {u}, IF(MOD(n, 20) > 2, UTC_TIMESTAMP(3), NULL), UTC_TIMESTAMP(3) - INTERVAL n MINUTE FROM {numeros}");
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, enviado_por, creado_en) "
            + $"SELECT {Id('p')}, {es}, {Id('o')}, 1, IF(MOD(n, 20) = 2, 1, 0), ELT(1 + MOD(n, 20), 'enviado', 'rechazado', 'enviado'), '2030-06-20', 'MXN', 1, 100, REPEAT('a', 64), UTC_TIMESTAMP(3), {u}, UTC_TIMESTAMP(3) "
            + $"FROM {numeros} WHERE MOD(n, 20) < 3");
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, enviado_por, creado_en) "
            + $"SELECT {Id('p')}, {es}, {Id('o')}, 1, 'autorizado', '2030-06-20', 'MXN', 1, 100, REPEAT('a', 64), UTC_TIMESTAMP(3), {u}, UTC_TIMESTAMP(3) FROM {numeros} WHERE MOD(n, 20) >= 3");
        await e.EjecutarAsync(
            "INSERT INTO tal_autorizacion (id, empresa_id, sucursal_id, orden_id, presupuesto_id, presupuesto_huella, resultado, autorizo_nombre, medio, registro_id, autorizada_en, total_autorizado, creado_en) "
            + $"SELECT {Id('a')}, {es}, {Id('o')}, {Id('p')}, REPEAT('a', 64), IF(MOD(n, 20) = 1, 'rechazo', 'total'), 'Chofer ficticio', 'telefono', {u}, "
            + $"'2030-06-01' - INTERVAL MOD(n, 400) DAY, 0, UTC_TIMESTAMP(3) FROM {numeros} WHERE MOD(n, 20) = 1 OR MOD(n, 20) >= 3");
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) "
            + $"SELECT {Id('h')}, {es}, {Id('o')}, 1, 'Trabajo ficticio', 'baja', 'recomendacion', 'diagnostico', 'abierto', {u}, UTC_TIMESTAMP(3) - INTERVAL n MINUTE FROM {numeros} WHERE MOD(n, 4) = 1");
        await e.EjecutarAsync(
            "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, hallazgo_id, cantidad_presupuestada, estado, creado_en) "
            + $"SELECT {Id('l')}, {es}, {Id('o')}, 1, {Id('p')}, 'mano_obra', {Id('m')}, 'MO', 'Mano de obra', 'H', 'Hora', 0, {Id('h')}, 1, 'rechazada', UTC_TIMESTAMP(3) FROM {numeros} WHERE MOD(n, 20) = 1");
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto_linea (id, empresa_id, sucursal_id, presupuesto_id, orden_linea_id, numero, cantidad, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, unidad_nombre, "
            + "maneja_existencias, precio_lista, descuento_tipo, descuento_porcentaje, descuento_monto, precio_aplicado, base, impuestos, importe, creado_en) "
            + $"SELECT {Id('q')}, {es}, {Id('p')}, {Id('l')}, 1, 1, 'mano_obra', {Id('m')}, 0, 'MO', 'Mano de obra', 'H', 'Hora', 0, 100, 'ninguno', 0, 0, 100, 100, 0, 100, UTC_TIMESTAMP(3) FROM {numeros} WHERE MOD(n, 20) = 1");
        await e.EjecutarAsync(
            "INSERT INTO tal_autorizacion_linea (id, empresa_id, sucursal_id, autorizacion_id, orden_linea_id, presupuesto_linea_id, decision, cantidad_autorizada, creado_en) "
            + $"SELECT {Id('z')}, {es}, {Id('a')}, {Id('l')}, {Id('q')}, 'rechazada', 0, UTC_TIMESTAMP(3) FROM {numeros} WHERE MOD(n, 20) = 1");
        await e.EjecutarAsync("ANALYZE TABLE tal_orden, tal_presupuesto, tal_autorizacion, tal_hallazgo, tal_orden_linea, tal_presupuesto_linea, tal_autorizacion_linea");
        Assert.Equal(20_000, await e.ContarAsync("tal_orden"));

        async Task<(PaginaDeDocumentosPorSeguir Pagina, TimeSpan Mejor)> MedirAsync(string tipo, VistaDeSeguimiento vista)
        {
            var pagina = await ListarAsync(e, tipo, Filtro(vista), saltar: 0, tomar: 25);
            var mejor = TimeSpan.MaxValue;
            for (var i = 0; i < 3; i++)
            {
                var reloj = Stopwatch.StartNew();
                pagina = await ListarAsync(e, tipo, Filtro(vista), saltar: 0, tomar: 25);
                mejor = reloj.Elapsed < mejor ? reloj.Elapsed : mejor;
            }

            return (pagina, mejor);
        }

        var (abiertos, t1) = await MedirAsync("tal.presupuesto", VistaDeSeguimiento.Abiertos);
        var (_, t2) = await MedirAsync("tal.presupuesto", VistaDeSeguimiento.Vencidos);
        var (recomendaciones, t3) = await MedirAsync("tal.recomendacion", VistaDeSeguimiento.Abiertos);
        var relojC = Stopwatch.StartNew();
        var cierres = await FuenteAsync(e, "tal.presupuesto", f => f.CierresAsync(
            Alcance(),
            new PeriodoDeCierres(new DateOnly(2030, 5, 1), new DateOnly(2030, 5, 31), new DateTimeOffset(2030, 5, 1, 6, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 6, 1, 6, 0, 0, TimeSpan.Zero), Hoy),
            CancellationToken.None));
        var t4 = relojC.Elapsed;

        Assert.Equal(3_000, abiertos.Total);
        Assert.Equal(25, abiertos.Elementos.Count);
        Assert.Equal(5_000, recomendaciones.Total);
        Assert.True(cierres.Convertidos > 0 && cierres.Perdidos > 0);
        Assert.True(t1 <= TimeSpan.FromMilliseconds(500) && t2 <= TimeSpan.FromMilliseconds(500) && t3 <= TimeSpan.FromMilliseconds(500) && t4 <= TimeSpan.FromSeconds(2),
            $"abiertos {t1.TotalMilliseconds} ms, vencidos {t2.TotalMilliseconds} ms, recomendaciones {t3.TotalMilliseconds} ms, cierres {t4.TotalMilliseconds} ms");
    }
}
