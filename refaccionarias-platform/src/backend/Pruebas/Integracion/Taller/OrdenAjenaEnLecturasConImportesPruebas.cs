using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1018 (acta IT-1006, fila TAL 32; SPEC-TAL-002; BR-CORE-001, BR-CORE-002): calcular los importes de un presupuesto enviado (POST .../presupuestos/{version}/calcular, no escribe) con la orden REAL de otra sucursal
/// o de otra empresa responde 404 core.no_existe, sin efecto y sin filtrar ningún importe ni dato de la orden ajena; el control propio, con la orden devuelta, da 200 con el total. Las otras seis rutas de la ficha
/// (filas 30, 33, 36, 55, 56 y 57) ya las cubre IT-1053 (LecturasDeOrdenAjenaPruebas.cs:36-44); aquí solo se añade lo que ese archivo no tiene: calcular y la ausencia de importes en el 404 de la lectura de presupuestos.
/// Cuatro variantes por ruta: otra sucursal / otra empresa, cada una «todo TAL» y «solo la orden». Literales propios (L4); datos ficticios.
/// </summary>
public sealed class OrdenAjenaEnLecturasConImportesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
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
    private static async Task ExigirNoExisteSinEfectoAsync(EscenarioDeSesion e, string orden, Variante v, Func<string, Task<RespuestaHttp>> llamada, params string[] ajenosExtra)
    {
        // Lo que no puede salir en el 404: el id, el folio, el cliente y las líneas de la orden ajena.
        var folio = await e.ConsultarEscalarAsync<string>($"SELECT folio FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");
        string[] ajenos = [orden, folio, "Cliente Ficticio Taller", .. ajenosExtra];
        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, orden);
        await MoverAsync(e, v, haciaLoAjeno: true);
        RespuestaHttp r;
        RespuestaHttp inexistente;
        try
        {
            // De verdad ajena a la sesión (empresa o sucursal distinta), sin ser un Guid inventado.
            Assert.Equal(0, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
            Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}')"));
            r = await llamada(orden);
            inexistente = await llamada(Guid.NewGuid().ToString());
        }
        finally
        {
            await MoverAsync(e, v, haciaLoAjeno: false);
        }

        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 ({v.Nombre}): la orden ajena debe responder 404, no {r.Estado} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        // El 404 de lo ajeno es indistinguible del de un identificador inexistente (cuerpo completo, salvo los identificadores).
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal(Normalizado(inexistente.Texto), Normalizado(r.Texto));
        foreach (var dato in ajenos)
        {
            Assert.DoesNotContain(dato, r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        var fotoDespues = await FotoDeTablasAsync(e);
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, $"BR-CORE-002 ({v.Nombre}): la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    private static string Normalizado(string texto) =>
        System.Text.RegularExpressions.Regex.Replace(texto, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[0-9a-f]{32}", "#", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5));

    private static string Presupuestos(string orden) => $"{EscenarioTaller.Ruta}/{orden}/presupuestos";

    private static void SinImportes(RespuestaHttp r, params string[] importes)
    {
        foreach (var importe in importes)
        {
            Assert.DoesNotContain(importe, r.Texto, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_32_calcular_importes_con_orden_ajena_responde_404_sin_efecto_y_sin_importes()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var refaccion = await e.ProductoAsync(x.T, "TAL-IMP-REF", 1234.57m, existencia: 5m);
        var servicio = await e.ProductoAsync(x.T, "TAL-IMP-MO", 251.37m, tipo: "servicio");
        var a = await Actividades.AutorizadaAsync(x, null, ("refaccion", refaccion, 2m), ("manoObra", servicio, 1m));
        var ruta = $"{Presupuestos(x.Orden)}/{a.Version}/calcular";

        Task<RespuestaHttp> Calcular() => e.PublicarAsync(ruta, x.Jefe, new { lineas = a.Lineas });
        Task<RespuestaHttp> CalcularDe(string orden) => e.PublicarAsync($"{Presupuestos(orden)}/{a.Version}/calcular", x.Jefe, new { lineas = a.Lineas });

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, async orden =>
            {
                var r = await CalcularDe(orden);
                SinImportes(r, "1234.57", "251.37", "2469.14", "2720.51");
                return r;
            }, a.Lineas);
        }

        // Control: con la orden devuelta calcula el total (2 x 1234.57 + 251.37) y no escribe.
        var antes = await FotoDeTablasAsync(e);
        var control = await Calcular();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(2720.51m, control.Cuerpo.GetProperty("total").GetDecimal());
        var despues = await FotoDeTablasAsync(e);
        Assert.True(antes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal)).All(p => despues[p.Key] == p.Value), "calcular no puede escribir");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_56_el_404_de_leer_un_presupuesto_ajeno_no_trae_importes_y_la_orden_propia_si_los_ve()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var refaccion = await e.ProductoAsync(x.T, "TAL-IMP-REF2", 1234.57m, existencia: 5m);
        var a = await Actividades.AutorizadaAsync(x, null, ("refaccion", refaccion, 2m));
        var ruta = $"{Presupuestos(x.Orden)}/{a.Version}";

        foreach (var v in Variantes)
        {
            await ExigirNoExisteSinEfectoAsync(e, x.Orden, v, async orden =>
            {
                var r = await e.ObtenerAsync($"{Presupuestos(orden)}/{a.Version}", x.Jefe);
                SinImportes(r, "1234.57", "2469.14");
                return r;
            }, a.Lineas);
        }

        var control = await e.ObtenerAsync(ruta, x.Jefe);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Contains("1234.57", control.Texto, StringComparison.Ordinal);
    }
}
