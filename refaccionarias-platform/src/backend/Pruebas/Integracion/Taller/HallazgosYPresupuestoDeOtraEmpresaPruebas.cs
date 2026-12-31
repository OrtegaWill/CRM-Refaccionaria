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
/// IT-1049 (SPEC-TAL-001 §6, SPEC-TAL-002; BR-CORE-001, BR-CORE-002): lo que IT-1008 e IT-1017 dejaron sin probar. Atender un hallazgo (fila 48) y las filas 49 a 52 y 54 con datos de otra empresa
/// (misma sucursal); un hallazgo o una asignación ajenos colgados de una orden propia; y el hallazgo de otra orden propia con el <c>{id}</c> equivocado. Cada rechazo es exacto (404 core.no_existe con
/// su mensaje) y sin efecto en ninguna tabla; después el recurso vuelve y el control propio demuestra que la llamada era válida. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class HallazgosYPresupuestoDeOtraEmpresaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string SinOrden = "La orden no existe.";
    private const string SinHallazgo = "El hallazgo no existe.";
    private const string SinAsignacion = "La asignación no existe.";
    private const string Hallazgo = "Manguera reseca ficticia";
    private const string Motivo = "Motivo ficticio";
    private const string CodigoDeServicio = "TAL-1049-MO";

    private sealed record Mundo(Marco X, string Tecnico) : IDisposable
    {
        public EscenarioDeSesion E => X.E;

        public void Dispose() => X.E.Dispose();
    }

    // ---------- Preparación ----------

    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.diagnostico.registrar"]);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, orden, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        await Actividades.AceptarAsync(x, orden);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        return new Mundo(x, tecnico.Propiedad("id")!);
    }

    private static async Task<string> AsignarAsync(Mundo w, string orden, string papel)
    {
        var id = EscenarioTaller.NuevoId();
        var r = await w.E.PublicarAsync(
            $"{Actividades.Orden(w.X, orden)}/asignaciones", w.X.M.Asesor, new { asignacionId = id, papel, tecnicoId = w.Tecnico, version = await Actividades.VersionAsync(w.X, orden) });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static async Task<string> CrearHallazgoAsync(Mundo w, string orden, string clase = "necesario")
    {
        var id = EscenarioTaller.NuevoId();
        var r = await w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X, orden)}/hallazgos", w.X.Jefe,
            new { hallazgoId = id, descripcion = Hallazgo, gravedad = "alta", clase, version = (int?)null }, EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static async Task<string> SegundaOrdenAsync(Mundo w)
    {
        var (_, unidad) = await w.X.M.OtraUnidadAsync("ECO-1049");
        var orden = (await w.X.M.AbiertaAsync(EscenarioTaller.Apertura(w.X.M.Cliente, unidad))).Propiedad("id")!;
        await Actividades.AceptarAsync(w.X, orden);
        _ = await AsignarAsync(w, orden, "diagnostico");
        return orden;
    }

    private static Task<string> ServicioAsync(Mundo w) => w.E.ProductoAsync(w.X.T, CodigoDeServicio, 1873.41m, tipo: "servicio");

    private static async Task<int> CrearPresupuestoAsync(Mundo w)
    {
        var r = await w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X)}/presupuestos", w.X.Jefe,
            new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await Actividades.VersionAsync(w.X) }, EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static object CuerpoDeLinea(string lineaId, string concepto, decimal cantidad, int version) =>
        new { lineaId, tipo = "manoObra", conceptoId = concepto, cantidad, version };

    private static async Task<string> AgregarLineaAsync(Mundo w, string concepto)
    {
        var id = EscenarioTaller.NuevoId();
        var r = await w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X)}/lineas", w.X.Jefe, CuerpoDeLinea(id, concepto, 1m, await Actividades.VersionAsync(w.X)), EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    // ---------- Foto, traslado y comprobación ----------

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

    /// <summary>Filas y suma de comprobación de todas las tablas; <c>core_idempotencia</c> guarda la respuesta de toda escritura con clave (también el 404): no es un efecto.</summary>
    private static async Task<Dictionary<string, string>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = await ListaDeAsync(e, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'");
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var foto = new Dictionary<string, string>();
        foreach (var tabla in tablas)
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            var valores = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
            foto[tabla] = $"{filas} filas, suma {valores}";
        }

        return foto;
    }

    /// <summary>El cuerpo completo sin la correlación, que es única por petición; lo demás debe ser idéntico.</summary>
    private static string Normalizado(RespuestaHttp r) =>
        string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name != "correlacion").OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name + "=" + p.Value.GetRawText()));

    /// <summary>Llama con el recurso ajeno y con un identificador inexistente: mismo rechazo y mismo cuerpo, sin datos del ajeno (<paramref name="ocultos"/>) ni efecto en ninguna tabla.</summary>
    private static async Task SinEfectoAsync(
        EscenarioDeSesion e, Func<Task<RespuestaHttp>> llamada, Func<Task<RespuestaHttp>> conInexistente, IEnumerable<string> ocultos, string mensaje,
        HttpStatusCode estado = HttpStatusCode.NotFound, string codigo = "core.no_existe")
    {
        var antes = await FotoAsync(e);
        var r = await llamada();
        var inexistente = await conInexistente();
        var despues = await FotoAsync(e);
        foreach (var respuesta in new[] { r, inexistente })
        {
            Assert.True(respuesta.Estado == estado, $"BR-CORE-001: se esperaba {estado}, no {respuesta.Estado} {respuesta.Texto}");
            Assert.Equal(codigo, respuesta.Codigo);
            Assert.Equal(mensaje, respuesta.Propiedad("mensaje"));
        }

        Assert.Equal(Normalizado(inexistente), Normalizado(r));
        foreach (var oculto in ocultos)
        {
            Assert.DoesNotContain(oculto, r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la petición rechazada no puede escribir nada: " + string.Join("; ", cambios));
    }

    /// <summary>La columna que hace ajeno al recurso en la variante, con su valor propio y el ajeno. La otra columna no se toca.</summary>
    private static (string Columna, Guid Propio, Guid Ajeno) Alcance(string variante) => variante switch
    {
        "empresa" => ("empresa_id", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraEmpresaId),
        "sucursal" => ("sucursal_id", EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId),
        _ => throw new ArgumentOutOfRangeException(nameof(variante)),
    };

    /// <summary>Mueve UNA fila (las demás, incluida su orden, se quedan) y comprueba que de verdad quedó en el destino.</summary>
    private static async Task MoverFilaAsync(EscenarioDeSesion e, string tabla, string id, string columna, Guid hacia)
    {
        await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = UUID_TO_BIN('{hacia}') WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(1, await e.ContarAsync(tabla, $"id = UUID_TO_BIN('{id}') AND {columna} = UUID_TO_BIN('{hacia}')"));
    }

    private static async Task MoverTallerAsync(EscenarioDeSesion e, string columna, Guid desde, Guid hacia)
    {
        foreach (var tabla in await ListaDeAsync(e, $"SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = '{columna}' AND table_name LIKE 'tal\\_%'"))
        {
            await e.EjecutarAsync($"UPDATE `{tabla}` SET {columna} = UUID_TO_BIN('{hacia}') WHERE {columna} = UUID_TO_BIN('{desde}')");
        }
    }

    /// <summary>La orden propia pasa a otra empresa: primero solo su fila (aísla el filtro de la orden: con las hijas movidas, el de la hija contesta por él) y luego con todo TAL. Después todo vuelve.</summary>
    private static async Task ExigirOrdenDeOtraEmpresaAsync(Mundo w, Func<string, Task<RespuestaHttp>> llamada, params string[] delAjeno)
    {
        var inexistente = EscenarioTaller.NuevoId();
        string[] ocultos = [w.X.Orden, Hallazgo, Motivo, .. delAjeno];
        Task<RespuestaHttp> Ajena() => llamada(w.X.Orden);
        Task<RespuestaHttp> Inexistente() => llamada(inexistente);
        var (columna, propio, ajeno) = Alcance("empresa");
        await MoverFilaAsync(w.E, "tal_orden", w.X.Orden, columna, ajeno);
        await SinEfectoAsync(w.E, Ajena, Inexistente, ocultos, SinOrden);
        await MoverFilaAsync(w.E, "tal_orden", w.X.Orden, columna, propio);

        await MoverTallerAsync(w.E, columna, propio, ajeno);
        Assert.Equal(1, await w.E.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{w.X.Orden}') AND {columna} = UUID_TO_BIN('{ajeno}')"));
        await SinEfectoAsync(w.E, Ajena, Inexistente, ocultos, SinOrden);
        await MoverTallerAsync(w.E, columna, ajeno, propio);
        Assert.Equal(1, await w.E.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{w.X.Orden}') AND {columna} = UUID_TO_BIN('{propio}')"));
    }

    private static Task<string> HallazgoEnBaseAsync(EscenarioDeSesion e, string hallazgo) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '|', descripcion, '|', gravedad, '|', clase, '|', IFNULL(motivo_descarte, '-')) FROM tal_hallazgo WHERE id = UUID_TO_BIN('{hallazgo}')");

    private static async Task<Func<Task<RespuestaHttp>>> EditarAsync(Mundo w, string orden, string hallazgo)
    {
        var version = await Actividades.VersionAsync(w.X, orden);
        return () => w.E.ConClaveAsync(
            HttpMethod.Put, $"{Actividades.Orden(w.X, orden)}/hallazgos/{hallazgo}", w.X.Jefe,
            new { hallazgoId = hallazgo, descripcion = "Descripción ficticia cambiada", gravedad = "media", clase = "recomendacion", version }, EscenarioTaller.NuevoId());
    }

    private static async Task<Func<Task<RespuestaHttp>>> DescartarAsync(Mundo w, string orden, string hallazgo)
    {
        var version = await Actividades.VersionAsync(w.X, orden);
        return () => w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X, orden)}/hallazgos/{hallazgo}/descartar", w.X.Jefe, new { motivo = Motivo, version }, EscenarioTaller.NuevoId());
    }

    private static async Task ExigirControlAsync(Mundo w, string orden, string hallazgo, Func<Task<RespuestaHttp>> llamada, string enBase)
    {
        var version = await Actividades.VersionAsync(w.X, orden);
        var r = await llamada();
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(hallazgo, r.Cuerpo.GetProperty("hallazgo").GetProperty("id").GetString());
        Assert.Equal(enBase, await HallazgoEnBaseAsync(w.E, hallazgo));
        Assert.Equal(version + 1, await Actividades.VersionAsync(w.X, orden));
    }

    private const string Editado = "abierto|Descripción ficticia cambiada|media|recomendacion|-";
    private const string Descartado = "descartado|Manguera reseca ficticia|alta|necesario|Motivo ficticio";

    // ---------- (a) Hallazgo ajeno colgado de una orden propia ----------

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_editar_un_hallazgo_ajeno_colgado_de_la_orden_propia_responde_404_sin_efecto(string variante)
    {
        using var w = await PrepararAsync();
        _ = await AsignarAsync(w, w.X.Orden, "diagnostico");
        var hallazgo = await CrearHallazgoAsync(w, w.X.Orden);
        var editar = await EditarAsync(w, w.X.Orden, hallazgo);
        var (columna, propio, ajeno) = Alcance(variante);

        await MoverFilaAsync(w.E, "tal_hallazgo", hallazgo, columna, ajeno);
        await SinEfectoAsync(w.E, editar, await EditarAsync(w, w.X.Orden, EscenarioTaller.NuevoId()), [hallazgo, Hallazgo, Motivo], SinHallazgo);
        await MoverFilaAsync(w.E, "tal_hallazgo", hallazgo, columna, propio);

        await ExigirControlAsync(w, w.X.Orden, hallazgo, editar, Editado);
    }

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_descartar_un_hallazgo_ajeno_colgado_de_la_orden_propia_responde_404_sin_efecto(string variante)
    {
        using var w = await PrepararAsync();
        _ = await AsignarAsync(w, w.X.Orden, "diagnostico");
        var hallazgo = await CrearHallazgoAsync(w, w.X.Orden);
        var descartar = await DescartarAsync(w, w.X.Orden, hallazgo);
        var (columna, propio, ajeno) = Alcance(variante);

        await MoverFilaAsync(w.E, "tal_hallazgo", hallazgo, columna, ajeno);
        await SinEfectoAsync(w.E, descartar, await DescartarAsync(w, w.X.Orden, EscenarioTaller.NuevoId()), [hallazgo, Hallazgo, Motivo], SinHallazgo);
        await MoverFilaAsync(w.E, "tal_hallazgo", hallazgo, columna, propio);

        await ExigirControlAsync(w, w.X.Orden, hallazgo, descartar, Descartado);
    }

    // ---------- (b) Hallazgo real de OTRA orden propia ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_editar_el_hallazgo_de_otra_orden_propia_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        _ = await AsignarAsync(w, w.X.Orden, "diagnostico");
        var otra = await SegundaOrdenAsync(w);
        var hallazgoDeLaOtra = await CrearHallazgoAsync(w, otra);

        await SinEfectoAsync(
            w.E, await EditarAsync(w, w.X.Orden, hallazgoDeLaOtra), await EditarAsync(w, w.X.Orden, EscenarioTaller.NuevoId()), [hallazgoDeLaOtra, otra, Hallazgo, Motivo], SinHallazgo);

        await ExigirControlAsync(w, otra, hallazgoDeLaOtra, await EditarAsync(w, otra, hallazgoDeLaOtra), Editado);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_descartar_el_hallazgo_de_otra_orden_propia_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        _ = await AsignarAsync(w, w.X.Orden, "diagnostico");
        var otra = await SegundaOrdenAsync(w);
        var hallazgoDeLaOtra = await CrearHallazgoAsync(w, otra);

        await SinEfectoAsync(
            w.E, await DescartarAsync(w, w.X.Orden, hallazgoDeLaOtra), await DescartarAsync(w, w.X.Orden, EscenarioTaller.NuevoId()), [hallazgoDeLaOtra, otra, Hallazgo, Motivo], SinHallazgo);

        await ExigirControlAsync(w, otra, hallazgoDeLaOtra, await DescartarAsync(w, otra, hallazgoDeLaOtra), Descartado);
    }

    // ---------- (c) Asignación ajena colgada de la orden propia ----------

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_retirar_una_asignacion_ajena_colgada_de_la_orden_propia_responde_404_sin_efecto(string variante)
    {
        using var w = await PrepararAsync();
        _ = await AsignarAsync(w, w.X.Orden, "diagnostico");
        var apoyo = await AsignarAsync(w, w.X.Orden, "apoyo");
        Task<RespuestaHttp> RetirarA(string asignacion) => w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X)}/asignaciones/{asignacion}/retirar", w.X.M.Asesor, new { motivo = "Ya no apoya" }, EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Retirar() => RetirarA(apoyo);
        var inexistente = EscenarioTaller.NuevoId();
        var (columna, propio, ajeno) = Alcance(variante);

        await MoverFilaAsync(w.E, "tal_asignacion", apoyo, columna, ajeno);
        await SinEfectoAsync(w.E, Retirar, () => RetirarA(inexistente), [apoyo, w.Tecnico, "Ya no apoya"], SinAsignacion);
        await MoverFilaAsync(w.E, "tal_asignacion", apoyo, columna, propio);

        var version = await Actividades.VersionAsync(w.X);
        var control = await Retirar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(apoyo, control.Propiedad("id"));
        Assert.Equal("Ya no apoya", control.Propiedad("motivoCambio"));
        Assert.Equal(1, await w.E.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{apoyo}') AND hasta IS NOT NULL AND motivo_cambio = 'Ya no apoya'"));
        Assert.Equal(version + 1, await Actividades.VersionAsync(w.X));
    }

    // ---------- Fila 48: atender con datos de otra empresa ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_48_atender_con_hallazgo_u_orden_de_otra_empresa_no_tiene_efecto()
    {
        using var w = await PrepararAsync();
        _ = await AsignarAsync(w, w.X.Orden, "diagnostico");
        var hallazgo = await CrearHallazgoAsync(w, w.X.Orden, "recomendacion");
        var destino = (await w.X.M.AbiertaAsync(EscenarioTaller.Apertura(w.X.M.Cliente, w.X.M.Unidad, confirmar: true))).Propiedad("id")!;
        Task<RespuestaHttp> AtenderCon(string cual, string orden) => w.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/tal/hallazgos/{cual}/atender", w.X.Jefe, new { ordenId = orden }, EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Atender() => AtenderCon(hallazgo, destino);
        var hallazgoInexistente = EscenarioTaller.NuevoId();
        var ordenInexistente = EscenarioTaller.NuevoId();
        var (columna, propio, ajeno) = Alcance("empresa");

        // Solo el hallazgo es ajeno (su orden sigue propia); después solo su orden de origen.
        foreach (var (tabla, id) in new[] { ("tal_hallazgo", hallazgo), ("tal_orden", w.X.Orden) })
        {
            await MoverFilaAsync(w.E, tabla, id, columna, ajeno);
            await SinEfectoAsync(w.E, Atender, () => AtenderCon(hallazgoInexistente, destino), [hallazgo, w.X.Orden, Hallazgo], SinHallazgo);
            await MoverFilaAsync(w.E, tabla, id, columna, propio);
        }

        // La orden que atiende es la ajena: el contrato responde 422 con el mismo cuerpo que con una inexistente.
        await MoverFilaAsync(w.E, "tal_orden", destino, columna, ajeno);
        RespuestaHttp? rechazo = null;
        await SinEfectoAsync(
            w.E, async () => rechazo = await Atender(), () => AtenderCon(hallazgo, ordenInexistente), [destino, Hallazgo],
            "Revise los datos: alguno no es válido.", HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        var detalle = Assert.Single(rechazo!.Cuerpo.GetProperty("detalle").EnumerateArray().ToList());
        Assert.Equal(("ordenId", "Debe ser otra orden abierta de la misma unidad."), (detalle.GetProperty("campo").GetString(), detalle.GetProperty("mensaje").GetString()));
        await MoverFilaAsync(w.E, "tal_orden", destino, columna, propio);

        var version = await Actividades.VersionAsync(w.X, destino);
        var control = await Atender();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("atendido", control.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
        Assert.Equal(1, await w.E.ContarAsync("tal_hallazgo", $"id = UUID_TO_BIN('{hallazgo}') AND estado = 'atendido' AND atendido_orden_id = UUID_TO_BIN('{destino}')"));
        Assert.Equal(version + 1, await Actividades.VersionAsync(w.X, destino));
    }

    // ---------- Filas 49 a 52 y 54: orden de otra empresa ----------

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_49_crear_presupuesto_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        var version = await Actividades.VersionAsync(w.X);
        Task<RespuestaHttp> CrearEn(string orden) => w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X, orden)}/presupuestos", w.X.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version }, EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Crear() => CrearEn(w.X.Orden);

        await ExigirOrdenDeOtraEmpresaAsync(w, CrearEn);

        var control = await Crear();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal("borrador", control.Propiedad("estado"));
        Assert.Equal(1, await w.E.ContarAsync("tal_presupuesto", $"orden_id = UUID_TO_BIN('{w.X.Orden}') AND estado = 'borrador'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_50_agregar_linea_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        var servicio = await ServicioAsync(w);
        _ = await CrearPresupuestoAsync(w);
        var linea = EscenarioTaller.NuevoId();
        var version = await Actividades.VersionAsync(w.X);
        Task<RespuestaHttp> AgregarEn(string orden) => w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X, orden)}/lineas", w.X.Jefe, CuerpoDeLinea(linea, servicio, 1m, version), EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Agregar() => AgregarEn(w.X.Orden);

        await ExigirOrdenDeOtraEmpresaAsync(w, AgregarEn, linea, servicio, CodigoDeServicio);

        var control = await Agregar();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, await w.E.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{linea}') AND estado = 'propuesta' AND cantidad_presupuestada = 1"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_51_editar_linea_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        var servicio = await ServicioAsync(w);
        _ = await CrearPresupuestoAsync(w);
        var linea = await AgregarLineaAsync(w, servicio);
        var version = await Actividades.VersionAsync(w.X);
        Task<RespuestaHttp> EditarEn(string orden) => w.E.ConClaveAsync(
            HttpMethod.Put, $"{Actividades.Orden(w.X, orden)}/lineas/{linea}", w.X.Jefe, CuerpoDeLinea(linea, servicio, 3m, version), EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Editar() => EditarEn(w.X.Orden);

        await ExigirOrdenDeOtraEmpresaAsync(w, EditarEn, linea, servicio, CodigoDeServicio);

        var control = await Editar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(1, await w.E.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{linea}') AND estado = 'propuesta' AND cantidad_presupuestada = 3"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_52_retirar_linea_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        _ = await CrearPresupuestoAsync(w);
        var servicio = await ServicioAsync(w);
        var linea = await AgregarLineaAsync(w, servicio);
        var version = await Actividades.VersionAsync(w.X);
        Task<RespuestaHttp> RetirarEn(string orden) => w.E.ConClaveAsync(HttpMethod.Delete, $"{Actividades.Orden(w.X, orden)}/lineas/{linea}?version={version}", w.X.Jefe, null, EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Retirar() => RetirarEn(w.X.Orden);

        await ExigirOrdenDeOtraEmpresaAsync(w, RetirarEn, linea, servicio, CodigoDeServicio);

        var control = await Retirar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(0, control.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(1, await w.E.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{linea}') AND estado = 'cancelada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_54_descartar_presupuesto_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        using var w = await PrepararAsync();
        var presupuesto = await CrearPresupuestoAsync(w);
        var servicio = await ServicioAsync(w);
        var linea = await AgregarLineaAsync(w, servicio);
        var version = await Actividades.VersionAsync(w.X);
        Task<RespuestaHttp> DescartarEn(string orden) => w.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(w.X, orden)}/presupuestos/{presupuesto}/descartar", w.X.Jefe, new { motivo = "El cliente no lo quiere", version }, EscenarioTaller.NuevoId());
        Task<RespuestaHttp> Descartar() => DescartarEn(w.X.Orden);

        await ExigirOrdenDeOtraEmpresaAsync(w, DescartarEn, linea, servicio, CodigoDeServicio, "El cliente no lo quiere");

        var control = await Descartar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("descartado", control.Propiedad("estado"));
        Assert.Equal(1, await w.E.ContarAsync("tal_presupuesto", $"orden_id = UUID_TO_BIN('{w.X.Orden}') AND estado = 'descartado' AND motivo_descarte = 'El cliente no lo quiere'"));
    }
}
