using Plataforma.Compartido;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>Un requisito que falta para facturar: su código es estable y el mensaje dice qué hacer (SPEC-FIS-001 §6.1 punto 6, <c>GET /preparacion</c>).</summary>
public sealed record Faltante(string Codigo, string Mensaje);

/// <summary>
/// Errores de regla de FIS en la configuración. El código es estable y trazable al contrato (SPEC-FIS-001 §6.1 punto 6); el mensaje nombra la regla.
/// Ningún mensaje lleva certificado, llave, contraseña ni credencial (punto 14).
/// </summary>
public static class ErroresFiscales
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string CodigoEmisorIncompleto = "fis.emisor.incompleto";
    public const string CodigoCertificadoNoDisponible = "fis.certificado.no_disponible";
    public const string CodigoCatalogoNoCargado = "fis.catalogo.no_cargado";
    public const string CodigoCertificadoNoCorresponde = "fis.certificado.no_corresponde";
    public const string CodigoContrasenaIncorrecta = "fis.certificado.contrasena_incorrecta";
    public const string CodigoCertificadoVencido = "fis.certificado.vencido";
    public const string CodigoCertificadoDeOtroRfc = "fis.certificado.de_otro_rfc";
    public const string CodigoCertificadoNoEsDeSello = "fis.certificado.no_es_de_sello";
    public const string CodigoCertificadoYaRegistrado = "fis.certificado.ya_registrado";
    public const string CodigoCertificadoTransicionInvalida = "fis.certificado.transicion_invalida";
    public const string CodigoCatalogoArchivoNoValido = "fis.catalogo.archivo_no_valido";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-FIS-001 §6.1 punto 6).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string entidad) => new(CodigoNoExiste, $"{entidad}: no existe, o no es visible para usted (BR-CORE-001).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leerlo y repita la acción (modelo-fisico §7).");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta operación (SPEC-FIS-001 §6.1 punto 6).");

    public static ErrorRegla EmisorIncompleto() =>
        Con(new(CodigoEmisorIncompleto, "Falta capturar el emisor (RFC, nombre y régimen fiscal) antes de esta operación (SPEC-FIS-001 §6.1 punto 6)."), new Faltante("emisor", "Capture el emisor."));

    public static ErrorRegla CertificadoNoDisponible() =>
        Con(
            new(CodigoCertificadoNoDisponible, "No hay certificado de sello disponible o falta la llave maestra: se puede vender, pero no facturar (SPEC-FIS-001 §6.1 punto 14)."),
            new Faltante("certificado", "Cargue el certificado de sello o restablezca la llave maestra de la instalación."));

    public static ErrorRegla CatalogoNoCargado() =>
        Con(new(CodigoCatalogoNoCargado, "Los catálogos del SAT no están cargados (SPEC-FIS-001 §6.1 punto 15)."), new Faltante("catalogos", "Cargue los catálogos del SAT con la herramienta de carga."));

    public static ErrorRegla CertificadoNoCorresponde() =>
        new(CodigoCertificadoNoCorresponde, "La llave no corresponde al certificado (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla ContrasenaIncorrecta() =>
        new(CodigoContrasenaIncorrecta, "La llave no abre con esa contraseña, o el archivo de la llave no es válido (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla CertificadoVencido() =>
        new(CodigoCertificadoVencido, "El certificado no está vigente en este momento (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla CertificadoDeOtroRfc() =>
        new(CodigoCertificadoDeOtroRfc, "El RFC del certificado no es el del emisor (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla CertificadoNoEsDeSello() =>
        new(CodigoCertificadoNoEsDeSello, "No se confirmó que sea un certificado de sello digital y no una e.firma: confirme expresamente que lo es (SPEC-FIS-001 §6.1 punto 14, T10).");

    public static ErrorRegla CertificadoYaRegistrado() => new(CodigoCertificadoYaRegistrado, "Ese certificado ya está registrado y activo.");

    public static ErrorRegla CertificadoTransicionInvalida() => new(CodigoCertificadoTransicionInvalida, "El certificado ya está retirado.");

    public static ErrorRegla CatalogoArchivoNoValido(string motivo) =>
        new(CodigoCatalogoArchivoNoValido, $"El archivo de catálogos no es válido: {motivo} (SPEC-FIS-001 §6.1 punto 15).");

    private static ErrorRegla Con(ErrorRegla error, Faltante faltante) => error with { Datos = new Dictionary<string, object?> { ["faltantes"] = new[] { faltante } } };
}
