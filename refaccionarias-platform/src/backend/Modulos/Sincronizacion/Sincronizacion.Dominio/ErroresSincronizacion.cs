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
    public const string CodigoTipoFijo = "syn.dispositivo.tipo_fijo";
    public const string CodigoTransicionInvalida = "syn.dispositivo.transicion_invalida";
    public const string CodigoAltaRepetida = "syn.pc.alta_repetida";
    public const string CodigoCodigoRepetido = "syn.dispositivo.codigo_repetido";
    public const string CodigoActivacionNoValida = "syn.activacion.no_valida";
    public const string CodigoDemasiadosDesafios = "syn.desafio.demasiados_intentos";
    public const string CodigoPeticionMalFormada = "syn.peticion_mal_formada";
    public const string CodigoAltaNoValida = "syn.enlace.alta_no_valida";
    public const string CodigoEnlaceNoValido = "syn.enlace.no_valido";
    public const string CodigoEnlaceSuspendido = "syn.enlace.suspendido";
    public const string CodigoEnlaceNoActivo = "syn.enlace.no_activo";
    public const string CodigoEnlaceRevocado = "syn.enlace.revocado";
    public const string CodigoTransicionDeEnlace = "syn.enlace.transicion_invalida";
    public const string CodigoModoNoValido = "syn.enlace.modo_no_valido";
    public const string CodigoYaEnlazada = "syn.enlace.ya_enlazada";
    public const string CodigoUrlNoSegura = "syn.enlace.url_no_segura";
    public const string CodigoCentralNoDisponible = "syn.enlace.central_no_disponible";
    public const string CodigoAltaRechazada = "syn.enlace.alta_rechazada";
    public const string CodigoDemasiadosDesafiosDeEnlace = "syn.enlace.demasiados_desafios";
    public const string CodigoIdentidadNoCoincide = "syn.enlace.identidad_no_coincide";
    public const string CodigoIdentidadDistinta = "syn.enlace.identidad_distinta";
    public const string CodigoLoteConHueco = "syn.lote.hueco";
    public const string CodigoLoteDeOtraEpoca = "syn.lote.epoca";
    public const string CodigoSecuenciaUsada = "syn.lote.secuencia_usada";
    public const string CodigoNotaObligatoria = "syn.revision.nota_obligatoria";
    public const string CodigoAccionDeRevisionNoValida = "syn.revision.accion_no_valida";
    public const string CodigoNoDescartable = "syn.revision.no_descartable";
    public const string CodigoRevisionYaResuelta = "syn.revision.ya_resuelta";
    public const string CodigoRevisionOcupada = "syn.revision.ocupada";
    public const string CodigoOperacionDetenida = "syn.aplicacion.operacion_detenida";
    public const string CodigoLoteNoValido = "syn.lote.no_valido";
    public const string CodigoDemasiadasLlamadasDelEnlace = "syn.enlace.demasiadas_llamadas";
    public const string CodigoVersionNoSoportada = "syn.version.no_soportada";
    public const string CodigoLineaBaseYaHayEnvio = "syn.linea_base.ya_hay_envio";
    public const string CodigoLineaBaseSinExportadores = "syn.linea_base.sin_exportadores";
    public const string CodigoLineaBaseNoAplica = "syn.linea_base.no_aplica";
    public const string CodigoLineaBaseNoExiste = "syn.linea_base.no_existe";
    public const string CodigoLineaBaseResumenDistinto = "syn.linea_base.resumen_distinto";
    public const string CodigoLineaBaseParteDistinta = "syn.linea_base.parte_distinta";
    public const string CodigoLineaBaseIncompleta = "syn.linea_base.incompleta";
    public const string CodigoLineaBaseNoCuadra = "syn.linea_base.no_cuadra";
    public const string CodigoLineaBaseCerrada = "syn.linea_base.cerrada";
    public const string CodigoLineaBaseOcupada = "syn.linea_base.ocupada";
    public const string CodigoLineaBaseParteExcedeElTope = "syn.linea_base.parte_excede_el_tope";
    public const string CodigoVersionNoPublicable = "syn.version.no_publicable";
    public const string CodigoVersionSinClaveDeFirma = "syn.version.sin_clave_de_firma";
    public const string CodigoVersionNoExiste = "syn.version.no_existe";
    public const string CodigoVersionFirmaNoValida = "syn.version.firma_no_valida";
    public const string CodigoVersionIndiceNoValido = "syn.version.indice_no_valido";
    public const string CodigoVersionResumenDistinto = "syn.version.resumen_distinto";
    public const string CodigoVersionNoValida = "syn.version.no_valida";
    public const string CodigoVersionActivacionFallida = "syn.version.activacion_fallida";
    public const string CodigoOrdenNoPermitida = "syn.orden.no_permitida";
    public const string CodigoOrdenNoExiste = "syn.orden.no_existe";
    public const string CodigoOrdenYaResuelta = "syn.orden.ya_resuelta";
    public const string CodigoResultadoDeOrdenNoValido = "syn.orden.resultado_no_valido";
    public const string CodigoOrdenNoCancelable = "syn.orden.transicion_invalida";
    public const string CodigoEstadoDeOrdenNoValido = "syn.orden.estado_no_valido";
    public const string CodigoCambiosNoValidos = "syn.cambios.consulta_no_valida";
    public const string CodigoEmergenciaActiva = "syn.emergencia.activa";
    public const string CodigoEmergenciaSucursalEnLinea = "syn.emergencia.sucursal_en_linea";
    public const string CodigoEmergenciaNoConfigurada = "syn.emergencia.no_configurada";
    public const string CodigoReasignacionNoAlCorriente = "syn.pc.reasignacion.sucursal_no_al_corriente";
    public const string CodigoReasignacionTurnoAbierto = "syn.pc.reasignacion.turno_abierto";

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

    public static ErrorRegla TipoFijo() =>
        new(CodigoTipoFijo, "El tipo de una PC ya autorizada no se puede cambiar.");

    /// <summary>
    /// IT-693: la misma clave de idempotencia ya dio de alta una PC. La respuesta no se guarda (llevaba el código), así que solo se devuelve el
    /// <c>dispositivoId</c> para pedir «otro código»; nunca el código.
    /// </summary>
    public static ErrorRegla AltaRepetida(Guid dispositivoId) =>
        new(CodigoAltaRepetida, "Esta alta ya se pidió con la misma clave; el código se mostró una sola vez. Genere otro código para esa PC (SPEC-SYN-003 §6).")
        {
            Datos = new Dictionary<string, object?> { ["dispositivoId"] = dispositivoId },
        };

    /// <summary>IT-693: el resumen del código que manda el central ya existe en la sucursal (muy improbable); el portal pide otro código.</summary>
    public static ErrorRegla CodigoRepetido() =>
        new(CodigoCodigoRepetido, "El código de activación ya existe en la sucursal; genere otro (SPEC-SYN-002 §10).");

    public static ErrorRegla TransicionInvalida(string accion, string estadoActual) =>
        new(CodigoTransicionInvalida, $"No se puede {accion} una PC en estado '{estadoActual}' (SPEC-SYN-001 §7).");

    /// <summary>Una sola respuesta para código inexistente, vencido, usado o con demasiados intentos (DEC-094): no da pistas.</summary>
    public static ErrorRegla ActivacionNoValida() =>
        new(CodigoActivacionNoValida, "El código no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos (DEC-094).");

    public static ErrorRegla DemasiadosDesafios() =>
        new(CodigoDemasiadosDesafios, "Se pidieron demasiados desafíos sin contestar desde este origen; espere 15 minutos (DEC-212, SPEC-SYN-001 §7).");

    public static ErrorRegla PeticionMalFormada() =>
        new(CodigoPeticionMalFormada, "El cuerpo o los parámetros de la petición no tienen la forma esperada.");

    /// <summary>Una sola respuesta para código usado, vencido, inexistente o mal formado, clave que no es P-256 o demasiados intentos (SPEC-SYN-002 §7.1; SC-034, T-b).</summary>
    public static ErrorRegla AltaNoValida() =>
        new(CodigoAltaNoValida, "El código de enlace no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos, o la clave no es P-256 (SPEC-SYN-002 §7.1).");

    /// <summary>Enlace desconocido, sin alta, desafío vencido o usado, o firma que no corresponde a la clave del enlace (ADR-016).</summary>
    public static ErrorRegla EnlaceNoValido() =>
        new(CodigoEnlaceNoValido, "El enlace no se reconoce o la prueba de posesión no es válida (SPEC-SYN-002 §7.1, ADR-016).");

    public static ErrorRegla EnlaceSuspendido() =>
        new(CodigoEnlaceSuspendido, "El administrador suspendió el enlace de esta sucursal con el central (SPEC-SYN-002 §7.1).");

    /// <summary>IT-825 (SPEC-SYN-003 §6: «409 si el enlace no está activo»): el enlace de la sucursal aún no se enlazó (<c>porEnlazar</c>); el portal no emite órdenes sobre él.</summary>
    public static ErrorRegla EnlaceNoActivo() =>
        new(CodigoEnlaceNoActivo, "El enlace de esta sucursal con el central aún no está activo; termine de enlazarla antes de emitir órdenes (SPEC-SYN-003 §6).");

    public static ErrorRegla EnlaceRevocado() =>
        new(CodigoEnlaceRevocado, "El administrador revocó el enlace de esta sucursal con el central (SPEC-SYN-002 §7.1).");

    public static ErrorRegla TransicionDeEnlace(string accion, string estadoActual) =>
        new(CodigoTransicionDeEnlace, $"No se puede {accion} un enlace en estado '{estadoActual}' (SPEC-SYN-002 §6).");

    public static ErrorRegla ModoNoValido() =>
        new(CodigoModoNoValido, "El modo del enlace debe ser 'adoptar' o 'nueva' (SPEC-SYN-002 §7.1).");

    public static ErrorRegla YaEnlazada() =>
        new(CodigoYaEnlazada, "Esta sucursal ya tiene un enlace con el central; no se cambió nada (SPEC-SYN-002 §7.1).");

    public static ErrorRegla UrlNoSegura() =>
        new(CodigoUrlNoSegura, "La dirección del central debe ser absoluta y usar https:// (SPEC-SYN-002 §10: TLS obligatorio).");

    public static ErrorRegla CentralNoDisponible() =>
        new(CodigoCentralNoDisponible, "No se pudo hablar con el central, o su certificado no es válido; no se cambió nada (SPEC-SYN-002 §10).");

    public static ErrorRegla AltaRechazada(string codigoDelCentral) =>
        new(CodigoAltaRechazada, $"El central rechazó el alta ({codigoDelCentral}); no se cambió nada (SPEC-SYN-002 §7.1).");

    public static ErrorRegla IdentidadNoCoincide() =>
        new(CodigoIdentidadNoCoincide, "La organización, empresa o sucursal de este servidor no coincide con la que el central tiene para ese código; no se enlazó nada (SPEC-SYN-002 §7.1, DEC-293).");

    public static ErrorRegla DemasiadosDesafiosDeEnlace() =>
        new(CodigoDemasiadosDesafiosDeEnlace, "Se pidieron demasiados desafíos sin contestar desde este origen; espere 15 minutos (SPEC-SYN-002 §7.1, DEC-212).");

    public static ErrorRegla IdentidadDistinta() =>
        new(CodigoIdentidadDistinta, "Un evento del lote es de otra organización, empresa o sucursal que la del enlace; no se guardó ninguno (SPEC-SYN-002 §8.2, PS-55).");

    public static ErrorRegla LoteConHueco() =>
        new(CodigoLoteConHueco, "El lote empieza después del siguiente evento esperado; reenvíe desde recibidoHasta + 1 (SPEC-SYN-002 §8.2).");

    public static ErrorRegla LoteDeOtraEpoca() =>
        new(CodigoLoteDeOtraEpoca, "La época del lote no es la vigente del enlace (SPEC-SYN-002 §8.9).");

    public static ErrorRegla SecuenciaUsada() =>
        new(CodigoSecuenciaUsada, "La misma secuencia o el mismo evento ya llegó con otro contenido: el envío se detiene (SPEC-SYN-002 §7.1, §9.3).");

    public static ErrorRegla LoteNoValido() =>
        new(CodigoLoteNoValido, "El lote está vacío o sus secuencias no son consecutivas desde 'desde' en una sola época (SPEC-SYN-002 §7.1).");

    public static ErrorRegla VersionNoSoportada() =>
        new(CodigoVersionNoSoportada, "La aplicación de la sucursal es anterior a la versión mínima que acepta el central; actualícela (SPEC-SYN-002 §7.1).");

    public static ErrorRegla DemasiadasLlamadasDelEnlace() =>
        new(CodigoDemasiadasLlamadasDelEnlace, "El enlace pasó el tope de llamadas por minuto; espere el tiempo de Retry-After (SPEC-SYN-002 §10).");

    public static ErrorRegla NotaObligatoria() =>
        new(CodigoNotaObligatoria, "Toda resolución de la cola de revisión pide una nota de hasta 500 caracteres (SPEC-SYN-002 §8.4, FR-SYN-009).");

    public static ErrorRegla AccionDeRevisionNoValida() =>
        new(CodigoAccionDeRevisionNoValida, "La acción sobre una revisión es 'reintentar' o 'descartar' (SPEC-SYN-002 §8.4).");

    public static ErrorRegla NoDescartable() =>
        new(CodigoNoDescartable, "Solo se descartan eventos informativos, nunca de dinero, inventario o documentos (SPEC-SYN-002 §8.4).");

    public static ErrorRegla RevisionYaResuelta() =>
        new(CodigoRevisionYaResuelta, "La revisión ya está cerrada (SPEC-SYN-002 §8.4).");

    public const string CodigoTransicionDeSaltoDeFolios = "syn.salto_folios.transicion_invalida";
    public const string CodigoDatosInvalidosDeCore = "core.datos_invalidos";

    public static ErrorRegla TransicionDeSaltoDeFolios(string estadoActual) =>
        new(CodigoTransicionDeSaltoDeFolios, $"Solo se firma un salto de folios que falta firmar; este está '{estadoActual}' (SPEC-SYN-002 §8.9, DEC-346).");

    public static ErrorRegla MotivoDeSaltoDeFolios() =>
        new(CodigoDatosInvalidosDeCore, "Para pedir la firma del salto de folios hace falta el motivo (BR-CORE-004).",
            [new DetalleError("motivo", "Obligatorio, de 1 a 300 caracteres.")]);

    public static ErrorRegla OperacionDetenida() =>
        new(CodigoOperacionDetenida, "La operación no se pudo aplicar completa y se revirtió (SPEC-SYN-002 §8.3).");

    public static ErrorRegla RevisionOcupada() =>
        new(CodigoRevisionOcupada, "La sucursal se está aplicando en este momento; intente de nuevo (SPEC-SYN-002 §8.3).");

    public static ErrorRegla LineaBaseYaHayEnvio() =>
        new(CodigoLineaBaseYaHayEnvio, "La sucursal ya envió eventos al central: su historia no puede subir como línea base (SPEC-SYN-002 §8.6, ADR-017).");

    public static ErrorRegla LineaBaseSinExportadores() =>
        new(CodigoLineaBaseSinExportadores, "Ningún módulo exporta línea base; no se tomó nada (SPEC-SYN-002 §7.2, §8.6 paso 4).");

    public static ErrorRegla LineaBaseNoAplica() =>
        new(CodigoLineaBaseNoAplica, "La línea base solo se toma con un enlace vigente, enlazado y en modo 'adoptar' (SPEC-SYN-002 §8.6).");

    public static ErrorRegla LineaBaseNoExiste() =>
        new(CodigoLineaBaseNoExiste, "La línea base no existe o es de otra sucursal (SPEC-SYN-002 §7.1).");

    public static ErrorRegla LineaBaseResumenDistinto() =>
        new(CodigoLineaBaseResumenDistinto, "El resumen de la parte no coincide con su contenido; no se guardó (SPEC-SYN-002 §8.6 paso 4).");

    public static ErrorRegla LineaBaseParteDistinta() =>
        new(CodigoLineaBaseParteDistinta, "La parte ya se recibió con otro resumen; abra una línea base nueva (SPEC-SYN-002 §8.6 paso 4).");

    public static ErrorRegla LineaBaseIncompleta() =>
        new(CodigoLineaBaseIncompleta, "Faltan partes por recibir; suba las que faltan y cierre otra vez (SPEC-SYN-002 §8.6 paso 4).");

    public static ErrorRegla LineaBaseNoCuadra() =>
        new(CodigoLineaBaseNoCuadra, "Los totales del central no coinciden con los de la sucursal; la línea base no se aceptó y se puede repetir (SPEC-SYN-002 §8.6 paso 5).");

    public static ErrorRegla LineaBaseCerrada() =>
        new(CodigoLineaBaseCerrada, "La línea base ya no está abierta (SPEC-SYN-002 §8.6).");

    public static ErrorRegla LineaBaseOcupada() =>
        new(CodigoLineaBaseOcupada, "La sucursal se está aplicando en este momento; intente de nuevo (SPEC-SYN-002 §8.3).");

    public static ErrorRegla LineaBaseParteExcedeElTope(int filas, int bytes, int topeDeFilas, int topeDeBytes) =>
        new(CodigoLineaBaseParteExcedeElTope, $"La parte trae {filas} filas y {bytes} bytes; el tope es de {topeDeFilas} filas y {topeDeBytes} bytes por parte. No se guardó (IT-684).")
        {
            Datos = new Dictionary<string, object?> { ["filas"] = filas, ["bytes"] = bytes, ["topeDeFilas"] = topeDeFilas, ["topeDeBytes"] = topeDeBytes },
        };

    public static ErrorRegla VersionNoPublicable(IReadOnlyList<DetalleError> faltantes) =>
        new(CodigoVersionNoPublicable, "La versión no se puede publicar; revise la lista de faltantes (SPEC-SYN-002 §8.5; SPEC-SYN-003).", faltantes);

    public static ErrorRegla VersionSinClaveDeFirma() =>
        new(CodigoVersionSinClaveDeFirma, "El central no tiene configurada la clave con que firma las versiones; no se publica nada (SPEC-SYN-002 §8.5).");

    public static ErrorRegla VersionNoExiste() =>
        new(CodigoVersionNoExiste, "La versión no existe o no es de la empresa (SPEC-SYN-002 §8.5).");

    public static ErrorRegla OrdenNoPermitida() =>
        new(CodigoOrdenNoPermitida, "La orden no está en la lista cerrada o su cuerpo no es válido; no hay orden que ejecute texto, SQL ni archivos (SPEC-SYN-002 §10).");

    public static ErrorRegla OrdenNoExiste() =>
        new(CodigoOrdenNoExiste, "La orden no existe o es de otra sucursal (SPEC-SYN-002 §7.1).");

    public static ErrorRegla OrdenNoCancelable() =>
        new(CodigoOrdenNoCancelable, "Solo se cancela una orden pendiente, vigente y que ningún latido haya entregado; suspenderVenta no se cancela (SPEC-SYN-003 §6, IT-656).");

    public static ErrorRegla EstadoDeOrdenNoValido() =>
        new(CodigoEstadoDeOrdenNoValido, "El filtro de estado es 'pendiente', 'ejecutada', 'rechazada', 'vencida' o 'cancelada' (SPEC-SYN-003 §6).");

    public static ErrorRegla OrdenYaResuelta() =>
        new(CodigoOrdenYaResuelta, "La orden ya tiene otro resultado (SPEC-SYN-002 §7.1).");

    public static ErrorRegla ResultadoDeOrdenNoValido() =>
        new(CodigoResultadoDeOrdenNoValido, "El resultado de una orden es 'ejecutada', 'rechazada' o 'vencida', con detalle de hasta 500 caracteres (SPEC-SYN-002 §7.1).");

    public static ErrorRegla CambiosNoValidos() =>
        new(CodigoCambiosNoValidos, "La descarga de cambios pide 'desde' de 0 en adelante y 'limite' dentro del tope (SPEC-SYN-002 §7.1, §8.8).");

    public static ErrorRegla EmergenciaYaAbierta() =>
        new(CodigoEmergenciaActiva, "La sucursal ya tiene una emergencia abierta; solo puede haber una (ADR-015 punto 1).");

    public static ErrorRegla EmergenciaSucursalEnLinea() =>
        new(CodigoEmergenciaSucursalEnLinea, "La sucursal llamó al central hace menos del tiempo configurado; la emergencia no se abre (ADR-015 punto 2).");

    public static ErrorRegla EmergenciaNoConfigurada() =>
        new(CodigoEmergenciaNoConfigurada, "Falta capturar syn.emergencia.minutos_sin_latido; sin ese valor la emergencia no se puede abrir (ADR-015 punto 2, DV2-04).");

    /// <summary>IT-858 (SPEC-SYN-001 §6.6, DEC-338): la sucursal de origen tiene envíos pendientes o cambios del central sin confirmar.</summary>
    public static ErrorRegla ReasignacionNoAlCorriente() =>
        new(CodigoReasignacionNoAlCorriente, "La sucursal de origen no está al corriente con el central; espere a que envíe y reciba todo (SPEC-SYN-001 §6.6).");

    /// <summary>IT-858 (SPEC-SYN-001 §6.6, DEC-338): el equipo tiene un turno de caja abierto en la sucursal de origen.</summary>
    public static ErrorRegla ReasignacionTurnoAbierto() =>
        new(CodigoReasignacionTurnoAbierto, "El equipo tiene un turno de caja abierto; ciérrelo antes de reasignarlo de sucursal (SPEC-SYN-001 §6.6).");
}
