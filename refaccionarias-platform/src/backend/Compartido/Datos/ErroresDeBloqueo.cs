using MySqlConnector;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// Un bloqueo mutuo (1213) o una espera de bloqueo agotada (1205) de MySQL: la base ya revirtió la transacción y la operación completa puede repetirse. Quien es dueño de la
/// transacción la reintenta; quien solo participa en la de otro deja subir el error para que su dueño la reintente.
/// </summary>
public static class ErroresDeBloqueo
{
    public static bool Es(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return ex is MySqlException { ErrorCode: MySqlErrorCode.LockDeadlock or MySqlErrorCode.LockWaitTimeout }
            || ex.InnerException is MySqlException { ErrorCode: MySqlErrorCode.LockDeadlock or MySqlErrorCode.LockWaitTimeout };
    }
}
