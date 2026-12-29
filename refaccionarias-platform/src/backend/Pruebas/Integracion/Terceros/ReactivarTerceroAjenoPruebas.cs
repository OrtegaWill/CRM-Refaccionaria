using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-1220 (SPEC-TER-001; BR-CORE-001): <c>POST /ter/terceros/{id}/reactivar</c> con un tercero REAL e inactivo de otra empresa responde 404
/// <c>core.no_existe</c> con el cuerpo de un Guid inexistente, sin el nombre ajeno y sin reactivarlo ni cambiar ninguna tabla. El tercero es de empresa,
/// sin sucursal: la única variante es «otra empresa». Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ReactivarTerceroAjenoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string NombreAjeno = "Cliente Ficticio de Otra Empresa 7741";

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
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

    private static string Normalizado(string texto) =>
        Regex.Replace(texto, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[0-9a-f]{32}", "#", RegexOptions.None, TimeSpan.FromSeconds(5));

    [Fact(Timeout = 240_000)]
    public async Task IT1220_reactivar_un_tercero_inactivo_de_otra_empresa_da_404_igual_al_de_un_Guid_inexistente_y_no_lo_reactiva()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var propio = await e.TerceroOkAsync(admin, "Cliente Ficticio Propio 7742");
        var inactivado = await e.PublicarAsync($"/api/v1/ter/terceros/{propio}/inactivar", admin, new { motivo = "Cerró", version = 1 });
        Assert.True(inactivado.Estado == HttpStatusCode.OK, $"{inactivado.Numero}: {inactivado.Texto}");
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, estado, creado_en, version) VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', '{NombreAjeno}', '{NombreAjeno.ToLowerInvariant()}', 'inactivo', UTC_TIMESTAMP(3), 1)");
        var antes = await FotoDeTablasAsync(e);

        var inexistente = await e.PublicarAsync($"/api/v1/ter/terceros/{Guid.CreateVersion7()}/reactivar", admin, new { version = 1 });
        var r = await e.PublicarAsync($"/api/v1/ter/terceros/{ajeno}/reactivar", admin, new { version = 1 });

        Assert.True(r.Estado == HttpStatusCode.NotFound, $"debía dar 404 y dio {r.Numero}: {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(Normalizado(inexistente.Texto), Normalizado(r.Texto));
        foreach (var dato in new[] { ajeno.ToString(), NombreAjeno })
        {
            Assert.DoesNotContain(dato, r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        var despues = await FotoDeTablasAsync(e);
        Assert.Equal(antes.OrderBy(p => p.Key).ToList(), despues.OrderBy(p => p.Key).ToList());
        Assert.Equal(1L, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{ajeno}') AND estado = 'inactivo' AND version = 1"));

        // Control: el mismo POST sobre el tercero propio e inactivo sí lo reactiva.
        var control = await e.PublicarAsync($"/api/v1/ter/terceros/{propio}/reactivar", admin, new { version = 2 });
        Assert.True(control.Estado == HttpStatusCode.OK, $"{control.Numero}: {control.Texto}");
        Assert.Equal("activo", control.Propiedad("estado"));
    }
}
