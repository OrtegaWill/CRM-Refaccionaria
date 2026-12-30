using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-1220 (SPEC-CORE-002 §5.1; BR-CORE-001): <c>PUT /core/catalogos/{nombre}/{id}</c> con un elemento REAL de otra empresa (y con uno de la plataforma,
/// sin empresa) responde 404 <c>core.no_existe</c> con el cuerpo de un Guid inexistente, sin el clave ni la descripción ajenas y sin cambiar ninguna
/// tabla. El catálogo no tiene sucursal: la única variante es «otra empresa». Literales propios (L4); datos ficticios.
/// </summary>
public sealed class CatalogoDeOtraEmpresaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/core/catalogos/motivos";
    private const string ClaveAjena = "MOT-AJENO-77";
    private const string DescripcionAjena = "Motivo Ficticio de Otra Empresa 7731";
    private const string ClaveDePlataforma = "MOT-PLAT-77";
    private const string DescripcionDePlataforma = "Motivo Ficticio de la Plataforma 7732";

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

    private static Task SembrarAsync(EscenarioDeSesion e, Guid id, string empresa, string clave, string descripcion) =>
        e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en, version) VALUES (UUID_TO_BIN('{id}'), {empresa}, '{clave}', '{descripcion}', 'inventario', 1, UTC_TIMESTAMP(3), 1)");

    private static object Cuerpo(string clave, string descripcion) => new { clave, descripcion, tipo = "inventario", activo = true, version = 1 };

    [Theory(Timeout = 240_000)]
    [InlineData("otra_empresa")]
    [InlineData("de_la_plataforma")]
    public async Task IT1220_editar_un_elemento_de_catalogo_de_otra_empresa_o_de_la_plataforma_da_404_igual_al_de_un_Guid_inexistente_sin_efecto(string variante)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await e.CrearUsuarioConRolAsync("admin", [PermisosDeCore.ParametroEditar]);
        var admin = await e.TokenDeAsync("admin");
        var propio = await e.PublicarAsync(Ruta, admin, new { clave = "MOT-PROPIO", descripcion = "Motivo Ficticio Propio 7733", tipo = "inventario" });
        Assert.True(propio.Estado == HttpStatusCode.Created, $"{propio.Numero}: {propio.Texto}");
        var ajeno = Guid.CreateVersion7();
        var (clave, descripcion) = variante == "otra_empresa" ? (ClaveAjena, DescripcionAjena) : (ClaveDePlataforma, DescripcionDePlataforma);
        await SembrarAsync(e, ajeno, variante == "otra_empresa" ? $"UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')" : "NULL", clave, descripcion);
        var antes = await FotoDeTablasAsync(e);

        var inexistente = await e.EnviarAsync(HttpMethod.Put, $"{Ruta}/{Guid.CreateVersion7()}", admin, Cuerpo("MOT-X", "Intento sin existir 7734"));
        var r = await e.EnviarAsync(HttpMethod.Put, $"{Ruta}/{ajeno}", admin, Cuerpo("MOT-X", "Intento sobre lo ajeno 7735"));

        Assert.True(r.Estado == HttpStatusCode.NotFound, $"{variante}: debía dar 404 y dio {r.Numero}: {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(Normalizado(inexistente.Texto), Normalizado(r.Texto));
        foreach (var dato in new[] { ajeno.ToString(), clave, descripcion })
        {
            Assert.DoesNotContain(dato, r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        var despues = await FotoDeTablasAsync(e);
        Assert.Equal(antes.OrderBy(p => p.Key).ToList(), despues.OrderBy(p => p.Key).ToList());
        Assert.Equal(1L, await e.ContarAsync("core_motivo", $"id = UUID_TO_BIN('{ajeno}') AND version = 1 AND clave = '{clave}' AND descripcion = '{descripcion}'"));

        // Control: el mismo PUT sobre el elemento propio sí edita (el 404 de arriba lo explica solo el filtro de empresa).
        var control = await e.EnviarAsync(HttpMethod.Put, $"{Ruta}/{propio.Propiedad("id")}", admin, new { clave = "MOT-PROPIO", descripcion = "Motivo Ficticio Propio Editado 7736", tipo = "inventario", activo = true, version = 1 });
        Assert.True(control.Estado == HttpStatusCode.OK, $"{control.Numero}: {control.Texto}");
        Assert.Equal("Motivo Ficticio Propio Editado 7736", control.Propiedad("descripcion"));
    }
}
