using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1008 (acta IT-1006, filas TAL 29 y 48 a 54; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): crear presupuesto, agregar, editar y retirar líneas, enviar y descartar presupuestos, atender una recomendación y
/// cancelar una línea responden 404 core.no_existe y sin efecto cuando la orden es de otra sucursal. Cada ruta se prueba primero con la orden ajena (estado limpio: un 2xx sería un defecto real) y, con la
/// orden de vuelta en su sucursal, con su control propio (la misma llamada, 2xx o el 4xx de regla exacto). Sin efecto: filas y valores (CHECKSUM) de todas las tablas, salvo core_idempotencia, y estado y versión
/// de la orden. Una línea de otra orden de la misma sucursal con el {id} propio también es 404 sin efecto. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class OrdenAjenaEnPresupuestoYLineasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Orden, string Servicio);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.importe.consultar", "tal.diagnostico.registrar", "ven.descuento.manual",
    ];

    private static string Orden(string orden) => $"{EscenarioTaller.Ruta}/{orden}";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe, new Dictionary<string, decimal> { ["ven.descuento.manual"] = 0m });
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var motivo = await e.PublicarAsync($"{Orden(orden)}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(e, m.Asesor, orden) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        var servicio = await e.ProductoAsync(t, "TAL-AJ-MO", 500m, tipo: "servicio");
        return new Marco(e, t, m, jefe, orden, servicio);
    }

    private static async Task<int> VersionAsync(EscenarioDeSesion e, string asesor, string orden)
    {
        var r = await e.ObtenerAsync(Orden(orden), asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static Task<int> VersionAsync(Marco x, string? orden = null) => VersionAsync(x.E, x.M.Asesor, orden ?? x.Orden);

    // ---------- Peticiones: el cuerpo se arma antes de mover la orden, y cada llamada lleva su propia clave de idempotencia ----------

    private static Func<Task<RespuestaHttp>> Peticion(Marco x, HttpMethod metodo, string ruta, object? cuerpo, string? token = null) =>
        () => x.E.ConClaveAsync(metodo, ruta, token ?? x.Jefe, cuerpo, EscenarioTaller.NuevoId());

    private static async Task<(Func<Task<RespuestaHttp>> Llamada, string BorradorId)> CrearPresupuestoAsync(Marco x, string? orden = null)
    {
        var id = EscenarioTaller.NuevoId();
        var cuerpo = new { presupuestoId = id, esComplementario = false, version = await VersionAsync(x, orden) };
        return (Peticion(x, HttpMethod.Post, $"{Orden(orden ?? x.Orden)}/presupuestos", cuerpo), id);
    }

    private static async Task<RespuestaHttp> BorradorConLineaAsync(Marco x, string? orden = null, string? lineaId = null)
    {
        var o = orden ?? x.Orden;
        var (crea, _) = await CrearPresupuestoAsync(x, o);
        var creado = await crea();
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        var linea = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(o)}/lineas", x.Jefe,
            new { lineaId = lineaId ?? EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = x.Servicio, cantidad = 1m, version = await VersionAsync(x, o) }, EscenarioTaller.NuevoId());
        Assert.True(linea.Estado == HttpStatusCode.Created, linea.Texto);
        return linea;
    }

    private static string IdDeLinea(RespuestaHttp r) => r.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

    // ---------- Foto de todas las tablas y movimiento de la orden a otra sucursal (patrón de IT-1007) ----------

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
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
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static async Task MoverTallerAsync(EscenarioDeSesion e, Guid sucursal)
    {
        var tablas = new List<string>();
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var lector = await new MySqlCommand(
                "SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = 'sucursal_id' AND table_name LIKE 'tal\\_%'", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        foreach (var tabla in tablas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{sucursal}')");
        }
    }

    private static Task<string> EstadoYVersionAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    /// <summary>
    /// Dos veces: (1) todo TAL pasa a la otra sucursal y (2) solo la fila de <c>tal_orden</c>, con sus hijas (presupuesto, líneas, hallazgos) en la sucursal de la sesión. La segunda es la que prueba el
    /// filtro de la orden por sí solo: con todo movido, el filtro de sucursal de las tablas hijas también devuelve 404 y lo esconde (lección de IT-1011). Cada vez se exige 404 core.no_existe sin cambio
    /// alguno y la orden vuelve a su sucursal.
    /// </summary>
    private static async Task ExigirNoExisteSinEfectoAsync(EscenarioDeSesion e, string orden, Func<Task<RespuestaHttp>> llamada)
    {
        foreach (var soloLaOrden in new[] { false, true })
        {
            var fotoAntes = await FotoDeTablasAsync(e);
            var estadoAntes = await EstadoYVersionAsync(e, orden);
            if (soloLaOrden)
            {
                await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");
            }
            else
            {
                await MoverTallerAsync(e, EscenarioDeSesion.OtraSucursalId);
            }

            var r = await llamada();
            if (soloLaOrden)
            {
                await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");
            }
            else
            {
                await MoverTallerAsync(e, EscenarioDeSesion.SucursalId);
            }

            var variante = soloLaOrden ? "solo la orden" : "todo TAL";
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 ({variante}): la orden ajena debe responder 404, no " + r.Estado + " " + r.Texto);
            Assert.Equal("core.no_existe", r.Codigo);
            await ExigirSinCambioAsync(e, orden, fotoAntes, estadoAntes);
        }
    }

    private static async Task ExigirSinCambioAsync(EscenarioDeSesion e, string orden, Dictionary<string, long> fotoAntes, string estadoAntes)
    {
        var fotoDespues = await FotoDeTablasAsync(e);
        // core_idempotencia guarda la respuesta de toda escritura con clave (también el 404): es el registro de la petición, no un efecto sobre la orden.
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    // ---------- Filas 49 a 54 ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_49_crear_presupuesto_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (llamada, _) = await CrearPresupuestoAsync(x);

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada(); // con la orden propia crea el borrador
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal("borrador", control.Propiedad("estado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_50_agregar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (crea, _) = await CrearPresupuestoAsync(x);
        Assert.Equal(HttpStatusCode.Created, (await crea()).Estado);
        var llamada = Peticion(x, HttpMethod.Post, $"{Orden(x.Orden)}/lineas", new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = x.Servicio, cantidad = 1m, version = await VersionAsync(x) });

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, control.Cuerpo.GetProperty("lineas").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_51_editar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var linea = IdDeLinea(await BorradorConLineaAsync(x));
        var llamada = Peticion(x, HttpMethod.Put, $"{Orden(x.Orden)}/lineas/{linea}", new { tipo = "manoObra", conceptoId = x.Servicio, cantidad = 3m, version = await VersionAsync(x) });

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(3m, control.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidades").GetProperty("presupuestada").GetDecimal());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_52_retirar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var linea = IdDeLinea(await BorradorConLineaAsync(x));
        var llamada = Peticion(x, HttpMethod.Delete, $"{Orden(x.Orden)}/lineas/{linea}?version={await VersionAsync(x)}", null);

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "estado = 'cancelada' AND motivo_cancelacion = 'Retirada del presupuesto'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_53_enviar_presupuesto_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var linea = await BorradorConLineaAsync(x);
        var total = linea.Cuerpo.GetProperty("total").GetDecimal();
        var llamada = Peticion(x, HttpMethod.Post, $"{Orden(x.Orden)}/presupuestos/1/enviar", new { totalEsperado = total, observaciones = "Incluye revisión", autorizacionId = (string?)null, version = await VersionAsync(x) });

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada(); // con la orden propia se envía y la orden pasa a presupuestada
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("enviado", control.Propiedad("estado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_54_descartar_presupuesto_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        _ = await BorradorConLineaAsync(x);
        var llamada = Peticion(x, HttpMethod.Post, $"{Orden(x.Orden)}/presupuestos/1/descartar", new { motivo = "Se capturó mal", version = await VersionAsync(x) });

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("descartado", control.Propiedad("estado"));
    }

    // ---------- Fila 29: cancelar una línea (la orden debe tener su presupuesto autorizado) ----------

    /// <summary>El escenario de actividades de TAL: la orden aceptada, con jefe, mecánicos y bahía; se usa solo para dejar una orden con líneas autorizadas.</summary>
    private async Task<Actividades.Marco> MarcoAutorizadoAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", Actividades.PermisosDelJefe);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B7", nombre = "Bahía B7" });
        Assert.True(bahia.Estado == HttpStatusCode.Created, bahia.Texto);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        return x;
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_29_cancelar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAutorizadoAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-AJ-C1", 500m, tipo: "servicio");
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m), ("manoObra", servicio, 1m));
        var version = await Actividades.VersionAsync(x);
        Func<Task<RespuestaHttp>> llamada = () => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/lineas/{a.Lineas[0]}/cancelar", x.Jefe, new { motivo = "El cliente lo hará después", version }, EscenarioTaller.NuevoId());

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada(); // con la orden propia, la línea sin trabajo se cancela
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("cancelada", control.Propiedad("estado"));
    }

    // ---------- Fila 48: atender una recomendación desde otra orden ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_48_atender_recomendacion_con_hallazgo_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (mecanicoUsuario, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.diagnostico.registrar"]);
        var mecanico = await e.TokenDeAsync("mecanico");
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", x.M.Asesor, new { usuarioId = mecanicoUsuario.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var asignada = await e.PublicarAsync(
            $"{Orden(x.Orden)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "diagnostico", tecnicoId = tecnico.Propiedad("id"), version = await VersionAsync(x) });
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        var hallazgo = EscenarioTaller.NuevoId();
        var registrado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x.Orden)}/hallazgos", mecanico,
            new { hallazgoId = hallazgo, descripcion = "Cambiar líquido de frenos", gravedad = "media", clase = "recomendacion", version = (int?)null }, EscenarioTaller.NuevoId());
        Assert.True(registrado.Estado == HttpStatusCode.Created, registrado.Texto);
        var segunda = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, x.M.Unidad, confirmar: true))).Propiedad("id")!;
        var llamada = Peticion(x, HttpMethod.Post, $"/api/v1/tal/hallazgos/{hallazgo}/atender", new { ordenId = segunda });

        await ExigirNoExisteSinEfectoAsync(e, x.Orden, llamada);

        var control = await llamada();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("atendido", control.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
    }

    // ---------- Cruce de hijo: una línea de otra orden de la misma sucursal con el {id} propio ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_una_linea_de_otra_orden_con_el_id_propio_responde_404_sin_efecto_en_editar_y_retirar()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var lineaDeLaOtra = IdDeLinea(await BorradorConLineaAsync(x));
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var propia = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        var motivo = await e.PublicarAsync($"{Orden(propia)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x, propia) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        _ = await BorradorConLineaAsync(x, propia); // la orden propia tiene su borrador y su línea: el 404 viene de la línea ajena, no de un estado de la orden

        var llamadas = new (string Nombre, Func<Task<RespuestaHttp>> Llamada)[]
        {
            ("editar", Peticion(x, HttpMethod.Put, $"{Orden(propia)}/lineas/{lineaDeLaOtra}", new { tipo = "manoObra", conceptoId = x.Servicio, cantidad = 5m, version = await VersionAsync(x, propia) })),
            ("retirar", Peticion(x, HttpMethod.Delete, $"{Orden(propia)}/lineas/{lineaDeLaOtra}?version={await VersionAsync(x, propia)}", null)),
        };

        foreach (var (nombre, llamada) in llamadas)
        {
            var fotoAntes = await FotoDeTablasAsync(e);
            var estadoAntes = await EstadoYVersionAsync(e, propia);
            var r = await llamada();
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{nombre}: la línea de otra orden debe responder 404, no {r.Estado} {r.Texto}");
            Assert.Equal("core.no_existe", r.Codigo);
            await ExigirSinCambioAsync(e, propia, fotoAntes, estadoAntes);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_una_linea_de_otra_orden_con_el_id_propio_responde_404_sin_efecto_en_cancelar()
    {
        var x = await MarcoAutorizadoAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-AJ-C2", 500m, tipo: "servicio");
        var deLaOtra = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var propia = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        await Actividades.AceptarAsync(x, propia);
        var deLaPropia = await Actividades.AutorizadaAsync(x, propia, ("manoObra", servicio, 1m)); // la orden propia sí admite cancelar: el 404 viene de la línea ajena
        var version = await Actividades.VersionAsync(x, propia);
        Task<RespuestaHttp> Cancelar(string linea) => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x, propia)}/lineas/{linea}/cancelar", x.Jefe, new { motivo = "Cruce de línea", version }, EscenarioTaller.NuevoId());

        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, propia);
        var r = await Cancelar(deLaOtra.Lineas[0]);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"la línea de otra orden debe responder 404, no {r.Estado} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        await ExigirSinCambioAsync(e, propia, fotoAntes, estadoAntes);

        // Control: la línea propia sí se cancela.
        var control = await Cancelar(deLaPropia.Lineas[0]);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
    }
}
