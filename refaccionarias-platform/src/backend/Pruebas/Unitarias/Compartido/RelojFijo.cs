using Plataforma.Compartido;

namespace Plataforma.Pruebas.Unitarias.Compartido;

/// <summary>Reloj de prueba que el test mueve a voluntad.</summary>
internal sealed class RelojFijo(DateTimeOffset ahora) : IReloj
{
    public DateTimeOffset Ahora { get; set; } = ahora;
}
