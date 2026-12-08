using Plataforma.Compartido;

namespace Plataforma.Crm.Dominio;

/// <summary>Errores de regla de CRM. El código es estable y trazable al contrato (SPEC-CRM-001 §6.1 punto 5); el mensaje nombra la regla.</summary>
public static class ErroresCrm
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string CodigoTransicionInvalida = "crm.tarea.transicion_invalida";
    public const string CodigoFechaPasada = "crm.tarea.fecha_pasada";
    public const string CodigoResponsableNoValido = "crm.tarea.responsable_no_valido";
    public const string CodigoResultadoRequerido = "crm.tarea.resultado_requerido";
    public const string CodigoTerceroNoValido = "crm.tercero.no_valido";
    public const string CodigoTerceroPublicoGeneral = "crm.tercero.publico_general";
    public const string CodigoContactoNoValido = "crm.contacto.no_valido";
    public const string CodigoRelacionadoNoValido = "crm.relacionado.no_valido";
    public const string CodigoMotivoRequerido = "crm.oportunidad.motivo_requerido";
    public const string CodigoOportunidadTransicionInvalida = "crm.oportunidad.transicion_invalida";
    public const string CodigoEtapaEnUso = "crm.etapa.en_uso";
    public const string CodigoProspectoYaEsCliente = "crm.prospecto.ya_es_cliente";
    public const string CodigoCriterioNoValido = "crm.segmento.criterio_no_valido";
    public const string CodigoSegmentoDemasiadoGrande = "crm.segmento.demasiado_grande";
    public const string CodigoProspectoPosibleDuplicado = "crm.prospecto.posible_duplicado";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-CRM-001 §6.1 punto 5).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string entidad) => new(CodigoNoExiste, $"{entidad}: no existe, o no es visible para usted (BR-CORE-001).");

    public static ErrorRegla VersionObsoleta() =>
        new(CodigoVersionObsoleta, "Tarea: otro cambio se guardó antes; vuelva a leerla y repita la acción (modelo-fisico §7).");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta operación en esta sucursal (SPEC-CRM-001 §6.1 punto 6).");

    public static ErrorRegla TransicionInvalida() => new(CodigoTransicionInvalida, "La tarea ya está cerrada y no admite más cambios (SPEC-CRM-001 §6.1 punto 3).");

    public static ErrorRegla FechaPasada() => new(CodigoFechaPasada, "La fecha compromiso no puede ser anterior a hoy (BR-CRM-002).");

    public static ErrorRegla ResponsableNoValido() =>
        new(CodigoResponsableNoValido, "El responsable debe ser un usuario activo con permiso de seguimiento en la sucursal y distinto del actual (BR-CRM-002).");

    public static ErrorRegla ResultadoRequerido() => new(CodigoResultadoRequerido, "Para cerrar una tarea se necesita el resultado (SPEC-CRM-001 §7).");

    public static ErrorRegla TerceroNoValido() => new(CodigoTerceroNoValido, "El tercero no existe o no es de la empresa (BR-CORE-001).");

    public static ErrorRegla TerceroPublicoGeneral() => new(CodigoTerceroPublicoGeneral, "Al público en general no se le da seguimiento: no hay a quién (SPEC-CRM-001 §6.1 punto 5).");

    public static ErrorRegla ContactoNoValido() => new(CodigoContactoNoValido, "El contacto no existe, está inactivo o no es de ese tercero.");

    /// <summary>No dice cuál de las tres condiciones falló: quien pregunta no necesita saberlo (BR-CRM-004).</summary>
    public static ErrorRegla RelacionadoNoValido() => new(CodigoRelacionadoNoValido, "El documento relacionado no es válido para este tercero y este usuario (BR-CRM-004).");

    public static ErrorRegla MotivoRequerido() => new(CodigoMotivoRequerido, "Para perder una oportunidad se necesita el motivo (BR-CRM-003).");

    public static ErrorRegla OportunidadTransicionInvalida() =>
        new(CodigoOportunidadTransicionInvalida, "La oportunidad ya está cerrada y no admite más cambios; se crea otra (SPEC-CRM-002 §6 punto 3).");

    public static ErrorRegla EtapaEnUso() => new(CodigoEtapaEnUso, "La etapa tiene oportunidades abiertas y no se puede desactivar (SPEC-CRM-002 §7).");

    public static ErrorRegla ProspectoYaEsCliente() => new(CodigoProspectoYaEsCliente, "El prospecto ya es cliente: no se convierte otra vez (BR-CRM-001).");

    /// <summary>BR-TER-001: ya hay un tercero con ese teléfono; la respuesta lo devuelve en <c>existente</c> para ofrecer usarlo y no se crea nada.</summary>
    public static ErrorRegla ProspectoPosibleDuplicado(Guid existente) =>
        new(CodigoProspectoPosibleDuplicado, "Ya existe un tercero con ese teléfono; úselo en lugar de duplicarlo (BR-TER-001).")
        {
            Datos = new Dictionary<string, object?> { ["existente"] = existente },
        };

    /// <summary>SPEC-CRM-002 §5 y §7: un criterio que el esquema no admite (clave desconocida, versión, tipo o valor malo). El detalle dice cuál.</summary>
    public static ErrorRegla CriterioNoValido(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoCriterioNoValido, "Los criterios del segmento no son válidos para el esquema versión 1 (SPEC-CRM-002 §6 punto 6).", detalle);

    /// <summary>IT-441 (SPEC-CRM-002 §6.6): un recorrido completo de terceros (compras o «sin compra») pasa del tope; no se evalúa a medias. 422.</summary>
    public static ErrorRegla SegmentoDemasiadoGrande(int maximo) =>
        new(CodigoSegmentoDemasiadoGrande, $"El recorrido abarca más de {maximo} terceros y no se evalúa en una consulta: acote los criterios del segmento (SPEC-CRM-002 §6 punto 6).")
        {
            Datos = new Dictionary<string, object?> { ["maximo"] = maximo },
        };
}
