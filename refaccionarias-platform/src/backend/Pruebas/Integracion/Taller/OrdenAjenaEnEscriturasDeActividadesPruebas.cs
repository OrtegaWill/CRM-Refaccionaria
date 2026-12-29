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
/// IT-1016 (acta IT-1006, filas TAL 21, 22, 24, 25, 26 y 27; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): las seis escrituras de actividades de mecánico (crear, iniciar, terminar, cancelar, corregir un tramo
/// e incidencia) responden 404 <c>core.no_existe</c> y sin efecto cuando la orden es de otra sucursal (misma empresa) o de otra empresa (misma sucursal). El recurso ajeno es la orden real, movida por SQL; cada
/// ruta se prueba con dos alcances del movimiento: «todo TAL» (la orden y sus hijas) y «solo la orden» (las hijas quedan en la sesión), porque los filtros de las hijas esconderían un filtro roto en la orden.
/// Sin efecto: filas y valores (CHECKSUM) de todas las tablas salvo core_idempotencia; estado y versión de la orden. Después la orden vuelve a su dueño y el control propio da el 2xx exacto. Literales propios (L4).
/// </summary>
public sealed class OrdenAjenaEnEscriturasDeActividadesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Variante(string Nombre, bool OtraEmpresa, bool SoloLaOrden);

    private static readonly Variante[] Variantes =
    [
        new("otra sucursal, todo TAL", false, false),
        new("otra sucursal, solo la orden", false, true),
        new("otra empresa, todo TAL", true, false),
        new("otra empresa, solo la orden", true, true),
    ];

    private async Task<Actividades.Marco> MarcoAsync()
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

    private static readonly DateTimeOffset Diez = new(2026, 11, 30, 13, 0, 0, TimeSpan.Zero);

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

    private static async Task<List<string>> TablasDeTallerConAsync(EscenarioDeSesion e, string columna)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = '{columna}' AND table_name LIKE 'tal\\_%'", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    private static async Task MoverAsync(EscenarioDeSesion e, Variante v, bool haciaLoAjeno)
    {
        var columna = v.OtraEmpresa ? "empresa_id" : "sucursal_id";
        var propio = v.OtraEmpresa ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.SucursalId;
        var ajeno = v.OtraEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
        List<string> tablas = v.SoloLaOrden ? ["tal_orden"] : await TablasDeTallerConAsync(e, columna);
        foreach (var tabla in tablas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = UUID_TO_BIN('{(haciaLoAjeno ? ajeno : propio)}') WHERE {columna} = UUID_TO_BIN('{(haciaLoAjeno ? propio : ajeno)}')");
        }
    }

    private static Task<string> EstadoYVersionAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    /// <summary>Con la orden movida a lo ajeno (una variante) la llamada da 404 core.no_existe y no cambia nada; la orden vuelve a su dueño.</summary>
    private static async Task ExigirNoExisteSinEfectoAsync(EscenarioDeSesion e, string orden, Variante v, Func<Task<RespuestaHttp>> llamada)
    {
        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, orden);
        await MoverAsync(e, v, haciaLoAjeno: true);
        RespuestaHttp r;
        try
        {
            // De verdad ajena a la sesión (empresa o sucursal distinta), sin ser un Guid inventado.
            Assert.Equal(0, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
            Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}')"));
            r = await llamada();
        }
        finally
        {
            await MoverAsync(e, v, haciaLoAjeno: false);
        }

        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 ({v.Nombre}): la orden ajena debe responder 404, no {r.Estado} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        var fotoDespues = await FotoDeTablasAsync(e);
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, $"BR-CORE-002 ({v.Nombre}): la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    private static async Task<string> UnaActividadAsync(Actividades.Marco x, string servicio, string? orden = null)
    {
        var a = await Actividades.AutorizadaAsync(x, orden, ("manoObra", servicio, 1m));
        var creada = await Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0], orden: orden);
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        return Actividades.Id(creada);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_21_crear_actividad_con_orden_ajena_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-AJE-21", 1873.41m, tipo: "servicio");
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, () => Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]));
        }

        Assert.Equal(0, await e.ContarAsync("tal_actividad"));
        var control = await Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_actividad"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_22_iniciar_actividad_con_orden_ajena_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var act = await UnaActividadAsync(x, await e.ProductoAsync(x.T, "TAL-AJE-22", 1873.41m, tipo: "servicio"));
        e.Reloj.Ahora = Diez;

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, () => Actividades.AccionAsync(x, act, "iniciar"));
        }

        Assert.Equal(1, await e.ContarAsync("tal_actividad", "estado = 'pendiente'"));
        var control = await Actividades.AccionAsync(x, act, "iniciar");
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_actividad", "estado = 'en_curso'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_24_terminar_actividad_con_orden_ajena_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var act = await UnaActividadAsync(x, await e.ProductoAsync(x.T, "TAL-AJE-24", 1873.41m, tipo: "servicio"));
        e.Reloj.Ahora = Diez;
        Assert.True((await Actividades.AccionAsync(x, act, "iniciar")).Estado == HttpStatusCode.OK);
        e.Reloj.Ahora = Diez.AddMinutes(30);

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, () => Actividades.AccionAsync(x, act, "terminar", new { observaciones = "Listo", lineaRealizada = true }));
        }

        Assert.Equal(1, await e.ContarAsync("tal_actividad", "estado = 'en_curso'"));
        var control = await Actividades.AccionAsync(x, act, "terminar", new { observaciones = "Listo", lineaRealizada = true });
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_actividad", "estado = 'terminada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_25_cancelar_actividad_con_orden_ajena_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var act = await UnaActividadAsync(x, await e.ProductoAsync(x.T, "TAL-AJE-25", 1873.41m, tipo: "servicio"));

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, () => Actividades.AccionAsync(x, act, "cancelar", new { motivo = "Se pidió por error" }, token: x.Jefe));
        }

        Assert.Equal(1, await e.ContarAsync("tal_actividad", "estado = 'pendiente'"));
        var control = await Actividades.AccionAsync(x, act, "cancelar", new { motivo = "Se pidió por error" }, token: x.Jefe);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_actividad", "estado = 'cancelada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_26_corregir_tramo_con_orden_ajena_responde_404_sin_cambiar_las_horas()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var act = await UnaActividadAsync(x, await e.ProductoAsync(x.T, "TAL-AJE-26", 1873.41m, tipo: "servicio"));
        e.Reloj.Ahora = Diez;
        _ = await Actividades.AccionAsync(x, act, "iniciar");
        e.Reloj.Ahora = Diez.AddMinutes(20);
        var pausa = await Actividades.AccionAsync(x, act, "pausar", new { motivo = "Comida" });
        var tramo = pausa.Cuerpo.GetProperty("actividad").GetProperty("tramos")[0].GetProperty("id").GetString()!;
        e.Reloj.Ahora = Diez.AddHours(3);
        var horasAntes = await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(inicio, '|', fin) FROM tal_actividad_tramo WHERE id = UUID_TO_BIN('{tramo}')");

        Task<RespuestaHttp> Corregir() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Act(x, act, "tramos")}/{tramo}/corregir", x.Jefe, new { inicio = Diez, fin = Diez.AddMinutes(90), motivo = "Olvidó pausar", version = 2 }, EscenarioTaller.NuevoId());

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, Corregir);
            Assert.Equal(horasAntes, await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(inicio, '|', fin) FROM tal_actividad_tramo WHERE id = UUID_TO_BIN('{tramo}')"));
        }

        var control = await Corregir();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(90, control.Cuerpo.GetProperty("actividad").GetProperty("minutosReales").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_27_registrar_incidencia_con_orden_ajena_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        _ = await UnaActividadAsync(x, await e.ProductoAsync(x.T, "TAL-AJE-27", 1873.41m, tipo: "servicio"));
        var antes = await e.ContarAsync("tal_actividad");

        Task<RespuestaHttp> Incidencia() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(x)}/incidencias", x.Mecanico, new { actividadId = EscenarioTaller.NuevoId(), descripcion = "Tornillo barrido en la mordaza" }, EscenarioTaller.NuevoId());

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, Incidencia);
        }

        Assert.Equal(antes, await e.ContarAsync("tal_actividad"));
        var control = await Incidencia();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(antes + 1, await e.ContarAsync("tal_actividad"));
    }

    /// <summary>La actividad (o el tramo) es real y de la sucursal de la sesión, pero de OTRA orden: con la ruta de la orden propia no existe (404), sin efecto.</summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_actividad_de_otra_orden_con_la_ruta_de_la_orden_propia_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-AJE-XX", 1873.41m, tipo: "servicio");
        var servicioB = await e.ProductoAsync(x.T, "TAL-AJE-XY", 1873.41m, tipo: "servicio");
        var deA = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var actividadDeA = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, deA.Lineas[0]));
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var ordenB = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        await Actividades.AceptarAsync(x, ordenB);
        var b = await Actividades.AutorizadaAsync(x, ordenB, ("manoObra", servicioB, 1m), ("manoObra", servicio, 1m));
        var pendiente = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, b.Lineas[0], orden: ordenB));
        var pausada = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, b.Lineas[1], orden: ordenB));
        e.Reloj.Ahora = Diez;
        Assert.True((await Actividades.AccionAsync(x, pausada, "iniciar", orden: ordenB)).Estado == HttpStatusCode.OK);
        e.Reloj.Ahora = Diez.AddMinutes(20);
        var pausa = await Actividades.AccionAsync(x, pausada, "pausar", new { motivo = "Comida" }, orden: ordenB);
        Assert.True(pausa.Estado == HttpStatusCode.OK, pausa.Texto);
        var tramo = pausa.Cuerpo.GetProperty("actividad").GetProperty("tramos")[0].GetProperty("id").GetString()!;
        e.Reloj.Ahora = Diez.AddHours(3);
        var horasAntes = await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(inicio, '|', fin) FROM tal_actividad_tramo WHERE id = UUID_TO_BIN('{tramo}')");

        async Task Exigir(Func<Task<RespuestaHttp>> llamada)
        {
            var antes = await FotoDeTablasAsync(e);
            var r = await llamada();
            Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: la actividad de otra orden debe responder 404, no " + r.Estado + " " + r.Texto);
            Assert.Equal("core.no_existe", r.Codigo);
            var despues = await FotoDeTablasAsync(e);
            var cambios = antes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && despues[p.Key] != p.Value).Select(p => p.Key).ToList();
            Assert.True(cambios.Count == 0, "BR-CORE-002: la actividad de otra orden no puede escribir nada: " + string.Join("; ", cambios));
        }

        await Exigir(() => Actividades.AccionAsync(x, pendiente, "iniciar"));
        await Exigir(() => Actividades.AccionAsync(x, pausada, "terminar", new { observaciones = "Listo", lineaRealizada = true }));
        await Exigir(() => Actividades.AccionAsync(x, pendiente, "cancelar", new { motivo = "Se pidió por error" }, token: x.Jefe));
        await Exigir(() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Act(x, pausada, "tramos")}/{tramo}/corregir", x.Jefe, new { inicio = Diez, fin = Diez.AddMinutes(90), motivo = "Olvidó pausar", version = 2 }, EscenarioTaller.NuevoId()));
        // El tramo es de la orden B y la actividad y la ruta son de la orden A (real, propia): el tramo de otra orden tampoco se corrige.
        await Exigir(() => e.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Act(x, actividadDeA, "tramos")}/{tramo}/corregir", x.Jefe, new { inicio = Diez, fin = Diez.AddMinutes(90), motivo = "Olvidó pausar", version = 2 }, EscenarioTaller.NuevoId()));
        Assert.Equal(horasAntes, await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(inicio, '|', fin) FROM tal_actividad_tramo WHERE id = UUID_TO_BIN('{tramo}')"));

        // Control: por su propia orden la misma actividad pendiente sí se inicia.
        var control = await Actividades.AccionAsync(x, pendiente, "iniciar", orden: ordenB);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
    }
}
