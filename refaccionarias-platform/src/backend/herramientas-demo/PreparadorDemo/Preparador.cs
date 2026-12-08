namespace Plataforma.Herramientas.PreparadorDemo;

/// <summary>Esqueleto del preparador (SPEC-DEMO-001 §6.4): todavía no prepara nada; el código 2 es «uso incorrecto». IT-445 lo reemplaza.</summary>
public static class Preparador
{
    public const int UsoIncorrecto = 2;

    public static int Ejecutar(string[] args, TextWriter errores)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(errores);
        errores.WriteLine("El preparador de la demostración aún no está implementado.");
        return UsoIncorrecto;
    }
}
