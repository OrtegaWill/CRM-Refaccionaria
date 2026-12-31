using System.Globalization;
using MySqlConnector;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Compartido.Migraciones;

/// <summary>
/// Reintentos acotados al conectar con MySQL al arrancar (DEC-063, ADR-014 D5): el servidor espera a que la base responda en
/// lugar de abortar a la primera. Son <see cref="Intentos"/> intentos en total, con <see cref="Espera"/> entre uno y otro; si el
/// último falla, la excepción original sube y el servidor no arranca. Solo se reintentan los fallos de conexión que MySqlConnector
/// reconoce como transitorios (base caída o que aún arranca): una contraseña mala o una base que no existe fallan al instante.
/// </summary>
public sealed class ReintentosDeConexion(int intentos, TimeSpan espera, Func<TimeSpan, CancellationToken, Task>? esperar = null)
{
    public const int IntentosPorOmision = 10;

    public static readonly TimeSpan EsperaPorOmision = TimeSpan.FromSeconds(3);

    public int Intentos { get; } = Math.Max(1, intentos);

    public TimeSpan Espera { get; } = espera;

    /// <summary>Quien espera entre intentos; las pruebas lo cambian para no esperar de verdad.</summary>
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar = esperar ?? Task.Delay;

    /// <summary>Abre una conexión, reintentando mientras la base no responda. Devuelve la conexión abierta.</summary>
    public async Task<MySqlConnection> AbrirAsync(string cadena, CancellationToken cancelacion)
    {
        for (var intento = 1; ; intento++)
        {
            var conexion = new MySqlConnection(cadena);
            try
            {
                await conexion.OpenAsync(cancelacion);
                return conexion;
            }
            catch (MySqlException ex) when (ex.IsTransient && intento < Intentos)
            {
                await conexion.DisposeAsync();
                await _esperar(Espera, cancelacion);
            }
            catch
            {
                await conexion.DisposeAsync();
                throw;
            }
        }
    }
}

