using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Taller;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-610 (SPEC-SYN-005 §6 paso 4; ADR-015 punto 1; AC-V2-35): con la venta suspendida por <c>suspenderVenta</c>, las demás escrituras que crean o cobran un
/// documento responden 409 <c>syn.emergencia.activa</c> sin efecto: <c>POST /pos/cobros</c>, el cierre técnico del taller (<c>POST /tal/ordenes/{id}/cerrar</c>),
/// <c>POST /ven/documentos/{id}/aplicar-saldo-favor</c>, <c>POST /ven/devoluciones</c>, <c>POST /ven/documentos/{id}/cancelar</c>, <c>POST /ven/anticipos/{id}/aplicar</c>,
/// <c>/devolver</c>, <c>POST /pos/reembolsos</c> y <c>POST /tal/ordenes/{id}/pasar-a-credito</c>.
/// El 409 no queda bajo la clave de idempotencia: al reabrir, la misma petición se aplica. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaEnEscriturasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Codigo = "syn.emergencia.activa";
    private static readonly Guid Emergencia = Guid.Parse("00000000-0000-7000-8000-0000000e6101");
    private static readonly Guid Portal = Guid.Parse("00000000-0000-7000-8000-0000000e6109");

    /// <summary>Ejecuta la orden <c>suspenderVenta</c> como lo hace <see cref="EjecutarOrdenesDelCentral"/>, en su transacción y con el contexto del enlace.</summary>
    private static async Task SuspenderAsync(EscenarioDeSesion e)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var contexto = p.GetRequiredService<ContextoDeOrdenDelCentral>();
        contexto.EmpresaId = EscenarioDeSesion.EmpresaId;
        contexto.SucursalId = EscenarioDeSesion.SucursalId;
        var orden = p.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == "suspenderVenta");
        var r = (await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await orden.EjecutarAsync(new OrdenDelCentral(Guid.CreateVersion7(), "suspenderVenta", $"{{\"emergenciaId\":\"{Emergencia}\",\"epoca\":1}}", Portal), ct)),
            CancellationToken.None)).Valor;
        Assert.Equal("ejecutada", r.Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT610_1_AC_V2_35_con_la_venta_suspendida_el_cobro_responde_409_sin_pago_y_al_reabrir_la_misma_clave_cobra()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = await m.PendienteAsync(m.Cajero);
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'pos.pago.%'");

        await SuspenderAsync(e);

        object[] pago = [MarcoDeCobro.Pago("efectivo", 100m, id: Guid.Parse("00000000-0000-7000-8000-0000000e610a"))];
        var cobro = await m.CobrarAsync(m.Cajero, documento, pago, "emergencia-610-a");
        Assert.True(cobro.Estado == HttpStatusCode.Conflict && cobro.Codigo == Codigo, cobro.Texto);
        Assert.Equal(0, await e.ContarAsync("pos_pago"));
        Assert.Equal(eventosAntes, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'pos.pago.%'"));

        // La guardia corre después del permiso: sin pos.cobro.registrar sigue siendo 403.
        var sinCobro = await e.ConPermisosAsync("sincobro610", "ven.venta.crear");
        Assert.Equal(HttpStatusCode.Forbidden, (await m.CobrarAsync(sinCobro, documento, pago, "emergencia-610-b")).Estado);

        // Se reabre borrando la fila (IT-597 D6). El 409 no quedó bajo la clave: la misma petición ahora cobra.
        await e.EjecutarAsync("DELETE FROM syn_emergencia_local");
        var reintento = await m.CobrarAsync(m.Cajero, documento, pago, "emergencia-610-a");
        Assert.True(reintento.Estado == HttpStatusCode.Created, reintento.Texto);
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT610_2_AC_V2_35_con_la_venta_suspendida_el_cierre_tecnico_responde_409_sin_documento_y_al_reabrir_la_misma_clave_cierra()
    {
        var falla = new FallaDeTaller();
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var t = await e.TiendaAsync();
        var mundo = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.orden.cerrar"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", mundo.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", mundo.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", mundo.Asesor, new { codigo = "B6", nombre = "Bahía B6" });
        var ordenId = (await mundo.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(
            e, t, mundo, jefe, ordenId, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, ordenId);
        var servicio = await e.ProductoAsync(t, "TAL-EME-S", 500m, tipo: "servicio");
        var autorizada = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var orden = Actividades.Orden(x);
        var actividad = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, autorizada.Lineas[0]));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, actividad, "terminar", new { lineaRealizada = true })).Estado == HttpStatusCode.OK);
        var listo = await e.ConClaveAsync(HttpMethod.Post, $"{orden}/terminar-trabajo", jefe, new { version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        var pasa = await e.ConClaveAsync(
            HttpMethod.Post, $"{orden}/calidad", revisor,
            new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Prueba de patio", version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        var condiciones = await e.ObtenerAsync($"{orden}/condiciones-cierre", jefe);
        Assert.True(condiciones.Cuerpo.GetProperty("cumple").GetBoolean(), condiciones.Texto);
        var total = condiciones.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal();

        await SuspenderAsync(e);

        var cuerpo = new { cierreId = EscenarioTaller.NuevoId(), totalEsperado = total, version = await Actividades.VersionAsync(x) };
        const string clave = "emergencia-610-c";
        var cierre = await e.ConClaveAsync(HttpMethod.Post, $"{orden}/cerrar", jefe, cuerpo, clave);
        Assert.True(cierre.Estado == HttpStatusCode.Conflict && cierre.Codigo == Codigo, cierre.Texto);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("tal_cierre"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.%'"));

        // Sin permiso de cerrar sigue siendo 403.
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ConClaveAsync(HttpMethod.Post, $"{orden}/cerrar", x.Mecanico, cuerpo, "emergencia-610-d")).Estado);

        // Al reabrir, la misma petición con la misma clave cierra y crea el documento.
        await e.EjecutarAsync("DELETE FROM syn_emergencia_local");
        var reintento = await e.ConClaveAsync(HttpMethod.Post, $"{orden}/cerrar", jefe, cuerpo, clave);
        Assert.True(reintento.Estado == HttpStatusCode.OK, reintento.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT610_3_AC_V2_35_con_la_venta_suspendida_la_devolucion_y_el_saldo_a_favor_responden_409_sin_efecto_y_al_reabrir_la_misma_clave_aplica()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "EME-610", 100m, existencia: 30m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente de emergencia");

        // Saldo a favor de 100.00 por una devolución previa; una venta pagada para devolver y otra pendiente para aplicar el saldo.
        var origen = await m.VenderAsync([new(p, 1m)], cliente);
        await m.CobrarAsync(origen, 100m);
        var lineaOrigen = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{origen}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var previa = await m.DevolverAutorizadaAsync(origen, [EscenarioCorrecciones.Linea(lineaOrigen, 1m)], "saldoFavor");
        Assert.True(previa.Estado == HttpStatusCode.Created, previa.Texto);
        var pagada = await m.VenderAsync([new(p, 1m)], cliente);
        await m.CobrarAsync(pagada, 100m);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{pagada}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var destino = await m.VenderAsync([new(p, 1m)], cliente);
        var devolucionesAntes = await m.E.ContarAsync("ven_devolucion");
        var eventosAntes = await m.E.ContarAsync("syn_bandeja_salida");

        await SuspenderAsync(m.E);

        var devolucion = await m.DevolverAsync(pagada, await m.VersionAsync(pagada), [EscenarioCorrecciones.Linea(linea, 1m)], clave: "emergencia-610-e");
        Assert.True(devolucion.Estado == HttpStatusCode.Conflict && devolucion.Codigo == Codigo, devolucion.Texto);
        var cuerpo = new { aplicacionId = EscenarioVentas.NuevoId(), importe = 100m, version = await m.VersionAsync(destino) };
        var ruta = $"/api/v1/ven/documentos/{destino}/aplicar-saldo-favor";
        var aplicar = await m.E.ConClaveAsync(HttpMethod.Post, ruta, m.Cajero, cuerpo, "emergencia-610-f");
        Assert.True(aplicar.Estado == HttpStatusCode.Conflict && aplicar.Codigo == Codigo, aplicar.Texto);
        Assert.Equal(devolucionesAntes, await m.E.ContarAsync("ven_devolucion"));
        Assert.Equal(eventosAntes, await m.E.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(100m, await m.SaldoFavorAsync(cliente));

        // Al reabrir, la misma petición con la misma clave aplica el saldo, y la devolución se registra.
        await m.E.EjecutarAsync("DELETE FROM syn_emergencia_local");
        var reintento = await m.E.ConClaveAsync(HttpMethod.Post, ruta, m.Cajero, cuerpo, "emergencia-610-f");
        Assert.True(reintento.Estado == HttpStatusCode.OK, reintento.Texto);
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
        var registrada = await m.DevolverAutorizadaAsync(pagada, [EscenarioCorrecciones.Linea(linea, 1m)], "saldoFavor");
        Assert.True(registrada.Estado == HttpStatusCode.Created, registrada.Texto);
        Assert.Equal(devolucionesAntes + 1, await m.E.ContarAsync("ven_devolucion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT610_4_AC_V2_35_con_la_venta_suspendida_cancelar_anticipos_y_reembolsos_responden_409_sin_efecto_y_al_reabrir_la_cancelacion_no_quedo_guardada()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "EME-6104", 100m, existencia: 30m);
        var documento = await m.VenderAsync([new(p, 1m)]);
        var version = await m.VersionAsync(documento);
        var caja = await m.E.UsuarioConLimitesAsync("caja6104", ["ven.anticipo.recibir", "pos.cobro.registrar", "ven.venta.crear"]);
        var eventosAntes = await m.E.ContarAsync("syn_bandeja_salida");

        await SuspenderAsync(m.E);

        // Cancelar una venta confirmada: 409 sin cancelación ni cambio de estado.
        var cancelacionId = EscenarioVentas.NuevoId();
        var cancelar = await m.CancelarAsync(documento, version, cancelacionId, clave: "emergencia-610-g");
        Assert.True(cancelar.Estado == HttpStatusCode.Conflict && cancelar.Codigo == Codigo, cancelar.Texto);
        Assert.Equal(0, await m.E.ContarAsync("ven_cancelacion"));
        Assert.Equal(version, await m.VersionAsync(documento));

        // Anticipos (aplicar y devolver) y reembolsos: la guardia responde antes de leer el cuerpo o buscar el anticipo.
        var anticipo = EscenarioVentas.NuevoId();
        foreach (var (ruta, clave) in new[]
                 {
                     ($"/api/v1/ven/anticipos/{anticipo}/aplicar", "emergencia-610-h"),
                     ($"/api/v1/ven/anticipos/{anticipo}/devolver", "emergencia-610-i"),
                     ("/api/v1/pos/reembolsos", "emergencia-610-j"),
                 })
        {
            var r = await m.E.ConClaveAsync(HttpMethod.Post, ruta, caja, new { documentoId = documento, importe = 100m, version = 1 }, clave);
            Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == Codigo, $"{ruta}: {r.Texto}");
        }

        Assert.Equal(eventosAntes, await m.E.ContarAsync("syn_bandeja_salida"));

        // Al reabrir, la misma cancelación con la misma clave ya no responde el 409 de la emergencia: no quedó guardado.
        await m.E.EjecutarAsync("DELETE FROM syn_emergencia_local");
        var reintento = await m.CancelarAsync(documento, version, cancelacionId, clave: "emergencia-610-g");
        Assert.NotEqual(Codigo, reintento.Codigo);
        var cancelada = await m.CancelarAutorizadaAsync(documento, version);
        Assert.True(cancelada.Estado is HttpStatusCode.OK or HttpStatusCode.Created, cancelada.Texto);
        Assert.Equal(1, await m.E.ContarAsync("ven_cancelacion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT610_5_AC_V2_35_con_la_venta_suspendida_pasar_a_credito_la_orden_responde_409_sin_cambiarla()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        _ = await e.TiendaAsync();
        var mundo = await EscenarioTaller.MundoAsync(e);
        var entrega = await e.UsuarioConLimitesAsync("entrega6105", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar"]);
        var orden = (await mundo.AbiertaAsync()).Propiedad("id")!;
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

        await SuspenderAsync(e);

        var r = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/tal/ordenes/{orden}/pasar-a-credito", entrega, new { version, motivo = "Prueba" }, "emergencia-610-k");
        Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == Codigo, r.Texto);
        Assert.Equal(version, await e.ConsultarEscalarAsync<int>($"SELECT version FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')"));
    }
}
