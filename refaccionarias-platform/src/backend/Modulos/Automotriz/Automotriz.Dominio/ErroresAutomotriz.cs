using Plataforma.Compartido;

namespace Plataforma.Automotriz.Dominio;

/// <summary>Todos los códigos de error de AUT, en un solo archivo. Aquí van los que fijan los contratos de SPEC-AUT-001; las iteraciones de AUT agregan los suyos.</summary>
public static class ErroresAutomotriz
{
    public const string CatalogoDePlataforma = "aut.catalogo.de_plataforma";
    public const string BusquedaSinCriterio = "aut.busqueda.sin_criterio";

    /// <summary>El tipo de parte depende del motor y la configuración no lo trae (BR-AUT-002). <paramref name="motores"/> son las configuraciones del mismo modelo y año.</summary>
    public static ErrorRegla MotorRequerido(IReadOnlyList<Contratos.MotorDisponible> motores) =>
        new(Contratos.ErroresDeCompatibilidad.MotorRequerido, "El tipo de parte depende del motor y la configuración no lo trae.")
        {
            Datos = new Dictionary<string, object?> { ["motores"] = motores },
        };
}