/// <summary>
/// Aplica los guiones de <c>{raiz}/{modulo}/NNNN_nombre.sql</c> en orden, módulo por módulo siguiendo el grafo
/// de dependencias, con una tabla de control por módulo (<c>{modulo}_migracion</c>). Solo hacia adelante.
/// Un guion ya aplicado que cambió, o que desapareció, detiene la ejecución (estrategia-migraciones §2).
/// Como DDL no es transaccional en MySQL, un guion que falla a medias no queda registrado: se corrige
/// restaurando el respaldo anterior a la actualización, no con migraciones inversas.
/// Un guion que agrega llaves foráneas declara sus relaciones y se comprueban antes de ejecutarlo (<see cref="ComprobacionDeHuerfanas"/>).
/// Un guion publicado que no se puede editar puede llevar un adjunto repetible: si está pendiente, corre el adjunto en su lugar y se anota el guion (IT-1305).
/// Sucursal y central aplican los mismos guiones, con la misma huella. Lo que cambia entre ambos lo decide el guion con <c>@modo_central</c> (1 en el central, 0 en la sucursal),
/// que se fija antes de cada guion; por omisión, sucursal (IT-1301).
/// </summary>
public sealed class EjecutorMigraciones(
    string cadenaConexion, string raizMigraciones, IReloj reloj, ReintentosDeConexion? reintentos = null, TimeSpan? tiempoDeComando = null,
    bool modoCentral = false)
{
    /// <summary>
    /// Tiempo máximo de cada guion (IT-1279). Los 30 segundos por omisión de MySqlConnector no alcanzan para la migración inicial en un disco lento (cada
    /// <c>CREATE TABLE</c> espera su escritura sincronizada): se medió en un servidor con ≈80 ms por escritura. Solo cubre el guion; no el candado ni la tabla de control.
    /// </summary>
    public static readonly TimeSpan TiempoDeComandoPorOmision = TimeSpan.FromSeconds(600);

    private readonly TimeSpan _tiempoDeComando = tiempoDeComando is { } t && t >= TimeSpan.FromSeconds(1) ? t : TiempoDeComandoPorOmision;

    private readonly ReintentosDeConexion _reintentos = reintentos ?? new ReintentosDeConexion(ReintentosDeConexion.IntentosPorOmision, ReintentosDeConexion.EsperaPorOmision);

    // La misma cadena normalizada que usan los contextos (ADR-014 D3): GuidFormat=Binary16, o excepción si pide otro formato.
    private readonly string _cadena = CadenaConexionPlataforma.Normalizar(cadenaConexion);

    // Solo para aplicar guiones (IT-1301): los que se pueden repetir usan variables de sesión (SET @x, PREPARE), que sin esto MySqlConnector toma por parámetros sin definir.
    private string CadenaParaAplicar => new MySqlConnectionStringBuilder(_cadena) { AllowUserVariables = true }.ConnectionString;

    /// <summary>Formato de identificador con el que el ejecutor se conecta; siempre <c>Binary16</c> (ADR-014 D3).</summary>
    public MySqlGuidFormat FormatoDeIdentificador => new MySqlConnectionStringBuilder(_cadena).GuidFormat;

    private const string PrefijoCandado = "plataforma_migraciones";
    private const int EsperaCandadoSegundos = 60;
    private const int TopeNombreCandado = 64; // GET_LOCK admite 64 caracteres como máximo.

    /// <summary>
    /// Nombre del candado de esta base (IT-895): <c>plataforma_migraciones:&lt;base&gt;</c>. GET_LOCK es del servidor MySQL, no de la
    /// base; con el nombre fijo, todas las bases de un mismo servidor hacían cola entre sí. Si excede 64 caracteres se acorta con un hash.
    /// </summary>
    public static string NombreDelCandado(string baseDeDatos)
    {
        // MySQL no distingue mayúsculas en el nombre de la base (según el sistema): una sola forma, un solo candado.
        baseDeDatos = baseDeDatos.ToLowerInvariant();
        var nombre = $"{PrefijoCandado}:{baseDeDatos}";
        if (nombre.Length <= TopeNombreCandado)
        {
            return nombre;
        }

        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(baseDeDatos)))[..16];
        return $"{PrefijoCandado}:{baseDeDatos[..(TopeNombreCandado - PrefijoCandado.Length - 1 - 1 - hash.Length)]}~{hash}";
    }

    private string Candado => NombreDelCandado(new MySqlConnectionStringBuilder(_cadena).Database);

    /// <summary>Devuelve los guiones aplicados en esta ejecución, con la forma <c>modulo:NNNN</c>.</summary>
    public async Task<IReadOnlyList<string>> EjecutarAsync(IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion = default)
    {
        var orden = ValidadorModulos.Validar(modulos);
        var aplicadas = new List<string>();

        await using var conexion = await _reintentos.AbrirAsync(CadenaParaAplicar, cancelacion);
        await TomarCandadoAsync(conexion, Candado, cancelacion);
        try
        {
            foreach (var modulo in orden)
            {
                await CrearTablaControlAsync(conexion, modulo.Codigo, cancelacion);
                var guiones = LectorGuiones.Leer(Path.Combine(raizMigraciones, modulo.Codigo));
                var previas = await LeerAplicadasAsync(conexion, modulo.Codigo, cancelacion);
                var pendientes = Comparar(modulo.Codigo, guiones, previas);
                ComprobarAdjuntos(modulo.Codigo, pendientes);

                foreach (var guion in pendientes)
                {
                    await AplicarAsync(conexion, modulo.Codigo, guion, cancelacion);
                    aplicadas.Add($"{modulo.Codigo}:{guion.Orden:D4}");
                }
            }
        }
        finally
        {
            await LiberarCandadoAsync(conexion, Candado);
        }

        return aplicadas;
    }

    /// <summary>
    /// Modo «solo verificar» (ADR-014 D5): comprueba que cada guion de cada módulo esté aplicado y con la misma huella, sin tocar
    /// la base (no crea tablas de control ni toma el candado). Si falta alguno, o uno aplicado cambió, lanza la excepción que dice
    /// cuál. Si la base no responde se aplican los reintentos acotados.
    /// </summary>
    public async Task VerificarAsync(IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion = default)
    {
        var orden = ValidadorModulos.Validar(modulos);
        var faltantes = new List<string>();

        await using var conexion = await _reintentos.AbrirAsync(_cadena, cancelacion);
        foreach (var modulo in orden)
        {
            var guiones = LectorGuiones.Leer(Path.Combine(raizMigraciones, modulo.Codigo));
            var previas = await LeerAplicadasSiExisteAsync(conexion, modulo.Codigo, cancelacion);
            faltantes.AddRange(Comparar(modulo.Codigo, guiones, previas).Select(g => $"{modulo.Codigo}:{g.Orden:D4}"));
        }

        if (faltantes.Count > 0)
        {
            throw new MigracionInvalidaException(
                $"La base no tiene aplicadas todas las migraciones y este servidor solo verifica (ADR-014 D5). Faltan: {string.Join(", ", faltantes)}. Aplíquelas antes de arrancar.");
        }
    }

    private static async Task<List<(int Orden, string Nombre, string Huella)>> LeerAplicadasSiExisteAsync(
        MySqlConnection conexion, string modulo, CancellationToken cancelacion)
    {
        try
        {
            return await LeerAplicadasAsync(conexion, modulo, cancelacion);
        }
        // Con la cuenta de operar (IT-055), una tabla de control que no existe se ve como «negada» (MySQL no revela la existencia de lo que no se puede leer), y las que existen siempre se le conceden.
        catch (MySqlException ex) when (ex.ErrorCode is MySqlErrorCode.NoSuchTable or MySqlErrorCode.TableAccessDenied)
        {
            return [];
        }
    }

    private static async Task TomarCandadoAsync(MySqlConnection conexion, string nombre, CancellationToken cancelacion)
    {
        // El tiempo del comando debe superar la espera del candado; si no, sale «Command Timeout» en vez del mensaje de abajo.
        await using var comando = new MySqlCommand("SELECT GET_LOCK(@nombre, @espera)", conexion) { CommandTimeout = EsperaCandadoSegundos + 10 };
        comando.Parameters.AddWithValue("@nombre", nombre);
        comando.Parameters.AddWithValue("@espera", EsperaCandadoSegundos);
        if (Convert.ToInt32(await comando.ExecuteScalarAsync(cancelacion), CultureInfo.InvariantCulture) != 1)
        {
            throw new MigracionInvalidaException("Otra instancia está aplicando migraciones; no se pudo obtener el candado.");
        }
    }

    /// <summary>
    /// Libera el candado sin lanzar nunca: si la conexión murió, el candado ya se perdió con ella, y una excepción
    /// aquí taparía la que realmente detuvo las migraciones.
    /// </summary>
    private static async Task LiberarCandadoAsync(MySqlConnection conexion, string nombre)
    {
        try
        {
            await using var liberar = new MySqlCommand("SELECT RELEASE_LOCK(@nombre)", conexion);
            liberar.Parameters.AddWithValue("@nombre", nombre);
            await liberar.ExecuteScalarAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is MySqlException or InvalidOperationException or IOException or ObjectDisposedException)
        {
            // Se ignora a propósito (ver el resumen del método).
        }
    }

    private static async Task CrearTablaControlAsync(MySqlConnection conexion, string modulo, CancellationToken cancelacion)
    {
        var sql = $"""
            CREATE TABLE IF NOT EXISTS `{modulo}_migracion` (
              orden INT NOT NULL,
              nombre VARCHAR(200) NOT NULL,
              huella CHAR(64) NOT NULL,
              aplicada_en DATETIME(6) NOT NULL,
              PRIMARY KEY (orden)
            ) ENGINE=InnoDB
            """;
        await using var comando = new MySqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(cancelacion);
    }

    private static async Task<List<(int Orden, string Nombre, string Huella)>> LeerAplicadasAsync(
        MySqlConnection conexion, string modulo, CancellationToken cancelacion)
    {
        await using var comando = new MySqlCommand($"SELECT orden, nombre, huella FROM `{modulo}_migracion` ORDER BY orden", conexion);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        var filas = new List<(int, string, string)>();
        while (await lector.ReadAsync(cancelacion))
        {
            filas.Add((lector.GetInt32(0), lector.GetString(1), lector.GetString(2)));
        }

        return filas;
    }

    private static List<GuionMigracion> Comparar(
        string modulo, IReadOnlyList<GuionMigracion> guiones, List<(int Orden, string Nombre, string Huella)> previas)
    {
        foreach (var previa in previas)
        {
            var guion = guiones.FirstOrDefault(g => g.Orden == previa.Orden)
                ?? throw new MigracionModificadaException(
                    $"Módulo '{modulo}': el guion {previa.Orden:D4}_{previa.Nombre}.sql ya se aplicó y ya no está en la carpeta.");
            if (guion.Huella != previa.Huella || guion.Nombre != previa.Nombre)
            {
                throw new MigracionModificadaException(
                    $"Módulo '{modulo}': el guion {guion.Archivo} ya se aplicó y fue modificado. Un error se corrige con otra migración.");
            }
        }

        var mayor = previas.Count == 0 ? 0 : previas.Max(p => p.Orden);
        var pendientes = guiones.Where(g => previas.All(p => p.Orden != g.Orden)).ToList();
        var tarde = pendientes.FirstOrDefault(g => g.Orden < mayor);
        if (tarde is not null)
        {
            throw new MigracionInvalidaException(
                $"Módulo '{modulo}': el guion {tarde.Archivo} es nuevo pero su número es menor que el de uno ya aplicado ({mayor:D4}).");
        }

        return pendientes;
    }

    /// <summary>Un adjunto escrito para otra versión del guion detiene la migración antes de aplicar cualquiera de los pendientes del módulo.</summary>
    private static void ComprobarAdjuntos(string modulo, List<GuionMigracion> pendientes)
    {
        var ajeno = pendientes.FirstOrDefault(g => g.Repetible is { } r && r.HuellaSustituida != g.Huella);
        if (ajeno is not null)
        {
            throw new MigracionInvalidaException(
                $"Módulo '{modulo}': el adjunto {ajeno.Repetible!.Archivo} se escribió para otro contenido de {ajeno.Archivo}: la huella que declara no es la del guion.");
        }
    }

    private async Task AplicarAsync(MySqlConnection conexion, string modulo, GuionMigracion guion, CancellationToken cancelacion)
    {
        // Con adjunto se comprueba y se ejecuta su contenido, pero los mensajes y la fila de control llevan el archivo y la huella del guion original.
        guion = guion.Repetible is { } repetible ? guion with { Contenido = repetible.Contenido } : guion;
        await ComprobacionDeHuerfanas.ComprobarAsync(conexion, modulo, guion, modoCentral, _tiempoDeComando, cancelacion);
        await using (var modo = new MySqlCommand($"SET @modo_central = {(modoCentral ? 1 : 0)}", conexion))
        {
            await modo.ExecuteNonQueryAsync(cancelacion);
        }

        // Si corre el adjunto, el error lo dice: lo que hay que revisar no es el .sql.
        var fallo = $"Módulo '{modulo}': falló el guion {guion.Archivo}"
            + (guion.Repetible is { } adjunto ? $", en cuyo lugar se ejecutó su adjunto {adjunto.Archivo}" : string.Empty);
        try
        {
            // MySqlConnector envía varias sentencias separadas por ';' en un mismo comando.
            // No se admiten guiones con DELIMITER (rutinas almacenadas): el expediente no los pide.
            await using var guionSql = new MySqlCommand(guion.Contenido, conexion) { CommandTimeout = (int)Math.Ceiling(_tiempoDeComando.TotalSeconds) };
            await guionSql.ExecuteNonQueryAsync(cancelacion);
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.CommandTimeoutExpired)
        {
            // El tiempo se agotó, no el SQL: casi siempre es un disco o un servidor MySQL lentos. El guion pudo dejar tablas a medias (el DDL de MySQL no se deshace).
            throw new MigracionInvalidaException(
                $"{fallo}: se agotó el tiempo de comando ({(int)_tiempoDeComando.TotalSeconds} s). El disco o el servidor MySQL están lentos; "
                + "el guion pudo dejar tablas a medias.");
        }
        catch (MySqlException ex)
        {
            throw new MigracionInvalidaException($"{fallo}: {ex.Message}");
        }

        await using var registro = new MySqlCommand(
            $"INSERT INTO `{modulo}_migracion` (orden, nombre, huella, aplicada_en) VALUES (@orden, @nombre, @huella, @en)", conexion);
        registro.Parameters.AddWithValue("@orden", guion.Orden);
        registro.Parameters.AddWithValue("@nombre", guion.Nombre);
        registro.Parameters.AddWithValue("@huella", guion.Huella);
        registro.Parameters.AddWithValue("@en", reloj.Ahora.UtcDateTime);
        await registro.ExecuteNonQueryAsync(cancelacion);
    }
}
