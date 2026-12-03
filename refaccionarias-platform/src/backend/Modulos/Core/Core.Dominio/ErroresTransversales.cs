using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Errores de regla de SPEC-CORE-002 §5.1: autorizaciones, parámetros, catálogos, series, módulos y archivos. El código es estable; el
/// mensaje nombra la regla que lo exige.
/// </summary>
public static class ErroresTransversales
{
    public const string CodigoLimiteInsuficiente = "core.autorizacion.limite_insuficiente";
    public const string CodigoAutoautorizacionNoPermitida = "core.autorizacion.autoautorizacion_no_permitida";
    public const string CodigoTransicionDeAutorizacionInvalida = "core.autorizacion.transicion_invalida";
    public const string CodigoAutorizacionNoValida = "core.autorizacion.no_valida";
    public const string CodigoMotivoRequerido = "core.autorizacion.motivo_requerido";
    public const string CodigoIdempotenciaCuerpoDistinto = "core.idempotencia.cuerpo_distinto";
    public const string CodigoParametroFueraDeRango = "core.parametro.fuera_de_rango";
    public const string CodigoParametroNivelNoPermitido = "core.parametro.nivel_no_permitido";
    public const string CodigoParametroTipoInvalido = "core.parametro.tipo_invalido";
    public const string CodigoParametroReferenciaInvalida = "core.parametro.referencia_invalida";
    public const string CodigoMotivoTipoNoDeclarado = "core.catalogo.tipo_no_declarado";
    public const string CodigoEfectivoConTurnosAbiertos = "core.catalogo.efectivo_con_turnos_abiertos";
    public const string CodigoCatalogoClaveRepetida = "core.catalogo.clave_repetida";
    public const string CodigoCatalogoEnUso = "core.catalogo.en_uso";
    public const string CodigoSerieRepetida = "core.serie.repetida";
    public const string CodigoSerieRetrocesoNoPermitido = "core.serie.retroceso_no_permitido";
    public const string CodigoSerieNoDisponible = "core.serie.no_disponible";
    public const string CodigoSerieConFolios = "core.serie.con_folios";
    public const string CodigoSeriePrefijoRepetido = "core.serie.prefijo_repetido";
    public const string CodigoModuloDependenciaFaltante = "core.modulo.dependencia_faltante";
    public const string CodigoModuloRequeridoPor = "core.modulo.requerido_por";
    public const string CodigoModuloProcesosAbiertos = "core.modulo.procesos_abiertos";
    public const string CodigoModuloObligatorio = "core.modulo.obligatorio";
    public const string CodigoArchivoTipoNoPermitido = "core.archivo.tipo_no_permitido";
    public const string CodigoArchivoDemasiadoGrande = "core.archivo.demasiado_grande";
    public const string CodigoArchivoDiscoLleno = "core.archivo.disco_lleno";
    public const string CodigoArchivoEntidadNoPermitida = "core.archivo.entidad_no_permitida";

    public static ErrorRegla LimiteInsuficiente() =>
        new(CodigoLimiteInsuficiente, "El límite del autorizador no alcanza el valor solicitado (SPEC-CORE-002 §7).");

    public static ErrorRegla AutoautorizacionNoPermitida() =>
        new(CodigoAutoautorizacionNoPermitida, "Nadie autoriza la excepción que solicitó, salvo que un parámetro de la empresa lo permita (BR-CORE-011).");

    public static ErrorRegla TransicionDeAutorizacionInvalida(string estado) =>
        new(CodigoTransicionDeAutorizacionInvalida, $"La autorización está '{estado}' y ya no se puede resolver (SPEC-CORE-002 §7).");

    /// <summary>H1 (DEC-137): la solicitud exige motivo y se intentó aprobarla o rechazarla sin él, también desde la bandeja.</summary>
    public static ErrorRegla MotivoRequerido() =>
        new(CodigoMotivoRequerido, "Esta autorización exige un motivo para aprobarla o rechazarla (BR-CORE-004, SPEC-CORE-002 §5.1).", [new DetalleError("motivo", "Es obligatorio.")]);

    public static ErrorRegla AutorizacionNoValida() =>
        new(CodigoAutorizacionNoValida, "La autorización no sirve para esta operación: venció, ya se usó, o es de otro documento u otra acción (BR-CORE-004, SPEC-CORE-002 §7).");

    public static ErrorRegla IdempotenciaCuerpoDistinto() =>
        new(CodigoIdempotenciaCuerpoDistinto, "La clave de idempotencia ya se usó con otro cuerpo (ADR-011; SPEC-CORE-002 §6.3).");

    public static ErrorRegla ParametroFueraDeRango(string codigo) =>
        new(CodigoParametroFueraDeRango, $"El valor de '{codigo}' está fuera de su rango (SPEC-CORE-002 §7).", [new DetalleError("valor", "Fuera de rango.")]);

    public static ErrorRegla ParametroNivelNoPermitido(string codigo, string nivel) =>
        new(CodigoParametroNivelNoPermitido, $"El parámetro '{codigo}' no admite excepción en el nivel '{nivel}' (BR-CORE-013).", [new DetalleError("nivel", "Nivel no permitido.")]);

