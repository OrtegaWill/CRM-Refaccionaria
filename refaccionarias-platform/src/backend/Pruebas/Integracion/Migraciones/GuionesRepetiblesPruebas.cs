using System.Globalization;
using System.Text.RegularExpressions;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// IT-1305 (NFR-INT-04, NFR-MAN-04): <c>cat/0008</c> y <c>rep/0004</c>, ya publicados, con su adjunto <c>.repetible</c>. Cada prueba migra CORE, CAT y REP hasta <c>cat/0007</c> y
/// <c>rep/0003</c>, siembra datos ficticios y agrega los guiones reales. Las huérfanas se crean sin apagar las llaves: se borra el padre, que entonces todavía se puede.
/// Literales propios (L4).
/// </summary>
public sealed partial class GuionesRepetiblesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string GuionCat = "0008_llaves_foraneas";
    private const string GuionRep = "0004_llaves_foraneas";
    private const string HuellaCat = "e2b0bb2b8972744e68b146116df2cdcfbbaaa7f6bd41c71ac622b5106c6c15f0";
    private const string HuellaRep = "d3a221f0625a660de4e42f49da53049714f75406d732bfaa37b7bfb73ac72d45";
    private const string Ahora = "'2026-03-01 10:00:00.000'";

    private const int Org = 1, Empresa = 2, Sucursal = 3, Usuario = 4, Unidad = 5, OtraSucursal = 21, OtroUsuario = 22;

    private static readonly string[] LlavesDeCat = ["cat_concepto.alta_sucursal_id -> core_sucursal.id", "cat_importacion.sucursal_id -> core_sucursal.id"];
    private static readonly string[] LlavesDeRep = ["rep_exportacion.solo_usuario_id -> core_usuario.id"];
    private static readonly string[] Llaves = [.. LlavesDeCat, .. LlavesDeRep];

    private static readonly IReadOnlyList<ModuloDeclaracion> Modulos =
        [.. MigracionesDelProducto.DeclaracionesDelProducto.Where(m => m.Codigo is "core" or "cat" or "rep")];

    private readonly List<string> _carpetas = [];

    [GeneratedRegex("^-- huerfanas(?: solo sucursal)?: (?<relacion>.+)$", RegexOptions.Multiline, 2000)]
    private static partial Regex LineaDeclarada();

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    // ---- Base y datos ---------------------------------------------------------------------------------------------------------------

    private static string Ruta(string modulo, string archivo) => Path.Combine(RutaDeMigracionesDelProducto, modulo, archivo);

    private static EjecutorMigraciones Ejecutor(string cadena, string raiz, bool central = false) => new(cadena, raiz, new RelojSistema(), modoCentral: central);

    private string CarpetaNueva()
    {
        var raiz = Directory.CreateTempSubdirectory("guiones-repetibles-").FullName;
        _carpetas.Add(raiz);
        return raiz;
    }

    /// <summary>Los guiones de CORE, CAT y REP: hasta 0007 y 0003, o también <c>cat/0008</c> y <c>rep/0004</c>, con sus adjuntos o como los tenía la versión anterior.</summary>
    private string Carpeta(bool conLlaves, bool conAdjuntos)
    {
        var raiz = CarpetaNueva();
        foreach (var modulo in Modulos)
        {
            Directory.CreateDirectory(Path.Combine(raiz, modulo.Codigo));
            var tope = modulo.Codigo switch { "cat" => 7, "rep" => 3, _ => int.MaxValue };
            foreach (var archivo in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo.Codigo), "*.sql").Where(a => MigracionesDelProducto.Numero(a) <= tope))
            {
                File.Copy(archivo, Path.Combine(raiz, modulo.Codigo, Path.GetFileName(archivo)));
            }
        }

        if (conLlaves)
        {
            AgregarLlaves(raiz, conAdjuntos);
        }

        return raiz;
    }

    private static void AgregarLlaves(string raiz, bool conAdjuntos = true)
    {
        string[] extensiones = conAdjuntos ? [".sql", ".repetible"] : [".sql"];
        foreach (var extension in extensiones)
        {
            File.Copy(Ruta("cat", GuionCat + extension), Path.Combine(raiz, "cat", GuionCat + extension));
            File.Copy(Ruta("rep", GuionRep + extension), Path.Combine(raiz, "rep", GuionRep + extension));
        }
    }

    /// <summary>Base en <c>cat/0007</c> y <c>rep/0003</c> con datos sanos y nulos, y su carpeta ya con los dos guiones y sus adjuntos (sin aplicar).</summary>
    private async Task<(string Cadena, string Raiz)> BaseSinLlavesAsync()
    {
        var raiz = Carpeta(conLlaves: false, conAdjuntos: false);
        var cadena = await MySql.CrearBaseVaciaAsync();
        var aplicadas = await Ejecutor(cadena, raiz).EjecutarAsync(Modulos);
        Assert.Contains("cat:0007", aplicadas);
        Assert.Contains("rep:0003", aplicadas);
        Assert.Empty(Llaves.Intersect(await ForaneasAsync(cadena)));
        AgregarLlaves(raiz);

        await EjecutarAsync(
            cadena,
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Id(Org)}, 'Organización de prueba', {Ahora})",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Id(Empresa)}, {Id(Org)}, 'Empresa de prueba', 'XEXX010101000', 'MXN', 'America/Mexico_City', 1, {Ahora})",
            InsertarSucursal(Sucursal),
            InsertarUsuario(Usuario),
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Id(Unidad)}, {Id(Empresa)}, 'ZZP', 'Pieza de prueba', {Ahora})",
            Concepto(100, Sucursal),
            Concepto(101, null),
            Importacion(200, Sucursal),
            Importacion(201, null),
            Exportacion(300, Usuario),
            Exportacion(301, null));
        return (cadena, raiz);
    }

    private static string Id(int n) => $"UNHEX('{n.ToString("X32", CultureInfo.InvariantCulture)}')";

    private static string IdONulo(int? n) => n is { } valor ? Id(valor) : "NULL";

    /// <summary>El identificador como lo muestra el mensaje.</summary>
    private static string Uuid(int n) => "00000000-0000-0000-0000-" + n.ToString("x12", CultureInfo.InvariantCulture);

    private static string InsertarSucursal(int id) =>
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(id)}, {Id(Empresa)}, 'S{id}', 'Sucursal de prueba', {Ahora})";

    private static string InsertarUsuario(int id) =>
        $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(id)}, {Id(Org)}, 'usuario.{id}', 'Usuario de prueba', 'no-es-una-contrasena', {Ahora})";

    private static string Concepto(int id, int? altaSucursal) =>
        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en, alta_sucursal_id) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, 'producto', 'ZZ{id}', 'Artículo ficticio', {Id(Unidad)}, 1, {Ahora}, {IdONulo(altaSucursal)})";

    private static string Importacion(int id, int? sucursal) =>
        "INSERT INTO cat_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, errores, creado_en) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, {IdONulo(sucursal)}, 'ficticio.csv', 'simulada', 1, 0, 0, 0, '[]', {Ahora})";

    private static string Exportacion(int id, int? soloUsuario) =>
        "INSERT INTO rep_exportacion (id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, solicito_id, solicitado_en, con_costo, solo_usuario_id, permisos, horas_de_vida, creado_en) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, {Id(Sucursal)}, 'ficticio', '{{}}', 'xlsx', 'sucursal', UNHEX(REPEAT('{id % 10}{id % 10}', 32)), 'lista', {Id(Usuario)}, {Ahora}, 0, {IdONulo(soloUsuario)}, '[]', 24, {Ahora})";

    private static string BorrarSucursal(int id) => $"DELETE FROM core_sucursal WHERE id = {Id(id)}";

    /// <summary>Una huérfana solo en <c>cat_importacion</c>, la segunda tabla de <c>cat/0008</c>.</summary>
    private static Task SembrarHuerfanaEnImportacionAsync(string cadena) =>
        EjecutarAsync(cadena, InsertarSucursal(OtraSucursal), Importacion(202, OtraSucursal), BorrarSucursal(OtraSucursal));

    /// <summary>Corre un guion publicado tal cual, sin el ejecutor: lo que hacía la versión anterior antes de anotarlo.</summary>
    private static async Task CorrerOriginalAsync(string cadena, string modulo, string guion) =>
        await EjecutarAsync(cadena, await File.ReadAllTextAsync(Ruta(modulo, guion + ".sql")));

    // ---- Lecturas -------------------------------------------------------------------------------------------------------------------

    private static async Task<MySqlConnection> AbrirAsync(string cadena)
    {
        var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        return conexion;
    }

    private static async Task EjecutarAsync(string cadena, params string[] sentencias)
    {
        await using var conexion = await AbrirAsync(cadena);
        foreach (var sql in sentencias)
        {
            await using var comando = new MySqlCommand(sql, conexion);
            await comando.ExecuteNonQueryAsync();
        }
    }

    private static async Task<List<string>> LeerAsync(string cadena, string sql)
    {
        await using var conexion = await AbrirAsync(cadena);
        await using var comando = new MySqlCommand(sql, conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private const string DeCatYRep = "(table_name LIKE 'cat\\_%' OR table_name LIKE 'rep\\_%')";

    /// <summary>Columnas, índices, restricciones y llaves con su destino y sus reglas, de las tablas de CAT y REP.</summary>
    private static async Task<List<string>> FirmaAsync(string cadena)
    {
        string[] consultas =
        [
            $"SELECT table_name, column_name, column_type, is_nullable FROM information_schema.columns WHERE table_schema = DATABASE() AND {DeCatYRep} ORDER BY table_name, ordinal_position",
            $"SELECT table_name, index_name, seq_in_index, column_name, non_unique FROM information_schema.statistics WHERE table_schema = DATABASE() AND {DeCatYRep} ORDER BY table_name, index_name, seq_in_index",
            $"SELECT table_name, constraint_name, constraint_type FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND {DeCatYRep} ORDER BY table_name, constraint_name",
            $"SELECT table_name, constraint_name, referenced_table_name, delete_rule, update_rule FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND {DeCatYRep} ORDER BY table_name, constraint_name",
            $"SELECT table_name, constraint_name, column_name, referenced_table_name, referenced_column_name FROM information_schema.key_column_usage WHERE table_schema = DATABASE() AND referenced_table_name IS NOT NULL AND {DeCatYRep} ORDER BY table_name, constraint_name, ordinal_position",
        ];
        var firma = new List<string>();
        foreach (var consulta in consultas)
        {
            firma.AddRange(await LeerAsync(cadena, consulta));
        }

        return firma;
    }

    /// <summary>Cuántas filas tiene y qué contiene cada tabla de CAT y REP (menos las de control).</summary>
    private static async Task<List<string>> DatosAsync(string cadena)
    {
        var datos = new List<string>();
        foreach (var tabla in await LeerAsync(cadena, $"SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND {DeCatYRep} AND table_name NOT LIKE '%\\_migracion' ORDER BY table_name"))
        {
            datos.AddRange(await LeerAsync(cadena, $"SELECT '{tabla}', COUNT(*) FROM `{tabla}`"));
            datos.AddRange(await LeerAsync(cadena, $"CHECKSUM TABLE `{tabla}`"));
        }

        return datos;
    }

    private static Task<List<string>> ForaneasAsync(string cadena) =>
        LeerAsync(
            cadena,
            "SELECT CONCAT(table_name, '.', column_name, ' -> ', referenced_table_name, '.', referenced_column_name) FROM information_schema.key_column_usage "
            + $"WHERE table_schema = DATABASE() AND referenced_table_name IS NOT NULL AND {DeCatYRep}");

    private static async Task<List<string>> ControlAsync(string cadena) =>
    [
        .. await LeerAsync(cadena, "SELECT 'cat', orden, nombre, huella, DATE_FORMAT(aplicada_en, '%Y-%m-%d %H:%i:%s.%f') FROM cat_migracion ORDER BY orden"),
        .. await LeerAsync(cadena, "SELECT 'rep', orden, nombre, huella, DATE_FORMAT(aplicada_en, '%Y-%m-%d %H:%i:%s.%f') FROM rep_migracion ORDER BY orden"),
    ];

    private static async Task<bool> AnotadoAsync(string cadena, string modulo, int orden) =>
        (await LeerAsync(cadena, $"SELECT orden FROM {modulo}_migracion WHERE orden = {orden}")).Count == 1;

    private static async Task<string> MigrarYFallarAsync(string cadena, string raiz, bool central = false) =>
        (await Assert.ThrowsAsync<MigracionInvalidaException>(() => Ejecutor(cadena, raiz, central).EjecutarAsync(Modulos))).Message;

    /// <summary>La estructura de una base que aplicó los guiones publicados tal cual, sin adjuntos: la de quien ya actualizó.</summary>
    private async Task<List<string>> FirmaConOriginalesAsync(bool central = false)
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await Ejecutor(cadena, Carpeta(conLlaves: true, conAdjuntos: false), central).EjecutarAsync(Modulos);
        return await FirmaAsync(cadena);
    }

    /// <summary>Se aplican los dos, queda la estructura de los originales y un segundo arranque no hace nada.</summary>
    private async Task VerificarQueTerminaAsync(string cadena, string raiz, bool central = false)
    {
        Assert.Equal(["cat:0008", "rep:0004"], await Ejecutor(cadena, raiz, central).EjecutarAsync(Modulos));

        Assert.True(await AnotadoAsync(cadena, "cat", 8));
        Assert.True(await AnotadoAsync(cadena, "rep", 4));
        Assert.Equal(await FirmaConOriginalesAsync(central), await FirmaAsync(cadena));
        Assert.Empty(await Ejecutor(cadena, raiz, central).EjecutarAsync(Modulos));
    }

    // ---- Criterios ------------------------------------------------------------------------------------------------------------------

    /// <summary>En los dos modos: el central lleva las mismas tres llaves que la sucursal, así que busca las mismas huérfanas.</summary>
    [Theory(Timeout = 240_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IT1305_AC_1_el_error_nombra_el_guion_las_relaciones_sus_totales_y_cada_fila(bool central)
    {
        const string Porque = "porque hay filas que apuntan a un registro que no existe. Este guion no cambió ni borró nada. No continúe; haga un respaldo y avise al soporte con este mensaje. Filas: ";
        var (cadena, raiz) = await BaseSinLlavesAsync();
        await EjecutarAsync(
            cadena,
            InsertarSucursal(OtraSucursal),
            InsertarUsuario(OtroUsuario),
            Concepto(102, OtraSucursal),
            Concepto(103, OtraSucursal),
            Importacion(202, OtraSucursal),
            Exportacion(302, OtroUsuario),
            BorrarSucursal(OtraSucursal),
            $"DELETE FROM core_usuario WHERE id = {Id(OtroUsuario)}");

        Assert.Equal(
            $"Módulo 'cat': no se aplicó el guion 0008_llaves_foraneas.sql {Porque}"
            + $"cat_concepto.alta_sucursal_id -> core_sucursal, 2 filas: fila {Uuid(102)} (busca {Uuid(OtraSucursal)}), fila {Uuid(103)} (busca {Uuid(OtraSucursal)})"
            + $" | cat_importacion.sucursal_id -> core_sucursal, 1 fila: fila {Uuid(202)} (busca {Uuid(OtraSucursal)}).",
            await MigrarYFallarAsync(cadena, raiz, central));

        // Repuesta la sucursal, CAT pasa y se detiene REP.
        await EjecutarAsync(cadena, InsertarSucursal(OtraSucursal));
        Assert.Equal(
            $"Módulo 'rep': no se aplicó el guion 0004_llaves_foraneas.sql {Porque}"
            + $"rep_exportacion.solo_usuario_id -> core_usuario, 1 fila: fila {Uuid(302)} (busca {Uuid(OtroUsuario)}).",
            await MigrarYFallarAsync(cadena, raiz, central));
        Assert.True(await AnotadoAsync(cadena, "cat", 8));
        Assert.False(await AnotadoAsync(cadena, "rep", 4));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1305_AC_2_con_una_huerfana_en_la_segunda_tabla_no_cambia_ni_el_esquema_ni_los_datos_ni_el_control()
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();
        await SembrarHuerfanaEnImportacionAsync(cadena);
        var esquema = await FirmaAsync(cadena);
        var datos = await DatosAsync(cadena);
        var control = await ControlAsync(cadena);

        _ = await MigrarYFallarAsync(cadena, raiz);

        Assert.Equal(esquema, await FirmaAsync(cadena));
        Assert.Equal(datos, await DatosAsync(cadena));
        Assert.Equal(control, await ControlAsync(cadena));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1305_AC_3_una_base_que_quedo_a_medias_con_el_guion_original_se_completa_al_reponer_el_padre()
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();
        await SembrarHuerfanaEnImportacionAsync(cadena);
        var ex = await Assert.ThrowsAsync<MySqlException>(() => CorrerOriginalAsync(cadena, "cat", GuionCat));
        Assert.Equal(MySqlErrorCode.NoReferencedRow2, ex.ErrorCode);
        Assert.Equal([LlavesDeCat[0]], Llaves.Intersect(await ForaneasAsync(cadena)));

        // Con la huérfana todavía ahí, dice cuál es y no toca más.
        var aMedias = await FirmaAsync(cadena);
        Assert.Contains($"cat_importacion.sucursal_id -> core_sucursal, 1 fila: fila {Uuid(202)}", await MigrarYFallarAsync(cadena, raiz), StringComparison.Ordinal);
        Assert.Equal(aMedias, await FirmaAsync(cadena));

        await EjecutarAsync(cadena, InsertarSucursal(OtraSucursal));

        await VerificarQueTerminaAsync(cadena, raiz);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1305_AC_4_los_guiones_completos_pero_sin_anotar_se_anotan_sin_cambiar_el_esquema()
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();
        await CorrerOriginalAsync(cadena, "cat", GuionCat);
        await CorrerOriginalAsync(cadena, "rep", GuionRep);
        var esquema = await FirmaAsync(cadena);
        Assert.Equal(Llaves, Llaves.Intersect(await ForaneasAsync(cadena)));
        Assert.False(await AnotadoAsync(cadena, "cat", 8));
        Assert.False(await AnotadoAsync(cadena, "rep", 4));

        await VerificarQueTerminaAsync(cadena, raiz);

        Assert.Equal(esquema, await FirmaAsync(cadena));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1305_AC_5_una_base_que_ya_los_aplico_con_los_originales_no_cambia_nada()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await Ejecutor(cadena, Carpeta(conLlaves: true, conAdjuntos: false)).EjecutarAsync(Modulos);
        var esquema = await FirmaAsync(cadena);
        var control = await ControlAsync(cadena);
        var conAdjuntos = Carpeta(conLlaves: true, conAdjuntos: true);

        Assert.Empty(await Ejecutor(cadena, conAdjuntos).EjecutarAsync(Modulos));
        await Ejecutor(cadena, conAdjuntos).VerificarAsync(Modulos);

        // Con el guion ya aplicado, un adjunto escrito para otro contenido no detiene nada: la huella solo se compara si está pendiente (§3.1).
        foreach (var (modulo, guion, huella) in new[] { ("cat", GuionCat, HuellaCat), ("rep", GuionRep, HuellaRep) })
        {
            var adjunto = Path.Combine(conAdjuntos, modulo, guion + ".repetible");
            var texto = await File.ReadAllTextAsync(adjunto);
            Assert.Contains(huella, texto, StringComparison.Ordinal);
            await File.WriteAllTextAsync(adjunto, texto.Replace(huella, new string('0', 64), StringComparison.Ordinal));
        }

        IReadOnlyList<string>? aplicadas = null;
        Assert.Null(await Record.ExceptionAsync(async () => aplicadas = await Ejecutor(cadena, conAdjuntos).EjecutarAsync(Modulos)));
        Assert.Empty(aplicadas!);
        await Ejecutor(cadena, conAdjuntos).VerificarAsync(Modulos);

        Assert.Equal(esquema, await FirmaAsync(cadena));
        Assert.Equal(control, await ControlAsync(cadena));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1305_AC_6_se_anota_la_huella_del_guion_original_y_la_version_anterior_reconoce_la_base()
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();

        _ = await Ejecutor(cadena, raiz).EjecutarAsync(Modulos);

        Assert.Equal([$"llaves_foraneas|{HuellaCat}"], await LeerAsync(cadena, "SELECT nombre, huella FROM cat_migracion WHERE orden = 8"));
        Assert.Equal([$"llaves_foraneas|{HuellaRep}"], await LeerAsync(cadena, "SELECT nombre, huella FROM rep_migracion WHERE orden = 4"));
        var versionAnterior = Carpeta(conLlaves: true, conAdjuntos: false);
        await Ejecutor(cadena, versionAnterior).VerificarAsync(Modulos);
        Assert.Empty(await Ejecutor(cadena, versionAnterior).EjecutarAsync(Modulos));
    }

    /// <summary>También en el central: si ahí se omitiera una llave, los centrales que ya aplicaron los originales quedarían con otro esquema.</summary>
    [Theory(Timeout = 240_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IT1305_AC_7_el_adjunto_deja_el_mismo_esquema_que_el_original_y_declara_todas_sus_llaves(bool central)
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();
        var antes = await ForaneasAsync(cadena);

        await VerificarQueTerminaAsync(cadena, raiz, central);

        var agregadas = (await ForaneasAsync(cadena)).Except(antes).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(Llaves, agregadas);
        Assert.Equal(LlavesDeCat, await DeclaradasAsync("cat", GuionCat));
        Assert.Equal(LlavesDeRep, await DeclaradasAsync("rep", GuionRep));
    }

    private static async Task<IEnumerable<string>> DeclaradasAsync(string modulo, string guion)
    {
        var adjunto = await File.ReadAllTextAsync(Ruta(modulo, guion + ".repetible"));
        Assert.DoesNotContain("foreign_key_checks", adjunto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("modo_central", adjunto, StringComparison.OrdinalIgnoreCase);
        return LineaDeclarada().Matches(adjunto).Select(m => m.Groups["relacion"].Value.TrimEnd());
    }

    [Theory(Timeout = 60_000)]
    [InlineData("0002_segundo.repetible", "-- sustituye: {ajena}\n-- huerfanas: core_hija.padre_id -> core_padre.id\n", "0002_segundo.repetible se escribió para otro contenido de 0002_segundo.sql")]
    [InlineData("0002_segundo.repetible", "-- huerfanas: core_hija.padre_id -> core_padre.id\n", "0002_segundo.repetible no dice a qué guion sustituye")]
    [InlineData("0002_segundo.repetible", "-- sustituye: {propia}\n", "0002_segundo.repetible no declara ninguna relación")]
    [InlineData("0003_tercero.repetible", "-- sustituye: {propia}\n-- huerfanas: core_hija.padre_id -> core_padre.id\n", "0003_tercero.repetible no tiene su guion")]
    [InlineData("0002_segundo.Repetibles", "-- sustituye: {propia}\n-- huerfanas: core_hija.padre_id -> core_padre.id\n", "0002_segundo.Repetibles no tiene su guion")]
    public async Task IT1305_AC_8_un_adjunto_que_no_corresponde_a_su_guion_detiene_la_migracion_sin_ejecutar_nada(string archivo, string contenido, string esperado)
    {
        const string Segundo = "CREATE TABLE core_hija (id BINARY(16) NOT NULL PRIMARY KEY, padre_id BINARY(16) NULL);\n";
        var raiz = CarpetaNueva();
        var core = Directory.CreateDirectory(Path.Combine(raiz, "core")).FullName;
        await File.WriteAllTextAsync(Path.Combine(core, "0001_primero.sql"), "CREATE TABLE core_padre (id BINARY(16) NOT NULL PRIMARY KEY);\n");
        await File.WriteAllTextAsync(Path.Combine(core, "0002_segundo.sql"), Segundo);
        await File.WriteAllTextAsync(
            Path.Combine(core, archivo),
            contenido.Replace("{propia}", LectorGuiones.Huella(Segundo), StringComparison.Ordinal).Replace("{ajena}", LectorGuiones.Huella(Segundo + "-- otro"), StringComparison.Ordinal));
        var cadena = await MySql.CrearBaseVaciaAsync();

        var ex = await Assert.ThrowsAsync<MigracionInvalidaException>(() => Ejecutor(cadena, raiz).EjecutarAsync([new ModuloDeclaracion("core", [], [])]));

        Assert.Contains(esperado, ex.Message, StringComparison.Ordinal);
        Assert.Empty(await LeerAsync(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name IN ('core_padre', 'core_hija')"));
        Assert.Empty(await LeerAsync(cadena, "SELECT orden FROM core_migracion"));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("cat", 8, "cat_concepto", "alta_sucursal_id", "core_sucursal (id) ON DELETE CASCADE ON UPDATE RESTRICT")]
    [InlineData("cat", 8, "cat_importacion", "sucursal_id", "core_empresa (id) ON DELETE RESTRICT ON UPDATE RESTRICT")]
    [InlineData("rep", 4, "rep_exportacion", "solo_usuario_id", "core_usuario (id) ON DELETE RESTRICT ON UPDATE CASCADE")]
    public async Task IT1305_AC_9_una_llave_con_el_nombre_esperado_y_otra_definicion_detiene_la_migracion(string modulo, int orden, string tabla, string columna, string destino)
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();
        await EjecutarAsync(
            cadena,
            $"DELETE FROM {tabla}",
            $"ALTER TABLE {tabla} ADD CONSTRAINT fk_{tabla}_{columna} FOREIGN KEY ({columna}) REFERENCES {destino}");

        var mensaje = await MigrarYFallarAsync(cadena, raiz);

        // Lo que falló es el adjunto: el mensaje nombra los dos, para que no se busque el error en el .sql.
        var guion = modulo == "cat" ? GuionCat : GuionRep;
        Assert.StartsWith($"Módulo '{modulo}': falló el guion {guion}.sql, en cuyo lugar se ejecutó su adjunto {guion}.repetible: ", mensaje, StringComparison.Ordinal);
        Assert.Contains($"fk_{tabla}_{columna}", mensaje, StringComparison.Ordinal);
        Assert.False(await AnotadoAsync(cadena, modulo, orden));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT1305_si_el_adjunto_agota_el_tiempo_de_comando_el_mensaje_nombra_el_guion_y_el_adjunto()
    {
        const string Segundo = "DO 0;\n";
        var raiz = CarpetaNueva();
        var core = Directory.CreateDirectory(Path.Combine(raiz, "core")).FullName;
        await File.WriteAllTextAsync(
            Path.Combine(core, "0001_primero.sql"),
            "CREATE TABLE core_padre (id BINARY(16) NOT NULL PRIMARY KEY);\nCREATE TABLE core_hija (id BINARY(16) NOT NULL PRIMARY KEY, padre_id BINARY(16) NULL);\n");
        var cadena = await MySql.CrearBaseVaciaAsync();
        IReadOnlyList<ModuloDeclaracion> core0 = [new ModuloDeclaracion("core", [], [])];
        _ = await Ejecutor(cadena, raiz).EjecutarAsync(core0);
        await File.WriteAllTextAsync(Path.Combine(core, "0002_segundo.sql"), Segundo);

        // Una consulta que sí falla al interrumpirse (un SLEEP interrumpido no da error en MySQL).
        await File.WriteAllTextAsync(
            Path.Combine(core, "0002_segundo.repetible"),
            $"-- sustituye: {LectorGuiones.Huella(Segundo)}\n-- huerfanas: core_hija.padre_id -> core_padre.id\n"
            + "SELECT COUNT(*) FROM information_schema.columns a, information_schema.columns b, information_schema.columns c, information_schema.columns d;\n");
        var ejecutor = new EjecutorMigraciones(cadena, raiz, new RelojSistema(), tiempoDeComando: TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<MigracionInvalidaException>(() => ejecutor.EjecutarAsync(core0));

        Assert.StartsWith(
            "Módulo 'core': falló el guion 0002_segundo.sql, en cuyo lugar se ejecutó su adjunto 0002_segundo.repetible: se agotó el tiempo de comando (1 s)",
            ex.Message,
            StringComparison.Ordinal);
        Assert.Equal(["1"], await LeerAsync(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1305_AC_10_con_datos_sanos_y_nulos_termina_conserva_los_datos_y_no_se_repite()
    {
        var (cadena, raiz) = await BaseSinLlavesAsync();
        Assert.Equal(["1"], await LeerAsync(cadena, "SELECT COUNT(*) FROM cat_concepto WHERE alta_sucursal_id IS NULL"));
        Assert.Equal(["1"], await LeerAsync(cadena, "SELECT COUNT(*) FROM cat_importacion WHERE sucursal_id IS NULL"));
        Assert.Equal(["1"], await LeerAsync(cadena, "SELECT COUNT(*) FROM rep_exportacion WHERE solo_usuario_id IS NULL"));
        var datos = await DatosAsync(cadena);

        await VerificarQueTerminaAsync(cadena, raiz);

        Assert.Equal(datos, await DatosAsync(cadena));
    }
}
