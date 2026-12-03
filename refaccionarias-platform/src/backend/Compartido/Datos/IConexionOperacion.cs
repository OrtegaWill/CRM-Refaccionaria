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
    /// El identificador de la operación en curso: uno por transacción, igual para todo lo que se escribe en ella (los eventos lo llevan en <c>operacion_id</c>,
    /// SPEC-SYN-002 §13.1). Lo pone la operación, no el módulo. Nulo fuera de <see cref="EjecutarAsync{TResultado}"/>; una operación que se reintenta recibe otro.
    /// </summary>
    Guid? OperacionId { get; }

    /// <summary>
    /// Inscribe a quien tiene trabajo que hacer justo antes de confirmar (la bandeja de salida escribe ahí sus eventos). Solo dentro de la transacción y antes de que
    /// empiece a confirmar: fuera de ella, o cuando ya está confirmando, falla. Inscribir dos veces al mismo participante no lo repite.
    /// </summary>
    void Inscribir(IParticipanteDeOperacion participante);

    /// <summary>
    /// Deja la operación como estaba antes del intento que la base revirtió, para repetirla desde cero (<see cref="ReintentoDeOperacion"/>): limpia lo que los
    /// contextos de datos del alcance guardaron en memoria y devuelve todo el contexto de auditoría (quién, dónde, correlación y autorización) al que había al empezar ese intento. Solo fuera
    /// de una transacción.
    /// </summary>
    void PrepararReintento();

    /// <summary>
    /// Ejecuta <paramref name="trabajo"/> dentro de la transacción de la operación: la confirma si el resultado es correcto
    /// y la revierte si es un fallo o si el trabajo lanza una excepción (que se vuelve a lanzar). Si ya hay una transacción
    /// en curso, el trabajo se une a ella y quien la abrió decide: ningún módulo abre una transacción dentro de otra.
    /// </summary>
    Task<TResultado> EjecutarAsync<TResultado>(Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion)
        where TResultado : Resultado;
}

/// <summary>
/// Quien deja trabajo para el final de la operación (SPEC-SYN-002 §13.1). La operación llama a <see cref="AntesDeConfirmarAsync"/> una sola vez, dentro de la
/// transacción, cuando el trabajo terminó bien y justo antes de confirmar, en el orden en que se inscribieron; y a <see cref="AlTerminar"/> siempre, se haya
/// confirmado o revertido, para que suelte lo que acumuló.
/// </summary>
public interface IParticipanteDeOperacion
{
    Task AntesDeConfirmarAsync(Guid operacionId, CancellationToken cancelacion);

    void AlTerminar(bool confirmada);
}
