namespace Plataforma.Compartido;

/// <summary>Marca del ensamblado compartido, para las pruebas de arquitectura.</summary>
public static class ReferenciaCompartido
{
    public static System.Reflection.Assembly Ensamblado => typeof(ReferenciaCompartido).Assembly;
}
