using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1233 (Q-022 y Q-026; filas TAL 40 y 41 del acta IT-1006; SPEC-TAL-001 §6.1 punto 4; BR-CORE-001, BR-CORE-002): un tipo de unidad de otra empresa y uno que no existe responden lo mismo y no
/// escriben nada. En la ruta (campos de recepción), 404 core.no_existe; como referencia en el cuerpo (listas de verificación), 422. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class TipoDeUnidadAjenoEnTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Listas = "/api/v1/tal/listas-verificacion";
    private const string Campos = "/api/v1/tal/campos-recepcion/";

    private static string B(object id) => $"UUID_TO_BIN('{id}')";

    /// <summary>Un tipo de unidad real de la empresa ajena.</summary>
    private static async Task<string> TipoAjenoAsync(EscenarioDeSesion e)
    {
        var id = EscenarioTaller.NuevoId();
        await e.EjecutarAsync(
            "INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES "
            + $"({B(id)}, {B(EscenarioDeSesion.OtraEmpresaId)}, 'AJ1233', 'Tipo ajeno ficticio', 'kilometros', UTC_TIMESTAMP(3))");
        return id;
    }

    /// <summary>Filas y suma de verificación de cada tabla; fuera, el registro de la petición (core_idempotencia).</summary>
    private static async Task<Dictionary<string, long>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var c = new MySqlConnection(e.Cadena);
        await c.OpenAsync();
        await using (var l = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", c).ExecuteReaderAsync())
        {
            while (await l.ReadAsync())
            {
                tablas.Add(l.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var t in tablas.Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal)))
        {
            foto[t] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{t}`", c).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var s = await new MySqlCommand($"CHECKSUM TABLE `{t}`", c).ExecuteReaderAsync();
            _ = await s.ReadAsync();
            foto[t + "#valores"] = s.IsDBNull(1) ? 0 : s.GetInt64(1);
        }

        return foto;
    }

    private static async Task ExigirNadaEscritoAsync(EscenarioDeSesion e, Dictionary<string, long> antes)
    {
        var despues = await FotoAsync(e);
        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: un tipo de unidad ajeno o inexistente no puede escribir nada: " + string.Join("; ", cambios));
    }

    /// <summary>El error sin la correlación: lo que no puede distinguir «no existe» de «es de otra empresa».</summary>
    private static string Error(RespuestaHttp r) =>
        $"{(int)r.Estado}|{r.Codigo}|{r.Propiedad("mensaje")}|{(r.Cuerpo.TryGetProperty("detalle", out var detalle) ? detalle.GetRawText() : "")}";

    private static object CamposNuevos => new { campos = new object[] { new { campo = "condiciones", obligatorio = true } } };

    private static object Lista(string nombre, string? tipo, int? version = null) =>
        new { nombre, momento = "ingreso", tipoUnidadId = tipo, activa = true, puntos = new object[] { new { texto = "Punto ficticio 1233", tipoRespuesta = "si_no", obligatorio = false } }, version };

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_fila_40_el_GET_de_campos_de_un_tipo_de_unidad_ajeno_o_inexistente_responde_404_core_no_existe()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var ajeno = await TipoAjenoAsync(e);

        var propio = await e.ObtenerAsync(Campos + m.Tipo, m.Lector); // control
        Assert.True(propio.Estado == HttpStatusCode.OK, propio.Texto);
        var deOtra = await e.ObtenerAsync(Campos + ajeno, m.Lector);
        var inexistente = await e.ObtenerAsync(Campos + EscenarioTaller.NuevoId(), m.Lector);

        Assert.True(deOtra.Estado == HttpStatusCode.NotFound, "BR-CORE-001: el tipo de otra empresa debe responder 404, no " + deOtra.Estado + " " + deOtra.Texto);
        Assert.Equal("core.no_existe", deOtra.Codigo);
        Assert.True(inexistente.Estado == HttpStatusCode.NotFound, "El tipo que no existe debe responder 404, no " + inexistente.Estado + " " + inexistente.Texto);
        Assert.Equal(Error(inexistente), Error(deOtra));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_fila_41_el_PUT_de_campos_de_un_tipo_de_unidad_ajeno_o_inexistente_responde_404_sin_escribir()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var ajeno = await TipoAjenoAsync(e);
        var foto = await FotoAsync(e);

        var deOtra = await e.ReemplazarAsync(Campos + ajeno, m.Asesor, CamposNuevos);
        var inexistente = await e.ReemplazarAsync(Campos + EscenarioTaller.NuevoId(), m.Asesor, CamposNuevos);

        Assert.True(deOtra.Estado == HttpStatusCode.NotFound, "BR-CORE-001: el tipo de otra empresa debe responder 404, no " + deOtra.Estado + " " + deOtra.Texto);
        Assert.Equal("core.no_existe", deOtra.Codigo);
        Assert.True(inexistente.Estado == HttpStatusCode.NotFound, "El tipo que no existe debe responder 404, no " + inexistente.Estado + " " + inexistente.Texto);
        Assert.Equal(Error(inexistente), Error(deOtra));
        await ExigirNadaEscritoAsync(e, foto);

        // Control: el tipo propio se configura, también desactivado (se exige que exista y sea de la empresa, no que esté activo).
        await e.EjecutarAsync($"UPDATE ter_tipo_unidad SET activo = 0 WHERE id = {B(m.Tipo)}");
        var propio = await e.ReemplazarAsync(Campos + m.Tipo, m.Asesor, CamposNuevos);
        Assert.True(propio.Estado == HttpStatusCode.OK, "El control propio debe responder 200: " + propio.Estado + " " + propio.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_recepcion_campo", $"tipo_unidad_id = {B(m.Tipo)} AND obligatorio = 1"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_crear_una_lista_con_un_tipo_de_unidad_ajeno_o_inexistente_responde_422_sin_escribir()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var ajeno = await TipoAjenoAsync(e);
        var foto = await FotoAsync(e);

        var deOtra = await e.PublicarAsync(Listas, m.Asesor, Lista("Lista 1233", ajeno));
        var inexistente = await e.PublicarAsync(Listas, m.Asesor, Lista("Lista 1233", EscenarioTaller.NuevoId()));

        Assert.True(deOtra.Estado == HttpStatusCode.UnprocessableEntity, "BR-CORE-001: la referencia a otra empresa debe responder 422, no " + deOtra.Estado + " " + deOtra.Texto);
        Assert.Equal("core.datos_invalidos", deOtra.Codigo);
        Assert.Contains("tipoUnidadId", deOtra.Texto, StringComparison.Ordinal);
        Assert.Equal(Error(inexistente), Error(deOtra));
        await ExigirNadaEscritoAsync(e, foto);

        var propia = await e.PublicarAsync(Listas, m.Asesor, Lista("Lista 1233", m.Tipo)); // control
        Assert.True(propia.Estado == HttpStatusCode.Created, propia.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_editar_una_lista_hacia_un_tipo_de_unidad_ajeno_o_inexistente_responde_422_sin_escribir()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var ajeno = await TipoAjenoAsync(e);
        var creada = await e.PublicarAsync(Listas, m.Asesor, Lista("Lista 1233", m.Tipo));
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var ruta = $"{Listas}/{creada.Propiedad("id")}";
        var foto = await FotoAsync(e);

        var deOtra = await e.ReemplazarAsync(ruta, m.Asesor, Lista("Nombre nuevo 1233", ajeno, 1));
        var inexistente = await e.ReemplazarAsync(ruta, m.Asesor, Lista("Nombre nuevo 1233", EscenarioTaller.NuevoId(), 1));

        Assert.True(deOtra.Estado == HttpStatusCode.UnprocessableEntity, "BR-CORE-001: la referencia a otra empresa debe responder 422, no " + deOtra.Estado + " " + deOtra.Texto);
        Assert.Equal("core.datos_invalidos", deOtra.Codigo);
        Assert.Contains("tipoUnidadId", deOtra.Texto, StringComparison.Ordinal);
        Assert.Equal(Error(inexistente), Error(deOtra));
        await ExigirNadaEscritoAsync(e, foto);

        var propia = await e.ReemplazarAsync(ruta, m.Asesor, Lista("Nombre nuevo 1233", m.Tipo, 1)); // control
        Assert.True(propia.Estado == HttpStatusCode.OK, propia.Texto);
    }
}
