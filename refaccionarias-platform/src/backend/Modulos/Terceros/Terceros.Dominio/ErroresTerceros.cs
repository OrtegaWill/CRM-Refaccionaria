using Plataforma.Compartido;

namespace Plataforma.Terceros.Dominio;

/// <summary>Errores de regla de TER. El código es estable y trazable al contrato (SPEC-TER-001 §5.1); el mensaje nombra la regla.</summary>
public static class ErroresTerceros
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPeticionMalFormada = "core.peticion_mal_formada";

    public const string CodigoPosibleDuplicado = "ter.tercero.posible_duplicado";
    public const string CodigoIdentificadorRepetido = "ter.tercero.identificador_fiscal_repetido";
    public const string CodigoClasificacionNoValida = "ter.tercero.clasificacion_no_valida";
    public const string CodigoRolNoValido = "ter.tercero.rol_no_valido";
    public const string CodigoRolRepetido = "ter.tercero.rol_repetido";
    public const string CodigoRolNoAsignado = "ter.tercero.rol_no_asignado";
    public const string CodigoPublicoNoEditable = "ter.tercero.publico_general_no_editable";
    public const string CodigoPublicoProtegido = "ter.tercero.publico_general_protegido";
    public const string CodigoPublicoNoBloqueable = "ter.tercero.publico_general_no_bloqueable";
    public const string CodigoMotivoRequerido = "ter.tercero.motivo_requerido";
    public const string CodigoTerceroTransicion = "ter.tercero.transicion_invalida";

    public const string CodigoContactoSinMedio = "ter.contacto.sin_medio";
    public const string CodigoDireccionTipoNoValido = "ter.direccion.tipo_no_valido";

    public const string CodigoCondicionRolNoAsignado = "ter.condicion.rol_no_asignado";
    public const string CodigoCondicionVigencia = "ter.condicion.vigencia_incoherente";
    public const string CodigoCondicionPorcentaje = "ter.condicion.porcentaje_fuera_de_rango";
    public const string CodigoCondicionTope = "ter.condicion.tope_fuera_de_rango";
    public const string CodigoCondicionLista = "ter.condicion.lista_no_existe";
    public const string CodigoCondicionVendedor = "ter.condicion.vendedor_no_valido";
    public const string CodigoCondicionMoneda = "ter.condicion.moneda_no_valida";

    public const string CodigoClasificacionClaveRepetida = "ter.clasificacion.clave_repetida";
    public const string CodigoTipoUnidadClaveRepetida = "ter.tipo_unidad.clave_repetida";

    public const string CodigoUnidadIdentificadorRepetido = "ter.unidad.identificador_repetido";
    public const string CodigoUnidadTipoNoValido = "ter.unidad.tipo_no_valido";
    public const string CodigoUnidadPropietarioNoValido = "ter.unidad.propietario_no_valido";
    public const string CodigoUnidadMismoPropietario = "ter.unidad.mismo_propietario";
    public const string CodigoUnidadEnBaja = "ter.unidad.en_baja";

    public const string CodigoImportacionArchivoNoValido = "ter.importacion.archivo_no_valido";
    public const string CodigoImportacionArchivoGrande = "ter.importacion.archivo_demasiado_grande";
    public const string CodigoImportacionSimulacionRequerida = "ter.importacion.simulacion_requerida";
    public const string CodigoImportacionSimulacionObsoleta = "ter.importacion.simulacion_obsoleta";
    public const string CodigoImportacionConErrores = "ter.importacion.con_errores";
    public const string CodigoImportacionFilaRepetida = "ter.importacion.fila_repetida";
    public const string CodigoImportacionAmbigua = "ter.importacion.coincidencia_ambigua";
    public const string CodigoImportacionPosibleDuplicado = "ter.importacion.posible_duplicado";
    public const string CodigoImportacionFichaIncompleta = "ter.importacion.ficha_incompleta";
    public const string CodigoImportacionTerceroInactivo = "ter.importacion.tercero_inactivo";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public static ErrorRegla PermisoDeRolDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para agregar este rol (SPEC-TER-001 §5.1; DEC-219 H-28 A).");

    public static ErrorRegla PermisoDeContactosDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para editar contactos ni direcciones (SPEC-TER-001 §5.2; DEC-219 H-29 A).");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta importación (SPEC-TER-001 §14.3).");

    public static ErrorRegla ImportacionArchivoNoValido(string mensaje) =>
        new(CodigoImportacionArchivoNoValido, "El archivo no es una plantilla de importación válida (SPEC-TER-001 §14.6).", [new DetalleError("archivo", mensaje)]);

    public static ErrorRegla ImportacionArchivoGrande(int filas) =>
        new(CodigoImportacionArchivoGrande, $"El archivo pasa del máximo: {filas} filas de datos y 5 MB (SPEC-TER-001 §14.4).", [new DetalleError("archivo", "Es demasiado grande.")]);

    public static ErrorRegla ImportacionSimulacionRequerida() =>
        new(CodigoImportacionSimulacionRequerida, "Simule el archivo antes de aplicarlo y envíe su huella (SPEC-TER-001 §14.6).", [new DetalleError("huella", "Falta la de una simulación.")]);

    public static ErrorRegla ImportacionSimulacionObsoleta() =>
        new(CodigoImportacionSimulacionObsoleta, "El archivo no es el que se simuló: simúlelo otra vez (SPEC-TER-001 §14.6).", [new DetalleError("huella", "Es de otro archivo.")]);

    public static ErrorRegla ImportacionConErrores(Guid importacionId, IReadOnlyList<DetalleError> primeros) =>
        new(CodigoImportacionConErrores, "El archivo tiene errores: no se aplicó nada (SPEC-TER-001 §14.6).", primeros)
        {
            Datos = new Dictionary<string, object?> { ["importacionId"] = importacionId },
        };

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-TER-001 §7).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string entidad) =>
        new(CodigoNoExiste, $"{entidad}: no existe, o no pertenece a la empresa (BR-TER-003).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leer el registro y repita la acción (modelo-fisico §7).");

    public static ErrorRegla PosibleDuplicado(object coincidencias) =>
        new(CodigoPosibleDuplicado, "Hay terceros parecidos: use la ficha existente o confirme que es otro (SPEC-TER-001 §6.1).")
        {
            Datos = new Dictionary<string, object?> { ["coincidencias"] = coincidencias },
        };

    public static ErrorRegla IdentificadorRepetido(object existente) =>
        new(CodigoIdentificadorRepetido, "Ya existe un tercero con ese identificador fiscal en la empresa (BR-TER-001).", [new DetalleError("identificadorFiscal", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = existente },
        };

    public static ErrorRegla ClasificacionNoValida() =>
        new(CodigoClasificacionNoValida, "La clasificación no existe o está inactiva.", [new DetalleError("clasificacionId", "No es válida.")]);

    public static ErrorRegla RolNoValido(string mensaje) =>
        new(CodigoRolNoValido, "El rol no es válido: cliente, proveedor o prospecto (BR-TER-005 para el público en general).", [new DetalleError("rol", mensaje)]);

    public static ErrorRegla RolRepetido() => new(CodigoRolRepetido, "El tercero ya tiene ese rol.", [new DetalleError("rol", "Ya lo tiene.")]);

    public static ErrorRegla RolNoAsignado() => new(CodigoRolNoAsignado, "El tercero no tiene ese rol.", [new DetalleError("rol", "No lo tiene.")]);

    public static ErrorRegla PublicoNoEditable() =>
        new(CodigoPublicoNoEditable, "El identificador fiscal y el tipo de persona del público en general no se cambian (BR-TER-005).");

    public static ErrorRegla PublicoProtegido(string accion) =>
        new(CodigoPublicoProtegido, $"El público en general no se puede {accion} (BR-TER-005).");

    public static ErrorRegla PublicoNoBloqueable() =>
        new(CodigoPublicoNoBloqueable, "El público en general no puede bloquearse (SPEC-TER-001 §8, BR-TER-005).");

    public static ErrorRegla MotivoRequerido() =>
        new(CodigoMotivoRequerido, "El motivo es obligatorio (BR-CORE-003).", [new DetalleError("motivo", "Es obligatorio.")]);

    public static ErrorRegla TerceroTransicion(string accion, string estado) =>
        new(CodigoTerceroTransicion, $"No se puede {accion} un tercero en estado «{estado}».");

    public static ErrorRegla ContactoSinMedio() =>
        new(CodigoContactoSinMedio, "Un contacto necesita al menos un teléfono o un correo (FR-TER-003).", [new DetalleError("telefono", "Indique teléfono o correo.")]);

    public static ErrorRegla DireccionTipoNoValido() =>
        new(CodigoDireccionTipoNoValido, "El tipo de dirección debe ser «fiscal», «entrega» o «cobranza» (FR-TER-004).", [new DetalleError("tipo", "No es válido.")]);

    public static ErrorRegla CondicionRolNoAsignado(string bloque) =>
        new(CodigoCondicionRolNoAsignado, $"El tercero no tiene el rol de {bloque}: no admite esas condiciones.", [new DetalleError(bloque, "El tercero no tiene el rol.")]);

    public static ErrorRegla CondicionVigencia() =>
        new(CodigoCondicionVigencia, "La vigencia del descuento no es coherente: «hasta» no puede ser anterior a «desde» ni haber vigencia sin porcentaje (SPEC-TER-001 §7).", [new DetalleError("cliente.descuentoHasta", "No es coherente.")]);

    public static ErrorRegla CondicionPorcentaje() =>
        new(CodigoCondicionPorcentaje, "El porcentaje de descuento va de 0 a 100 (SPEC-TER-001 §7).", [new DetalleError("cliente.descuentoPorcentaje", "Fuera de rango.")]);

    public static ErrorRegla CondicionTope() =>
        new(CodigoCondicionTope, "El tope de descuento es un porcentaje mayor que 0 y de 100 como máximo (DEC-116 punto 11).", [new DetalleError("cliente.descuentoTope", "Fuera de rango.")]);

    public static ErrorRegla CondicionLista() =>
        new(CodigoCondicionLista, "La lista de precios no existe o está inactiva.", [new DetalleError("cliente.listaPrecioId", "No existe o está inactiva.")]);

    public static ErrorRegla CondicionVendedor() =>
        new(CodigoCondicionVendedor, "El vendedor no existe en la empresa.", [new DetalleError("cliente.vendedorId", "No existe.")]);

    public static ErrorRegla CondicionMoneda() =>
        new(CodigoCondicionMoneda, "La moneda no existe.", [new DetalleError("proveedor.monedaId", "No existe.")]);

    public static ErrorRegla ClaveRepetida(string codigo, string entidad) =>
        new(codigo, $"Ya existe {entidad} con esa clave en la empresa.", [new DetalleError("clave", "Ya existe.")]);

    public static ErrorRegla UnidadIdentificadorRepetido(object existente, bool ofreceCambio) =>
        new(CodigoUnidadIdentificadorRepetido, "Ya existe una unidad con ese identificador y tipo en la empresa (SPEC-TER-001 §7).", [new DetalleError("identificador", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = existente, ["ofreceCambioPropietario"] = ofreceCambio },
        };

    public static ErrorRegla UnidadTipoNoValido() =>
        new(CodigoUnidadTipoNoValido, "El tipo de unidad no existe o está inactivo.", [new DetalleError("tipoUnidadId", "No es válido.")]);

    public static ErrorRegla UnidadPropietarioNoValido(string campo = "propietarioId") =>
        new(CodigoUnidadPropietarioNoValido, "El propietario debe ser un tercero activo con rol de cliente (DEC-116 punto 12).", [new DetalleError(campo, "No es válido.")]);

    public static ErrorRegla UnidadMismoPropietario() =>
        new(CodigoUnidadMismoPropietario, "El nuevo propietario es el propietario actual.", [new DetalleError("nuevoPropietarioId", "Es el actual.")]);

    public static ErrorRegla UnidadEnBaja() => new(CodigoUnidadEnBaja, "La unidad está dada de baja: reactívela antes de cambiar su propietario.");
}
