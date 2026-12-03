using Plataforma.Compartido;

namespace Plataforma.Automotriz.Dominio;

/// <summary>Todos los códigos de error de AUT, en un solo archivo. El código es estable y trazable a SPEC-AUT-001 §5.1; el mensaje nombra la regla BR cuando aplica.</summary>
public static class ErroresAutomotriz
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string CatalogoDePlataforma = "aut.catalogo.de_plataforma";
    public const string BusquedaSinCriterio = "aut.busqueda.sin_criterio";

    public const string AplicacionRepetida = "aut.aplicacion.repetida";
    public const string AplicacionReferenciaNoValida = "aut.aplicacion.referencia_no_valida";
    public const string AplicacionPosicionOLadoNoValido = "aut.aplicacion.posicion_o_lado_no_valido";
    public const string AplicacionTransicionInvalida = "aut.aplicacion.transicion_invalida";

    public const string NumeroVacio = "aut.numero.vacio";
    public const string NumeroRepetido = "aut.numero.repetido";

    public const string ReferenciaRepetida = "aut.referencia.repetida";
    public const string ReferenciaConsigoMisma = "aut.referencia.consigo_misma";
    public const string ReferenciaCicloDeSustitucion = "aut.referencia.ciclo_de_sustitucion";

    public const string VinculoRepetido = "aut.vinculo.repetido";
    public const string VinculoConceptoNoValido = "aut.vinculo.concepto_no_valido";
    public const string VinculoParteNoValida = "aut.vinculo.parte_no_valida";

    public const string UnidadConfiguracionNoValida = "aut.unidad.configuracion_no_valida";
    public const string UnidadNumeroSerieRepetido = "aut.unidad.numero_serie_repetido";
    public const string UnidadEnBaja = "aut.unidad.unidad_en_baja";
    public const string UnidadSerieNoEstandar = "aut.unidad.serie_no_estandar";

    public const string VersionArchivoNoValido = "aut.version.archivo_no_valido";
    public const string VersionArchivoDemasiadoGrande = "aut.version.archivo_demasiado_grande";
    public const string VersionNumeroNoValido = "aut.version.numero_no_valido";
    public const string VersionNumeroConOtroContenido = "aut.version.numero_con_otro_contenido";
    public const string VersionPendiente = "aut.version.pendiente";
    public const string VersionConErrores = "aut.version.con_errores";
    public const string VersionIncompleta = "aut.version.incompleta";
    public const string VersionEnProceso = "aut.version.en_proceso";
    public const string VersionTransicionInvalida = "aut.version.transicion_invalida";
    public const string VersionMotivoRequerido = "aut.version.motivo_requerido";

    public const string PaqueteFilaRepetida = "aut.paquete.fila_repetida";
    public const string PaqueteReferenciaNoValida = "aut.paquete.referencia_no_valida";
    public const string PaqueteValorNoValido = "aut.paquete.valor_no_valido";
    public const string PaqueteColumnaFaltante = "aut.paquete.columna_faltante";
    public const string PaqueteMotorRequerido = "aut.configuracion.motor_requerido";
    public const string PaqueteCicloDeSustitucion = "aut.referencia.ciclo_de_sustitucion";
    public const string PaqueteConceptoNoExiste = "aut.paquete.concepto_no_existe";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-AUT-001 §7).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string entidad) =>
        new(CodigoNoExiste, $"{entidad}: no existe, o no pertenece a la empresa (SPEC-AUT-001 §5.1).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leer el registro y repita la acción (modelo-fisico §7).");

    public static ErrorRegla DeLaPlataforma(string entidad) =>
        new(CatalogoDePlataforma, $"{entidad}: es del catálogo de la plataforma y no se edita desde una empresa (SPEC-AUT-001 §9).");

    public static ErrorRegla ArchivoNoValido(string causa) =>
        new(VersionArchivoNoValido, $"El archivo no es un paquete válido: {causa} (SPEC-AUT-001 §5.1; DEC-156).");

    public static ErrorRegla ArchivoDemasiadoGrande(string causa) =>
        new(VersionArchivoDemasiadoGrande, $"El archivo es demasiado grande: {causa} (SPEC-AUT-001 §5.1).");

    public static ErrorRegla NumeroDeVersionNoValido(int mayor) =>
        new(VersionNumeroNoValido, $"El número debe ser mayor que {mayor}, la mayor versión ya activada o reemplazada (BR-AUT-005).", [new DetalleError("numero", $"Debe ser mayor que {mayor}.")]);

    public static ErrorRegla NumeroDeVersionConOtroContenido(int numero) =>
        new(VersionNumeroConOtroContenido, $"La versión {numero} ya existe con otro contenido; descártela o use un número mayor (BR-AUT-005).", [new DetalleError("numero", "Ya existe con otro contenido.")]);

    public static ErrorRegla VersionPendienteError(int numero) =>
        new(VersionPendiente, $"Ya hay una versión pendiente ({numero}) en este alcance: actívela o descártela antes de cargar otra (DEC-156).");

    public static ErrorRegla VersionConErroresError() =>
        new(VersionConErrores, "La versión tiene errores por fila y no puede activarse (SPEC-AUT-001 §7).");

    public static ErrorRegla VersionIncompletaError() =>
        new(VersionIncompleta, "La versión está incompleta: reenvíe el archivo o descártela (SPEC-AUT-001 §5.1).");

    public static ErrorRegla VersionEnProcesoError() =>
        new(VersionEnProceso, "La versión se está cargando (SPEC-AUT-001 §5.1).");

    public static ErrorRegla VersionTransicion(string estado, string accion) =>
        new(VersionTransicionInvalida, $"La versión está {estado}: no se puede {accion} (SPEC-AUT-001 §5.1).");

    public static ErrorRegla MotivoDeDescarteRequerido() =>
        new(VersionMotivoRequerido, "El motivo es obligatorio para descartar una versión (SPEC-AUT-001 §5.1).", [new DetalleError("motivo", "Es obligatorio.")]);

    public static ErrorRegla AplicacionYaExiste(Guid existenteId) =>
        new(AplicacionRepetida, "Ya existe una aplicación de esa parte a esa configuración, con la misma posición y lado (BR-AUT-001; SPEC-AUT-001 §7).", [new DetalleError("parteReferenciaId", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { id = existenteId } },
        };

    public static ErrorRegla AplicacionSinReferencia(string campo) =>
        new(AplicacionReferenciaNoValida, "La parte o la configuración no existe (BR-AUT-001).", [new DetalleError(campo, "No existe.")]);

    public static ErrorRegla PosicionOLadoNoValido(string campo, IReadOnlyList<string> validos) =>
        new(AplicacionPosicionOLadoNoValido, "La posición o el lado no es un valor del catálogo (SPEC-AUT-001 §5.1).", [new DetalleError(campo, "Valores: " + string.Join(", ", validos) + ".")]);

    public static ErrorRegla AplicacionTransicion(string estado) =>
        new(AplicacionTransicionInvalida, $"La aplicación ya está {estado}: no se puede revisar (BR-AUT-007).");

    public static ErrorRegla NumeroVacioError(string campo) =>
        new(NumeroVacio, "El número no deja ningún carácter al normalizarlo (SPEC-AUT-001 §7; BR-AUT-003).", [new DetalleError(campo, "Es obligatorio.")]);

    public static ErrorRegla NumeroYaExiste(Guid existenteId) =>
        new(NumeroRepetido, "El concepto ya tiene ese número alterno (BR-AUT-003).", [new DetalleError("numero", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { id = existenteId } },
        };

    public static ErrorRegla ReferenciaYaExiste(Guid existenteId) =>
        new(ReferenciaRepetida, "Ya existe esa referencia cruzada: mismo par y tipo; en una equivalencia (A, B) es lo mismo que (B, A) (BR-AUT-004).", [new DetalleError("numeroDestino", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { id = existenteId } },
        };

    public static ErrorRegla ReferenciaConsigo() =>
        new(ReferenciaConsigoMisma, "Un número no puede ser equivalente ni sustituto de sí mismo (BR-AUT-004).", [new DetalleError("numeroDestino", "Es el mismo número que el origen.")]);

    public static ErrorRegla CicloDeSustitucion() =>
        new(ReferenciaCicloDeSustitucion, "La sustitución formaría un ciclo: A sustituida por B y B por A, directa o por una cadena (BR-AUT-004).", [new DetalleError("numeroDestino", "Forma un ciclo de sustitución.")]);

    public static ErrorRegla VinculoYaExiste(Guid existenteId) =>
        new(VinculoRepetido, "El concepto ya está vinculado a esa parte (FR-AUT-004).", [new DetalleError("parteReferenciaId", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { id = existenteId } },
        };

    public static ErrorRegla VinculoConcepto() =>
        new(VinculoConceptoNoValido, "El concepto no existe, está inactivo o no es un producto (FR-AUT-004).", [new DetalleError("conceptoId", "No es válido.")]);

    public static ErrorRegla VinculoParte() =>
        new(VinculoParteNoValida, "La parte de referencia no existe (FR-AUT-004).", [new DetalleError("parteReferenciaId", "No existe.")]);

    public static ErrorRegla UnidadSinConfiguracion() =>
        new(UnidadConfiguracionNoValida, "La configuración vehicular no existe (FR-AUT-011).", [new DetalleError("configuracionId", "No existe.")]);

    public static ErrorRegla UnidadSerieRepetida(Guid unidadId) =>
        new(UnidadNumeroSerieRepetido, "Otra unidad de la empresa ya tiene ese número de serie (modelo-logico §4).", [new DetalleError("numeroSerie", "Ya existe.")])
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { unidadId } },
        };

    public static ErrorRegla UnidadDeBaja() =>
        new(UnidadEnBaja, "La unidad está en baja: no se le cambian los datos de vehículo (FR-AUT-011).");

    /// <summary>El tipo de parte depende del motor y la configuración no lo trae (BR-AUT-002). <paramref name="motores"/> son las configuraciones del mismo modelo y año.</summary>
    public static ErrorRegla MotorRequerido(IReadOnlyList<Contratos.MotorDisponible> motores) =>
        new(Contratos.ErroresDeCompatibilidad.MotorRequerido, "El tipo de parte depende del motor y la configuración no lo trae (BR-AUT-002).")
        {
            Datos = new Dictionary<string, object?> { ["motores"] = motores },
        };
}

/// <summary>Validaciones de forma de los campos de texto de AUT. Cada una agrega su error al detalle y devuelve el valor limpio.</summary>
public static class ValidacionAutomotriz
{
    public static string Texto(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var limpio = (valor ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
        }
        else if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }
        else if (limpio.Any(char.IsControl))
        {
            errores.Add(new DetalleError(campo, "No puede llevar caracteres de control."));
        }

        return limpio;
    }

    public static string? TextoOpcional(string campo, string? valor, int maximo, List<DetalleError> errores) =>
        string.IsNullOrWhiteSpace(valor) ? null : Texto(campo, valor, maximo, errores);

    /// <summary>Un número de parte: obligatorio y de largo acotado. Devuelve el original recortado y el normalizado, que queda vacío si no deja ningún carácter (SPEC-AUT-001 §7): quien llama responde <see cref="ErroresAutomotriz.NumeroVacioError"/>.</summary>
    public static string Numero(string campo, string? valor, List<DetalleError> errores, out string normalizado, ReglaDeMarca? regla = null)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var original = (valor ?? string.Empty).Trim();
        normalizado = string.Empty;
        if (original.Length == 0 || original.Length > NormalizadorNumeroParte.LongitudMaxima || original.Any(char.IsControl))
        {
            errores.Add(new DetalleError(campo, original.Length > NormalizadorNumeroParte.LongitudMaxima ? $"No puede pasar de {NormalizadorNumeroParte.LongitudMaxima} caracteres." : "Es obligatorio."));
            return original;
        }

        // Un número que no deja nada al normalizarlo no es un dato mal formado sino aut.numero.vacio: lo responde quien llama al ver normalizado vacío.
        normalizado = NormalizadorNumeroParte.Normalizar(original, regla);
        return original;
    }
}
