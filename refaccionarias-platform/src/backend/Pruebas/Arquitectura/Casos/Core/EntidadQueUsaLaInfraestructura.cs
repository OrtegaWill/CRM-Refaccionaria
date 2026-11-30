namespace Plataforma.Pruebas.Arquitectura.Casos.Core.Dominio;

/// <summary>VIOLACIÓN DELIBERADA de (d): el dominio usa infraestructura.</summary>
public static class EntidadQueUsaLaInfraestructura
{
    public static object Crear() => new Infraestructura.RepositorioConcreto();
}
