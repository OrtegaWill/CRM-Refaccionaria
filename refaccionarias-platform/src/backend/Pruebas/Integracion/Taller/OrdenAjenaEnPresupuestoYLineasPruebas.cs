using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;
using Marco = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas.Marco;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1008 (acta IT-1006, filas TAL 29 y 48 a 54; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): presupuestos, líneas, hallazgo atendido y cancelación de línea responden 404 core.no_existe y sin efecto
/// cuando la orden es de otra sucursal, o cuando la línea es de otra orden. Primero la llamada ajena (estado limpio: un 2xx sería un defecto real), después la orden vuelve a su sucursal y su control
/// propio demuestra que la llamada era válida. Sin efecto: el conteo y la suma de todas las tablas y el estado y la versión de la orden no cambian. El mensaje dice qué no existe: en una orden ajena es
/// «La orden», para que el rechazo sea el de la carga de la orden y no el de una fila hija. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class OrdenAjenaEnPresupuestoYLineasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string SinOrden = "La orden no existe.";
    private const string SinLinea = "La línea no existe.";
    private const string SinHallazgo = "El hallazgo no existe.";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.diagnostico.registrar"]);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, orden, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        return x;
    }

    private static Task<string> ServicioAsync(Marco x, string codigo, decimal precio = 1873.41m) => x.E.ProductoAsync(x.T, codigo, precio, tipo: "servicio");

    private static async Task<string> SegundaOrdenAsync(Marco x, string identificador)
    {
        var (_, unidad) = await x.M.OtraUnidadAsync(identificador);
        var orden = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad))).Propiedad("id")!;
        await Actividades.AceptarAsync(x, orden);
        return orden;
    }

    private static async Task<int> CrearPresupuestoAsync(Marco x, string orden)
    {
        var r = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x, orden)}/presupuestos", x.Jefe,
            new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await Actividades.VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static object CuerpoDeLinea(string lineaId, string concepto, decimal cantidad, int version) =>
        new { lineaId, tipo = "manoObra", conceptoId = concepto, cantidad, version };

    private static async Task<string> AgregarLineaAsync(Marco x, string orden, string concepto)
    {
        var lineaId = EscenarioTaller.NuevoId();
        var r = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x, orden)}/lineas", x.Jefe, CuerpoDeLinea(lineaId, concepto, 1m, await Actividades.VersionAsync(x, orden)), EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return lineaId;
    }

    private static async Task<decimal> TotalAsync(Marco x, string orden, int presupuesto) =>
        (await x.E.ObtenerAsync($"{Actividades.Orden(x, orden)}/presupuestos/{presupuesto}", x.Jefe)).Cuerpo.GetProperty("total").GetDecimal();

    /// <summary>Orden autorizada con dos líneas de mano de obra, sin técnico: basta para cancelar una.</summary>
    private static async Task<string[]> AutorizarAsync(Marco x, string orden, string concepto)
    {
        var presupuesto = await CrearPresupuestoAsync(x, orden);
        _ = await AgregarLineaAsync(x, orden, concepto);
        _ = await AgregarLineaAsync(x, orden, concepto);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x, orden)}/presupuestos/{presupuesto}/enviar", x.Jefe,
            new { totalEsperado = await TotalAsync(x, orden, presupuesto), version = await Actividades.VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] lineas = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await Actividades.DecidirAsync(x, orden, presupuesto, enviado.Propiedad("huella")!, "total", lineas, []);
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        return lineas;
    }

    // ---------- Foto, traslado y la comprobación ----------

    private static async Task<List<string>> ListaDeAsync(EscenarioDeSesion e, string consulta)
    {
        var lista = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            lista.Add(lector.GetString(0));
        }

        return lista;
    }

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = await ListaDeAsync(e, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'");
        var foto = new Dictionary<string, long>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    /// <summary>La orden y todas sus filas de TAL (las tablas con sucursal y <c>orden_id</c>) pasan a la sucursal dada; las demás órdenes se quedan donde están.</summary>
    private static async Task MoverOrdenAsync(EscenarioDeSesion e, string orden, Guid sucursal)
    {
        var tablas = await ListaDeAsync(
            e,
            "SELECT s.table_name FROM information_schema.columns s INNER JOIN information_schema.columns o ON o.table_schema = s.table_schema AND o.table_name = s.table_name AND o.column_name = 'orden_id' "
            + "WHERE s.table_schema = DATABASE() AND s.column_name = 'sucursal_id' AND s.table_name LIKE 'tal\\_%'");
        foreach (var tabla in tablas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{sucursal}') WHERE orden_id = UUID_TO_BIN('{orden}')");
        }

        await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{sucursal}') WHERE id = UUID_TO_BIN('{orden}')");
    }

    private static Task<string> EstadoYVersionAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    /// <summary>Se hace la llamada y se exige el estado, el código y (si se da) el mensaje exactos, sin cambio alguno en ninguna tabla.</summary>
    private static async Task ExigirSinEfectoAsync(
        EscenarioDeSesion e, string orden, Func<Task<RespuestaHttp>> llamada, string? mensaje, HttpStatusCode estado = HttpStatusCode.NotFound, string codigo = "core.no_existe")
    {
        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, orden);
        var r = await llamada();
        Assert.True(r.Estado == estado, $"BR-CORE-001: se esperaba {estado}, no {r.Estado} {r.Texto}");
        Assert.Equal(codigo, r.Codigo);
        if (mensaje is not null)
        {
            Assert.Equal(mensaje, r.Propiedad("mensaje"));
        }

        var fotoDespues = await FotoDeTablasAsync(e);
        // core_idempotencia guarda la respuesta de toda escritura con clave (también el 404): es el registro de la petición, no un efecto sobre la orden.
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la petición rechazada no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    /// <summary>La orden pasa a la otra sucursal, se exige 404 sin efecto y la orden vuelve a la suya.</summary>
    private static async Task ExigirOrdenAjenaAsync(EscenarioDeSesion e, string orden, Func<Task<RespuestaHttp>> llamada, string mensaje = SinOrden)
    {
        await MoverOrdenAsync(e, orden, EscenarioDeSesion.OtraSucursalId);
        await ExigirSinEfectoAsync(e, orden, llamada, mensaje);
        await MoverOrdenAsync(e, orden, EscenarioDeSesion.SucursalId);
    }

    /// <summary>
    /// Una recomendación abierta en la orden del marco y otra orden abierta de la misma unidad, desde la que se atiende. Devuelve esa orden, el hallazgo y la llamada.
    /// </summary>
    private static async Task<(string Destino, string Hallazgo, Func<Task<RespuestaHttp>> Atender)> HallazgoPorAtenderAsync(Marco x)
    {
        var e = x.E;
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", x.M.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var asignada = await e.PublicarAsync(
            $"{Actividades.Orden(x)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "diagnostico", tecnicoId = tecnico.Propiedad("id"), version = await Actividades.VersionAsync(x) });
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        var hallazgo = EscenarioTaller.NuevoId();
        var creado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/hallazgos", x.Jefe,
            new { hallazgoId = hallazgo, descripcion = "Manguera reseca", gravedad = "alta", clase = "recomendacion", version = (int?)null }, EscenarioTaller.NuevoId());
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        // La orden que atiende es otra, abierta, de la misma unidad y de la sucursal de la sesión.
        var destino = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, x.M.Unidad, confirmar: true))).Propiedad("id")!;
        return (destino, hallazgo, () => e.ConClaveAsync(HttpMethod.Post, $"/api/v1/tal/hallazgos/{hallazgo}/atender", x.Jefe, new { ordenId = destino }, EscenarioTaller.NuevoId()));
    }

    // ---------- Las rutas ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_29_cancelar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var lineas = await AutorizarAsync(x, x.Orden, await ServicioAsync(x, "TAL-1008-MO"));
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Cancelar() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/lineas/{lineas[0]}/cancelar", x.Jefe, new { motivo = "El cliente lo hará después", version }, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Cancelar);

        var control = await Cancelar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("cancelada", control.Propiedad("estado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_48_atender_un_hallazgo_de_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (destino, _, Atender) = await HallazgoPorAtenderAsync(x);

        // Cruce: hallazgo de una orden ajena pedido desde una orden propia.
        await ExigirOrdenAjenaAsync(e, x.Orden, Atender, SinHallazgo);

        // Y al revés: la orden que atiende es la ajena. El contrato responde 422 (igual que con una orden inexistente), sin efecto.
        await MoverOrdenAsync(e, destino, EscenarioDeSesion.OtraSucursalId);
        RespuestaHttp? rechazo = null;
        await ExigirSinEfectoAsync(e, destino, async () => rechazo = await Atender(), "Revise los datos: alguno no es válido.", HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        var detalle = Assert.Single(rechazo!.Cuerpo.GetProperty("detalle").EnumerateArray().ToList());
        Assert.Equal(("ordenId", "Debe ser otra orden abierta de la misma unidad."), (detalle.GetProperty("campo").GetString(), detalle.GetProperty("mensaje").GetString()));
        await MoverOrdenAsync(e, destino, EscenarioDeSesion.SucursalId);

        var control = await Atender();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("atendido", control.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
    }

    /// <summary>
    /// Cada filtro de sucursal por separado. Son filas que no deberían existir (un hallazgo en una sucursal y su orden en otra), sembradas a propósito: así cada lectura tiene que rechazar sola.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_48_el_hallazgo_y_su_orden_de_origen_se_comprueban_cada_uno_contra_la_sucursal()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (_, hallazgo, Atender) = await HallazgoPorAtenderAsync(x);

        foreach (var (tabla, id) in new[] { ("tal_hallazgo", hallazgo), ("tal_orden", x.Orden) })
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{id}')");
            await ExigirSinEfectoAsync(e, x.Orden, Atender, SinHallazgo);
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') WHERE id = UUID_TO_BIN('{id}')");
        }

        var control = await Atender();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("atendido", control.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_49_crear_presupuesto_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Crear() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version }, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Crear);

        var control = await Crear();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_50_agregar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await ServicioAsync(x, "TAL-1008-MO");
        _ = await CrearPresupuestoAsync(x, x.Orden);
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Agregar() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/lineas", x.Jefe, CuerpoDeLinea(EscenarioTaller.NuevoId(), servicio, 1m, version), EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Agregar);

        var control = await Agregar();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_51_editar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await ServicioAsync(x, "TAL-1008-MO");
        _ = await CrearPresupuestoAsync(x, x.Orden);
        var linea = await AgregarLineaAsync(x, x.Orden, servicio);
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Editar() => e.ConClaveAsync(
            HttpMethod.Put, $"{Actividades.Orden(x)}/lineas/{linea}", x.Jefe, CuerpoDeLinea(linea, servicio, 3m, version), EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Editar);

        var control = await Editar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_52_retirar_linea_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        _ = await CrearPresupuestoAsync(x, x.Orden);
        var linea = await AgregarLineaAsync(x, x.Orden, await ServicioAsync(x, "TAL-1008-MO"));
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Retirar() => e.ConClaveAsync(HttpMethod.Delete, $"{Actividades.Orden(x)}/lineas/{linea}?version={version}", x.Jefe, null, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Retirar);

        var control = await Retirar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(0, control.Cuerpo.GetProperty("lineas").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_53_enviar_presupuesto_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var presupuesto = await CrearPresupuestoAsync(x, x.Orden);
        _ = await AgregarLineaAsync(x, x.Orden, await ServicioAsync(x, "TAL-1008-MO"));
        var total = await TotalAsync(x, x.Orden, presupuesto);
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Enviar() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/presupuestos/{presupuesto}/enviar", x.Jefe, new { totalEsperado = total, version }, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Enviar);

        var control = await Enviar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("enviado", control.Propiedad("estado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_54_descartar_presupuesto_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var presupuesto = await CrearPresupuestoAsync(x, x.Orden);
        _ = await AgregarLineaAsync(x, x.Orden, await ServicioAsync(x, "TAL-1008-MO"));
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Descartar() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/presupuestos/{presupuesto}/descartar", x.Jefe, new { motivo = "El cliente no lo quiere", version }, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(e, x.Orden, Descartar);

        var control = await Descartar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("descartado", control.Propiedad("estado"));
    }

    // ---------- Cruce de hijo: una línea de otra orden de la misma sucursal ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_filas_51_y_52_una_linea_de_otra_orden_con_el_id_propio_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await ServicioAsync(x, "TAL-1008-MO");
        var otra = await SegundaOrdenAsync(x, "ECO-CRUCE");
        _ = await CrearPresupuestoAsync(x, x.Orden);
        _ = await CrearPresupuestoAsync(x, otra);
        var lineaDeLaOtra = await AgregarLineaAsync(x, otra, servicio);
        var version = await Actividades.VersionAsync(x);

        await ExigirSinEfectoAsync(
            e, otra,
            () => e.ConClaveAsync(HttpMethod.Put, $"{Actividades.Orden(x)}/lineas/{lineaDeLaOtra}", x.Jefe, CuerpoDeLinea(lineaDeLaOtra, servicio, 3m, version), EscenarioTaller.NuevoId()),
            SinLinea);
        await ExigirSinEfectoAsync(
            e, otra,
            () => e.ConClaveAsync(HttpMethod.Delete, $"{Actividades.Orden(x)}/lineas/{lineaDeLaOtra}?version={version}", x.Jefe, null, EscenarioTaller.NuevoId()),
            SinLinea);

        // Control: con su propia orden, la misma línea se retira.
        var control = await e.ConClaveAsync(
            HttpMethod.Delete, $"{Actividades.Orden(x, otra)}/lineas/{lineaDeLaOtra}?version={await Actividades.VersionAsync(x, otra)}", x.Jefe, null, EscenarioTaller.NuevoId());
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_fila_29_cancelar_una_linea_de_otra_orden_con_el_id_propio_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await ServicioAsync(x, "TAL-1008-MO");
        var otra = await SegundaOrdenAsync(x, "ECO-CRUCE");
        _ = await AutorizarAsync(x, x.Orden, servicio);
        var lineasDeLaOtra = await AutorizarAsync(x, otra, servicio);
        var version = await Actividades.VersionAsync(x);
        Task<RespuestaHttp> Cancelar(string orden, int v) => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x, orden)}/lineas/{lineasDeLaOtra[0]}/cancelar", x.Jefe, new { motivo = "El cliente lo hará después", version = v }, EscenarioTaller.NuevoId());

        await ExigirSinEfectoAsync(e, otra, () => Cancelar(x.Orden, version), SinLinea);

        var control = await Cancelar(otra, await Actividades.VersionAsync(x, otra));
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
    }
}
