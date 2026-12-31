using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// El guion <c>syn/0030</c> y su reversa manual (IT-861 parte B; ADR-018; DEC-276): la protección admite <c>enclave</c> (la llave de la Mac en
/// el Secure Enclave) y nada más nuevo; <c>llavero</c> sigue fuera. Literales propios, sin la constante del código (L4). Solo datos
/// ficticios: las huellas son bytes repetidos, no hay certificados ni llaves.
/// </summary>
public sealed class EsquemaProteccionEnclavePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly ModuloDeclaracion[] Modulos = [DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion];

    private const string Org = "UUID_TO_BIN('00000000-0000-7000-8000-000000086101')";
    private const string Empresa = "UUID_TO_BIN('00000000-0000-7000-8000-000000086102')";
    private const string Sucursal = "UUID_TO_BIN('00000000-0000-7000-8000-000000086103')";

    private static string RutaDeReversa { get; } =
        Path.Combine(RaizDelRepositorio.Raiz(), "database", "reversas", "syn", "0030_proteccion_enclave.reversa.sql");

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i) ? "NULL" : Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    /// <summary>Corre el guion de reversa tal como lo corre el cliente mysql (con su <c>DELIMITER</c>).</summary>
    private static async Task ReversaAsync(string cadena)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var delimitador = ";";
        var sentencia = new System.Text.StringBuilder();
        foreach (var linea in await File.ReadAllLinesAsync(RutaDeReversa))
        {
            var recortada = linea.Trim();
            if (recortada.StartsWith("DELIMITER ", StringComparison.Ordinal))
            {
                delimitador = recortada["DELIMITER ".Length..].Trim();
                continue;
            }

            if (recortada.Length == 0 || recortada.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            _ = sentencia.AppendLine(linea);
            if (recortada.EndsWith(delimitador, StringComparison.Ordinal))
            {
                var texto = sentencia.ToString().TrimEnd();
                _ = await new MySqlCommand(texto[..^delimitador.Length], conexion).ExecuteNonQueryAsync();
                _ = sentencia.Clear();
            }
        }
    }

    /// <summary>Las migraciones del producto hasta <c>syn/0029</c>: el esquema anterior a esta iteración.</summary>
    private static string RutaHastaSyn0029() => RutaHastaSyn("0029");

    /// <summary>Las migraciones del producto hasta el guion de SYN dado, incluido: estas pruebas no dependen de los que lleguen después de <c>syn/0030</c>.</summary>
    private static string RutaHastaSyn(string ultimo)
    {
        var destino = Directory.CreateTempSubdirectory($"plataforma-syn-{ultimo}-").FullName;
        foreach (var modulo in new[] { "core", "syn" })
        {
            Directory.CreateDirectory(Path.Combine(destino, modulo));
            foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo), "*.sql")
                         .Where(g => modulo != "syn" || string.CompareOrdinal(Path.GetFileName(g)[..4], ultimo) <= 0))
            {
                File.Copy(guion, Path.Combine(destino, modulo, Path.GetFileName(guion)));
            }
        }

        return destino;
    }

    /// <summary>Aplica las migraciones hasta el guion de SYN dado y devuelve las que corrió.</summary>
    private static async Task<IReadOnlyList<string>> MigrarHastaSynAsync(string cadena, string ultimo)
    {
        var carpeta = RutaHastaSyn(ultimo);
        try
        {
            return [.. await new EjecutorMigraciones(cadena, carpeta, new RelojSistema()).EjecutarAsync(Modulos)];
        }
        finally
        {
            Directory.Delete(carpeta, true);
        }
    }

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await MigrarHastaSynAsync(cadena, "0030");
        await SembrarCoreAsync(cadena);
        return cadena;
    }

    private static async Task SembrarCoreAsync(string cadena)
    {
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org 861', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp 861', 'E861', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Sucursal}, {Empresa}, 'S861', 'Suc 861', UTC_TIMESTAMP(3))");
    }

    /// <summary>Un equipo con huella (<paramref name="huella"/> es un byte repetido 32 veces) y la protección dada.</summary>
    private static string Equipo(string nombre, string estado, int huella, string? proteccion) =>
        "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, huella, proteccion, creado_en) "
        + $"VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, '{nombre}', 'administracion', '{estado}', NULL, UTC_TIMESTAMP(3), "
        + $"UNHEX(REPEAT('{huella:x2}', 32)), {(proteccion is null ? "NULL" : "'" + proteccion + "'")}, UTC_TIMESTAMP(3))";

    private static Task<List<string>> FilasAsync(string cadena) =>
        Leer(cadena, "SELECT nombre, estado, HEX(huella), IFNULL(proteccion, 'NULL'), version, creado_en FROM syn_dispositivo ORDER BY nombre");

    [Fact(Timeout = 180_000)]
    public async Task AC_IT861b_1_la_proteccion_admite_enclave_y_sigue_negando_llavero_y_lo_que_no_esta_en_la_lista()
    {
        var cadena = await BaseMigradaAsync();

        await EjecutarAsync(cadena, Equipo("Mac enclave", "activa", 0x61, "enclave"));
        await EjecutarAsync(cadena, Equipo("Pc tpm", "activa", 0x62, "tpm"));
        await EjecutarAsync(cadena, Equipo("Pc software", "activa", 0x63, "software"));
        await EjecutarAsync(cadena, Equipo("Movil archivo", "activa", 0x64, "archivo"));
        await EjecutarAsync(cadena, Equipo("Sin proteccion", "activa", 0x65, null));

        foreach (var fuera in new[] { "llavero", "enclave2", "hardware" })
        {
            var negada = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Equipo("Fuera " + fuera, "activa", 0x70, fuera)));
            Assert.Contains("ck_syn_dispositivo_proteccion", negada.Message, StringComparison.Ordinal);
        }

        Assert.Equal(["5|1"], await Leer(cadena, "SELECT COUNT(*), SUM(proteccion = 'enclave') FROM syn_dispositivo"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT861b_2_al_migrar_a_syn_0030_las_filas_no_cambian_y_antes_enclave_no_entraba()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await MigrarHastaSynAsync(cadena, "0029");
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, Equipo("A tpm", "activa", 0x21, "tpm"));
        await EjecutarAsync(cadena, Equipo("B software", "suspendida", 0x22, "software"));
        await EjecutarAsync(cadena, Equipo("C archivo", "revocada", 0x23, "archivo"));
        await EjecutarAsync(cadena, Equipo("D nula", "activa", 0x24, null));
        var antesNegada = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Equipo("Mac", "activa", 0x25, "enclave")));
        Assert.Contains("ck_syn_dispositivo_proteccion", antesNegada.Message, StringComparison.Ordinal);
        var antes = await FilasAsync(cadena);

        var aplicadas = await MigrarHastaSynAsync(cadena, "0030");

        Assert.Equal(["syn:0030"], aplicadas);
        Assert.Equal(4, antes.Count);
        Assert.Equal(antes, await FilasAsync(cadena));
        await EjecutarAsync(cadena, Equipo("Mac", "activa", 0x25, "enclave"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT861b_3_la_reversa_se_niega_con_un_equipo_enclave_sin_revocar_y_respalda_los_revocados()
    {
        foreach (var estado in new[] { "activa", "suspendida" })
        {
            var cadena = await BaseMigradaAsync();
            await EjecutarAsync(cadena, Equipo("Mac vigente", estado, 0x31, "enclave"));

            var negada = await Assert.ThrowsAsync<MySqlException>(() => ReversaAsync(cadena));

            Assert.Contains("Reversa de syn/0030 negada", negada.Message, StringComparison.Ordinal);
            Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 30"));
            Assert.Equal(["enclave"], await Leer(cadena, "SELECT proteccion FROM syn_dispositivo"));
            Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo_proteccion_respaldo'"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT861b_4_la_reversa_deja_el_CHECK_anterior_respalda_enclave_y_se_puede_repetir_y_volver_a_aplicar()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, Equipo("Mac revocada", "revocada", 0x41, "enclave"));
        await EjecutarAsync(cadena, Equipo("Pc tpm", "activa", 0x42, "tpm"));
        var tpmAntes = await Leer(cadena, "SELECT nombre, estado, HEX(huella), proteccion, version FROM syn_dispositivo WHERE nombre = 'Pc tpm'");

        await ReversaAsync(cadena);

        Assert.Equal(["Mac revocada|revocada|NULL"], await Leer(cadena, "SELECT nombre, estado, IFNULL(proteccion, 'NULL') FROM syn_dispositivo WHERE nombre = 'Mac revocada'"));
        Assert.Equal(tpmAntes, await Leer(cadena, "SELECT nombre, estado, HEX(huella), proteccion, version FROM syn_dispositivo WHERE nombre = 'Pc tpm'"));
        Assert.Equal(["1|enclave"], await Leer(cadena, "SELECT COUNT(*), MAX(r.proteccion) FROM syn_dispositivo_proteccion_respaldo r JOIN syn_dispositivo d ON d.id = r.id WHERE d.nombre = 'Mac revocada'"));
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 30"));
        Assert.Equal(["29"], await Leer(cadena, "SELECT MAX(orden) FROM syn_migracion"));
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema = DATABASE() AND routine_name = 'syn_reversa_0030_temporal'"));
        var sinEnclave = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Equipo("Mac nueva", "activa", 0x43, "enclave")));
        Assert.Contains("ck_syn_dispositivo_proteccion", sinEnclave.Message, StringComparison.Ordinal);

        // La versión anterior arranca (el ejecutor no se detiene) y repetir la reversa no falla ni duplica el respaldo.
        var carpeta = RutaHastaSyn0029();
        try
        {
            Assert.Empty(await new EjecutorMigraciones(cadena, carpeta, new RelojSistema()).EjecutarAsync(Modulos));
        }
        finally
        {
            Directory.Delete(carpeta, true);
        }

        await ReversaAsync(cadena);
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo_proteccion_respaldo"));

        // La nueva vuelve a aplicar 0030 y admite enclave otra vez.
        Assert.Equal(["syn:0030"], await MigrarHastaSynAsync(cadena, "0030"));
        await EjecutarAsync(cadena, Equipo("Mac nueva", "activa", 0x43, "enclave"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT861b_5_la_reversa_se_repite_si_el_corte_cae_tras_quitar_el_CHECK()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, Equipo("Mac revocada", "revocada", 0x51, "enclave"));

        // El corte: ya se respaldo, se dejo NULL y se quito el CHECK nuevo; falta poner el anterior y borrar la fila de 0030.
        await EjecutarAsync(cadena, "CREATE TABLE syn_dispositivo_proteccion_respaldo (id BINARY(16) NOT NULL, proteccion VARCHAR(10) NOT NULL, copiado_en DATETIME(3) NOT NULL, PRIMARY KEY (id))");
        await EjecutarAsync(cadena, "INSERT INTO syn_dispositivo_proteccion_respaldo SELECT id, proteccion, UTC_TIMESTAMP(3) FROM syn_dispositivo WHERE proteccion = 'enclave'");
        await EjecutarAsync(cadena, "UPDATE syn_dispositivo SET proteccion = NULL WHERE proteccion = 'enclave'");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion");

        await ReversaAsync(cadena);

        Assert.Equal(["1|enclave"], await Leer(cadena, "SELECT COUNT(*), MAX(proteccion) FROM syn_dispositivo_proteccion_respaldo"));
        Assert.Equal(["29"], await Leer(cadena, "SELECT MAX(orden) FROM syn_migracion"));
        var negada = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, Equipo("Mac nueva", "activa", 0x52, "enclave")));
        Assert.Contains("ck_syn_dispositivo_proteccion", negada.Message, StringComparison.Ordinal);
        await EjecutarAsync(cadena, Equipo("Pc tpm", "activa", 0x53, "tpm"));
    }
}
