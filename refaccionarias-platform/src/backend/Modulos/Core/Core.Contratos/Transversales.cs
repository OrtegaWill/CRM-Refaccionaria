using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>Un evento que una operación publica en la bandeja de salida (ADR-009). Lleva versión y contrato documentado.</summary>
/// <param name="EmpresaId">Empresa de la operación (de la sesión).</param>
/// <param name="SucursalId">Sucursal de la operación (de la sesión). La secuencia es consecutiva por sucursal.</param>
/// <param name="Tipo">Por ejemplo <c>ven.documento.confirmado</c>.</param>
/// <param name="VersionTipo">Versión del contrato del cuerpo; empieza en 1.</param>
/// <param name="Cuerpo">JSON del evento.</param>
/// <param name="OcurrioEn">Momento del hecho.</param>
public sealed record EventoNuevo(Guid EmpresaId, Guid SucursalId, string Tipo, int VersionTipo, string Cuerpo, DateTimeOffset OcurrioEn);

/// <summary>
/// Publica un evento dentro de la transacción en curso (SPEC-CORE-002 §2; regla dura 11): el evento existe solo si la operación se
/// confirma. Lo implementa SYN, dueño de la bandeja de salida. Sin una transacción en curso, falla.
/// </summary>
public interface IEventos
{
    /// <returns>La secuencia asignada, consecutiva por sucursal y sin huecos.</returns>
    Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion);
}

/// <summary>Un folio asignado: el texto legible, el prefijo y el número.</summary>
public sealed record FolioAsignado(string Prefijo, long Numero, string Texto);

/// <summary>
/// Folios consecutivos por sucursal y tipo de documento, sin huecos ni colisiones (BR-CORE-006). Se llama dentro de la transacción del
/// documento: bloquea la fila de la serie hasta que la transacción termina, y si se revierte el número no se consume.
/// </summary>
public interface IFolios
{
    Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion);

    /// <summary>
    /// Deja <c>siguiente = max(siguiente, numeroUsado + 1)</c> en la serie de la sucursal (restauración, DEC-304): idempotente, nunca retrocede la serie y corre
    /// en la transacción de la operación. Devuelve el valor de <c>siguiente</c> con que queda la serie.
    /// </summary>
    Task<Resultado<long>> AvanzarHastaAsync(Guid sucursalId, string tipoDocumento, long numeroUsado, CancellationToken cancelacion);
}

/// <summary>El valor de un parámetro para un contexto y el nivel del que sale.</summary>
public sealed record ParametroResuelto(string Codigo, string Valor, string Nivel)
{
    public bool EsVerdadero => string.Equals(Valor, "true", StringComparison.OrdinalIgnoreCase);

    public int Entero => int.Parse(Valor, System.Globalization.CultureInfo.InvariantCulture);

    public decimal Numero => decimal.Parse(Valor, System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Parámetros por niveles (BR-CORE-013): sucursal, empresa, organización y, al final, el valor por omisión.</summary>
public interface IParametros
{
    /// <summary>El valor vigente para la sucursal de la sesión. Un código que no existe devuelve <c>core.no_existe</c>.</summary>
    Task<Resultado<ParametroResuelto>> ObtenerAsync(string codigo, CancellationToken cancelacion);

    /// <summary>El valor vigente para una sucursal concreta (procesos sin sesión).</summary>
    Task<Resultado<ParametroResuelto>> ObtenerAsync(string codigo, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>Un registro explícito de la bitácora para una acción sensible que no pasa por el ORM (BR-CORE-003).</summary>
public sealed record EntradaDeBitacora(
    string Entidad,
    Guid EntidadId,
    string Accion,
    IReadOnlyDictionary<string, object?>? ValoresAnteriores = null,
    IReadOnlyDictionary<string, object?>? ValoresNuevos = null,
    Guid? AutorizacionId = null);

/// <summary>Bitácora: solo se escribe. Las altas y los cambios de las entidades de cada módulo los registra el interceptor de la capa de datos.</summary>
public interface IBitacora
{
    Task RegistrarAsync(EntradaDeBitacora entrada, CancellationToken cancelacion);
}

/// <summary>Cada módulo expone la consulta de sus procesos abiertos para poder deshabilitarse (SPEC-CORE-002 §6.4, BR-CORE-008).</summary>
public interface IProcesosAbiertos
{
    string Modulo { get; }

    /// <returns>Una descripción por proceso abierto; vacío si no hay.</returns>
    Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <summary>Dónde se ve el archivo de una entidad (DEC-212, N-11): en toda la empresa o solo en la sucursal que lo subió.</summary>
public enum AlcanceDeArchivos
{
    /// <summary>La entidad es de sucursal: su archivo solo se ve en la sucursal que lo subió. Es el valor 0: un alcance sin asignar no amplía quién ve.</summary>
    Sucursal = 0,

    /// <summary>La entidad es de la empresa: su archivo se ve y se descarga desde cualquier sucursal de la empresa.</summary>
    Empresa = 1,
}

/// <summary>
/// Un módulo declara qué entidades admiten archivos, con qué permiso (SPEC-CORE-002 §5.1, «el de la entidad vinculada») y con qué alcance
/// (DEC-212, N-11). Una entidad que ningún módulo declara no admite archivos.
/// </summary>
public interface IEntidadConArchivos
{
    string Entidad { get; }

    /// <summary>Alcance de la entidad según el modelo de datos: lo declara el módulo dueño, sin valor por omisión.</summary>
    AlcanceDeArchivos Alcance { get; }

    string PermisoDeCarga { get; }

    string PermisoDeLectura { get; }

    /// <summary>
    /// Dice si la entidad existe y es de la empresa. CORE lo pregunta al subir, listar y descargar: una entidad que no existe o es de otra
    /// empresa responde 404, nunca se vincula un archivo a ella (BR-CORE-001).
    /// </summary>
    Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion);
}

/// <summary>Un módulo indica si un elemento de un catálogo general está en uso, para impedir desactivarlo (<c>core.catalogo.en_uso</c>).</summary>
public interface IUsoDeCatalogo
{
    Task<bool> EstaEnUsoAsync(string catalogo, Guid elementoId, string clave, CancellationToken cancelacion);
}

/// <summary>Registra la ejecución de tareas programadas (SPEC-CORE-002 §8): resultado y detalle, para el estado del respaldo y la auditoría.</summary>
public interface ITareasProgramadas
{
    /// <summary>Ejecuta la tarea y registra si salió bien o falló; un fallo se registra y no se propaga.</summary>
    Task<bool> EjecutarAsync(string tarea, Func<CancellationToken, Task<string?>> trabajo, CancellationToken cancelacion);

    /// <summary>Registra el resultado de una tarea que corrió fuera del proceso (el guion de respaldo).</summary>
    Task RegistrarAsync(string tarea, bool correcta, string? detalle, DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancelacion);
}
