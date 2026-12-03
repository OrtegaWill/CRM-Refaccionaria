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
    private readonly List<IParticipanteDeOperacion> _participantes = [];
    private readonly Action? _limpiarEstado;
    private readonly IGeneradorIdentificador? _identificadores;
    private DbTransaction? _transaccion;
    private bool _confirmando;
    private ContextoDeAuditoria? _auditoriaAlEmpezar;

    /// <summary>
    /// La cadena debe venir ya normalizada por <c>CadenaConexionPlataforma.Normalizar</c>. Se le agregan las dos opciones
    /// que el proveedor del ORM exige a toda conexión que se le entrega (<c>AllowUserVariables=True</c> y
    /// <c>UseAffectedRows=False</c>): si faltan, el proveedor intenta cambiarlas y falla porque la conexión ya está abierta.
    /// </summary>
    /// <param name="cadenaNormalizada">La cadena de conexión, ya normalizada.</param>
    /// <param name="limpiarEstado">Limpia lo que el alcance de la operación guarda en memoria (los contextos de datos); se usa antes de repetir una operación revertida.</param>
    /// <param name="identificadores">De donde sale el <see cref="OperacionId"/> de cada transacción. Sin él (pruebas que arman la conexión a mano) se usa un UUID v7 propio.</param>
    public ConexionOperacion(string cadenaNormalizada, Action? limpiarEstado = null, IGeneradorIdentificador? identificadores = null)
    {
        _limpiarEstado = limpiarEstado;
        _identificadores = identificadores;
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

    public Guid? OperacionId { get; private set; }

    public ContextoDeAuditoria Auditoria { get; } = new();

    public void Inscribir(IParticipanteDeOperacion participante)
    {
        ArgumentNullException.ThrowIfNull(participante);
        if (_transaccion is null)
        {
            throw new InvalidOperationException("Solo se deja trabajo para el final dentro de la transacción de la operación (ADR-014 D2).");
        }

        if (_confirmando)
        {
            throw new InvalidOperationException("La operación ya está confirmando y no admite más trabajo (SPEC-SYN-002 §13.1).");
        }

        if (!_participantes.Contains(participante))
        {
            _participantes.Add(participante);
        }
    }

    /// <summary>
    /// La operación dueña de una conexión, o nulo si la conexión no es de una operación. Lo usan los
    /// interceptores de los contextos de los módulos, que no guardan estado propio.
    /// </summary>
    public static IConexionOperacion? De(DbConnection? conexion) =>
        conexion is not null && PorConexion.TryGetValue(conexion, out var operacion) ? operacion : null;

    public void PrepararReintento()
    {
        if (_transaccion is not null)
        {
            throw new InvalidOperationException("Una operación solo se repite completa: no se prepara un reintento con la transacción en curso (SPEC-SYN-002 §13.1).");
        }

        if (_auditoriaAlEmpezar is not null)
        {
            Auditoria.Restaurar(_auditoriaAlEmpezar);
        }

        _limpiarEstado?.Invoke();
    }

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
        OperacionId = _identificadores?.Nuevo() ?? Guid.CreateVersion7();
        _auditoriaAlEmpezar = Auditoria.Copiar();
        var confirmada = false;
        try
        {
            var resultado = await trabajo(cancelacion);
            if (resultado.EsCorrecto)
            {
                // Lo que se dejó para el final (los eventos de la bandeja de salida) se escribe aquí, cuando ya no falta ningún otro bloqueo: el contador de la
                // sucursal es siempre el último y nadie lo retiene mientras trabaja (SPEC-SYN-002 §13.1).
                _confirmando = true;
                foreach (var participante in _participantes)
                {
                    await participante.AntesDeConfirmarAsync(OperacionId.Value, cancelacion);
                }

                await transaccion.CommitAsync(cancelacion);
                confirmada = true;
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
            OperacionId = null;
            _confirmando = false;
            var participantes = _participantes.ToArray();
            _participantes.Clear();
            foreach (var participante in participantes)
            {
                participante.AlTerminar(confirmada);
            }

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
