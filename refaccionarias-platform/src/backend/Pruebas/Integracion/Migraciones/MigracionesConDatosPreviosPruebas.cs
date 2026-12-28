using System.Globalization;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// IT-1045 (NFR-MAN-04, estrategia-migraciones §2): los guiones reales que reescriben filas existentes (core/0007, core/0009, syn/0004)
/// se aplican sobre una base ya poblada. Cada prueba migra hasta el guion anterior (copia en una carpeta temporal, los guiones del
/// producto no se tocan), siembra los casos que el guion arregla, aplica el guion y verifica los datos; después repite el ejecutor
/// (no cambia datos, huellas ni esquema) y compara la firma del esquema con la de una base nueva migrada hasta el mismo guion.
/// </summary>
public sealed class MigracionesConDatosPreviosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private static readonly ModuloDeclaracion Core = new("core", [], []);
    private static readonly ModuloDeclaracion Syn = new("syn", ["core"], []);

    private readonly List<string> _carpetas = [];

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private sealed record Escenario(string Cadena, string Raiz, IReadOnlyList<ModuloDeclaracion> Modulos, IReadOnlyList<string> Aplicadas);

    private static EjecutorMigraciones Ejecutor(string cadena, string raiz) => new(cadena, raiz, new RelojSistema());

    private static int Orden(string archivo) => int.Parse(Path.GetFileName(archivo)[..4], CultureInfo.InvariantCulture);

    /// <summary>Carpeta temporal con los guiones reales: los de <paramref name="modulo"/> hasta <paramref name="numero"/> - 1 y, si hay otros módulos, completos.</summary>
    private string CopiarGuionesHastaAnterior(string modulo, int numero, IEnumerable<ModuloDeclaracion> modulos)
    {
        var raiz = Directory.CreateTempSubdirectory("migraciones-datos-").FullName;
        _carpetas.Add(raiz);
        foreach (var m in modulos)
        {
            Directory.CreateDirectory(Path.Combine(raiz, m.Codigo));
            foreach (var archivo in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, m.Codigo), "*.sql"))
            {
                if (m.Codigo != modulo || Orden(archivo) < numero)
                {
                    File.Copy(archivo, Path.Combine(raiz, m.Codigo, Path.GetFileName(archivo)));
                }
            }
        }

        return raiz;
    }

    private static void CopiarGuion(string raiz, string modulo, int numero)
    {
        var archivo = Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo), "*.sql").Single(a => Orden(a) == numero);
        File.Copy(archivo, Path.Combine(raiz, modulo, Path.GetFileName(archivo)));
    }

    /// <summary>Base nueva migrada hasta el guion anterior; devuelve lo que se aplicó.</summary>
    private async Task<Escenario> HastaAnteriorAsync(string modulo, int numero, params ModuloDeclaracion[] modulos)
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CopiarGuionesHastaAnterior(modulo, numero, modulos);
        var aplicadas = await Ejecutor(cadena, raiz).EjecutarAsync(modulos);
        return new Escenario(cadena, raiz, modulos, aplicadas);
    }

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private static async Task Ejecutar(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Columnas, índices, restricciones y checks: lo que distingue un esquema de otro (no los datos).</summary>
    private static readonly string[] FirmaDelEsquema =
    [
        "SELECT table_name, column_name, column_type, is_nullable, column_default, extra, generation_expression FROM information_schema.columns WHERE table_schema = DATABASE() ORDER BY table_name, ordinal_position",
        "SELECT table_name, index_name, seq_in_index, column_name, non_unique FROM information_schema.statistics WHERE table_schema = DATABASE() ORDER BY table_name, index_name, seq_in_index",
        "SELECT table_name, constraint_name, constraint_type FROM information_schema.table_constraints WHERE table_schema = DATABASE() ORDER BY table_name, constraint_name",
        "SELECT constraint_name, check_clause FROM information_schema.check_constraints WHERE constraint_schema = DATABASE() ORDER BY constraint_name",
    ];

    private static async Task<List<string>> Firma(string cadena)
    {
        var firma = new List<string>();
        foreach (var consulta in FirmaDelEsquema)
        {
            firma.AddRange(await Leer(cadena, consulta));
        }

        return firma;
    }

    /// <summary>Repetir el ejecutor no aplica nada ni cambia datos, huellas ni esquema; y el esquema es el de una base nueva migrada a la par.</summary>
    private async Task VerificarRepeticionYEsquemaAsync(Escenario e, string consultaDeDatos, string tablaDeControl)
    {
        var esquemaAntes = await Firma(e.Cadena);
        var datosAntes = await Leer(e.Cadena, consultaDeDatos);
        var controlAntes = await Leer(e.Cadena, $"SELECT orden, huella, aplicada_en FROM {tablaDeControl} ORDER BY orden");
        Assert.NotEmpty(datosAntes);

        var segunda = await Ejecutor(e.Cadena, e.Raiz).EjecutarAsync(e.Modulos);

        Assert.Empty(segunda);
        Assert.Equal(datosAntes, await Leer(e.Cadena, consultaDeDatos));
        Assert.Equal(controlAntes, await Leer(e.Cadena, $"SELECT orden, huella, aplicada_en FROM {tablaDeControl} ORDER BY orden"));
        Assert.Equal(esquemaAntes, await Firma(e.Cadena));

        var nueva = await MySql.CrearBaseVaciaAsync();
        await Ejecutor(nueva, e.Raiz).EjecutarAsync(e.Modulos);
        Assert.Equal(await Firma(nueva), esquemaAntes);
    }

    private static string Id(int n) => $"UNHEX('{n.ToString("X32", CultureInfo.InvariantCulture)}')";

    private static string HexDe(int n) => n.ToString("X32", CultureInfo.InvariantCulture);

    private const int Org = 1, Empresa = 2, Sucursal = 3, UsuarioA = 4, UsuarioB = 5, Documento = 6, OtroDocumento = 7, OtraSucursal = 8, OtraEmpresa = 9, SucursalDeOtraEmpresa = 10;

    private static async Task SembrarEmpresaYSucursalAsync(string cadena, bool conUsuarios)
    {
        await Ejecutar(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Id(Org)}, 'Organización de prueba', '2026-01-01 00:00:00.000')");
        await Ejecutar(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Id(Empresa)}, {Id(Org)}, 'Empresa de prueba', 'XAXX010101000', 'MXN', 'America/Mexico_City', 1, '2026-01-01 00:00:00.000')");
        await Ejecutar(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(Sucursal)}, {Id(Empresa)}, 'S1', 'Sucursal de prueba', '2026-01-01 00:00:00.000')");
        if (conUsuarios)
        {
            foreach (var (id, acceso) in new[] { (UsuarioA, "usuario.a"), (UsuarioB, "usuario.b") })
            {
                await Ejecutar(cadena, $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(id)}, {Id(Org)}, '{acceso}', '{acceso}', 'no-es-una-contrasena', '2026-01-01 00:00:00.000')");
            }
        }
    }

    /// <summary>Una segunda sucursal de la misma empresa.</summary>
    private static Task SembrarOtraSucursalAsync(string cadena) =>
        Ejecutar(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(OtraSucursal)}, {Id(Empresa)}, 'S2', 'Otra sucursal de prueba', '2026-01-01 00:00:00.000')");

    /// <summary>Una segunda empresa de la misma organización, con su propia sucursal.</summary>
    private static async Task SembrarOtraEmpresaAsync(string cadena)
    {
        await Ejecutar(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Id(OtraEmpresa)}, {Id(Org)}, 'Otra empresa de prueba', 'XEXX010101000', 'MXN', 'America/Mexico_City', 1, '2026-01-01 00:00:00.000')");
        await Ejecutar(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(SucursalDeOtraEmpresa)}, {Id(OtraEmpresa)}, 'S1', 'Sucursal de otra empresa', '2026-01-01 00:00:00.000')");
    }

    // ---- core/0007: una sola pendiente por clave ------------------------------------------------------------------------------------

    private static Task SembrarAutorizacionAsync(string cadena, int id, int solicitante, int documento, string? valor, string estado, string solicitadaEn, int empresa = Empresa, int sucursal = Sucursal) =>
        Ejecutar(
            cadena,
            $"INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, valor_solicitado, unidad, solicitante_id, estado, solicitada_en, vence_en, creado_en) " +
            $"VALUES ({Id(id)}, {Id(empresa)}, {Id(sucursal)}, 'descuento', 'venta', {Id(documento)}, {valor ?? "NULL"}, 'porcentaje', {Id(solicitante)}, '{estado}', '2026-03-01 {solicitadaEn}.000', '2026-03-02 00:00:00.000', '2026-03-01 {solicitadaEn}.000')");

    private const string DatosDeAutorizacion = "SELECT HEX(id), estado, version, HEX(clave_pendiente), solicitada_en FROM core_autorizacion ORDER BY id";

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_core_0007_deja_una_sola_pendiente_por_clave_la_mas_antigua_y_conserva_las_demas()
    {
        var e = await HastaAnteriorAsync("core", 7, Core);
        Assert.Equal(["core:0001", "core:0002", "core:0003", "core:0004", "core:0005", "core:0006"], e.Aplicadas);
        await SembrarEmpresaYSucursalAsync(e.Cadena, conUsuarios: true);
        // Misma clave (usuario A, venta 6, 10 %): tres pendientes, de la más antigua a la más nueva.
        await SembrarAutorizacionAsync(e.Cadena, 11, UsuarioA, Documento, "10", "pendiente", "10:00:00");
        await SembrarAutorizacionAsync(e.Cadena, 12, UsuarioA, Documento, "10", "pendiente", "10:01:00");
        await SembrarAutorizacionAsync(e.Cadena, 13, UsuarioA, Documento, "10", "pendiente", "10:02:00");
        // Otro valor con la misma solicitada_en que la más antigua: es otra clave, sigue pendiente.
        await SembrarAutorizacionAsync(e.Cadena, 14, UsuarioA, Documento, "20", "pendiente", "10:00:00");
        // Sin valor (NULL), dos a la misma hora: el desempate es el id, la de id menor se queda.
        await SembrarAutorizacionAsync(e.Cadena, 15, UsuarioA, Documento, null, "pendiente", "11:00:00");
        await SembrarAutorizacionAsync(e.Cadena, 16, UsuarioA, Documento, null, "pendiente", "11:00:00");
        // Misma clave pero ya aprobada: no es pendiente, no se toca.
        await SembrarAutorizacionAsync(e.Cadena, 17, UsuarioA, Documento, "10", "aprobada", "10:00:00");
        // Otro solicitante y otro documento con el mismo valor: claves distintas.
        await SembrarAutorizacionAsync(e.Cadena, 18, UsuarioB, Documento, "10", "pendiente", "10:05:00");
        await SembrarAutorizacionAsync(e.Cadena, 19, UsuarioA, OtroDocumento, "10", "pendiente", "10:30:00");

        CopiarGuion(e.Raiz, "core", 7);
        Assert.Equal(["core:0007"], await Ejecutor(e.Cadena, e.Raiz).EjecutarAsync(e.Modulos));

        Assert.Equal(
            [
                $"{HexDe(11)}|pendiente|1",
                $"{HexDe(12)}|vencida|2",
                $"{HexDe(13)}|vencida|2",
                $"{HexDe(14)}|pendiente|1",
                $"{HexDe(15)}|pendiente|1",
                $"{HexDe(16)}|vencida|2",
                $"{HexDe(17)}|aprobada|1",
                $"{HexDe(18)}|pendiente|1",
                $"{HexDe(19)}|pendiente|1",
            ],
            await Leer(e.Cadena, "SELECT HEX(id), estado, version FROM core_autorizacion ORDER BY id"));

        // La garantía quedó en la base: una segunda pendiente igual a la 11 se rechaza (1062); una aprobada igual sí cabe.
        var ex = await Assert.ThrowsAsync<MySqlException>(() => SembrarAutorizacionAsync(e.Cadena, 20, UsuarioA, Documento, "10", "pendiente", "12:00:00"));
        Assert.Equal(1062, (int)ex.ErrorCode);
        Assert.Contains("uq_core_autorizacion_clave_pendiente", ex.Message, StringComparison.Ordinal);
        await SembrarAutorizacionAsync(e.Cadena, 21, UsuarioA, Documento, "10", "aprobada", "12:00:00");
        await Ejecutar(e.Cadena, $"DELETE FROM core_autorizacion WHERE id IN ({Id(21)})");

        await VerificarRepeticionYEsquemaAsync(e, DatosDeAutorizacion, "core_migracion");
    }

    /// <summary>
    /// BR-CORE-001/002: la clave de pendiente incluye empresa y sucursal. La misma solicitante, acción, documento y valor en un alcance ajeno REAL
    /// (otra sucursal u otra empresa) no es repetida: ambas siguen pendientes. Un documento tiene la más antigua en cada alcance, para
    /// que quitar la condición del enlace venza una pendiente en cualquiera de los dos sentidos.
    /// </summary>
    private async Task VerificarAlcanceAjenoAsync(Func<string, Task> sembrarAlcance, int empresaAjena, int sucursalAjena)
    {
        var e = await HastaAnteriorAsync("core", 7, Core);
        await SembrarEmpresaYSucursalAsync(e.Cadena, conUsuarios: true);
        await sembrarAlcance(e.Cadena);
        await SembrarAutorizacionAsync(e.Cadena, 11, UsuarioA, Documento, "10", "pendiente", "10:00:00");
        await SembrarAutorizacionAsync(e.Cadena, 12, UsuarioA, Documento, "10", "pendiente", "10:01:00", empresaAjena, sucursalAjena);
        await SembrarAutorizacionAsync(e.Cadena, 13, UsuarioA, OtroDocumento, "10", "pendiente", "10:00:00", empresaAjena, sucursalAjena);
        await SembrarAutorizacionAsync(e.Cadena, 14, UsuarioA, OtroDocumento, "10", "pendiente", "10:01:00");

        CopiarGuion(e.Raiz, "core", 7);
        Assert.Equal(["core:0007"], await Ejecutor(e.Cadena, e.Raiz).EjecutarAsync(e.Modulos));

        Assert.Equal(
            [
                $"{HexDe(11)}|{HexDe(Empresa)}|{HexDe(Sucursal)}|pendiente|1",
                $"{HexDe(12)}|{HexDe(empresaAjena)}|{HexDe(sucursalAjena)}|pendiente|1",
                $"{HexDe(13)}|{HexDe(empresaAjena)}|{HexDe(sucursalAjena)}|pendiente|1",
                $"{HexDe(14)}|{HexDe(Empresa)}|{HexDe(Sucursal)}|pendiente|1",
            ],
            await Leer(e.Cadena, "SELECT HEX(id), HEX(empresa_id), HEX(sucursal_id), estado, version FROM core_autorizacion ORDER BY id"));
        await VerificarRepeticionYEsquemaAsync(e, DatosDeAutorizacion, "core_migracion");
    }

    [Fact(Timeout = 120_000)]
    public Task BR_CORE_002_core_0007_no_vence_la_pendiente_de_otra_sucursal_de_la_misma_empresa() =>
        VerificarAlcanceAjenoAsync(SembrarOtraSucursalAsync, Empresa, OtraSucursal);

    [Fact(Timeout = 120_000)]
    public Task BR_CORE_001_core_0007_no_vence_la_pendiente_de_otra_empresa_con_su_propia_sucursal() =>
        VerificarAlcanceAjenoAsync(SembrarOtraEmpresaAsync, OtraEmpresa, SucursalDeOtraEmpresa);

    /// <summary>
    /// Aísla la condición de empresa: sin llave compuesta, una fila puede llevar la empresa ajena con la misma sucursal. Si el guion dejara de
    /// comparar empresa, esa pendiente vencería aunque la sucursal coincide; con la sucursal sola (otra sucursal, otra empresa) no se nota.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public Task BR_CORE_001_core_0007_la_condicion_de_empresa_se_cumple_aunque_la_sucursal_coincida() =>
        VerificarAlcanceAjenoAsync(SembrarOtraEmpresaAsync, OtraEmpresa, Sucursal);

    // ---- core/0009: folios emitidos por serie ---------------------------------------------------------------------------------------

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_006_core_0009_calcula_los_folios_emitidos_de_cada_serie_a_partir_de_siguiente()
    {
        var e = await HastaAnteriorAsync("core", 9, Core);
        Assert.Equal(8, e.Aplicadas.Count);
        Assert.Equal("core:0008", e.Aplicadas[^1]);
        await SembrarEmpresaYSucursalAsync(e.Cadena, conUsuarios: false);
        // El esquema anterior exige siguiente >= 1 (ck_core_serie_folio_siguiente): una serie recién creada vale 1.
        foreach (var (n, tipo, siguiente) in new[] { (31, "cotizacion", 1), (32, "venta", 2), (33, "remision", 500) })
        {
            await Ejecutar(
                e.Cadena,
                $"INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, creado_en) VALUES ({Id(n)}, {Id(Empresa)}, {Id(Sucursal)}, '{tipo}', 'A', {siguiente}, 6, '2026-02-01 00:00:00.000')");
        }

        CopiarGuion(e.Raiz, "core", 9);
        Assert.Equal(["core:0009"], await Ejecutor(e.Cadena, e.Raiz).EjecutarAsync(e.Modulos));

        Assert.Equal(
            [$"{HexDe(31)}|1|0", $"{HexDe(32)}|2|1", $"{HexDe(33)}|500|499"],
            await Leer(e.Cadena, "SELECT HEX(id), siguiente, folios_emitidos FROM core_serie_folio ORDER BY id"));
        // Una serie nueva tras la migración parte de 0 emitidos.
        await Ejecutar(e.Cadena, $"INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, siguiente, longitud, creado_en) VALUES ({Id(34)}, {Id(Empresa)}, {Id(Sucursal)}, 'pedido', 1, 6, '2026-02-01 00:00:00.000')");
        Assert.Equal(["0"], await Leer(e.Cadena, $"SELECT folios_emitidos FROM core_serie_folio WHERE id = {Id(34)}"));
        await Ejecutar(e.Cadena, $"DELETE FROM core_serie_folio WHERE id = {Id(34)}");

        await VerificarRepeticionYEsquemaAsync(e, "SELECT HEX(id), siguiente, folios_emitidos, version, actualizado_en FROM core_serie_folio ORDER BY id", "core_migracion");
    }

    // ---- syn/0004: operación de cada evento -----------------------------------------------------------------------------------------

    [Fact(Timeout = 120_000)]
    public async Task BR_SYN_operacion_syn_0004_deja_cada_evento_anterior_como_su_propia_operacion()
    {
        var e = await HastaAnteriorAsync("syn", 4, Core, Syn);
        Assert.Equal(["syn:0001", "syn:0002", "syn:0003"], e.Aplicadas.Where(a => a.StartsWith("syn:", StringComparison.Ordinal)).ToList());
        await SembrarEmpresaYSucursalAsync(e.Cadena, conUsuarios: false);
        await SembrarOtraSucursalAsync(e.Cadena);
        // Dos sucursales de la misma empresa, con secuencias propias (la secuencia solo es única por sucursal).
        foreach (var (n, secuencia, estado, intentos, sucursal) in new[] { (41, 1, "enviado", 2, Sucursal), (42, 2, "pendiente", 0, Sucursal), (43, 3, "pendiente", 1, Sucursal), (44, 1, "pendiente", 0, OtraSucursal), (45, 2, "enviado", 3, OtraSucursal) })
        {
            await Ejecutar(
                e.Cadena,
                $"INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, tipo, version_tipo, cuerpo, ocurrio_en, estado, intentos) VALUES ({Id(n)}, {Id(Empresa)}, {Id(sucursal)}, {secuencia}, 'prueba.evento', 1, '{{}}', '2026-04-01 09:00:00.000', '{estado}', {intentos})");
        }

        CopiarGuion(e.Raiz, "syn", 4);
        Assert.Equal(["syn:0004"], await Ejecutor(e.Cadena, e.Raiz).EjecutarAsync(e.Modulos));

        Assert.Equal(
            [
                $"{HexDe(41)}|{HexDe(41)}|{HexDe(Sucursal)}|1|enviado|2",
                $"{HexDe(42)}|{HexDe(42)}|{HexDe(Sucursal)}|2|pendiente|0",
                $"{HexDe(43)}|{HexDe(43)}|{HexDe(Sucursal)}|3|pendiente|1",
                $"{HexDe(44)}|{HexDe(44)}|{HexDe(OtraSucursal)}|1|pendiente|0",
                $"{HexDe(45)}|{HexDe(45)}|{HexDe(OtraSucursal)}|2|enviado|3",
            ],
            await Leer(e.Cadena, "SELECT HEX(id), HEX(operacion_id), HEX(sucursal_id), secuencia, estado, intentos FROM syn_bandeja_salida ORDER BY id"));
        Assert.Equal(
            ["binary(16)|NO"],
            await Leer(e.Cadena, "SELECT column_type, is_nullable FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_bandeja_salida' AND column_name = 'operacion_id'"));

        await VerificarRepeticionYEsquemaAsync(e, "SELECT HEX(id), HEX(operacion_id), secuencia, estado, enviado_en, intentos FROM syn_bandeja_salida ORDER BY id", "syn_migracion");
    }

    // ---- Control del ejecutor con guiones reales (M5) -------------------------------------------------------------------------------

    [Fact(Timeout = 120_000)]
    public async Task AC_IT001_10_un_guion_nuevo_con_numero_menor_que_uno_aplicado_se_rechaza_con_los_guiones_reales_de_core()
    {
        var e = await HastaAnteriorAsync("core", 9, Core);
        await File.WriteAllTextAsync(Path.Combine(e.Raiz, "core", "0000_tarde.sql"), "SELECT 1;");

        var ex = await Assert.ThrowsAsync<MigracionInvalidaException>(() => Ejecutor(e.Cadena, e.Raiz).EjecutarAsync(e.Modulos));

        Assert.Equal("Módulo 'core': el guion 0000_tarde.sql es nuevo pero su número es menor que el de uno ya aplicado (0008).", ex.Message);
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8"], await Leer(e.Cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
    }
}
