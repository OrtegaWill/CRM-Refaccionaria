using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1017 (acta IT-1006, filas TAL 10, 44, 46 y 47; SPEC-TAL-001 §6, SPEC-TAL-002; BR-CORE-001, BR-CORE-002): listar, editar y descartar hallazgos y retirar una asignación responden 404
/// core.no_existe y sin efecto con la orden de otra empresa (misma sucursal) y con la de otra sucursal (misma empresa). Cada ruta se prueba dos veces por variante: con SOLO la fila de
/// <c>tal_orden</c> ajena (aísla el filtro de la orden: si las hijas también se mueven, en editar, descartar y retirar el filtro de la hija contesta el mismo 404 con otro mensaje y puede esconder la
/// falta del primero; el GET de la lista no: sin el filtro de la orden responde 200 con la lista vacía) y con toda la orden y sus tablas <c>tal_*</c> ajenas (el recurso ajeno completo). Después todo vuelve y el control propio demuestra que la llamada era válida. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class OrdenAjenaEnHallazgosYRetiroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string OrdenNoExiste = "La orden no existe.";

    private sealed record MundoAjeno(EscenarioDeSesion E, MundoDeTaller M, string Diagnostico, string Tecnico, string Orden, string Hallazgo, string Texto);

    private static string Ruta(string orden) => $"{EscenarioTaller.Ruta}/{orden}";

    private static async Task<int> VersionDeAsync(MundoAjeno x, string orden) =>
        await x.E.ConsultarEscalarAsync<int>($"SELECT version FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    private async Task<MundoAjeno> PrepararAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("diagnostico", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.diagnostico.registrar"]);
        var diagnostico = await e.TokenDeAsync("diagnostico");
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);

        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new MundoAjeno(e, m, diagnostico, tecnico.Propiedad("id")!, orden, EscenarioTaller.NuevoId(), "Balata ficticia de la orden probada");
        await AceptarYDiagnosticarAsync(x, orden);
        await CrearHallazgoAsync(x, orden, x.Hallazgo, x.Texto);
        return x;
    }

    private static async Task AceptarYDiagnosticarAsync(MundoAjeno x, string orden)
    {
        var aceptada = await x.E.PublicarAsync($"{Ruta(orden)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionDeAsync(x, orden) });
        Assert.True(aceptada.Estado == HttpStatusCode.OK, aceptada.Texto);
        _ = await AsignarAsync(x, orden, "diagnostico");
    }

    private static async Task<string> AsignarAsync(MundoAjeno x, string orden, string papel)
    {
        var id = EscenarioTaller.NuevoId();
        var r = await x.E.PublicarAsync($"{Ruta(orden)}/asignaciones", x.M.Asesor, new { asignacionId = id, papel, tecnicoId = x.Tecnico, version = await VersionDeAsync(x, orden) });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static async Task CrearHallazgoAsync(MundoAjeno x, string orden, string id, string texto)
    {
        var r = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/hallazgos", x.Diagnostico, new { hallazgoId = id, descripcion = texto, gravedad = "alta", clase = "necesario" }, EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    /// <summary>Filas y suma de comprobación de todas las tablas; <c>core_idempotencia</c> es el registro de la petición, no un efecto.</summary>
    private static async Task<Dictionary<string, string>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = await TablasAsync(e, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'");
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

    private static async Task<List<string>> TablasAsync(EscenarioDeSesion e, string consulta)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    /// <summary>La columna que hace ajeno al recurso en la variante, con su valor propio y el ajeno. La otra columna no se toca.</summary>
    private static (string Columna, Guid Propio, Guid Ajeno) Alcance(string variante) => variante switch
    {
        "empresa" => ("empresa_id", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraEmpresaId),
        "sucursal" => ("sucursal_id", EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId),
        _ => throw new ArgumentOutOfRangeException(nameof(variante)),
    };

    private static async Task MoverAsync(EscenarioDeSesion e, string orden, string columna, Guid desde, Guid hacia, bool soloLaOrden)
    {
        if (soloLaOrden)
        {
            await e.EjecutarAsync($"UPDATE tal_orden SET {columna} = UUID_TO_BIN('{hacia}') WHERE id = UUID_TO_BIN('{orden}') AND {columna} = UUID_TO_BIN('{desde}')");
            return;
        }

        foreach (var tabla in await TablasAsync(e, $"SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = '{columna}' AND table_name LIKE 'tal\\_%'"))
        {
            await e.EjecutarAsync($"UPDATE `{tabla}` SET {columna} = UUID_TO_BIN('{hacia}') WHERE {columna} = UUID_TO_BIN('{desde}')");
        }
    }

    private static async Task SinEfectoAsync(EscenarioDeSesion e, Func<Task<RespuestaHttp>> llamada, string mensaje, Action<RespuestaHttp>? ademas = null)
    {
        var antes = await FotoAsync(e);
        var r = await llamada();
        var despues = await FotoAsync(e);
        Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: debe responder 404, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(mensaje, r.Propiedad("mensaje"));
        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la petición rechazada no puede escribir nada: " + string.Join("; ", cambios));
        ademas?.Invoke(r);
    }

    /// <summary>Primero solo la fila de la orden ajena y después la orden completa; en ambos casos 404 sin efecto. Todo vuelve a su dueño al terminar.</summary>
    private static async Task ExigirOrdenAjenaAsync(MundoAjeno x, string variante, Func<Task<RespuestaHttp>> llamada, Action<RespuestaHttp>? ademas = null)
    {
        var (columna, propio, ajeno) = Alcance(variante);
        foreach (var soloLaOrden in new[] { true, false })
        {
            await MoverAsync(x.E, x.Orden, columna, propio, ajeno, soloLaOrden);
            try
            {
                Assert.Equal(1, await x.E.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND {columna} = UUID_TO_BIN('{ajeno}')"));
                await SinEfectoAsync(x.E, llamada, OrdenNoExiste, ademas);
            }
            finally
            {
                await MoverAsync(x.E, x.Orden, columna, ajeno, propio, soloLaOrden);
            }

            Assert.Equal(1, await x.E.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND {columna} = UUID_TO_BIN('{propio}')"));
        }
    }

    private static string[] Ids(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("elementos").EnumerateArray().Select(h => h.GetProperty("id").GetString()!)];

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_fila_44_listar_hallazgos_de_una_orden_ajena_responde_404_sin_datos(string variante)
    {
        var x = await PrepararAsync();
        using var e = x.E;
        Task<RespuestaHttp> Listar() => e.ObtenerAsync($"{Ruta(x.Orden)}/hallazgos", x.M.Lector);

        await ExigirOrdenAjenaAsync(x, variante, Listar, r =>
        {
            Assert.DoesNotContain(x.Hallazgo, r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(x.Texto, r.Texto, StringComparison.Ordinal);
        });

        var control = await Listar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal([x.Hallazgo], Ids(control));
    }

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_002_fila_44_la_lista_propia_no_mezcla_un_hallazgo_ajeno(string variante)
    {
        var x = await PrepararAsync();
        using var e = x.E;
        var ajeno = EscenarioTaller.NuevoId();
        const string textoAjeno = "Texto ficticio que no debe salir";
        await CrearHallazgoAsync(x, x.Orden, ajeno, textoAjeno);
        // La fila cuelga de la orden propia pero es de otro dueño: solo el filtro de la lista puede dejarla fuera.
        var (columna, _, otro) = Alcance(variante);
        await e.EjecutarAsync($"UPDATE tal_hallazgo SET {columna} = UUID_TO_BIN('{otro}') WHERE id = UUID_TO_BIN('{ajeno}')");
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", $"id = UUID_TO_BIN('{ajeno}') AND {columna} = UUID_TO_BIN('{otro}') AND orden_id = UUID_TO_BIN('{x.Orden}')"));

        var r = await e.ObtenerAsync($"{Ruta(x.Orden)}/hallazgos", x.M.Lector);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal([x.Hallazgo], Ids(r));
        Assert.DoesNotContain(ajeno, r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(textoAjeno, r.Texto, StringComparison.Ordinal);
    }

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_fila_46_editar_hallazgo_de_una_orden_ajena_responde_404_sin_efecto(string variante)
    {
        var x = await PrepararAsync();
        using var e = x.E;
        var version = await VersionDeAsync(x, x.Orden);
        Task<RespuestaHttp> Editar() => e.ConClaveAsync(
            HttpMethod.Put, $"{Ruta(x.Orden)}/hallazgos/{x.Hallazgo}", x.Diagnostico,
            new { hallazgoId = x.Hallazgo, descripcion = "Descripción ficticia cambiada", gravedad = "media", clase = "recomendacion", version }, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(x, variante, Editar);

        var control = await Editar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("recomendacion", control.Cuerpo.GetProperty("hallazgo").GetProperty("clase").GetString());
    }

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_fila_47_descartar_hallazgo_de_una_orden_ajena_responde_404_sin_efecto(string variante)
    {
        var x = await PrepararAsync();
        using var e = x.E;
        var version = await VersionDeAsync(x, x.Orden);
        Task<RespuestaHttp> Descartar() => e.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(x.Orden)}/hallazgos/{x.Hallazgo}/descartar", x.Diagnostico, new { motivo = "Motivo ficticio", version }, EscenarioTaller.NuevoId());

        await ExigirOrdenAjenaAsync(x, variante, Descartar);

        var control = await Descartar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal("descartado", control.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
    }

    private static Task<RespuestaHttp> RetirarAsync(MundoAjeno x, string orden, string asignacion) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{Ruta(orden)}/asignaciones/{asignacion}/retirar", x.M.Asesor, new { motivo = "Ya no apoya" }, EscenarioTaller.NuevoId());

    private static Task<long> VigentesAsync(MundoAjeno x, string asignacion) => x.E.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{asignacion}') AND hasta IS NULL");

    [Theory(Timeout = 300_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task BR_CORE_001_fila_10_retirar_asignacion_de_una_orden_ajena_responde_404_sin_efecto(string variante)
    {
        var x = await PrepararAsync();
        using var e = x.E;
        var apoyo = await AsignarAsync(x, x.Orden, "apoyo");

        await ExigirOrdenAjenaAsync(x, variante, () => RetirarAsync(x, x.Orden, apoyo));

        Assert.Equal(1, await VigentesAsync(x, apoyo));
        var control = await RetirarAsync(x, x.Orden, apoyo);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(0, await VigentesAsync(x, apoyo));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_fila_10_retirar_con_la_asignacion_de_otra_orden_responde_404_sin_efecto()
    {
        var x = await PrepararAsync();
        using var e = x.E;
        var (_, unidad) = await x.M.OtraUnidadAsync("ECO-2");
        var otra = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad))).Propiedad("id")!;
        var apoyoDeLaOtra = await AsignarAsync(x, otra, "apoyo");

        await SinEfectoAsync(e, () => RetirarAsync(x, x.Orden, apoyoDeLaOtra), "La asignación no existe.");

        Assert.Equal(1, await VigentesAsync(x, apoyoDeLaOtra));
        var control = await RetirarAsync(x, otra, apoyoDeLaOtra);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
    }
}
