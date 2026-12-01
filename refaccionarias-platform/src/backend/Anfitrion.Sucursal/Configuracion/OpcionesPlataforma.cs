namespace Plataforma.Anfitrion.Sucursal.Configuracion;

/// <summary>
/// Configuración del servidor, bajo la sección <c>Plataforma</c>. Se llena con variables de entorno
/// (por ejemplo <c>Plataforma__BaseDatos__CadenaConexion</c>); nunca con valores dentro del repositorio.
/// </summary>
public sealed class OpcionesPlataforma
{
    public const string Seccion = "Plataforma";

    public OpcionesBaseDatos BaseDatos { get; set; } = new();

    public OpcionesMigraciones Migraciones { get; set; } = new();
}

public sealed class OpcionesBaseDatos
{
    public string CadenaConexion { get; set; } = string.Empty;
}

public sealed class OpcionesMigraciones
{
    /// <summary>Carpeta con una subcarpeta por módulo, por ejemplo <c>database/migrations</c>.</summary>
    public string Ruta { get; set; } = string.Empty;

    /// <summary>Si es falso, el arranque no toca la base (las pruebas lo usan para simular una base caída).</summary>
    /// <remarks>
    /// Con <c>false</c>, en desarrollo y pruebas no toca la base; en producción solo verifica que todas las migraciones estén
    /// aplicadas y con la misma huella, y no arranca si falta alguna (ADR-014 D5).
    /// </remarks>
    public bool EjecutarAlArrancar { get; set; } = true;

    /// <summary>Intentos totales de conexión con la base al arrancar (DEC-063). Por omisión 10.</summary>
    public int ReintentosDeConexion { get; set; } = Plataforma.Compartido.Migraciones.ReintentosDeConexion.IntentosPorOmision;

    /// <summary>Segundos de espera entre intentos de conexión al arrancar. Por omisión 3.</summary>
    public int EsperaEntreReintentosSegundos { get; set; } = 3;
}
