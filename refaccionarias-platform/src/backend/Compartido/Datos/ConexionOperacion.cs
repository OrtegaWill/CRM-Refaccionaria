using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using MySqlConnector;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// Implementación de <see cref="IConexionOperacion"/> sobre MySqlConnector. Se registra con vida de alcance
/// (una por petición u operación). La conexión se abre al iniciar la transacción o cuando un contexto la necesita.
/// Nivel de aislamiento: lectura confirmada (<c>modelo-fisico.md</c> §7).
/// </summary>
public sealed class ConexionOperacion : IConexionOperacion
{
    private static readonly ConditionalWeakTable<DbConnection, ConexionOperacion> PorConexion = [];

    private readonly MySqlConnection _conexion;
    private DbTransaction? _transaccion;

    /// <summary>
    /// La cadena debe venir ya normalizada por <c>CadenaConexionPlataforma.Normalizar</c>. Se le agregan las dos opciones
    /// que el proveedor del ORM exige a toda conexión que se le entrega (<c>AllowUserVariables=True</c> y
    /// <c>UseAffectedRows=False</c>): si faltan, el proveedor intenta cambiarlas y falla porque la conexión ya está abierta.
    /// </summary>
    public ConexionOperacion(string cadenaNormalizada)
    {
        var constructor = new MySqlConnectionStringBuilder(cadenaNormalizada)
        {
            AllowUserVariables = true,
            UseAffectedRows = false,
        };
        _conexion = new MySqlConnection(constructor.ConnectionString);
        PorConexion.Add(_conexion, this);
    }

    public DbConnection Conexion => _conexion;

    public DbTransaction? Transaccion => _transaccion;

    public ContextoDeAuditoria Auditoria { get; } = new();

    /// <summary>
    /// La operación dueña de una conexión, o nulo si la conexión no es de una operación. Lo usan los
    /// interceptores de los contextos de los módulos, que no guardan estado propio.
    /// </summary>
    public static IConexionOperacion? De(DbConnection? conexion) =>
        conexion is not null && PorConexion.TryGetValue(conexion, out var operacion) ? operacion : null;

    public async Task<TResultado> EjecutarAsync<TResultado>(Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion)
        where TResultado : Resultado
    {
        ArgumentNullException.ThrowIfNull(trabajo);
        if (_transaccion is not null)
        {
            return await trabajo(cancelacion);
        }

        if (_conexion.State != ConnectionState.Open)
        {
            await _conexion.OpenAsync(cancelacion);
        }

        var transaccion = await _conexion.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancelacion);
        _transaccion = transaccion;
        try
        {
            var resultado = await trabajo(cancelacion);
            if (resultado.EsCorrecto)
            {
                await transaccion.CommitAsync(cancelacion);
            }
            else
            {
                await transaccion.RollbackAsync(CancellationToken.None);
            }

            return resultado;
        }
        catch
        {
            await RevertirSinLanzarAsync(transaccion);
            throw;
        }
        finally
        {
            _transaccion = null;
            await transaccion.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_transaccion is not null)
        {
            await RevertirSinLanzarAsync(_transaccion);
            await _transaccion.DisposeAsync();
            _transaccion = null;
        }

        await _conexion.DisposeAsync();
    }

    /// <summary>Si la conexión murió, la base ya revirtió; una excepción aquí taparía la que detuvo la operación.</summary>
    private static async Task RevertirSinLanzarAsync(DbTransaction transaccion)
    {
        try
        {
            await transaccion.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is MySqlException or InvalidOperationException or ObjectDisposedException)
        {
            // Se ignora a propósito (ver el resumen del método).
        }
    }
}
