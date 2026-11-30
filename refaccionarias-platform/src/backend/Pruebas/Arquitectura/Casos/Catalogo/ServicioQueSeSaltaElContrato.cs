namespace Plataforma.Pruebas.Arquitectura.Casos.Catalogo.Aplicacion;

/// <summary>VIOLACIÓN DELIBERADA de (a) y (b): usa una clase interna de otro módulo.</summary>
public static class ServicioQueSeSaltaElContrato
{
    public static object Crear() => new Terceros.Dominio.Cliente();
}
