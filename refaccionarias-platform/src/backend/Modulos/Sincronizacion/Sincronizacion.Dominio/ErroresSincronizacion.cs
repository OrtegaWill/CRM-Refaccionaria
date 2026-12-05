using Plataforma.Compartido;

namespace Plataforma.Sincronizacion.Dominio;

/// <summary>Errores de regla de SYN. El código es estable y trazable; el mensaje nombra la regla o la especificación que lo exige.</summary>
public static class ErroresSincronizacion
{
    public const string CodigoDatosInvalidos = "syn.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoEsElDeLaSesion = "syn.dispositivo.es_el_de_la_sesion";
    public const string CodigoNombreRepetido = "syn.dispositivo.nombre_repetido";
    public const string CodigoPcYaActivada = "syn.dispositivo.ya_activada";
    public const string CodigoTipoNoValido = "syn.dispositivo.tipo_no_valido";
    public const string CodigoTransicionInvalida = "syn.dispositivo.transicion_invalida";
    public const string CodigoActivacionNoValida = "syn.activacion.no_valida";
    public const string CodigoDemasiadosDesafios = "syn.desafio.demasiados_intentos";
    public const string CodigoPeticionMalFormada = "syn.peticion_mal_formada";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-SYN-001 §7).", detalle);

    public static ErrorRegla NoExiste(string entidad) =>
        new(CodigoNoExiste, $"{entidad}: no existe, o no pertenece a la sucursal (SPEC-SYN-001 §5).");

    public static ErrorRegla VersionObsoleta() =>
        new(CodigoVersionObsoleta, "PC: otro cambio se guardó antes; vuelva a leer el registro y repita la acción (modelo-fisico §7).");

    public static ErrorRegla EsElDeLaSesion(string accion) =>
        new(CodigoEsElDeLaSesion, $"No se puede {accion} la PC desde la que se opera; hágalo desde otra PC (DEC-091, DEC-094).");

    public static ErrorRegla NombreRepetido() =>
        new(CodigoNombreRepetido, "Ya existe una PC con ese nombre en la sucursal (SPEC-SYN-001 §7).");

    /// <summary>H6 (DEC-137): el nombre es de una PC que ya se activó; no se le emite otro código, y el mensaje dice qué hacer.</summary>
    public static ErrorRegla PcYaActivada(string nombre, string estadoActual) =>
        new(
            CodigoPcYaActivada,
            $"La PC «{nombre}» ya está {estadoActual}: no se le puede emitir otro código. Si es otro equipo, use otro nombre. "
            + "Si debe volver a activarse, primero revóquela en Administración de PCs y repita el comando con el mismo nombre (SPEC-SYN-001 §6.1.5).");

    public static ErrorRegla TipoNoValido() =>
        new(CodigoTipoNoValido, "El tipo de PC no existe (DEC-095).");

    public static ErrorRegla TransicionInvalida(string accion, string estadoActual) =>
        new(CodigoTransicionInvalida, $"No se puede {accion} una PC en estado '{estadoActual}' (SPEC-SYN-001 §7).");

    /// <summary>Una sola respuesta para código inexistente, vencido, usado o con demasiados intentos (DEC-094): no da pistas.</summary>
    public static ErrorRegla ActivacionNoValida() =>
        new(CodigoActivacionNoValida, "El código no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos (DEC-094).");

    public static ErrorRegla DemasiadosDesafios() =>
        new(CodigoDemasiadosDesafios, "Se pidieron demasiados desafíos sin contestar desde este origen; espere 15 minutos (DEC-212, SPEC-SYN-001 §7).");

    public static ErrorRegla PeticionMalFormada() =>
        new(CodigoPeticionMalFormada, "El cuerpo o los parámetros de la petición no tienen la forma esperada.");
}
