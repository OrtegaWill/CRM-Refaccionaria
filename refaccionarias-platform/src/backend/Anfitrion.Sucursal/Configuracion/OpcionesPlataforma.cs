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
    public bool EjecutarAlArrancar { get; set; } = true;
}
