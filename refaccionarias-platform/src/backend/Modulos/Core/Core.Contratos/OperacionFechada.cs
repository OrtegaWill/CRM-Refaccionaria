namespace Plataforma.Core.Contratos;

/// <summary>
/// Puerto con el que CORE pregunta a los módulos si una empresa ya tiene operación fechada con su zona horaria (SPEC-REP-001 §6.1: la zona decide en qué día cae
/// cada hecho, así que no cambia con operación hecha). CORE lo define y cada módulo con documentos fechados lo implementa; CORE no conoce a ninguno. Corre
/// dentro de la transacción que cambia la zona, después de bloquear la fila de la empresa: quien guarda un documento de la empresa toma un bloqueo compartido
/// sobre esa fila por su llave foránea, de modo que un documento simultáneo espera al cambio o el cambio espera al documento y lo ve.
/// </summary>
public interface IOperacionFechadaDeLaEmpresa
{
    /// <returns>Verdadero si el módulo tiene al menos un documento fechado de la empresa.</returns>
    Task<bool> TieneOperacionFechadaAsync(Guid empresaId, CancellationToken cancelacion);
}
