using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// El guion <c>syn/0028</c> y su reversa manual (IT-841; ADR-018 decisiones 1, 2 y 7; enmienda de SPEC-SYN-001 §7, «Datos y reversa»; DEC-315, P3 opción A):
/// la huella del equipo y su protección, la unicidad entre las no revocadas, los CHECK nuevos, la bitácora de «autorizar de nuevo» y la
/// vuelta atrás. Solo datos ficticios: las huellas son bytes repetidos, no hay certificados ni llaves.
/// </summary>
public sealed class EsquemaHuellaDelEquipoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly ModuloDeclaracion[] Modulos = [DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion];

    private const string Org = "UUID_TO_BIN('00000000-0000-7000-8000-000000000001')";
    private const string Empresa = "UUID_TO_BIN('00000000-0000-7000-8000-000000000002')";
    private const string Sucursal = "UUID_TO_BIN('00000000-0000-7000-8000-000000000003')";
    private const string Clave = "'{\"kty\":\"EC\"}'";

    private static string RutaDeReversa { get; } =
        Path.Combine(RaizDelRepositorio.Raiz(), "database", "reversas", "syn", "0028_huella_del_equipo.reversa.sql");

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
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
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

    /// <summary>Las migraciones del producto hasta <c>syn/0027</c>: el esquema anterior a esta iteración.</summary>
    private static string RutaHastaSyn0027() => RutaHastaSyn("0027");

    /// <summary>Las migraciones del producto hasta el guion de SYN dado, incluido: estas pruebas no dependen de los que lleguen después de <c>syn/0028</c>.</summary>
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

    private async Task<string> BaseHastaSyn0027Async()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await MigrarHastaSynAsync(cadena, "0027");
        return cadena;
    }

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await MigrarHastaSynAsync(cadena, "0028");
        return cadena;
    }

    private static async Task SembrarCoreAsync(string cadena)
    {
        await EjecutarAsync(cadena, $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Org}, 'Org', UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Empresa}, {Org}, 'Emp', 'E1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        await EjecutarAsync(cadena, $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Sucursal}, {Empresa}, 'S1', 'Suc', UTC_TIMESTAMP(3))");
    }

    /// <summary>Una PC del método anterior (sin huella): <paramref name="estado"/> decide si lleva clave y fecha de activación.</summary>
    private static string PcAnterior(string nombre, string estado) =>
        "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) "
        + $"VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, '{nombre}', 'caja', '{estado}', {(estado == "pendiente" ? "NULL, NULL" : Clave + ", UTC_TIMESTAMP(3)")}, UTC_TIMESTAMP(3))";

    /// <summary>Una PC con huella (<c>huella</c> es un byte repetido 32 veces); <paramref name="clave"/> agrega también la clave del método anterior.</summary>
    private static string PcConHuella(string nombre, string estado, int huella, string? proteccion = "software", bool clave = false) =>
        "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, huella, proteccion, creado_en) "
        + $"VALUES (UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, '{nombre}', 'caja', '{estado}', {(clave ? Clave : "NULL")}, "
        + $"{(estado == "pendiente" ? "NULL" : "UTC_TIMESTAMP(3)")}, UNHEX(REPEAT('{huella:x2}', 32)), {(proteccion is null ? "NULL" : "'" + proteccion + "'")}, UTC_TIMESTAMP(3))";

    /// <summary>Todas las filas de las PCs con las columnas que ya existían antes de <c>syn/0028</c>.</summary>
    private static Task<List<string>> FilasAnterioresAsync(string cadena) =>
        Leer(cadena, "SELECT BIN_TO_UUID(id), nombre, tipo, estado, IFNULL(clave_publica, 'NULL'), IFNULL(activada_en, 'NULL'), version, creado_en FROM syn_dispositivo ORDER BY nombre");

    // ---- integración 1: las filas existentes no cambian ----

    [Fact(Timeout = 180_000)]
    public async Task AC_IT841_1_al_migrar_a_syn_0028_las_PCs_del_metodo_anterior_en_los_cuatro_estados_no_cambian()
    {
        var cadena = await BaseHastaSyn0027Async();
        await SembrarCoreAsync(cadena);
        foreach (var estado in new[] { "pendiente", "activa", "suspendida", "revocada" })
        {
            await EjecutarAsync(cadena, PcAnterior("Caja " + estado, estado));
        }

        var antes = await FilasAnterioresAsync(cadena);
        var huellaAntes = await Leer(cadena, "SELECT COUNT(*), MD5(GROUP_CONCAT(CONCAT_WS('|', HEX(id), nombre, estado, IFNULL(clave_publica, ''), version) ORDER BY nombre)) FROM syn_dispositivo");

        var aplicadas = await MigrarHastaSynAsync(cadena, "0028");

        Assert.Equal(["syn:0028"], aplicadas);
        Assert.Equal(4, antes.Count);
        Assert.Equal(antes, await FilasAnterioresAsync(cadena));
        Assert.Equal(huellaAntes, await Leer(cadena, "SELECT COUNT(*), MD5(GROUP_CONCAT(CONCAT_WS('|', HEX(id), nombre, estado, IFNULL(clave_publica, ''), version) ORDER BY nombre)) FROM syn_dispositivo"));
        Assert.Equal(["4|4"], await Leer(cadena, "SELECT COUNT(*), SUM(huella IS NULL AND proteccion IS NULL AND huella_vigente IS NULL) FROM syn_dispositivo"));
    }

    // ---- integración 2: el CHECK de la clave ----

    [Fact(Timeout = 180_000)]
    public async Task AC_IT841_2_una_PC_activa_con_huella_y_sin_clave_cumple_el_CHECK_y_una_pendiente_con_huella_no()
    {
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);

        await EjecutarAsync(cadena, PcConHuella("Solo huella", "activa", 1));
        await EjecutarAsync(cadena, PcConHuella("Suspendida con huella", "suspendida", 2));
        await EjecutarAsync(cadena, PcConHuella("Revocada con huella", "revocada", 3));
        await EjecutarAsync(cadena, PcConHuella("Con las dos", "activa", 4, clave: true));
        var pendiente = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcConHuella("Pendiente con huella", "pendiente", 5, proteccion: null)));
        var sinNada = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcAnterior("Activa sin nada", "activa").Replace(Clave, "NULL", StringComparison.Ordinal)));

        Assert.Contains("ck_syn_dispositivo_clave", pendiente.Message, StringComparison.Ordinal);
        Assert.Contains("ck_syn_dispositivo_clave", sinNada.Message, StringComparison.Ordinal);
        Assert.Equal(["4"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo"));
        // El CHECK anterior sigue valiendo para el método anterior: una pendiente con clave no cumple.
        _ = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcAnterior("Pendiente con clave", "pendiente").Replace("NULL, NULL", Clave + ", UTC_TIMESTAMP(3)", StringComparison.Ordinal)));
    }

    // ---- integración 3: la huella es única entre las no revocadas ----

    [Fact(Timeout = 180_000)]
    public async Task AC_IT841_3_dos_PCs_no_revocadas_no_comparten_huella_pero_una_revocada_la_libera()
    {
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, PcConHuella("Primera", "activa", 9));

        var repetida = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcConHuella("Segunda", "activa", 9)));
        var suspendida = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcConHuella("Tercera", "suspendida", 9)));
        Assert.Equal(MySqlErrorCode.DuplicateKeyEntry, repetida.ErrorCode);
        Assert.Contains("uq_syn_dispositivo_huella_vigente", repetida.Message, StringComparison.Ordinal);
        Assert.Equal(MySqlErrorCode.DuplicateKeyEntry, suspendida.ErrorCode);
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo"));

        // Revocada la primera, la huella queda libre: la segunda entra, y las dos revocadas pueden compartirla.
        await EjecutarAsync(cadena, "UPDATE syn_dispositivo SET estado = 'revocada' WHERE nombre = 'Primera'");
        Assert.Equal(["1|NULL"], await Leer(cadena, "SELECT COUNT(*), IFNULL(HEX(MAX(huella_vigente)), 'NULL') FROM syn_dispositivo"));
        await EjecutarAsync(cadena, PcConHuella("Segunda", "activa", 9));
        await EjecutarAsync(cadena, PcConHuella("Cuarta", "revocada", 9));
        Assert.Equal(["3"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo WHERE huella = UNHEX(REPEAT('09', 32))"));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo WHERE huella_vigente = UNHEX(REPEAT('09', 32))"));

        // Y la que sigue vigente no admite una tercera con la misma huella.
        _ = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcConHuella("Quinta", "activa", 9)));
        // Dos PCs del método anterior (huella nula) conviven: nulo no compite con nulo.
        await EjecutarAsync(cadena, PcAnterior("Anterior 1", "activa"));
        await EjecutarAsync(cadena, PcAnterior("Anterior 2", "activa"));
    }

    // ---- integración 4: la protección ----

    [Fact(Timeout = 180_000)]
    public async Task AC_IT841_4_la_proteccion_solo_admite_tpm_software_o_archivo_y_exige_huella()
    {
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);

        await EjecutarAsync(cadena, PcConHuella("Tpm", "activa", 1, "tpm"));
        await EjecutarAsync(cadena, PcConHuella("Software", "activa", 2, "software"));
        await EjecutarAsync(cadena, PcConHuella("Archivo", "activa", 3, "archivo"));
        await EjecutarAsync(cadena, PcConHuella("Sin proteccion", "activa", 4, proteccion: null));
        var otra = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, PcConHuella("Otra", "activa", 5, "hardware")));
        var sinHuella = await Assert.ThrowsAsync<MySqlException>(() =>
            EjecutarAsync(cadena, PcAnterior("Proteccion sin huella", "activa").Replace("estado, clave_publica", "estado, proteccion, clave_publica", StringComparison.Ordinal).Replace("'activa', ", "'activa', 'tpm', ", StringComparison.Ordinal)));

        Assert.Contains("ck_syn_dispositivo_proteccion", otra.Message, StringComparison.Ordinal);
        Assert.Contains("ck_syn_dispositivo_proteccion_con_huella", sinHuella.Message, StringComparison.Ordinal);
        Assert.Equal(["4"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo"));
    }

    // ---- integración 5: la bitácora ----

    private static OrigenDelCambio Origen => OrigenDelCambio.Servidor;

    private static readonly DescripcionDePc Descripcion = new("equipo", "Edge 140", "Windows");

    private static HuellaDeEquipo Huella(byte relleno) => HuellaDeEquipo.Crear(Enumerable.Repeat(relleno, HuellaDeEquipo.Longitud).ToArray())!;

    private static string Base64(byte relleno) => Convert.ToBase64String(Enumerable.Repeat(relleno, HuellaDeEquipo.Longitud).ToArray());

    private static Task<Resultado> EnOperacionAsync(EscenarioDeSesion e, Func<IRepositorioDispositivos, Task> trabajo) =>
        e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                await trabajo(s.GetRequiredService<IRepositorioDispositivos>());
                return Resultado.Correcto();
            },
            CancellationToken.None));

    /// <summary>Lo que la bitácora de la PC guarda de su último registro: acción, huella y protección anteriores y nuevas.</summary>
    private static Task<string> UltimaBitacoraAsync(EscenarioDeSesion e, Guid pcId) => e.ConsultarEscalarAsync<string>(
        "SELECT CONCAT_WS('|', accion, IFNULL(NULLIF(JSON_UNQUOTE(JSON_EXTRACT(valores_anteriores, '$.huella')), 'null'), '-'), IFNULL(NULLIF(JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.huella')), 'null'), '-'), "
        + "IFNULL(NULLIF(JSON_UNQUOTE(JSON_EXTRACT(valores_anteriores, '$.proteccion')), 'null'), '-'), IFNULL(NULLIF(JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.proteccion')), 'null'), '-')) "
        + $"FROM core_bitacora WHERE entidad = 'pc' AND entidad_id = UUID_TO_BIN('{pcId}') ORDER BY creado_en DESC, id DESC LIMIT 1");

    [Fact(Timeout = 180_000)]
    public async Task AC_IT841_5_la_bitacora_registra_la_huella_anterior_y_la_accion_autorizar_de_nuevo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = Guid.CreateVersion7();
        _ = await EnOperacionAsync(e, async r =>
        {
            var pc = Dispositivo.Registrar(id, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "Caja 1", "caja", DateTimeOffset.UtcNow, Origen).Valor;
            await r.AgregarAsync(pc, CancellationToken.None);
        });
        Assert.StartsWith("alta|", await UltimaBitacoraAsync(e, id), StringComparison.Ordinal);

        // pendiente → activa con huella: «activar», sin huella anterior.
        _ = await EnOperacionAsync(e, async r =>
        {
            var pc = (await r.BuscarPorIdParaModificarAsync(id, CancellationToken.None))!;
            Assert.True(pc.AutorizarConHuella(Huella(1), ProteccionDeLlave.Tpm, Descripcion, DateTimeOffset.UtcNow, Origen).EsCorrecto);
            await r.GuardarAsync(CancellationToken.None);
        });
        Assert.Equal($"activar|-|{Base64(1)}|-|tpm", await UltimaBitacoraAsync(e, id));

        // activa → activa con otra huella: «autorizar_de_nuevo» y la huella anterior queda en la bitácora.
        _ = await EnOperacionAsync(e, async r =>
        {
            var pc = (await r.BuscarPorIdParaModificarAsync(id, CancellationToken.None))!;
            Assert.True(pc.AutorizarConHuella(Huella(2), ProteccionDeLlave.Software, Descripcion, DateTimeOffset.UtcNow, Origen).EsCorrecto);
            await r.GuardarAsync(CancellationToken.None);
        });
        Assert.Equal($"autorizar_de_nuevo|{Base64(1)}|{Base64(2)}|tpm|software", await UltimaBitacoraAsync(e, id));
        Assert.Equal(Base64(2), await e.ConsultarEscalarAsync<string>($"SELECT TO_BASE64(huella) FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')"));

        // revocada → activa: «autorizar_de_nuevo» (no «reactivar», que es de la suspendida) con la huella de antes.
        _ = await EnOperacionAsync(e, async r =>
        {
            var pc = (await r.BuscarPorIdParaModificarAsync(id, CancellationToken.None))!;
            Assert.True(pc.Revocar(DateTimeOffset.UtcNow, Origen).EsCorrecto);
            await r.GuardarAsync(CancellationToken.None);
        });
        Assert.StartsWith("revocar|", await UltimaBitacoraAsync(e, id), StringComparison.Ordinal);
        _ = await EnOperacionAsync(e, async r =>
        {
            var pc = (await r.BuscarPorIdParaModificarAsync(id, CancellationToken.None))!;
            Assert.True(pc.AutorizarConHuella(Huella(3), ProteccionDeLlave.Tpm, Descripcion, DateTimeOffset.UtcNow, Origen).EsCorrecto);
            await r.GuardarAsync(CancellationToken.None);
        });
        Assert.Equal($"autorizar_de_nuevo|{Base64(2)}|{Base64(3)}|software|tpm", await UltimaBitacoraAsync(e, id));
        Assert.Equal(["activa"], await Leer(e.Cadena, $"SELECT estado FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')"));

        // La clave pública sigue fuera de la bitácora (DEC-315, P3): ningún registro de la PC la menciona.
        Assert.Equal(0, await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND entidad_id = UUID_TO_BIN('{id}') AND (valores_nuevos LIKE '%clavePublica%' OR valores_anteriores LIKE '%clavePublica%')"));
    }

    // ---- integración 6: la reversa ----

    private static async Task<(List<string> Columnas, List<string> Indices, List<string> Checks, List<string> Restricciones, List<string> Tablas)> EsquemaAsync(string cadena) =>
    (
        await Leer(cadena, "SELECT column_name, ordinal_position, column_type, is_nullable, IFNULL(column_default, 'NULL'), extra, IFNULL(collation_name, ''), IFNULL(generation_expression, '') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' ORDER BY ordinal_position"),
        await Leer(cadena, "SELECT index_name, seq_in_index, IFNULL(column_name, ''), non_unique, IFNULL(expression, ''), index_type FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' ORDER BY index_name, seq_in_index"),
        await Leer(cadena, "SELECT cc.constraint_name, cc.check_clause FROM information_schema.check_constraints cc JOIN information_schema.table_constraints tc ON tc.constraint_schema = cc.constraint_schema AND tc.constraint_name = cc.constraint_name WHERE tc.table_schema = DATABASE() AND tc.table_name = 'syn_dispositivo' ORDER BY cc.constraint_name"),
        await Leer(cadena, "SELECT constraint_name, constraint_type FROM information_schema.table_constraints WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' ORDER BY constraint_name"),
        await Leer(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name <> 'syn_dispositivo_huella_respaldo' ORDER BY table_name"));

    private static void AfirmarIgual(
        (List<string> Columnas, List<string> Indices, List<string> Checks, List<string> Restricciones, List<string> Tablas) esperado,
        (List<string> Columnas, List<string> Indices, List<string> Checks, List<string> Restricciones, List<string> Tablas) real)
    {
        Assert.Equal(esperado.Columnas, real.Columnas);
        Assert.Equal(esperado.Indices, real.Indices);
        Assert.Equal(esperado.Checks, real.Checks);
        Assert.Equal(esperado.Restricciones, real.Restricciones);
        Assert.Equal(esperado.Tablas, real.Tablas);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT841_6_la_reversa_se_niega_con_una_PC_solo_huella_activa_y_sin_ella_deja_el_esquema_de_syn_0027()
    {
        var referencia = await BaseHastaSyn0027Async();
        var esquemaDe0027 = await EsquemaAsync(referencia);

        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        foreach (var estado in new[] { "pendiente", "activa", "suspendida", "revocada" })
        {
            await EjecutarAsync(cadena, PcAnterior("Caja " + estado, estado));
        }

        await EjecutarAsync(cadena, PcConHuella("Con las dos", "activa", 6, "tpm", clave: true));
        await EjecutarAsync(cadena, PcConHuella("Solo huella", "activa", 7, "software"));
        var esquemaCon0028 = await EsquemaAsync(cadena);
        var filasAntes = await FilasAnterioresAsync(cadena);
        Assert.NotEqual(esquemaDe0027.Columnas, esquemaCon0028.Columnas);

        // Con una PC solo-huella activa se niega y no cambia nada.
        var negada = await Assert.ThrowsAsync<MySqlException>(() => ReversaAsync(cadena));
        Assert.Contains("Reversa de syn/0028 negada", negada.Message, StringComparison.Ordinal);
        AfirmarIgual(esquemaCon0028, await EsquemaAsync(cadena));
        Assert.Equal(filasAntes, await FilasAnterioresAsync(cadena));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 28"));
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo_huella_respaldo'"));
        Assert.Equal(["2"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo WHERE huella IS NOT NULL"));

        // Revocadas esas PCs (revocar no borra datos), la reversa corre y deja el esquema de syn/0027.
        await EjecutarAsync(cadena, "UPDATE syn_dispositivo SET estado = 'revocada' WHERE nombre IN ('Solo huella', 'Con las dos')");
        var filasDeLaPrueba = await FilasAnterioresAsync(cadena);
        await ReversaAsync(cadena);

        var despues = await EsquemaAsync(cadena);
        AfirmarIgual(esquemaDe0027, despues);
        Assert.Equal(filasDeLaPrueba, await FilasAnterioresAsync(cadena)); // conserva todas las filas
        Assert.Equal(["2|2|tpm,software"], await Leer(cadena, "SELECT COUNT(*), COUNT(DISTINCT huella), GROUP_CONCAT(proteccion ORDER BY proteccion DESC) FROM syn_dispositivo_huella_respaldo"));
        Assert.Equal(["06|tpm", "07|software"], await Leer(cadena, "SELECT LEFT(HEX(huella), 2), proteccion FROM syn_dispositivo_huella_respaldo ORDER BY huella"));
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 28"));
        Assert.Equal(["27"], await Leer(cadena, "SELECT MAX(orden) FROM syn_migracion"));

        // La versión anterior arranca (el ejecutor no se detiene) y la nueva vuelve a aplicar 0028.
        var carpeta = RutaHastaSyn0027();
        try
        {
            Assert.Empty(await new EjecutorMigraciones(cadena, carpeta, new RelojSistema()).EjecutarAsync(Modulos));
        }
        finally
        {
            Directory.Delete(carpeta, true);
        }

        Assert.Equal(["syn:0028"], await MigrarHastaSynAsync(cadena, "0028"));
        AfirmarIgual(esquemaCon0028, await EsquemaAsync(cadena));
        Assert.Equal(filasDeLaPrueba, await FilasAnterioresAsync(cadena));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT841_6_la_reversa_tambien_se_niega_con_una_PC_solo_huella_suspendida_y_se_puede_repetir()
    {
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, PcConHuella("Suspendida", "suspendida", 8));

        _ = await Assert.ThrowsAsync<MySqlException>(() => ReversaAsync(cadena));
        _ = await Assert.ThrowsAsync<MySqlException>(() => ReversaAsync(cadena)); // el procedimiento temporal que quedó no estorba al segundo intento
        Assert.Equal(["1|1"], await Leer(cadena, "SELECT COUNT(*), SUM(huella IS NOT NULL) FROM syn_dispositivo"));

        await EjecutarAsync(cadena, "UPDATE syn_dispositivo SET estado = 'revocada'");
        await ReversaAsync(cadena);
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema = DATABASE() AND routine_name = 'syn_reversa_0028_temporal'"));
    }

    // ---- IT-841b: la reversa endurecida ----

    [Fact(Timeout = 240_000)]
    public async Task AC_IT841b_1_la_reversa_se_niega_con_una_PC_activa_o_suspendida_con_huella_y_con_clave()
    {
        foreach (var estado in new[] { "activa", "suspendida" })
        {
            var cadena = await BaseMigradaAsync();
            await SembrarCoreAsync(cadena);
            await EjecutarAsync(cadena, PcConHuella("Con las dos", estado, 6, "tpm", clave: true));
            var esquema = await EsquemaAsync(cadena);

            var negada = await Assert.ThrowsAsync<MySqlException>(() => ReversaAsync(cadena));

            Assert.Contains("Reversa de syn/0028 negada", negada.Message, StringComparison.Ordinal);
            AfirmarIgual(esquema, await EsquemaAsync(cadena));
            Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 28"));

            await EjecutarAsync(cadena, "UPDATE syn_dispositivo SET estado = 'revocada'");
            await ReversaAsync(cadena);
            Assert.Equal(["27"], await Leer(cadena, "SELECT MAX(orden) FROM syn_migracion"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT841b_2_la_reversa_se_repite_tras_un_corte_a_la_mitad()
    {
        var referencia = await BaseHastaSyn0027Async();
        var esquemaDe0027 = await EsquemaAsync(referencia);
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, PcConHuella("Revocada", "revocada", 6, "tpm", clave: true));
        await EjecutarAsync(cadena, PcAnterior("Caja activa", "activa"));

        // El corte: el respaldo, los CHECK nuevos, el indice y la columna generada ya se quitaron; el resto no.
        await EjecutarAsync(cadena, "CREATE TABLE syn_dispositivo_huella_respaldo (id BINARY(16) NOT NULL, huella BINARY(32) NOT NULL, proteccion VARCHAR(10) NULL, copiado_en DATETIME(3) NOT NULL, PRIMARY KEY (id))");
        await EjecutarAsync(cadena, "INSERT INTO syn_dispositivo_huella_respaldo SELECT id, huella, proteccion, UTC_TIMESTAMP(3) FROM syn_dispositivo WHERE huella IS NOT NULL");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion_con_huella");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP INDEX uq_syn_dispositivo_huella_vigente");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP COLUMN huella_vigente");

        await ReversaAsync(cadena);

        AfirmarIgual(esquemaDe0027, await EsquemaAsync(cadena));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo_huella_respaldo"));
        Assert.Equal(["27"], await Leer(cadena, "SELECT MAX(orden) FROM syn_migracion"));

        // Y una vez terminada, repetirla no falla ni cambia nada.
        await ReversaAsync(cadena);
        AfirmarIgual(esquemaDe0027, await EsquemaAsync(cadena));
        Assert.Equal(["1"], await Leer(cadena, "SELECT COUNT(*) FROM syn_dispositivo_huella_respaldo"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT841b_3_la_reversa_no_duplica_filas_en_el_respaldo_al_repetirse_con_syn_0028_de_por_medio()
    {
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, PcConHuella("Revocada", "revocada", 6, "tpm"));

        await ReversaAsync(cadena);
        Assert.Equal(["syn:0028"], await MigrarHastaSynAsync(cadena, "0028"));
        await EjecutarAsync(cadena, "UPDATE syn_dispositivo SET huella = UNHEX(REPEAT('07', 32)), proteccion = 'software'");
        await ReversaAsync(cadena);

        Assert.Equal(["1|07|software"], await Leer(cadena, "SELECT COUNT(*), LEFT(HEX(MAX(huella)), 2), MAX(proteccion) FROM syn_dispositivo_huella_respaldo"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT841b_4_la_reversa_se_repite_si_el_corte_cae_justo_despues_de_quitar_proteccion()
    {
        var referencia = await BaseHastaSyn0027Async();
        var esquemaDe0027 = await EsquemaAsync(referencia);
        var cadena = await BaseMigradaAsync();
        await SembrarCoreAsync(cadena);
        await EjecutarAsync(cadena, PcConHuella("Revocada", "revocada", 6, "tpm", clave: true));
        await EjecutarAsync(cadena, PcAnterior("Caja activa", "activa"));
        var filas = await FilasAnterioresAsync(cadena);

        // El corte: ya se copio el respaldo y se quitaron los CHECK, el indice, huella_vigente y proteccion; falta quitar huella.
        await EjecutarAsync(cadena, "CREATE TABLE syn_dispositivo_huella_respaldo (id BINARY(16) NOT NULL, huella BINARY(32) NOT NULL, proteccion VARCHAR(10) NULL, copiado_en DATETIME(3) NOT NULL, PRIMARY KEY (id))");
        await EjecutarAsync(cadena, "INSERT INTO syn_dispositivo_huella_respaldo SELECT id, huella, proteccion, UTC_TIMESTAMP(3) FROM syn_dispositivo WHERE huella IS NOT NULL");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion_con_huella");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP CHECK ck_syn_dispositivo_proteccion");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP INDEX uq_syn_dispositivo_huella_vigente");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP COLUMN huella_vigente");
        await EjecutarAsync(cadena, "ALTER TABLE syn_dispositivo DROP COLUMN proteccion");

        await ReversaAsync(cadena);

        AfirmarIgual(esquemaDe0027, await EsquemaAsync(cadena));
        Assert.Equal(filas, await FilasAnterioresAsync(cadena));
        Assert.Equal(["1|06|tpm"], await Leer(cadena, "SELECT COUNT(*), LEFT(HEX(MAX(huella)), 2), MAX(proteccion) FROM syn_dispositivo_huella_respaldo"));
        Assert.Equal(["27"], await Leer(cadena, "SELECT MAX(orden) FROM syn_migracion"));
    }
}