    public static ErrorRegla ParametroTipoInvalido(string codigo, string tipo) =>
        new(CodigoParametroTipoInvalido, $"El valor de '{codigo}' no es del tipo '{tipo}' (SPEC-CORE-002 §7).", [new DetalleError("valor", $"Debe ser {tipo}.")]);

    public static ErrorRegla ParametroReferenciaInvalida(string codigo, string? porQue = null) =>
        new(CodigoParametroReferenciaInvalida, porQue ?? $"El valor de '{codigo}' apunta a un registro que no existe, está inactivo o es de otra empresa o sucursal (SPEC-CORE-002 §7).", [new DetalleError("valor", "No existe o no está disponible.")]);

    public static ErrorRegla MotivoTipoNoDeclarado() =>
        new(CodigoMotivoTipoNoDeclarado, "Ningún módulo usa ese tipo de motivo: elige uno de la lista (SPEC-CORE-002 §5.1).", [new DetalleError("tipo", "Tipo no declarado por ningún módulo.")]);

    public static ErrorRegla EfectivoConTurnosAbiertos() =>
        new(CodigoEfectivoConTurnosAbiertos, "No se puede desactivar una forma de pago en efectivo mientras haya turnos de caja abiertos en la empresa: haz el corte de esos turnos y vuelve a intentarlo (DEC-173).",
            [new DetalleError("activo", "Hay turnos de caja abiertos.")]);

    public static ErrorRegla CatalogoClaveRepetida() =>
        new(CodigoCatalogoClaveRepetida, "Ya existe un elemento con esa clave en el catálogo.", [new DetalleError("clave", "Repetida.")]);

    public static ErrorRegla CatalogoEnUso() =>
        new(CodigoCatalogoEnUso, "El elemento está en uso y no se puede desactivar.");

    public static ErrorRegla SerieRepetida() =>
        new(CodigoSerieRepetida, "Ya hay una serie para esa sucursal y ese tipo de documento (SPEC-CORE-002 §7).");

    public static ErrorRegla SerieRetrocesoNoPermitido() =>
        new(CodigoSerieRetrocesoNoPermitido, "El siguiente folio solo se adelanta: nunca retrocede (BR-CORE-006).", [new DetalleError("siguiente", "No puede ser menor que el actual.")]);

    public static ErrorRegla SerieConFolios() =>
        new(
            CodigoSerieConFolios,
            "La serie ya entregó folios: su prefijo y su longitud no se cambian, porque un folio impreso no se vuelve a escribir. Cree otra serie o desactive esta (DEC-143, BR-CORE-006).",
            [new DetalleError("prefijo", "No se puede cambiar después del primer folio.")]);

    public static ErrorRegla SeriePrefijoRepetido() =>
        new(
            CodigoSeriePrefijoRepetido,
            "Otra serie de la empresa ya usa ese prefijo: dos documentos imprimirían el mismo folio (DEC-143, BR-CORE-006).",
            [new DetalleError("prefijo", "Ya lo usa otra serie de la empresa.")]);

    public static ErrorRegla SerieNoDisponible(string tipoDocumento) =>
        new(CodigoSerieNoDisponible, $"No hay una serie activa de folios para '{tipoDocumento}' en la sucursal (BR-CORE-006).");

    public static ErrorRegla ModuloDependenciaFaltante(IReadOnlyList<string> codigos) =>
        new(
            CodigoModuloDependenciaFaltante,
            "El módulo necesita otros módulos habilitados antes de habilitarse (BR-CORE-008).",
            [.. codigos.Select(c => new DetalleError(c, $"El módulo '{c}' no está habilitado."))]);

    public static ErrorRegla ModuloRequeridoPor(IReadOnlyList<string> codigos) =>
        new(
            CodigoModuloRequeridoPor,
            "Otros módulos habilitados necesitan este módulo (BR-CORE-008).",
            [.. codigos.Select(c => new DetalleError(c, $"El módulo '{c}' lo requiere y está habilitado."))]);

    public static ErrorRegla ModuloProcesosAbiertos(IReadOnlyList<DetalleError> procesos) =>
        new(CodigoModuloProcesosAbiertos, "El módulo tiene procesos abiertos y no se puede deshabilitar (SPEC-CORE-002 §6.4).", procesos);

    public static ErrorRegla ModuloObligatorio(string codigo) =>
        new(CodigoModuloObligatorio, $"El módulo '{codigo}' es obligatorio y no se deshabilita (SPEC-CORE-002 §5.1).");

    public static ErrorRegla ArchivoTipoNoPermitido() =>
        new(CodigoArchivoTipoNoPermitido, "El tipo de archivo no está permitido (SPEC-CORE-002 §7).");

    public static ErrorRegla ArchivoDemasiadoGrande(int maximoMb) =>
        new(CodigoArchivoDemasiadoGrande, $"El archivo pasa del tamaño máximo de {maximoMb} MB (SPEC-CORE-002 §7).");

    public static ErrorRegla ArchivoDiscoLleno() =>
        new(CodigoArchivoDiscoLleno, "El disco está al 95 % o más: no se aceptan archivos nuevos (SPEC-CORE-002 §8).");

    public static ErrorRegla ArchivoEntidadNoPermitida() =>
        new(CodigoArchivoEntidadNoPermitida, "Esa entidad no admite archivos.");
}
