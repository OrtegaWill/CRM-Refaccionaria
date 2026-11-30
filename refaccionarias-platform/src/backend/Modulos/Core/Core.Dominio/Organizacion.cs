using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>Quien licencia la plataforma: el nivel superior que agrupa empresas (FR-CORE-001).</summary>
public sealed class Organizacion : EntidadDeCore
{
    public const int LongitudNombre = 200;

    private Organizacion()
    {
    }

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>BR-CORE-005: no hay borrado físico; lo que deja de usarse se desactiva.</summary>
    public bool Activo { get; private set; } = true;

    public static Resultado<Organizacion> Crear(Guid id, string? nombre, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        var errores = new List<DetalleError>();
        var limpio = Validaciones.Texto("nombre", nombre, LongitudNombre, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<Organizacion>(ErroresCore.DatosInvalidos(errores));
        }

        var organizacion = new Organizacion { Nombre = limpio };
        organizacion.MarcarCreada(id, ahora, origen);
        return Resultado.Correcto(organizacion);
    }
}
