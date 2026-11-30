namespace Plataforma.Compartido.Configuracion;

/// <summary>
/// Versión de MySQL con la que corre la plataforma (ADR-014 D6). Es el único lugar donde se escribe:
/// cada módulo construye con ella la versión que le pide el proveedor, y una prueba de arquitectura
/// vigila que nadie más la escriba con números.
/// </summary>
public static class VersionMySql
{
    /// <summary>MySQL 8.4 LTS, la misma de las pruebas de integración y del contenedor de desarrollo.</summary>
    public static readonly Version Servidor = new(8, 4, 0);
}
