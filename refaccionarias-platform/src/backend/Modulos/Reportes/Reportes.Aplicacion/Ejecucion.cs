using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Todo lo que un reporte necesita para ejecutarse: ya validado y con el alcance armado por REP (nunca con lo que envía el cliente).</summary>
public sealed record ContextoDeEjecucion(
    DefinicionDeReporte Definicion,
    SesionActual Sesion,
    AlcanceDeReporte Alcance,
    PeriodoDeReporte? Periodo,
    string? Agrupar,
    IReadOnlyDictionary<string, string> Parametros,
    PaginaDeReporte Pagina)
{
    /// <summary>Los permisos del solicitante, fijados al pedir el reporte; la tarea en segundo plano no tiene sesión y los lee de aquí.</summary>
    public IReadOnlySet<string>? Permisos { get; init; }

    /// <summary>
    /// Lo que los ejecutores preguntan por un permiso del solicitante: sale de <see cref="Permisos"/>, igual en pantalla (los de la sesión) que en segundo plano. Sin lista, no tiene ninguno.
    /// </summary>
    public bool TienePermiso(string permiso) => Permisos?.Contains(permiso) == true;

    public Guid? Identificador(string clave) => Parametros.TryGetValue(clave, out var v) && Guid.TryParse(v, out var g) ? g : null;

    public string? Texto(string clave) => Parametros.TryGetValue(clave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    /// <summary>El vendedor del filtro: con alcance propio, siempre el usuario de la sesión.</summary>
    public Guid? VendedorId => Alcance.SoloUsuarioId ?? Identificador("vendedorId");
}

public sealed record AvisoDeReporte(string Codigo, string Mensaje);

/// <summary>Lo que devuelve un reporte: columnas, filas (una propiedad por columna, más los identificadores para abrir el documento), totales de todo el filtro y avisos.</summary>
public sealed record ResultadoDeEjecucion(
    IReadOnlyList<ColumnaDeReporte> Columnas,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Datos,
    IReadOnlyDictionary<string, object?> Totales,
    int Total,
    IReadOnlyList<AvisoDeReporte> Avisos);

/// <summary>Un reporte. REP no lee tablas ajenas: cada ejecutor compone la consulta que publica el módulo dueño.</summary>
public interface IEjecutorDeReporte
{
    DefinicionDeReporte Definicion { get; }

    /// <summary>Verdadero si cada ejecución lee todas las filas del filtro y pagina en memoria: la exportación la pide una sola vez, porque pedirla por partes repetiría la consulta y los totales.</summary>
    bool ComponeEnMemoria(string? agrupar) => false;

    Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion);
}
