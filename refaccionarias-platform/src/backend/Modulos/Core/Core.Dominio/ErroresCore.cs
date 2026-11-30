using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Errores de regla de la organización, la empresa y la sucursal. El código es estable y trazable; el mensaje nombra la
/// regla o la especificación que lo exige.
/// </summary>
public static class ErroresCore
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoNombreOrganizacionRepetido = "core.organizacion.nombre_repetido";
    public const string CodigoIdentificadorFiscalRepetido = "core.empresa.identificador_fiscal_repetido";
    public const string CodigoCodigoSucursalRepetido = "core.sucursal.codigo_repetido";
    public const string CodigoTransicionInvalida = "core.sucursal.transicion_invalida";
    public const string CodigoSuspensionImpedida = "core.sucursal.suspension_impedida";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-CORE-001 §7).", detalle);

    public static ErrorRegla NoExiste(string entidad) =>
        new(CodigoNoExiste, $"{entidad}: no existe, o no pertenece al nivel indicado (SPEC-CORE-001 §7).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leer el registro y repita la edición (modelo-fisico §7).");

    public static ErrorRegla NombreOrganizacionRepetido() =>
        new(CodigoNombreOrganizacionRepetido, "Ya existe una organización con ese nombre (modelo-logico §2).");

    public static ErrorRegla IdentificadorFiscalRepetido() =>
        new(CodigoIdentificadorFiscalRepetido, "Ya existe una empresa con ese identificador fiscal en la organización (modelo-logico §2).");

    public static ErrorRegla CodigoSucursalRepetido() =>
        new(CodigoCodigoSucursalRepetido, "Ya existe una sucursal con ese código en la empresa (modelo-logico §2).");

    public static ErrorRegla TransicionInvalida(string accion, string estadoActual) =>
        new(CodigoTransicionInvalida, $"No se puede {accion} una sucursal en estado '{estadoActual}' (SPEC-CORE-001 §5).");

    public static ErrorRegla SuspensionImpedida(IReadOnlyList<string> motivos) =>
        new(
            CodigoSuspensionImpedida,
            "La sucursal no se puede suspender mientras haya motivos que lo impidan (SPEC-CORE-001 §6, punto 4).",
            [.. motivos.Select(m => new DetalleError("motivo", m))]);
}
