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
/// IT-1023 (acta COBERTURA-PS-01-29, fila 26, H-4; PS-26; BR-TAL-018): las dos ramas del parámetro <c>tal.calidad_revision_independiente</c>, por HTTP y con literales propios (L4). Encendido (valor por
/// defecto), quien ejecutó la orden no revisa su calidad: 422 BR-TAL-018, sin cambio en ninguna tabla (conteo y CHECKSUM, salvo <c>core_idempotencia</c>, que es el registro de la petición). Apagado, sí
/// puede (201) y la ronda y la bitácora guardan quién fue; vuelto a encender, rechaza otra vez. El parámetro se cambia por la ruta de parámetros de CORE y se restituye al final. Datos ficticios.
/// </summary>
public sealed class CalidadConParametroDelEjecutorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Parametro = "tal.calidad_revision_independiente";

    private sealed record Caso(Actividades.Marco X, string Revisor, string RevisorId, string EjecutorId, string ManoObra)
    {
        public int? Version { get; set; }
    }

    /// <summary>Orden con mano de obra autorizada, trabajada por «mecanico» (quien ejecuta) y con el trabajo terminado: en control de calidad. «revisor» es otra persona con el permiso.</summary>
    private async Task<Caso> EnCalidadAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", Actividades.PermisosDelJefe);
        var (revisor, _) = await e.CrearUsuarioConRolAsync("revisor", [.. Actividades.PermisosDelJefe, "tal.calidad.liberar"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", [.. Actividades.PermisosDelMecanico, "tal.calidad.liberar"]);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B7", nombre = "Bahía B7" });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        var servicio = await e.ProductoAsync(t, "TAL-PAR-MO", 1873.41m, tipo: "servicio");
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var actividad = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        var terminada = await Actividades.AccionAsync(x, actividad, "terminar", new { lineaRealizada = true });
        Assert.True(terminada.Estado == HttpStatusCode.OK, terminada.Texto);
        var listo = await TerminarTrabajoAsync(x);
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        return new Caso(x, await e.TokenDeAsync("revisor"), revisor.Id.ToString(), mecanico.Id.ToString(), a.Lineas[0]);
    }

    /// <summary>Cambia el parámetro por la ruta de CORE; el segundo cambio lleva la versión que devolvió el primero.</summary>
    private static async Task FijarAsync(Caso c, bool valor)
    {
        var r = await c.X.E.ReemplazarAsync("/api/v1/core/parametros/" + Parametro, c.X.T.Admin, new { nivel = "sucursal", valor, version = c.Version });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        c.Version = r.Cuerpo.GetProperty("valores")[0].GetProperty("version").GetInt32();
    }

    private static async Task<RespuestaHttp> TerminarTrabajoAsync(Actividades.Marco x) =>
        await x.E.ConClaveAsync(HttpMethod.Post, $"{Actividades.Orden(x)}/terminar-trabajo", x.Jefe, new { version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> RevisarAsync(Caso c, string resultado, string token, string? motivo = null, object[]? retrabajos = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(c.X)}/calidad", token,
            new { controlId = EscenarioTaller.NuevoId(), resultado, motivo, observaciones = "Se probó en el patio", retrabajos, version = await Actividades.VersionAsync(c.X) }, EscenarioTaller.NuevoId());

    private static async Task<Dictionary<string, long>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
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

    private static Task<string> EstadoYVersionAsync(Caso c) =>
        c.X.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{c.X.Orden}')");

    /// <summary>Encendido, quien ejecutó recibe 422 BR-TAL-018 y nada cambia: ni el estado y la versión de la orden ni una sola tabla.</summary>
    private static async Task ExigirRechazoDelEjecutorAsync(Caso c)
    {
        var antes = await FotoAsync(c.X.E);
        var estadoAntes = await EstadoYVersionAsync(c);
        var r = await RevisarAsync(c, "pasa", c.X.Mecanico);
        Assert.True((r.Estado, r.Codigo) == (HttpStatusCode.UnprocessableEntity, "BR-TAL-018"), "BR-TAL-018: con el parámetro encendido el ejecutor no revisa; fue " + r.Estado + " " + r.Texto);
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(c));
        var despues = await FotoAsync(c.X.E);
        foreach (var (tabla, valor) in antes)
        {
            Assert.True(despues[tabla] == valor, $"BR-TAL-018: el rechazo cambió {tabla} ({valor} -> {despues[tabla]})");
        }

        Assert.Equal(antes.Count, despues.Count);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_018_encendido_por_defecto_el_ejecutor_recibe_422_y_apagado_si_puede_con_su_bitacora()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;

        // Por defecto (sin fila de parámetro) está encendido: 422 exacto y sin efecto.
        await ExigirRechazoDelEjecutorAsync(c);
        Assert.Equal(0, await e.ContarAsync("tal_control_calidad"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'tal_control_calidad'"));

        // Apagado, el mismo ejecutor revisa: 201, la ronda guarda que no fue independiente y la bitácora lo nombra.
        await FijarAsync(c, false);
        var apagado = await RevisarAsync(c, "pasa", x.Mecanico);
        Assert.True(apagado.Estado == HttpStatusCode.Created, "BR-TAL-018: apagado el parámetro el ejecutor sí revisa; fue " + apagado.Estado + " " + apagado.Texto);
        Assert.Equal(("pasa", "enControlCalidad"), (apagado.Propiedad("resultado"), apagado.Propiedad("estadoOrden")));
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad", $"ronda = 1 AND revision_independiente = 0 AND reviso_id = UUID_TO_BIN('{c.EjecutorId}')"));
        Assert.True(await e.ContarAsync("tal_actividad_tramo r JOIN tal_tecnico t ON t.id = r.tecnico_id", $"t.usuario_id = UUID_TO_BIN('{c.EjecutorId}')") > 0);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'tal_control_calidad' AND usuario_id = UUID_TO_BIN('{c.EjecutorId}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.calidad.registrada'"));

        // Se restituye el parámetro.
        await FijarAsync(c, true);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_018_el_cambio_del_parametro_es_vivo_y_otra_persona_revisa_con_el_encendido()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;

        await ExigirRechazoDelEjecutorAsync(c);

        // Apagado: el ejecutor devuelve a trabajo («noPasa»), 201; la ronda no fue independiente.
        await FijarAsync(c, false);
        var actividad = EscenarioTaller.NuevoId();
        var regresa = await RevisarAsync(
            c, "noPasa", x.Mecanico, "Rechina al frenar", [new { actividadId = actividad, lineaId = c.ManoObra, descripcion = "Reapretar mordaza", tecnicoId = x.TecnicoId }]);
        Assert.True(regresa.Estado == HttpStatusCode.Created, "BR-TAL-018: apagado el parámetro el ejecutor sí revisa; fue " + regresa.Estado + " " + regresa.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad", "ronda = 1 AND resultado = 'no_pasa' AND revision_independiente = 0"));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, actividad, "terminar", new { observaciones = "Reapretada" })).Estado == HttpStatusCode.OK);
        Assert.True((await TerminarTrabajoAsync(x)).Estado == HttpStatusCode.OK);

        // Vuelto a encender, el ejecutor (con tramos de trabajo y de retrabajo) otra vez recibe 422 y nada cambia; el control: otra persona revisa y la ronda queda independiente.
        await FijarAsync(c, true);
        await ExigirRechazoDelEjecutorAsync(c);
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad"));
        var otra = await RevisarAsync(c, "pasa", c.Revisor);
        Assert.True(otra.Estado == HttpStatusCode.Created, "BR-TAL-018: con el parámetro encendido otra persona sí revisa; fue " + otra.Estado + " " + otra.Texto);
        Assert.Equal(("pasa", "enControlCalidad"), (otra.Propiedad("resultado"), otra.Propiedad("estadoOrden")));
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad", $"ronda = 2 AND revision_independiente = 1 AND reviso_id = UUID_TO_BIN('{c.RevisorId}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'tal_control_calidad' AND usuario_id = UUID_TO_BIN('{c.RevisorId}')"));
        Assert.NotEqual(c.EjecutorId, c.RevisorId);
    }
}
