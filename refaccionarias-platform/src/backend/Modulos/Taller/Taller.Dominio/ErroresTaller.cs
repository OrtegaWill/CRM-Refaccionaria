using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>Todos los códigos de error de TAL, en un solo archivo. El código es estable y trazable a SPEC-TAL-001 §6.1; las iteraciones siguientes agregan los suyos aquí.</summary>
public static class ErroresTaller
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string OrdenTransicionInvalida = "tal.orden.transicion_invalida";

    /// <summary>
    /// Un cambio de estado fuera de la tabla B de SPEC-TAL-001 (BR-TAL-002; AC-TAL-03). Responde 409. <c>estado</c> y <c>destino</c> van al nivel del error, en camelCase
    /// como todo enumerado de la API; <c>estado</c> es nulo cuando la orden todavía no existe.
    /// </summary>
    public static ErrorRegla TransicionInvalida(string? estado, string destino) =>
        new(OrdenTransicionInvalida, $"La orden no puede pasar de «{estado ?? "sin estado"}» a «{destino}» (BR-TAL-002; SPEC-TAL-001, tabla B).")
        {
            Datos = new Dictionary<string, object?>
            {
                ["estado"] = estado is null ? null : EstadosDeOrden.ACamelCase(estado),
                ["destino"] = EstadosDeOrden.ACamelCase(destino),
            },
        };
}
