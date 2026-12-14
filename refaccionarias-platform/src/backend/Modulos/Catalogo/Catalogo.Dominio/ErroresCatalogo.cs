using Plataforma.Compartido;

namespace Plataforma.Catalogo.Dominio;

/// <summary>Errores de regla de CAT. El código es estable y trazable al contrato (SPEC-CAT-001 §5.1); el mensaje nombra la regla.</summary>
public static class ErroresCatalogo
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPeticionMalFormada = "core.peticion_mal_formada";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string CodigoConceptoCodigoRepetido = "cat.concepto.codigo_repetido";
    public const string CodigoCodigoRepetido = "cat.codigo.repetido";
    public const string CodigoSinExistencias = "cat.concepto.sin_existencias";
    public const string CodigoReferenciaNoValida = "cat.concepto.referencia_no_valida";
    public const string CodigoSustitutoRequerido = "cat.concepto.sustituto_requerido";
    public const string CodigoSustitutoNoValido = "cat.concepto.sustituto_no_valido";
    public const string CodigoCambioUnidadConOperaciones = "cat.concepto.cambio_unidad_con_operaciones";
    public const string CodigoConceptoTransicion = "cat.concepto.transicion_invalida";
    public const string CodigoMotivoRequerido = "cat.concepto.motivo_requerido";

    public const string CodigoCategoriaClaveRepetida = "cat.categoria.clave_repetida";
    public const string CodigoCategoriaCiclo = "cat.categoria.ciclo";
    public const string CodigoMarcaClaveRepetida = "cat.marca.clave_repetida";
    public const string CodigoUnidadClaveRepetida = "cat.unidad.clave_repetida";
    public const string CodigoUnidadConversionInvalida = "cat.unidad.conversion_invalida";
    public const string CodigoImpuestoClaveRepetida = "cat.impuesto.clave_repetida";
    public const string CodigoClasificacionEnUso = "cat.clasificacion.en_uso";

    public const string CodigoListaClaveRepetida = "cat.lista.clave_repetida";
    public const string CodigoListaMonedaNoValida = "cat.lista.moneda_no_valida";
    public const string CodigoListaInactiva = "cat.lista.inactiva";
    public const string CodigoListaImpuestoNoModificable = "cat.lista.impuesto_no_modificable";

    public const string CodigoPrecioNegativo = "cat.precio.negativo";
    public const string CodigoPrecioVigenciaPasado = "cat.precio.vigencia_en_el_pasado";
    public const string CodigoPrecioVigenciaTraslape = "cat.precio.vigencia_traslape";
    public const string CodigoPrecioConceptoNoValido = "cat.precio.concepto_no_valido";
    public const string CodigoPrecioSinCambio = "cat.precio.sin_cambio";
    public const string CodigoPrecioNoCancelable = "cat.precio.no_cancelable";
    public const string CodigoCambioMasivoVacio = "cat.precio.cambio_masivo_vacio";
    public const string CodigoSimulacionRequerida = "cat.precio.simulacion_requerida";
    public const string CodigoSimulacionObsoleta = "cat.precio.simulacion_obsoleta";
    public const string CodigoPrecioSucursalSinPolitica = "cat.precio_sucursal.sin_politica";
    public const string CodigoPrecioSucursalFueraDePolitica = "cat.precio_sucursal.fuera_de_politica";
    public const string CodigoImportacionSimulacionRequerida = "cat.importacion.simulacion_requerida";
    public const string CodigoImportacionSimulacionObsoleta = "cat.importacion.simulacion_obsoleta";

    public const string CodigoImportacionConErrores = "cat.importacion.con_errores";
    public const string CodigoImportacionArchivoNoValido = "cat.importacion.archivo_no_valido";
    public const string CodigoImportacionArchivoGrande = "cat.importacion.archivo_demasiado_grande";
    public const string CodigoImportacionFilaRepetida = "cat.importacion.fila_repetida";

    public const string CodigoEquivalenciaRepetida = "cat.equivalencia.repetida";
    public const string CodigoMargenAlcance = "cat.margen.alcance_no_valido";
    public const string CodigoAltaUrgenteSinCentral = "cat.alta_urgente.sin_central";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-CAT-001 §7).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string entidad) =>
        new(CodigoNoExiste, $"{entidad}: no existe, o no pertenece a la empresa (SPEC-CAT-001 §5.1).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leer el registro y repita la acción (modelo-fisico §7).");

    public static ErrorRegla PermisoDenegado() =>
        new(CodigoPermisoDenegado, "No tiene el permiso para esta operación (BR-CORE-003, SPEC-CAT-001 §9).");

    public static ErrorRegla ConceptoCodigoRepetido(Guid existenteId) =>
        new(CodigoConceptoCodigoRepetido, "Ya existe un concepto con ese código interno en la empresa (BR-CAT-001).", [new DetalleError("codigo", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { id = existenteId } },
        };

    public static ErrorRegla CodigoRepetido(string valor, Guid conceptoId) =>
        new(CodigoCodigoRepetido, "Un código de barras o secundario ya existe en la empresa (FR-CAT-003).", [new DetalleError("codigos", $"«{valor}» ya es de otro concepto.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { conceptoId, codigo = valor } },
        };

    public static ErrorRegla SinExistencias() =>
        new(CodigoSinExistencias, "Un servicio o concepto comercial no maneja existencias (BR-CAT-005).", [new DetalleError("manejaExistencias", "Solo un producto puede manejar existencias.")]);

    public static ErrorRegla ReferenciaNoValida(string campo) =>
        new(CodigoReferenciaNoValida, "La categoría, la marca, la unidad de medida o el impuesto no existe o está inactivo.", [new DetalleError(campo, "No existe o está inactivo.")]);

    public static ErrorRegla SustitutoRequerido() =>
        new(CodigoSustitutoRequerido, "Un concepto sustituido necesita su sustituto (SPEC-CAT-001 §8).", [new DetalleError("sustitutoId", "Es obligatorio con el estado «sustituido».")]);

    public static ErrorRegla SustitutoNoValido() =>
        new(CodigoSustitutoNoValido, "El sustituto no puede ser el mismo concepto, ni uno inexistente o inactivo, ni formar un ciclo.", [new DetalleError("sustitutoId", "No es válido.")]);

    public static ErrorRegla CambioDeUnidadConOperaciones() =>
        new(CodigoCambioUnidadConOperaciones, "El concepto ya tiene movimientos: su unidad de medida no cambia; cree un concepto nuevo o una equivalencia (DEC-116 punto 7).");

    public static ErrorRegla ConceptoTransicion(string accion, string estado) =>
        new(CodigoConceptoTransicion, $"No se puede {accion} un concepto en estado «{estado}» (BR-CAT-004).");

    public static ErrorRegla MotivoRequerido() =>
        new(CodigoMotivoRequerido, "El motivo es obligatorio (BR-CORE-003).", [new DetalleError("motivo", "Es obligatorio.")]);

    public static ErrorRegla ClaveRepetida(string codigo, string entidad) =>
        new(codigo, $"Ya existe {entidad} con esa clave en la empresa.", [new DetalleError("clave", "Ya existe.")]);

    public static ErrorRegla CategoriaCiclo() =>
        new(CodigoCategoriaCiclo, "El padre no puede ser la categoría misma ni uno de sus descendientes.", [new DetalleError("padreId", "Formaría un ciclo.")]);

    public static ErrorRegla ConversionInvalida(string mensaje) =>
        new(CodigoUnidadConversionInvalida, "La conversión de unidades no es válida: el factor es positivo, no apunta a la misma unidad ni se repite.", [new DetalleError("conversiones", mensaje)]);

    public static ErrorRegla ClasificacionEnUso(string entidad) =>
        new(CodigoClasificacionEnUso, $"No se puede desactivar {entidad}: tiene conceptos activos.");

    public static ErrorRegla ListaMonedaNoValida() =>
        new(CodigoListaMonedaNoValida, "La moneda no es válida: en E1 solo hay MXN (DEC-116 punto 2).", [new DetalleError("monedaId", "No es válida.")]);

    public static ErrorRegla ListaInactiva() =>
        new(CodigoListaInactiva, "La lista de precios no existe o está inactiva.", [new DetalleError("listaPrecioId", "Está inactiva.")]);

    /// <summary>
    /// La lista con precios no cambia de forma: <c>cat_precio</c> no la guarda y cambiarla reinterpretaría también los precios pasados
    /// (SPEC-CAT-001 §6.1, BR-CAT-007). Para la otra forma se crea otra lista.
    /// </summary>
    public static ErrorRegla ListaImpuestoNoModificable() =>
        new(CodigoListaImpuestoNoModificable, "La lista ya tiene precios: no cambia si incluyen impuesto (BR-CAT-007). Cree otra lista.", [new DetalleError("impuestoIncluido", "No se puede cambiar.")]);

    public static ErrorRegla PrecioNegativo(string campo = "importe") =>
        new(CodigoPrecioNegativo, "Un precio no puede ser negativo (SPEC-CAT-001 §7).", [new DetalleError(campo, "No puede ser negativo.")]);

    public static ErrorRegla PrecioVigenciaPasado() =>
        new(CodigoPrecioVigenciaPasado, "Los precios pasados no se escriben: vigenteDesde no puede ser anterior a este momento (BR-CAT-002).", [new DetalleError("vigenteDesde", "Está en el pasado.")]);

    public static ErrorRegla PrecioVigenciaTraslape() =>
        new(CodigoPrecioVigenciaTraslape, "La vigencia se traslapa con la de otro precio de ese concepto y lista (DEC-116 punto 5).", [new DetalleError("vigenteDesde", "Se traslapa con otro precio.")]);

    public static ErrorRegla PrecioConceptoNoValido() =>
        new(CodigoPrecioConceptoNoValido, "El concepto no existe, está inactivo o no admite precio.", [new DetalleError("conceptoId", "No es válido.")]);

    public static ErrorRegla PrecioSinCambio() =>
        new(CodigoPrecioSinCambio, "El importe es el mismo que el vigente en ese momento.", [new DetalleError("importe", "No cambia el precio.")]);

    public static ErrorRegla PrecioNoCancelable() =>
        new(CodigoPrecioNoCancelable, "Solo se cancela un precio programado que aún no entra en vigor (DEC-116 punto 4).");

    public static ErrorRegla CambioMasivoVacio() =>
        new(CodigoCambioMasivoVacio, "El alcance del cambio masivo no alcanza ningún concepto.", [new DetalleError("alcance", "No alcanza ningún concepto.")]);

    public static ErrorRegla SimulacionRequerida() =>
        new(CodigoSimulacionRequerida, "El cambio masivo se simula antes de aplicarse: envíe «huellaDeSimulacion» de la simulación (DEC-116 punto 6).", [new DetalleError("huellaDeSimulacion", "Es obligatoria para aplicar.")]);

    public static ErrorRegla SimulacionObsoleta() =>
        new(CodigoSimulacionObsoleta, "Los precios cambiaron desde la simulación: simule de nuevo antes de aplicar.", [new DetalleError("huellaDeSimulacion", "Ya no corresponde.")]);

    public static ErrorRegla ImportacionSimulacionRequerida() =>
        new(CodigoImportacionSimulacionRequerida, "Aplicar este archivo exige simularlo antes: envíe «huella» de la simulación (DEC-116 punto 6).", [new DetalleError("huella", "Es obligatoria para aplicar.")]);

    public static ErrorRegla ImportacionSimulacionObsoleta() =>
        new(CodigoImportacionSimulacionObsoleta, "El archivo no es el que se simuló: simule de nuevo antes de aplicar.", [new DetalleError("huella", "Ya no corresponde.")]);

    public static ErrorRegla ImportacionConErrores(Guid importacionId, IReadOnlyList<DetalleError> primeros) =>
        new(CodigoImportacionConErrores, "El archivo tiene errores: no se aplicó nada (§6.2).", primeros)
        {
            Datos = new Dictionary<string, object?> { ["importacionId"] = importacionId },
        };

    public static ErrorRegla ImportacionArchivoNoValido(string mensaje) =>
        new(CodigoImportacionArchivoNoValido, "El archivo no es una plantilla de importación válida (DEC-116 punto 10).", [new DetalleError("archivo", mensaje)]);

    public static ErrorRegla ImportacionArchivoGrande(int maximo) =>
        new(CodigoImportacionArchivoGrande, $"El archivo pasa del máximo de {maximo} filas (DEC-116 punto 10).", [new DetalleError("archivo", "Demasiado grande.")]);

    public static ErrorRegla EquivalenciaRepetida() =>
        new(CodigoEquivalenciaRepetida, "Esa equivalencia ya existe.", [new DetalleError("equivalenteId", "Ya existe.")]);

    public static ErrorRegla MargenAlcance() =>
        new(CodigoMargenAlcance, "El margen mínimo es de un concepto o de una categoría, no de los dos ni de ninguno.", [new DetalleError("alcance", "Indique conceptoId o categoriaId.")]);

    public static ErrorRegla AltaUrgenteSinCentral() =>
        new(CodigoAltaUrgenteSinCentral, "El alta urgente es para cuando el catálogo lo administra el central; aquí use el alta normal (SPEC-CAT-003 §5).");

    /// <summary>Sin política activa y vigente para la lista (o su categoría), o sin precio de empresa del que sacar el rango: no se inventa un rango (SPEC-CAT-002 §4, BR-CAT-003).</summary>
    public static ErrorRegla PrecioSucursalSinPolitica(string? motivo = null) =>
        new(CodigoPrecioSucursalSinPolitica, "No hay política de precio de sucursal que aplique: sin ella no se admite precio de sucursal (BR-CAT-003).",
            [new DetalleError("listaPrecioId", motivo ?? "La lista no tiene política de precio de sucursal activa en esa fecha.")]);

    /// <summary>El importe sale del rango de la política; el rango viaja en la respuesta (AC-V2-02).</summary>
    public static ErrorRegla PrecioSucursalFueraDePolitica(RangoDePrecio rango)
    {
        ArgumentNullException.ThrowIfNull(rango);
        return new(CodigoPrecioSucursalFueraDePolitica, "El importe sale del rango que fija la política de la empresa (BR-CAT-003).", [new DetalleError("importe", "Fuera del rango de la política.")])
        {
            Datos = new Dictionary<string, object?> { ["rango"] = new Dictionary<string, object?> { ["minimo"] = rango.Minimo, ["maximo"] = rango.Maximo } },
        };
    }

    public static ErrorRegla PeticionMalFormada() =>
        new(CodigoPeticionMalFormada, "El cuerpo o los parámetros de la petición no tienen la forma esperada.");
}
