using System.Data.Common;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// Una conexión de base y una transacción por operación (ADR-014 D2). Los contextos de datos de todos los módulos
/// que participan en la operación se montan sobre esta misma conexión y se unen a su transacción, de modo que las
/// escrituras de negocio, el evento y la clave de idempotencia se confirman juntos o no queda nada.
/// Esta pieza no conoce el ORM: solo ofrece la conexión y la transacción de ADO.NET.
/// </summary>
public interface IConexionOperacion : IAsyncDisposable
{
    /// <summary>La conexión de la operación, creada con la cadena normalizada (<c>GuidFormat=Binary16</c>).</summary>
    DbConnection Conexion { get; }

    /// <summary>Quién y desde dónde opera, para la bitácora automática. Lo llenan el canal y la sesión; lo lee el interceptor de bitácora.</summary>
    ContextoDeAuditoria Auditoria { get; }

    /// <summary>La transacción en curso, o nulo si la operación no está dentro de <see cref="EjecutarAsync{TResultado}"/>.</summary>
    DbTransaction? Transaccion { get; }

    /// <summary>
    /// Ejecuta <paramref name="trabajo"/> dentro de la transacción de la operación: la confirma si el resultado es correcto
    /// y la revierte si es un fallo o si el trabajo lanza una excepción (que se vuelve a lanzar). Si ya hay una transacción
    /// en curso, el trabajo se une a ella y quien la abrió decide: ningún módulo abre una transacción dentro de otra.
    /// </summary>
    Task<TResultado> EjecutarAsync<TResultado>(Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion)
        where TResultado : Resultado;
}
