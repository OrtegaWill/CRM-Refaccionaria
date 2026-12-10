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

    /// <summary>La empresa dueña: la primera registrada de la organización. Solo ella escribe, por sincronización, la fila de la organización y sus parámetros (IT-482).</summary>
    public Guid? EmpresaDuenaId { get; private set; }

    /// <summary>Fija la empresa dueña si aún no hay; devuelve verdadero si cambió.</summary>
    public bool AsignarDuenaSiFalta(Guid empresaId, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (EmpresaDuenaId is not null)
        {
            return false;
        }

        EmpresaDuenaId = empresaId;
        MarcarCambiada(ahora, origen);
        return true;
    }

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
