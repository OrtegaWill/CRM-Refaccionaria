using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>NFR-MAN-04, estrategia-migraciones §2. Criterios 9 y 10 de IT-001. Los guiones son de prueba.</summary>
public sealed class MigracionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private static readonly ModuloDeclaracion Core = new("core", [], []);
    private static readonly ModuloDeclaracion Alfa = new("alfa", ["core"], []);

    private readonly List<string> _carpetas = [];

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    /// <summary>Copia los guiones de prueba a una carpeta propia, que la prueba puede alterar.</summary>
    private string CopiarGuiones()
    {
        var destino = Directory.CreateTempSubdirectory("migraciones-").FullName;
        _carpetas.Add(destino);
        var origen = Path.Combine(AppContext.BaseDirectory, "Migraciones", "Guiones");
        foreach (var archivo in Directory.EnumerateFiles(origen, "*", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(origen, archivo);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(destino, relativo))!);
            File.Copy(archivo, Path.Combine(destino, relativo));
        }

        return destino;
    }

    private static EjecutorMigraciones Ejecutor(string cadena, string raiz) => new(cadena, raiz, new RelojSistema());

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private const string FirmaDelEsquema =
        "SELECT table_name, column_name, column_type FROM information_schema.columns WHERE table_schema = DATABASE() ORDER BY table_name, ordinal_position";

    [Fact]
    public async Task AC_IT001_9_una_base_vacia_llega_al_esquema_vigente_solo_con_migraciones()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();

        var aplicadas = await Ejecutor(cadena, raiz).EjecutarAsync([Alfa, Core]);

        // El orden sigue el grafo: la tabla hija (con llave foránea a CORE) solo pudo crearse después.
        Assert.Equal(["core:0001", "core:0002", "alfa:0001"], aplicadas);
        var columnas = await Leer(cadena, FirmaDelEsquema);
        Assert.Contains("core_prueba_base|activo|tinyint(1)", columnas);
        Assert.Contains(columnas, c => c.StartsWith("alfa_prueba_hija|base_id", StringComparison.Ordinal));
        Assert.Equal(["1|crea_tabla_base", "2|agrega_columna_activo"], await Leer(cadena, "SELECT orden, nombre FROM core_migracion ORDER BY orden"));
        Assert.Equal(["1|crea_tabla_hija"], await Leer(cadena, "SELECT orden, nombre FROM alfa_migracion ORDER BY orden"));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM core_prueba_base"));
    }

    [Fact]
    public async Task AC_IT001_9_repetir_las_migraciones_no_cambia_nada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        await Ejecutor(cadena, raiz).EjecutarAsync([Core, Alfa]);
        var esquemaAntes = await Leer(cadena, FirmaDelEsquema);
        var controlAntes = await Leer(cadena, "SELECT orden, huella, aplicada_en FROM core_migracion ORDER BY orden");
        var datosAntes = await Leer(cadena, "SELECT * FROM core_prueba_base");

        var segunda = await Ejecutor(cadena, raiz).EjecutarAsync([Core, Alfa]);

        Assert.Empty(segunda);
        Assert.Equal(esquemaAntes, await Leer(cadena, FirmaDelEsquema));
        Assert.Equal(controlAntes, await Leer(cadena, "SELECT orden, huella, aplicada_en FROM core_migracion ORDER BY orden"));
        Assert.Equal(datosAntes, await Leer(cadena, "SELECT * FROM core_prueba_base"));
    }

    [Fact]
    public async Task Un_guion_nuevo_se_aplica_sin_repetir_los_anteriores()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        await Ejecutor(cadena, raiz).EjecutarAsync([Core]);

        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0003_agrega_columna_nota.sql"), "ALTER TABLE core_prueba_base ADD COLUMN nota VARCHAR(20) NULL;");
        var aplicadas = await Ejecutor(cadena, raiz).EjecutarAsync([Core]);

        Assert.Equal(["core:0003"], aplicadas);
    }

    [Fact]
    public async Task AC_IT001_10_una_migracion_aplicada_y_luego_modificada_se_detecta()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        await Ejecutor(cadena, raiz).EjecutarAsync([Core]);

        await File.AppendAllTextAsync(Path.Combine(raiz, "core", "0001_crea_tabla_base.sql"), "\n-- alterado después de aplicarse\n");

        var ex = await Assert.ThrowsAsync<MigracionModificadaException>(() => Ejecutor(cadena, raiz).EjecutarAsync([Core]));
        Assert.Contains("0001_crea_tabla_base.sql", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cambiar_solo_los_saltos_de_linea_no_cuenta_como_modificacion()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        await Ejecutor(cadena, raiz).EjecutarAsync([Core]);

        var ruta = Path.Combine(raiz, "core", "0001_crea_tabla_base.sql");
        await File.WriteAllTextAsync(ruta, (await File.ReadAllTextAsync(ruta)).Replace("\n", "\r\n", StringComparison.Ordinal));

        Assert.Empty(await Ejecutor(cadena, raiz).EjecutarAsync([Core]));
    }

    [Fact]
    public async Task Un_guion_aplicado_que_desaparece_de_la_carpeta_se_detecta()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        await Ejecutor(cadena, raiz).EjecutarAsync([Core]);
        File.Delete(Path.Combine(raiz, "core", "0002_agrega_columna_activo.sql"));

        await Assert.ThrowsAsync<MigracionModificadaException>(() => Ejecutor(cadena, raiz).EjecutarAsync([Core]));
    }

    [Fact]
    public async Task Un_guion_nuevo_con_numero_menor_que_uno_ya_aplicado_se_rechaza()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        File.Delete(Path.Combine(raiz, "core", "0001_crea_tabla_base.sql"));
        File.Move(Path.Combine(raiz, "core", "0002_agrega_columna_activo.sql"), Path.Combine(raiz, "core", "0005_agrega_columna_activo.sql"));
        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0001_crea_tabla_base.sql"), "CREATE TABLE core_prueba_base (id BINARY(16) NOT NULL PRIMARY KEY, nombre VARCHAR(50) NOT NULL);");
        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0005_agrega_columna_activo.sql"), "ALTER TABLE core_prueba_base ADD COLUMN activo TINYINT(1) NOT NULL DEFAULT 1;");
        await Ejecutor(cadena, raiz).EjecutarAsync([Core]);

        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0003_tarde.sql"), "SELECT 1;");

        await Assert.ThrowsAsync<MigracionInvalidaException>(() => Ejecutor(cadena, raiz).EjecutarAsync([Core]));
    }

    [Fact]
    public async Task Un_guion_con_error_detiene_la_ejecucion_y_no_se_registra()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0003_malo.sql"), "ESTO NO ES SQL;");

        await Assert.ThrowsAnyAsync<Exception>(() => Ejecutor(cadena, raiz).EjecutarAsync([Core]));

        Assert.Equal(["1", "2"], await Leer(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
    }

    [Fact]
    public async Task Si_la_conexion_muere_a_media_migracion_la_excepcion_original_no_se_pierde()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        // El guion mata su propia conexión: al liberar el candado, la conexión ya no existe.
        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0003_mata_la_conexion.sql"), "KILL CONNECTION_ID();");

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Ejecutor(cadena, raiz).EjecutarAsync([Core]));

        Assert.IsType<MigracionInvalidaException>(ex);
        Assert.Contains("0003_mata_la_conexion.sql", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT001_10_el_anfitrion_no_arranca_si_una_migracion_aplicada_fue_modificada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuiones();
        var configuracion = new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = raiz,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
        };

        using (var primera = new FabricaAnfitrion().ConConfiguracion(configuracion))
        using (primera.CreateClient())
        {
            Assert.Equal(["1", "2"], await Leer(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
        }

        await File.AppendAllTextAsync(Path.Combine(raiz, "core", "0001_crea_tabla_base.sql"), "\n-- alterado\n");

        using var segunda = new FabricaAnfitrion().ConConfiguracion(configuracion);
        var ex = Assert.ThrowsAny<Exception>(() => segunda.CreateClient());
        Assert.Contains("0001_crea_tabla_base.sql", ex.ToString(), StringComparison.Ordinal);
    }

    private async Task<Dictionary<string, string?>> ConfiguracionDeAnfitrionAsync(string raiz) => new()
    {
        ["Plataforma:BaseDatos:CadenaConexion"] = await MySql.CrearBaseVaciaAsync(),
        ["Plataforma:Migraciones:Ruta"] = raiz,
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
    };

    [Fact]
    public async Task AC_IT004_6_un_modulo_del_producto_que_no_esta_cargado_igual_queda_migrado()
    {
        var raiz = CopiarGuiones();
        var configuracion = await ConfiguracionDeAnfitrionAsync(raiz);
        var cadena = configuracion["Plataforma:BaseDatos:CadenaConexion"]!;

        // "alfa" es del producto pero no tiene módulo cargado: el anfitrión solo carga CORE.
        using (var fabrica = new FabricaAnfitrion().ConConfiguracion(configuracion).ConModulosDelProducto(new ModuloDelProducto(Alfa)))
        using (fabrica.CreateClient())
        {
            Assert.DoesNotContain(fabrica.Services.GetServices<IModulo>(), m => m.Declaracion.Codigo == "alfa");
        }

        Assert.Equal(["1|crea_tabla_hija"], await Leer(cadena, "SELECT orden, nombre FROM alfa_migracion ORDER BY orden"));
        Assert.Equal(
            ["alfa_prueba_hija"],
            await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'alfa_prueba_hija'"));
    }

    [Fact]
    public async Task AC_IT004_6_control_sin_declararlo_del_producto_el_modulo_no_se_migra()
    {
        var raiz = CopiarGuiones();
        var configuracion = await ConfiguracionDeAnfitrionAsync(raiz);
        var cadena = configuracion["Plataforma:BaseDatos:CadenaConexion"]!;

        using (var fabrica = new FabricaAnfitrion().ConConfiguracion(configuracion))
        using (fabrica.CreateClient())
        {
            Assert.Equal(["1", "2"], await Leer(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
        }

        Assert.Empty(await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'alfa%'"));
    }

    [Fact]
    public async Task AC_IT004_6_el_ejecutor_se_conecta_con_la_cadena_normalizada_y_rechaza_otro_formato()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();

        Assert.Equal(MySqlGuidFormat.Binary16, Ejecutor(cadena, CopiarGuiones()).FormatoDeIdentificador);
        Assert.Throws<CadenaConexionInvalidaException>(() => Ejecutor(cadena + ";GuidFormat=Char36", CopiarGuiones()));
    }

    [Fact]
    public async Task AC_IT004_arranque_falla_con_mensaje_claro_si_la_carpeta_raiz_de_migraciones_no_existe()
    {
        var configuracion = await ConfiguracionDeAnfitrionAsync(Path.Combine(Path.GetTempPath(), "migraciones-que-no-existen-" + Guid.NewGuid().ToString("N")));
        configuracion["Plataforma:BaseDatos:CadenaConexion"] += ";Password=secreto-ficticio-1";

        using var fabrica = new FabricaAnfitrion().ConConfiguracion(configuracion);
        var ex = Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());

        Assert.Contains("carpeta de migraciones", ex.ToString(), StringComparison.Ordinal);
        Assert.Contains("Plataforma:Migraciones:Ruta", ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secreto-ficticio-1", ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT004_una_ruta_relativa_se_toma_desde_la_raiz_de_contenido_y_no_desde_el_directorio_de_trabajo()
    {
        // La ruta del .env.ejemplo, tal como se documenta: tres niveles arriba de src/backend/Anfitrion.Sucursal.
        var configuracion = await ConfiguracionDeAnfitrionAsync("../../../database/migrations");
        var cadena = configuracion["Plataforma:BaseDatos:CadenaConexion"]!;

        using (var fabrica = new FabricaAnfitrion().ConConfiguracion(configuracion))
        using (fabrica.CreateClient())
        {
            Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8", "9"], await Leer(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
        }

        Assert.Equal(
            [.. new[] { "core_asignacion_rol", "core_empresa", "core_organizacion", "core_permiso", "core_rol", "core_rol_permiso", "core_sesion", "core_sucursal", "core_usuario" }
                .Concat(Plataforma.Pruebas.Integracion.Datos.ModeloContraEsquemaPruebas.TablasDeSqlDirecto).Order(StringComparer.Ordinal)],
            await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'core\\_%' AND table_name <> 'core_migracion' ORDER BY table_name"));
    }
}
