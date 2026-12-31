using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Central;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// IT-1301 (NFR-INT-04): <c>ven/0018</c> sobre una base con datos. Cada prueba migra VEN y sus dependencias hasta <c>ven/0017</c>, siembra datos ficticios y agrega el guion real.
/// Las huérfanas se crean sin apagar las llaves: se siembra la fila con su padre y se borra el padre, que en 0017 todavía se puede. Literales propios (L4).
/// </summary>
public sealed partial class LlavesDeVentasConDatosPreviosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Guion = "0018_llaves_foraneas.sql";
    private const string Ahora = "'2026-03-01 10:00:00.000'";
    private const string NombreDelCliente = "Cliente Ficticio Zeta";
    private const string RfcDelCliente = "XAXX010101000";
    private const string SerieDelFolio = "ZZF-";

    private const int Org = 1, Empresa = 2, Sucursal = 3, Usuario = 4, Unidad = 5, Lista = 6, ClienteSano = 20, ConceptoSano = 30;

    /// <summary>Las diez llaves que agrega el guion: tabla.columna -> referida.columna.</summary>
    private static readonly string[] Llaves =
    [
        "ven_anticipo.cliente_id -> ter_tercero.id",
        "ven_cotizacion.cliente_id -> ter_tercero.id",
        "ven_cotizacion_linea.concepto_id -> cat_concepto.id",
        "ven_cotizacion_linea_autorizacion.autorizador_id -> core_usuario.id",
        "ven_devolucion_linea.concepto_id -> cat_concepto.id",
        "ven_devolucion_linea.documento_id -> ven_documento.id",
        "ven_documento.cliente_id -> ter_tercero.id",
        "ven_documento_linea.concepto_id -> cat_concepto.id",
        "ven_documento_linea_autorizacion.autorizador_id -> core_usuario.id",
        "ven_regla_descuento.concepto_id -> cat_concepto.id",
    ];

    /// <summary>Las tres de cliente: solo existen en la sucursal (Q-127).</summary>
    private static readonly string[] LlavesDeCliente =
        ["ven_anticipo.cliente_id -> ter_tercero.id", "ven_cotizacion.cliente_id -> ter_tercero.id", "ven_documento.cliente_id -> ter_tercero.id"];

    /// <summary>VEN y todo lo que necesita, directa o indirectamente.</summary>
    private static readonly IReadOnlyList<ModuloDeclaracion> Modulos = VentasYSusDependencias();

    private readonly List<string> _carpetas = [];

    [GeneratedRegex(@"^-- huerfanas(?<solo> solo sucursal)?: (?<relacion>.+)$", RegexOptions.Multiline, 2000)]
    private static partial Regex LineaDeclarada();

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static List<ModuloDeclaracion> VentasYSusDependencias()
    {
        var todos = MigracionesDelProducto.DeclaracionesDelProducto;
        var codigos = new HashSet<string>(StringComparer.Ordinal) { "ven" };
        while (todos.Where(m => codigos.Contains(m.Codigo)).SelectMany(m => m.Dependencias).ToList() is var faltan && faltan.Any(codigos.Add))
        {
            // Cada vuelta agrega una dependencia que faltaba, hasta que no queda ninguna.
        }

        return [.. todos.Where(m => codigos.Contains(m.Codigo))];
    }

    // ---- Base y datos ---------------------------------------------------------------------------------------------------------------

    private static string RutaDelGuion => Path.Combine(RutaDeMigracionesDelProducto, "ven", Guion);

    private static EjecutorMigraciones Ejecutor(string cadena, string raiz, TimeSpan? tiempo = null, bool central = false) =>
        new(cadena, raiz, new RelojSistema(), tiempoDeComando: tiempo, modoCentral: central);

    /// <summary>Base migrada hasta <c>ven/0017</c> con datos sanos, y su carpeta de guiones ya con el 0018 real (sin aplicar).</summary>
    private async Task<(string Cadena, string Raiz)> BaseEn0017Async()
    {
        var raiz = Directory.CreateTempSubdirectory("llaves-ventas-").FullName;
        _carpetas.Add(raiz);
        foreach (var modulo in Modulos)
        {
            Directory.CreateDirectory(Path.Combine(raiz, modulo.Codigo));
            foreach (var archivo in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo.Codigo), "*.sql"))
            {
                if (modulo.Codigo != "ven" || MigracionesDelProducto.Numero(archivo) < 18)
                {
                    File.Copy(archivo, Path.Combine(raiz, modulo.Codigo, Path.GetFileName(archivo)));
                }
            }
        }

        var cadena = await MySql.CrearBaseVaciaAsync();
        var aplicadas = await Ejecutor(cadena, raiz).EjecutarAsync(Modulos);
        Assert.Equal("ven:0017", aplicadas.Last(a => a.StartsWith("ven:", StringComparison.Ordinal)));
        File.Copy(RutaDelGuion, Path.Combine(raiz, "ven", Guion));

        await EjecutarAsync(
            cadena,
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Id(Org)}, 'Organización de prueba', {Ahora})",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Id(Empresa)}, {Id(Org)}, 'Empresa de prueba', 'XEXX010101000', 'MXN', 'America/Mexico_City', 1, {Ahora})",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(Sucursal)}, {Id(Empresa)}, 'S1', 'Sucursal de prueba', {Ahora})",
            $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(Usuario)}, {Id(Org)}, 'usuario.a', 'usuario.a', 'no-es-una-contrasena', {Ahora})",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Id(Unidad)}, {Id(Empresa)}, 'ZZP', 'Pieza de prueba', {Ahora})",
            Tercero(ClienteSano, null),
            Concepto(ConceptoSano),
            Documento(100, ClienteSano),
            Linea(200, 100, ConceptoSano),
            Regla(300, ConceptoSano),
            Regla(301, null));
        return (cadena, raiz);
    }

    private static string Id(int n) => $"UNHEX('{n.ToString("X32", CultureInfo.InvariantCulture)}')";

    /// <summary>El identificador como lo muestra el mensaje.</summary>
    private static string Uuid(int n) => "00000000-0000-0000-0000-" + n.ToString("x12", CultureInfo.InvariantCulture);

    private static string Tercero(int id, string? rfc) =>
        $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, identificador_fiscal, nombre_busqueda, creado_en) VALUES ({Id(id)}, {Id(Empresa)}, 'fisica', '{NombreDelCliente}', {(rfc is null ? "NULL" : $"'{rfc}'")}, 'cliente ficticio zeta', {Ahora})";

    private static string Concepto(int id) =>
        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en, alta_sucursal_id) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, 'producto', 'ZZ{id}', 'Artículo ficticio', {Id(Unidad)}, 1, {Ahora}, {Id(Sucursal)})";

    private static string Documento(int id, int cliente) =>
        "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, saldo_por_pagar, fecha_local, huella, creado_en) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, {Id(Sucursal)}, '{SerieDelFolio}', {id}, '{SerieDelFolio}{id}', {Id(cliente)}, '{NombreDelCliente}', {Id(Usuario)}, 'MXN', 1, 100, 0, 16, 116, 116, '2026-03-01', REPEAT('a', 64), {Ahora})";

    private static string Linea(int id, int documento, int concepto) =>
        "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, precio_aplicado, base, importe, creado_en) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, {Id(Sucursal)}, {Id(documento)}, {id}, {Id(concepto)}, 'producto', 'ZZ', 'Artículo ficticio', 'ZZP', 'Pieza', 1, {Id(Lista)}, 116, 116, 100, 116, {Ahora})";

    /// <summary>Con concepto, una regla por producto; sin él, una promoción general (concepto nulo, que no es una huérfana).</summary>
    private static string Regla(int id, int? concepto) =>
        "INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, concepto_id, porcentaje, vigente_desde, creado_en) VALUES "
        + $"({Id(id)}, {Id(Empresa)}, '{(concepto is null ? "promocion" : "producto")}', 'Regla ficticia', {(concepto is { } c ? Id(c) : "NULL")}, 5, {Ahora}, {Ahora})";

    /// <summary>Tres ventas de un cliente que ya no existe, y una línea y una regla de un concepto que ya no existe.</summary>
    private static Task SembrarHuerfanasEnTresTablasAsync(string cadena) =>
        EjecutarAsync(
            cadena,
            Tercero(21, RfcDelCliente),
            Concepto(31),
            Documento(101, 21),
            Documento(102, 21),
            Documento(103, 21),
            Linea(201, 100, 31),
            Regla(302, 31),
            $"DELETE FROM ter_tercero WHERE id = {Id(21)}",
            $"DELETE FROM cat_concepto WHERE id = {Id(31)}");

    private static Task ReponerPadresAsync(string cadena) => EjecutarAsync(cadena, Tercero(21, RfcDelCliente), Concepto(31));

    // ---- Lecturas -------------------------------------------------------------------------------------------------------------------

    private static async Task<MySqlConnection> AbrirAsync(string cadena)
    {
        var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cadena) { AllowUserVariables = true }.ConnectionString);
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

    /// <summary>Columnas, índices, restricciones y llaves con su destino y sus reglas, de las tablas de VEN.</summary>
    private static async Task<List<string>> FirmaAsync(string cadena)
    {
        string[] consultas =
        [
            "SELECT table_name, column_name, column_type, is_nullable FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name LIKE 'ven\\_%' ORDER BY table_name, ordinal_position",
            "SELECT table_name, index_name, seq_in_index, column_name, non_unique FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name LIKE 'ven\\_%' ORDER BY table_name, index_name, seq_in_index",
            "SELECT table_name, constraint_name, constraint_type FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name LIKE 'ven\\_%' ORDER BY table_name, constraint_name",
            "SELECT table_name, constraint_name, referenced_table_name, delete_rule, update_rule FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND table_name LIKE 'ven\\_%' ORDER BY table_name, constraint_name",
        ];
        var firma = new List<string>();
        foreach (var consulta in consultas)
        {
            firma.AddRange(await LeerAsync(cadena, consulta));
        }

        return firma;
    }

    /// <summary>Cuántas filas tiene y qué contiene cada tabla de VEN (menos la de control).</summary>
    private static async Task<List<string>> DatosAsync(string cadena)
    {
        var datos = new List<string>();
        foreach (var tabla in await LeerAsync(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'ven\\_%' AND table_name <> 'ven_migracion' ORDER BY table_name"))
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
            + "WHERE table_schema = DATABASE() AND table_name LIKE 'ven\\_%' AND referenced_table_name IS NOT NULL");

    private static async Task<bool> AnotadoAsync(string cadena) => (await LeerAsync(cadena, "SELECT orden FROM ven_migracion WHERE orden = 18")).Count == 1;

    private static async Task<string> MigrarYFallarAsync(string cadena, string raiz, TimeSpan? tiempo = null, bool central = false) =>
        (await Assert.ThrowsAsync<MigracionInvalidaException>(() => Ejecutor(cadena, raiz, tiempo, central).EjecutarAsync(Modulos))).Message;

    /// <summary>
    /// El 0018 se aplica, deja las llaves de su modo (diez en la sucursal; en el central, las siete que no son de cliente) y la misma estructura que una base sin
    /// interrupciones, y un segundo arranque no hace nada.
    /// </summary>
    private async Task VerificarQueTerminaAsync(string cadena, string raiz, bool central = false)
    {
        Assert.Equal(["ven:0018"], await Ejecutor(cadena, raiz, central: central).EjecutarAsync(Modulos));

        Assert.True(await AnotadoAsync(cadena));
        Assert.Equal(central ? Llaves.Except(LlavesDeCliente) : Llaves, Llaves.Intersect(await ForaneasAsync(cadena)));
        var nueva = await MySql.CrearBaseVaciaAsync();
        await Ejecutor(nueva, raiz, central: central).EjecutarAsync(Modulos);
        Assert.Equal(await FirmaAsync(nueva), await FirmaAsync(cadena));
        Assert.Empty(await Ejecutor(cadena, raiz, central: central).EjecutarAsync(Modulos));
    }

    // ---- Criterios ------------------------------------------------------------------------------------------------------------------

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_1_el_error_nombra_todas_las_relaciones_con_huerfanas_sus_totales_y_cada_fila()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await SembrarHuerfanasEnTresTablasAsync(cadena);

        var mensaje = await MigrarYFallarAsync(cadena, raiz);

        Assert.Equal(
            "Módulo 'ven': no se aplicó el guion 0018_llaves_foraneas.sql porque hay filas que apuntan a un registro que no existe. Este guion no cambió ni borró nada. "
            + "No continúe; haga un respaldo y avise al soporte con este mensaje. Filas: "
            + $"ven_documento.cliente_id -> ter_tercero, 3 filas: fila {Uuid(101)} (busca {Uuid(21)}), fila {Uuid(102)} (busca {Uuid(21)}), fila {Uuid(103)} (busca {Uuid(21)})"
            + $" | ven_documento_linea.concepto_id -> cat_concepto, 1 fila: fila {Uuid(201)} (busca {Uuid(31)})"
            + $" | ven_regla_descuento.concepto_id -> cat_concepto, 1 fila: fila {Uuid(302)} (busca {Uuid(31)}).",
            mensaje);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_2_con_una_huerfana_en_la_ultima_tabla_no_cambia_ni_el_esquema_ni_los_datos_ni_el_control()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await EjecutarAsync(cadena, Concepto(31), Regla(302, 31), $"DELETE FROM cat_concepto WHERE id = {Id(31)}");
        var esquema = await FirmaAsync(cadena);
        var datos = await DatosAsync(cadena);

        _ = await MigrarYFallarAsync(cadena, raiz);

        Assert.Equal(esquema, await FirmaAsync(cadena));
        Assert.Equal(datos, await DatosAsync(cadena));
        Assert.False(await AnotadoAsync(cadena));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1301_AC_3_al_reponer_el_padre_el_reintento_termina()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await SembrarHuerfanasEnTresTablasAsync(cadena);
        _ = await MigrarYFallarAsync(cadena, raiz);

        await ReponerPadresAsync(cadena);

        await VerificarQueTerminaAsync(cadena, raiz);
    }

    [Theory(Timeout = 240_000)]
    [InlineData(4)]
    [InlineData(9)]
    public async Task IT1301_AC_4_un_corte_con_bloques_ya_aplicados_y_el_guion_sin_anotar_se_completa_al_reintentar(int bloquesAplicados)
    {
        var (cadena, raiz) = await BaseEn0017Async();
        const string FinDeBloque = "DEALLOCATE PREPARE sentencia;";
        var bloques = (await File.ReadAllTextAsync(RutaDelGuion)).Split(FinDeBloque);
        Assert.Equal(9, bloques.Length - 1);
        await EjecutarAsync(cadena, string.Join(FinDeBloque, bloques.Take(bloquesAplicados)) + FinDeBloque);
        Assert.False(await AnotadoAsync(cadena));
        Assert.Equal(bloquesAplicados == 9 ? 10 : 4, Llaves.Intersect(await ForaneasAsync(cadena)).Count());

        await VerificarQueTerminaAsync(cadena, raiz);
    }

    [Theory(Timeout = 180_000)]
    [InlineData("cat_categoria (id) ON DELETE RESTRICT ON UPDATE RESTRICT")]
    [InlineData("cat_concepto (id) ON DELETE CASCADE ON UPDATE RESTRICT")]
    public async Task IT1301_AC_5_una_llave_con_el_nombre_esperado_y_otra_definicion_detiene_la_migracion(string destino)
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await EjecutarAsync(
            cadena,
            "DELETE FROM ven_regla_descuento",
            $"ALTER TABLE ven_regla_descuento ADD CONSTRAINT fk_ven_regla_descuento_concepto_id FOREIGN KEY (concepto_id) REFERENCES {destino}");

        var mensaje = await MigrarYFallarAsync(cadena, raiz);

        Assert.Contains("fk_ven_regla_descuento_concepto_id", mensaje, StringComparison.Ordinal);
        Assert.False(await AnotadoAsync(cadena));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_6_con_muchas_huerfanas_dice_el_total_lista_20_y_no_muestra_datos_del_cliente()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await EjecutarAsync(cadena, [Tercero(21, RfcDelCliente), .. Enumerable.Range(101, 23).Select(n => Documento(n, 21)), $"DELETE FROM ter_tercero WHERE id = {Id(21)}"]);

        var mensaje = await MigrarYFallarAsync(cadena, raiz);

        Assert.Contains("ven_documento.cliente_id -> ter_tercero, 23 filas (se listan 20): fila ", mensaje, StringComparison.Ordinal);
        Assert.Equal(20, Regex.Count(mensaje, @"fila [0-9a-f]{8}-"));
        Assert.Contains(Uuid(120), mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(Uuid(121), mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', mensaje);
        Assert.DoesNotContain('\r', mensaje);
        Assert.DoesNotContain('=', mensaje);
        Assert.DoesNotContain(NombreDelCliente, mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RfcDelCliente, mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SerieDelFolio, mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(mensaje, ComandosDelCentral.MensajeSeguro(new MigracionInvalidaException(mensaje)));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_7_las_relaciones_declaradas_son_exactamente_las_llaves_que_agrega_el_guion()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        var guion = await File.ReadAllTextAsync(RutaDelGuion);
        var antes = await ForaneasAsync(cadena);

        await Ejecutor(cadena, raiz).EjecutarAsync(Modulos);

        var agregadas = (await ForaneasAsync(cadena)).Except(antes).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(Llaves.Order(StringComparer.Ordinal), agregadas);
        Assert.Equal(agregadas, LineaDeclarada().Matches(guion).Select(m => m.Groups["relacion"].Value.TrimEnd()).Order(StringComparer.Ordinal));
        Assert.Equal(LlavesDeCliente, LineaDeclarada().Matches(guion).Where(m => m.Groups["solo"].Success).Select(m => m.Groups["relacion"].Value.TrimEnd()));
        Assert.DoesNotContain("foreign_key_checks", guion, StringComparison.OrdinalIgnoreCase);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("-- huerfanas: core_hija.padre_id > core_padre.id")]
    [InlineData("-- huerfanas: core_hija.padre_id -> core_padre")]
    [InlineData("-- huerfanas core_hija.padre_id -> core_padre.id")]
    [InlineData("--huérfanas: core_hija.padre_id -> core_padre.id")]
    [InlineData("  -- Huerfanas: core_hija.padre_id -> core_padre.id")]
    [InlineData("-- huerfanas solo central: core_hija.padre_id -> core_padre.id")]
    [InlineData("-- huerfanas: core_hija.`padre_id` -> core_padre.id")]
    public async Task IT1301_AC_8_una_declaracion_mal_escrita_detiene_la_migracion_y_nombra_el_guion(string linea)
    {
        var raiz = Directory.CreateTempSubdirectory("llaves-ventas-").FullName;
        _carpetas.Add(raiz);
        Directory.CreateDirectory(Path.Combine(raiz, "core"));
        await File.WriteAllTextAsync(Path.Combine(raiz, "core", "0001_prueba.sql"), linea + "\nCREATE TABLE core_prueba_no_creada (id INT);\n");
        var cadena = await MySql.CrearBaseVaciaAsync();

        var ex = await Assert.ThrowsAsync<MigracionInvalidaException>(() => Ejecutor(cadena, raiz).EjecutarAsync([new ModuloDeclaracion("core", [], [])]));

        Assert.Contains("0001_prueba.sql declara mal una relación", ex.Message, StringComparison.Ordinal);
        Assert.Contains(linea.Trim(), ex.Message, StringComparison.Ordinal);
        Assert.Empty(await LeerAsync(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'core_prueba_no_creada'"));
        Assert.Empty(await LeerAsync(cadena, "SELECT orden FROM core_migracion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_9_la_comprobacion_tambien_tiene_el_tiempo_de_comando_y_al_agotarse_no_cambia_nada()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        var esquema = await FirmaAsync(cadena);
        await using var otra = await AbrirAsync(cadena);
        await using (var bloquear = new MySqlCommand("LOCK TABLES ven_documento WRITE", otra))
        {
            await bloquear.ExecuteNonQueryAsync();
        }

        // Se suelta a los 10 s: sin tiempo propio (30 s de MySqlConnector), la comprobación esperaría y seguiría adelante.
        var soltar = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            await using var liberar = new MySqlCommand("UNLOCK TABLES", otra);
            await liberar.ExecuteNonQueryAsync();
        });
        var mensaje = await MigrarYFallarAsync(cadena, raiz, TimeSpan.FromSeconds(1));
        await soltar;

        Assert.Contains("0018_llaves_foraneas.sql: se agotó el tiempo de comando (1 s) al buscar filas huérfanas", mensaje, StringComparison.Ordinal);
        Assert.Contains("lentos; el guion no se ejecutó y no cambió nada", mensaje, StringComparison.Ordinal);
        Assert.Equal(esquema, await FirmaAsync(cadena));
        Assert.False(await AnotadoAsync(cadena));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1301_AC_10_con_datos_sanos_y_conceptos_nulos_termina_conserva_los_datos_y_no_se_repite()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        Assert.Equal(["1"], await LeerAsync(cadena, "SELECT COUNT(*) FROM ven_regla_descuento WHERE concepto_id IS NULL"));
        var datos = await DatosAsync(cadena);

        Assert.Null(await Record.ExceptionAsync(() => VerificarQueTerminaAsync(cadena, raiz)));

        Assert.Equal(datos, await DatosAsync(cadena));
    }

    // ---- Modo central (Q-127): sin llave de cliente ni búsqueda de sus huérfanas ---------------------------------------------------------

    [Fact(Timeout = 240_000)]
    public async Task IT1301_AC_11_en_modo_central_no_se_crea_la_llave_de_cliente_y_sus_huerfanas_no_detienen_la_migracion()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await EjecutarAsync(cadena, Tercero(21, RfcDelCliente), Documento(101, 21), $"DELETE FROM ter_tercero WHERE id = {Id(21)}");
        var datos = await DatosAsync(cadena);

        // La misma base, como sucursal, sí se detiene.
        Assert.Contains("ven_documento.cliente_id -> ter_tercero, 1 fila", await MigrarYFallarAsync(cadena, raiz), StringComparison.Ordinal);
        await VerificarQueTerminaAsync(cadena, raiz, central: true);

        Assert.Equal(datos, await DatosAsync(cadena));
        await EjecutarAsync(cadena, Documento(102, 21));

        // Mismo guion, misma huella: lo que anotó un modo lo reconoce el otro.
        await Ejecutor(cadena, raiz).VerificarAsync(Modulos);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_12_en_la_sucursal_si_se_crea_la_llave_de_cliente_y_una_venta_sin_cliente_se_rechaza()
    {
        var (cadena, raiz) = await BaseEn0017Async();

        await Ejecutor(cadena, raiz).EjecutarAsync(Modulos);

        Assert.Equal(LlavesDeCliente, LlavesDeCliente.Intersect(await ForaneasAsync(cadena)));
        var ex = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Documento(102, 21)));
        Assert.Equal(MySqlErrorCode.NoReferencedRow2, ex.ErrorCode);
        Assert.Contains("fk_ven_documento_cliente_id", ex.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1301_AC_13_en_modo_central_las_demas_huerfanas_si_detienen_la_migracion_sin_mencionar_al_cliente()
    {
        var (cadena, raiz) = await BaseEn0017Async();
        await SembrarHuerfanasEnTresTablasAsync(cadena);
        var esquema = await FirmaAsync(cadena);

        var mensaje = await MigrarYFallarAsync(cadena, raiz, central: true);

        Assert.EndsWith(
            $"Filas: ven_documento_linea.concepto_id -> cat_concepto, 1 fila: fila {Uuid(201)} (busca {Uuid(31)})"
            + $" | ven_regla_descuento.concepto_id -> cat_concepto, 1 fila: fila {Uuid(302)} (busca {Uuid(31)}).",
            mensaje,
            StringComparison.Ordinal);
        Assert.Equal(esquema, await FirmaAsync(cadena));
        Assert.False(await AnotadoAsync(cadena));
    }

    /// <summary>Una base central con el guion a medias: aplicado como central, o con la llave de cliente ya puesta.</summary>
    [Theory(Timeout = 240_000)]
    [InlineData(4, true)]
    [InlineData(9, true)]
    [InlineData(4, false)]
    [InlineData(9, false)]
    public async Task IT1301_AC_14_un_central_con_la_llave_de_cliente_o_con_un_corte_la_quita_y_se_completa_al_reintentar(int bloquesAplicados, bool comoCentral)
    {
        var (cadena, raiz) = await BaseEn0017Async();
        const string FinDeBloque = "DEALLOCATE PREPARE sentencia;";
        var bloques = (await File.ReadAllTextAsync(RutaDelGuion)).Split(FinDeBloque);
        await EjecutarAsync(cadena, $"SET @modo_central = {(comoCentral ? 1 : 0)};" + string.Join(FinDeBloque, bloques.Take(bloquesAplicados)) + FinDeBloque);
        Assert.Equal(comoCentral ? 0 : bloquesAplicados == 9 ? 3 : 2, LlavesDeCliente.Intersect(await ForaneasAsync(cadena)).Count());

        await VerificarQueTerminaAsync(cadena, raiz, central: true);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1301_AC_15_el_servidor_central_arranca_sin_la_llave_de_cliente_y_recibe_el_anticipo_de_un_cliente_que_no_tiene()
    {
        await using var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        Assert.Equal(Llaves.Except(LlavesDeCliente), Llaves.Intersect(await ForaneasAsync(central.Cadena)));

        var anticipo = Guid.CreateVersion7();
        var cuerpo = $$"""
            {"anticipoId":"{{anticipo}}","folioSerie":"ZZA-","folioNumero":1,"folio":"ZZA-1","clienteId":"{{Guid.CreateVersion7()}}","clienteNombre":"Cliente en revisión","importe":417.63,"moneda":"USD","creadoEn":"2026-11-30T12:00:00Z","version":1}
            """;
        var sobre = new SobreDeEvento(
            Guid.CreateVersion7(), "ven.anticipo.recibido", 1, Guid.Empty, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, null, null, Guid.NewGuid(), 1, 1,
            new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero), cuerpo);
        await using var alcance = central.Servicios.CreateAsyncScope();
        ResultadoDeAplicacion? resultado = null;
        _ = await alcance.ServiceProvider.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sobre, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None);

        Assert.True(resultado!.Tipo == TipoDeAplicacion.Aplicado, $"{resultado.Tipo} {resultado.Detalle} {resultado.Referencia}");
        Assert.Equal(["417.63"], (await LeerAsync(central.Cadena, "SELECT importe FROM ven_anticipo")).Select(v => decimal.Parse(v, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture)));
    }
}
