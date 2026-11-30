using System.Globalization;
using MySqlConnector;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Compartido.Migraciones;

/// <summary>
/// Aplica los guiones de <c>{raiz}/{modulo}/NNNN_nombre.sql</c> en orden, módulo por módulo siguiendo el grafo
/// de dependencias, con una tabla de control por módulo (<c>{modulo}_migracion</c>). Solo hacia adelante.
/// Un guion ya aplicado que cambió, o que desapareció, detiene la ejecución (estrategia-migraciones §2).
/// Como DDL no es transaccional en MySQL, un guion que falla a medias no queda registrado: se corrige
/// restaurando el respaldo anterior a la actualización, no con migraciones inversas.
/// </summary>
public sealed class EjecutorMigraciones(string cadenaConexion, string raizMigraciones, IReloj reloj)
{
    // La misma cadena normalizada que usan los contextos (ADR-014 D3): GuidFormat=Binary16, o excepción si pide otro formato.
    private readonly string _cadena = CadenaConexionPlataforma.Normalizar(cadenaConexion);

    /// <summary>Formato de identificador con el que el ejecutor se conecta; siempre <c>Binary16</c> (ADR-014 D3).</summary>
    public MySqlGuidFormat FormatoDeIdentificador => new MySqlConnectionStringBuilder(_cadena).GuidFormat;

    private const string NombreCandado = "plataforma_migraciones";
    private const int EsperaCandadoSegundos = 60;

    /// <summary>Devuelve los guiones aplicados en esta ejecución, con la forma <c>modulo:NNNN</c>.</summary>
    public async Task<IReadOnlyList<string>> EjecutarAsync(IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion = default)
    {
        var orden = ValidadorModulos.Validar(modulos);
        var aplicadas = new List<string>();

        await using var conexion = new MySqlConnection(_cadena);
        await conexion.OpenAsync(cancelacion);
        await TomarCandadoAsync(conexion, cancelacion);
        try
        {
            foreach (var modulo in orden)
            {
                await CrearTablaControlAsync(conexion, modulo.Codigo, cancelacion);
                var guiones = LectorGuiones.Leer(Path.Combine(raizMigraciones, modulo.Codigo));
                var previas = await LeerAplicadasAsync(conexion, modulo.Codigo, cancelacion);
                var pendientes = Comparar(modulo.Codigo, guiones, previas);

                foreach (var guion in pendientes)
                {
                    await AplicarAsync(conexion, modulo.Codigo, guion, cancelacion);
                    aplicadas.Add($"{modulo.Codigo}:{guion.Orden:D4}");
                }
            }
        }
        finally
        {
            await LiberarCandadoAsync(conexion);
        }

        return aplicadas;
    }

    private static async Task TomarCandadoAsync(MySqlConnection conexion, CancellationToken cancelacion)
    {
        await using var comando = new MySqlCommand("SELECT GET_LOCK(@nombre, @espera)", conexion);
        comando.Parameters.AddWithValue("@nombre", NombreCandado);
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
    private static async Task LiberarCandadoAsync(MySqlConnection conexion)
    {
        try
        {
            await using var liberar = new MySqlCommand("SELECT RELEASE_LOCK(@nombre)", conexion);
            liberar.Parameters.AddWithValue("@nombre", NombreCandado);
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

    private async Task AplicarAsync(MySqlConnection conexion, string modulo, GuionMigracion guion, CancellationToken cancelacion)
    {
        try
        {
            // MySqlConnector envía varias sentencias separadas por ';' en un mismo comando.
            // No se admiten guiones con DELIMITER (rutinas almacenadas): el expediente no los pide.
            await using var guionSql = new MySqlCommand(guion.Contenido, conexion);
            await guionSql.ExecuteNonQueryAsync(cancelacion);
        }
        catch (MySqlException ex)
        {
            throw new MigracionInvalidaException($"Módulo '{modulo}': falló el guion {guion.Archivo}: {ex.Message}");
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
