using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-994 (DEC-115 punto 2; BR-CORE-001, BR-CORE-002; PS-10 y PS-12): <c>GET /ter/terceros/{id}/duplicados</c> devuelve los posibles duplicados de la empresa propia sin el consultado,
/// no revela terceros de otra empresa y exige <c>ter.tercero.crear</c>. Dos terceros de una empresa no pueden compartir identificador fiscal (llave única, BR-TER-001): entre propios
/// coinciden el nombre y el teléfono, y el identificador fiscal repetido se prueba con el tercero de la otra empresa. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class DuplicadosDeUnTerceroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Nombre = "Refacciones Inventadas";
    private const string Identificador = "RIN010101AA1";
    private const string Telefono = "9510000001";

    private sealed record Caso(EscenarioDeSesion E, string Admin, string Propio, string Gemelo, Guid Ajeno);

    /// <summary>Dos terceros propios con el mismo nombre y teléfono, y uno de otra empresa que además tiene el identificador fiscal del primero.</summary>
    private async Task<Caso> CasoAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var propio = await AltaAsync(e, admin, Identificador);
        var gemelo = await AltaAsync(e, admin, null);

        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, identificador_fiscal, identificador_fiscal_clave, estado, nombre_busqueda, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), tipo_persona, nombre, identificador_fiscal, identificador_fiscal_clave, estado, nombre_busqueda, creado_en "
            + $"FROM ter_tercero WHERE id = UUID_TO_BIN('{propio}')");
        await e.EjecutarAsync(
            "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, es_principal, activo, creado_en) "
            + $"SELECT UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{ajeno}'), nombre, telefono, es_principal, activo, creado_en "
            + $"FROM ter_contacto WHERE tercero_id = UUID_TO_BIN('{propio}')");

        // El tercero ajeno existe de verdad y coincide en todo: si no aparece, es por el filtro de empresa y no por los datos.
        Assert.Equal(1, await e.ContarAsync(
            "ter_tercero t JOIN ter_contacto c ON c.tercero_id = t.id",
            $"t.id = UUID_TO_BIN('{ajeno}') AND t.identificador_fiscal_clave = '{Identificador}' AND c.telefono = '{Telefono}' AND c.empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')"));
        return new Caso(e, admin, propio, gemelo, ajeno);
    }

    private static async Task<string> AltaAsync(EscenarioDeSesion e, string token, string? identificador)
    {
        var r = await e.TerceroAsync(token, Nombre, identificador, Telefono);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static Task<RespuestaHttp> DuplicadosAsync(EscenarioDeSesion e, string token, object id) => e.ObtenerAsync($"/api/v1/ter/terceros/{id}/duplicados", token);

    /// <summary>La única coincidencia es la esperada: por teléfono y nombre, y nada más.</summary>
    private static void ExigirSolo(string esperado, RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var coincidencia = Assert.Single(r.Cuerpo.GetProperty("coincidencias").EnumerateArray());
        Assert.Equal(esperado, coincidencia.GetProperty("existente").GetProperty("id").GetString());
        Assert.Equal(["telefono", "nombre"], coincidencia.GetProperty("criterios").EnumerateArray().Select(c => c.GetString()));
    }

    /// <summary>Filas y valores de todas las tablas, salvo <c>core_idempotencia</c>.</summary>
    private static async Task<SortedDictionary<string, string>> FotoAsync(EscenarioDeSesion e)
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

        var foto = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var tabla in tablas.Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal)))
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = $"{filas}/{(suma.IsDBNull(1) ? 0 : suma.GetInt64(1))}";
        }

        return foto;
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_TER_001_dos_terceros_parecidos_son_duplicado_uno_del_otro_y_no_de_si_mismos()
    {
        var c = await CasoAsync();
        using var e = c.E;

        ExigirSolo(c.Gemelo, await DuplicadosAsync(e, c.Admin, c.Propio));
        ExigirSolo(c.Propio, await DuplicadosAsync(e, c.Admin, c.Gemelo));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_001_los_duplicados_de_un_tercero_de_otra_empresa_responden_404_sin_efecto()
    {
        var c = await CasoAsync();
        using var e = c.E;
        var antes = await FotoAsync(e);

        var r = await DuplicadosAsync(e, c.Admin, c.Ajeno);

        Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: el tercero de otra empresa debe responder 404, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(antes, await FotoAsync(e));
        ExigirSolo(c.Gemelo, await DuplicadosAsync(e, c.Admin, c.Propio));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_002_el_tercero_de_otra_empresa_con_el_mismo_identificador_fiscal_no_aparece_en_la_lista()
    {
        var c = await CasoAsync();
        using var e = c.E;

        var r = await DuplicadosAsync(e, c.Admin, c.Propio);

        ExigirSolo(c.Gemelo, r);
        Assert.DoesNotContain(c.Ajeno.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 180_000)]
    public async Task PS_12_sin_el_permiso_de_crear_terceros_los_duplicados_responden_403_sin_efecto()
    {
        var c = await CasoAsync();
        using var e = c.E;
        var sinCrear = await e.UsuarioAsync("sincrear", [.. EscenarioTerceros.Todos.Where(p => p != PermisosDeTerceros.TerceroCrear)]);
        var antes = await FotoAsync(e);

        var r = await DuplicadosAsync(e, sinCrear, c.Propio);

        Assert.True(r.Estado == HttpStatusCode.Forbidden, "PS-12: sin ter.tercero.crear debe responder 403, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.permiso.denegado", r.Codigo);
        Assert.Equal(antes, await FotoAsync(e));
        ExigirSolo(c.Gemelo, await DuplicadosAsync(e, c.Admin, c.Propio));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_001_los_duplicados_de_un_tercero_inexistente_responden_404()
    {
        var c = await CasoAsync();
        using var e = c.E;

        var r = await DuplicadosAsync(e, c.Admin, Guid.NewGuid());

        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (r.Estado, r.Codigo));
    }
}
