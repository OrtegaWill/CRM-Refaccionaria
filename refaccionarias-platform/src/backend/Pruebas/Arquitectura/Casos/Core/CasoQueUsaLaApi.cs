namespace Plataforma.Pruebas.Arquitectura.Casos.Core.Aplicacion;

/// <summary>VIOLACIÓN DELIBERADA de (d): la aplicación usa la API.</summary>
public static class CasoQueUsaLaApi
{
    public static object Crear() => new Api.ControladorConcreto();
}
