using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Fiscal;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-489 (DEC-257 y DEC-258): la marca de la instalación (<c>core_instalacion_marca</c>), su comando <c>marca-instalacion</c> y <c>GET /core/instalacion</c>.
/// Literales propios (L4); datos ficticios. Los comandos corren el punto de entrada real, sin servidor HTTP.
/// </summary>
public sealed class MarcaDeInstalacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/core/instalacion";

    private static async Task<(int Codigo, string Texto)> ComandoAsync(string cadena, params string[] args)
    {
        var texto = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, texto, texto, (WebApplicationBuilder c) =>
        {
            c.Environment.EnvironmentName = "Production";
            _ = c.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            });
        });
        return (codigo, texto.ToString());
    }

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 180_000)]
    public async Task AC_INS_M_01_sin_filas_la_base_es_productiva_con_catalogos_no_solicitados_en_el_comando_y_en_la_ruta()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("uno", []);

        var leer = await ComandoAsync(e.Cadena, "marca-instalacion", "leer");
        var ruta = await e.ObtenerAsync(Ruta, await e.TokenDeAsync("uno"));

        Assert.Equal(0, leer.Codigo);
        Assert.Equal("tipo=productiva\ncatalogos=no_solicitados", leer.Texto.ReplaceLineEndings("\n").TrimEnd());
        Assert.Equal(HttpStatusCode.OK, ruta.Estado);
        Assert.Equal("productiva", ruta.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal("no_solicitados", ruta.Cuerpo.GetProperty("catalogos").GetString());
        Assert.Equal(0, await e.ContarAsync("core_instalacion_marca"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_INS_M_02_fijar_guarda_ambas_marcas_sube_la_version_solo_si_cambian_y_deja_bitacora()
    {
        using var e = await EscenarioAsync();

        var primera = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar", "--tipo", "demo", "--catalogos", "cargados");
        var repetida = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar", "--tipo", "demo", "--catalogos", "cargados");
        var cambio = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar", "--catalogos", "pendientes");

        Assert.True(primera.Codigo == 0 && repetida.Codigo == 0 && cambio.Codigo == 0, primera.Texto + repetida.Texto + cambio.Texto);
        Assert.Contains("tipo=demo", cambio.Texto, StringComparison.Ordinal);
        Assert.Contains("catalogos=pendientes", cambio.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_instalacion_marca WHERE clave = 'tipo'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_instalacion_marca WHERE clave = 'catalogos'"));
        // Tres cambios reales (tipo, catálogos, catálogos otra vez); la repetición no escribe.
        Assert.Equal(3, await e.ContarAsync("core_bitacora", "accion = 'marca_instalacion' AND usuario_id IS NULL AND empresa_id IS NULL"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "accion = 'marca_instalacion' AND JSON_EXTRACT(valores_anteriores, '$.catalogos') = 'cargados' AND JSON_EXTRACT(valores_nuevos, '$.catalogos') = 'pendientes'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_INS_M_03_un_valor_fuera_del_conjunto_sale_con_2_sin_escribir_y_el_CHECK_lo_rechaza_con_SQL_directo()
    {
        using var e = await EscenarioAsync();

        var malTipo = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar", "--tipo", "Demo");
        var malSat = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar", "--tipo", "demo", "--catalogos", "listos");
        var sinOpciones = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar");
        var sinSubcomando = await ComandoAsync(e.Cadena, "marca-instalacion");
        var directo = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync("INSERT INTO core_instalacion_marca (clave, valor, actualizado_en) VALUES ('tipo', 'otra', UTC_TIMESTAMP(3))"));
        var claveAjena = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync("INSERT INTO core_instalacion_marca (clave, valor, actualizado_en) VALUES ('otra', 'demo', UTC_TIMESTAMP(3))"));

        Assert.True(malTipo.Codigo == 2 && malSat.Codigo == 2 && sinOpciones.Codigo == 2 && sinSubcomando.Codigo == 2, malTipo.Texto + malSat.Texto);
        Assert.Equal(0, await e.ContarAsync("core_instalacion_marca"));
        Assert.Contains("ck_core_instalacion_marca_valor", directo.Message, StringComparison.Ordinal);
        Assert.Contains("ck_core_instalacion_marca_valor", claveAjena.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_INS_M_04_la_ruta_exige_sesion_y_solo_responde_la_marca()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("uno", []);
        _ = await ComandoAsync(e.Cadena, "marca-instalacion", "fijar", "--tipo", "demo");

        var sin = await e.ObtenerAsync(Ruta, null);
        var con = await e.ObtenerAsync(Ruta, await e.TokenDeAsync("uno"));

        Assert.Equal(HttpStatusCode.Unauthorized, sin.Estado);
        Assert.Equal(HttpStatusCode.OK, con.Estado);
        Assert.Equal("demo", con.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(["catalogos", "tipo"], con.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INS_M_06_cargar_catalogos_correcto_pasa_pendientes_a_cargados_y_con_otra_marca_o_si_falla_no_la_toca()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false);
        var carpeta = Directory.CreateTempSubdirectory("marca-sat").FullName;
        try
        {
            var bueno = Path.Combine(carpeta, "bueno.zip");
            await File.WriteAllBytesAsync(bueno, EscenarioFiscal.Zip("original-de-la-marca"));
            var danado = Path.Combine(carpeta, "danado.zip");
            await File.WriteAllBytesAsync(danado, EscenarioFiscal.Zip("original-danado-de-la-marca", dañarSha: true));
            var cadena = f.E.Cadena;

            _ = await ComandoAsync(cadena, "marca-instalacion", "fijar", "--catalogos", "pendientes");
            var falla = await ComandoAsync(cadena, "cargar-catalogos-fiscales", danado);
            var tras = (await ComandoAsync(cadena, "marca-instalacion", "leer")).Texto;
            var carga = await ComandoAsync(cadena, "cargar-catalogos-fiscales", bueno);
            var despues = (await ComandoAsync(cadena, "marca-instalacion", "leer")).Texto;
            _ = await ComandoAsync(cadena, "marca-instalacion", "fijar", "--catalogos", "no_solicitados");
            var repetida = await ComandoAsync(cadena, "cargar-catalogos-fiscales", bueno);
            var sinTocar = (await ComandoAsync(cadena, "marca-instalacion", "leer")).Texto;

            Assert.Equal(1, falla.Codigo);
            Assert.Contains("catalogos=pendientes", tras, StringComparison.Ordinal);
            Assert.Equal(0, carga.Codigo);
            Assert.Contains("catalogos=cargados", despues, StringComparison.Ordinal);
            Assert.Equal(0, repetida.Codigo);
            Assert.Contains("catalogos=no_solicitados", sinTocar, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}
