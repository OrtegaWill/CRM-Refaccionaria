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
/// IT-1239 (SPEC-TAL-003 §6.1; BR-CORE-001, BR-CORE-002): POST /ordenes/{id}/terminar-trabajo con la orden REAL y lista para terminar de otra sucursal (misma empresa) o de otra empresa (misma sucursal) responde lo mismo
/// que con una orden que no existe (404 core.no_existe), sin efecto (filas y CHECKSUM de todas las tablas salvo core_idempotencia) y sin filtrar id, folio ni cliente. Cuatro variantes: cada ámbito con «todo TAL» y
/// «solo la orden» movidos por SQL. La petición lleva la version real en todas las llamadas (es obligatoria y se valida antes de leer la orden). La segunda prueba cubre el alcance propio de
/// <c>PuedeTerminarTrabajoAsync</c>: con la orden propia, una asignación de responsable de otro ámbito no da derecho a terminar (dato inconsistente sembrado por SQL; el producto no lo crea).
/// Literales propios (L4); datos ficticios.
/// </summary>
public sealed class TerminarTrabajoDeOrdenAjenaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Variante(string Nombre, bool OtraEmpresa, bool SoloLaOrden);

    private static readonly Variante[] Variantes =
    [
        new("otra sucursal, todo TAL", false, false),
        new("otra sucursal, solo la orden", false, true),
        new("otra empresa, todo TAL", true, false),
        new("otra empresa, solo la orden", true, true),
    ];

    private static readonly DateTimeOffset Diez = new(2026, 11, 30, 13, 0, 0, TimeSpan.Zero);

    /// <summary>Orden en proceso con su mano de obra realizada y la actividad terminada: lo único que le falta es terminar el trabajo.</summary>
    private async Task<Actividades.Marco> OrdenListaParaTerminarAsync()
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

        var servicio = await e.ProductoAsync(x.T, "TAL-AJE-TT", 1873.41m, tipo: "servicio");
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var creada = await Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]);
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        e.Reloj.Ahora = Diez;
        var iniciada = await Actividades.AccionAsync(x, Actividades.Id(creada), "iniciar");
        Assert.True(iniciada.Estado == HttpStatusCode.OK, iniciada.Texto);
        e.Reloj.Ahora = Diez.AddMinutes(30);
        var terminada = await Actividades.AccionAsync(x, Actividades.Id(creada), "terminar", new { observaciones = "Listo", lineaRealizada = true });
        Assert.True(terminada.Estado == HttpStatusCode.OK, terminada.Texto);
        return x;
    }

    private static Task<RespuestaHttp> TerminarTrabajoAsync(Actividades.Marco x, string orden, int version, string token) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{EscenarioTaller.Ruta}/{orden}/terminar-trabajo", token, new { version }, EscenarioTaller.NuevoId());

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

    private static List<string> Cambios(Dictionary<string, long> antes, Dictionary<string, long> despues) =>
        antes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();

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

    private static (string Columna, string Propio, string Ajeno) Ambito(bool otraEmpresa) => otraEmpresa
        ? ("empresa_id", EscenarioDeSesion.EmpresaId.ToString(), EscenarioDeSesion.OtraEmpresaId.ToString())
        : ("sucursal_id", EscenarioDeSesion.SucursalId.ToString(), EscenarioDeSesion.OtraSucursalId.ToString());

    private static async Task MoverAsync(EscenarioDeSesion e, Variante v, bool haciaLoAjeno)
    {
        var (columna, propio, ajeno) = Ambito(v.OtraEmpresa);
        List<string> tablas = v.SoloLaOrden ? ["tal_orden"] : await TablasDeTallerConAsync(e, columna);
        foreach (var tabla in tablas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = UUID_TO_BIN('{(haciaLoAjeno ? ajeno : propio)}') WHERE {columna} = UUID_TO_BIN('{(haciaLoAjeno ? propio : ajeno)}')");
        }
    }

    private static Task<string> EstadoYVersionAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    private static string Normalizado(string texto) =>
        System.Text.RegularExpressions.Regex.Replace(texto, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[0-9a-f]{32}", "#", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5));

    [Fact(Timeout = 300_000)]
    public async Task AC_1239_1_2_3_BR_CORE_001_terminar_trabajo_de_una_orden_ajena_responde_como_inexistente_sin_efecto()
    {
        var x = await OrdenListaParaTerminarAsync();
        using var e = x.E;
        var version = await Actividades.VersionAsync(x);
        var folio = await e.ConsultarEscalarAsync<string>($"SELECT folio FROM tal_orden WHERE id = UUID_TO_BIN('{x.Orden}')");
        string[] ajenos = [x.Orden, folio, "Cliente Ficticio Taller"];
        var estadoAntes = await EstadoYVersionAsync(e, x.Orden);
        Assert.Equal($"en_proceso/{version}", estadoAntes);

        foreach (var v in Variantes)
        {
            var fotoAntes = await FotoDeTablasAsync(e);
            await MoverAsync(e, v, haciaLoAjeno: true);
            RespuestaHttp r;
            RespuestaHttp inexistente;
            try
            {
                // De verdad ajena a la sesión (empresa o sucursal distinta), sin ser un Guid inventado.
                Assert.Equal(0, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
                Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}')"));
                r = await TerminarTrabajoAsync(x, x.Orden, version, x.Jefe);
                inexistente = await TerminarTrabajoAsync(x, Guid.NewGuid().ToString(), version, x.Jefe);
            }
            finally
            {
                await MoverAsync(e, v, haciaLoAjeno: false);
            }

            Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 ({v.Nombre}): la orden ajena debe responder 404, no {r.Estado} {r.Texto}");
            Assert.Equal("core.no_existe", r.Codigo);
            Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
            Assert.Equal(Normalizado(inexistente.Texto), Normalizado(r.Texto));
            foreach (var dato in ajenos)
            {
                Assert.DoesNotContain(dato, r.Texto, StringComparison.OrdinalIgnoreCase);
            }

            var cambios = Cambios(fotoAntes, await FotoDeTablasAsync(e));
            Assert.True(cambios.Count == 0, $"BR-CORE-002 ({v.Nombre}): la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
            Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, x.Orden));
        }

        // Control: con la orden devuelta a su dueño la misma petición la pasa a control de calidad.
        var control = await TerminarTrabajoAsync(x, x.Orden, version, x.Jefe);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("enControlCalidad", control.Propiedad("estadoOrden"));
        Assert.Equal(version + 1, control.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal($"en_control_calidad/{version + 1}", await EstadoYVersionAsync(e, x.Orden));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1239_2_BR_CORE_001_una_asignacion_de_responsable_de_otro_ambito_no_permite_terminar_el_trabajo()
    {
        var x = await OrdenListaParaTerminarAsync();
        using var e = x.E;
        // El mecánico sigue viendo la orden propia por su apoyo; la de responsable se mueve a otro ámbito (dato inconsistente).
        var apoyo = await Actividades.AsignarAsync(x, null, x.TecnicoId, "apoyo");
        Assert.True(apoyo.Estado == HttpStatusCode.Created, apoyo.Texto);
        var version = await Actividades.VersionAsync(x);
        var responsable = $"tal_asignacion WHERE orden_id = UUID_TO_BIN('{x.Orden}') AND papel = 'responsable' AND hasta IS NULL";

        foreach (var otraEmpresa in new[] { false, true })
        {
            var (columna, propio, ajeno) = Ambito(otraEmpresa);
            var nombre = otraEmpresa ? "otra empresa" : "otra sucursal";
            var fotoAntes = await FotoDeTablasAsync(e);
            await e.EjecutarAsync($"UPDATE tal_asignacion SET {columna} = UUID_TO_BIN('{ajeno}') WHERE orden_id = UUID_TO_BIN('{x.Orden}') AND papel = 'responsable' AND hasta IS NULL");
            RespuestaHttp r;
            try
            {
                Assert.Equal($"{ajeno}", await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID({columna}) FROM {responsable}"), ignoreCase: true);
                r = await TerminarTrabajoAsync(x, x.Orden, version, x.Mecanico);
            }
            finally
            {
                await e.EjecutarAsync($"UPDATE tal_asignacion SET {columna} = UUID_TO_BIN('{propio}') WHERE orden_id = UUID_TO_BIN('{x.Orden}') AND papel = 'responsable' AND hasta IS NULL");
            }

            Assert.True(r.Estado == HttpStatusCode.Forbidden, $"BR-CORE-001 ({nombre}): la asignación de otro ámbito no da derecho a terminar, no {r.Estado} {r.Texto}");
            Assert.Equal("core.permiso.denegado", r.Codigo);
            var cambios = Cambios(fotoAntes, await FotoDeTablasAsync(e));
            Assert.True(cambios.Count == 0, $"BR-CORE-002 ({nombre}): la respuesta denegada no puede escribir nada: " + string.Join("; ", cambios));
        }

        // Control: con la asignación en su ámbito, el mismo responsable sí termina.
        var control = await TerminarTrabajoAsync(x, x.Orden, version, x.Mecanico);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal($"en_control_calidad/{version + 1}", await EstadoYVersionAsync(e, x.Orden));
    }
}
