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

    // IT-398 (OC-07; SPEC-TAL-001 §6.1 puntos 4 a 6). Los de conflicto (409) los mapea la ruta: no terminan en un sufijo que el canal reconozca.
    public const string ClienteNoValido = "tal.cliente.no_valido";
    public const string ClienteBloqueado = "tal.cliente.bloqueado";
    public const string UnidadNoValida = "tal.unidad.no_valida";
    public const string PropietarioDeLaUnidad = "BR-TER-004";
    public const string CamposObligatorios = "BR-TAL-020";
    public const string ListaNoVigente = "tal.lista.no_vigente";
    public const string ListaRepetida = "tal.lista.repetida";
    public const string LecturaMenor = "tal.recepcion.lectura_menor";
    public const string UnidadConOrdenAbierta = "tal.unidad.con_orden_abierta";
    public const string CitaNoValida = "tal.cita.no_valida";
    public const string OrdenYaAbierta = "tal.orden.ya_abierta";
    public const string RecepcionCambio = "tal.recepcion.cambio";
    public const string RecepcionYaAceptada = "tal.recepcion.ya_aceptada";
    public const string ArchivoNoValido = "tal.archivo.no_valido";

    // IT-399 (OC-08; SPEC-TAL-003 §6.1 puntos 1 y 4). «ya_registrado/a» responde 409 por su sufijo; los demás conflictos los mapea la ruta.
    public const string TecnicoUsuarioNoValido = "tal.tecnico.usuario_no_valido";
    public const string TecnicoYaRegistrado = "tal.tecnico.ya_registrado";
    public const string TecnicoConTrabajoAbierto = "tal.tecnico.con_trabajo_abierto";
    public const string TecnicoInactivo = "tal.tecnico.inactivo";
    public const string BahiaCodigoRepetido = "tal.bahia.codigo_repetido";
    public const string BahiaOcupada = "tal.bahia.ocupada";
    public const string BahiaInactiva = "tal.bahia.inactiva";
    public const string RecepcionSinAceptacion = "tal.recepcion.sin_aceptacion";
    public const string AsignacionMotivoRequerido = "tal.asignacion.motivo_requerido";
    public const string AsignacionYaRegistrada = "tal.asignacion.ya_registrada";
    public const string AsignacionNoRetirable = "tal.asignacion.no_retirable";
    public const string OrdenEstadoNoAdmitido = "tal.orden.estado_no_admitido";

    // IT-498 (OC-09; SPEC-TAL-002 §6.1 puntos 1 y 4). «ya_registrado» y «no_abierto» son códigos propuestos (la especificación no da el del identificador repetido ni el del hallazgo cerrado).
    public const string HallazgoYaPresupuestado = "tal.hallazgo.ya_presupuestado";
    public const string HallazgoYaRegistrado = "tal.hallazgo.ya_registrado";
    public const string HallazgoNoAbierto = "tal.hallazgo.no_abierto";
    public const string PresupuestoEstadoNoValido = "tal.presupuesto.estado_no_valido";
    public const string PresupuestoBorradorAbierto = "tal.presupuesto.borrador_abierto";
    public const string PresupuestoSinBorrador = "tal.presupuesto.sin_borrador";
    public const string PresupuestoYaRegistrado = "tal.presupuesto.ya_registrado";
    public const string LineaPrecioNoAdmitido = "tal.linea.precio_no_admitido";
    public const string LineaManoObraLibreNoConfigurada = "tal.linea.mano_obra_libre_no_configurada";
    public const string LineaYaRegistrada = "tal.linea.ya_registrada";
    public const string LineaNoEditable = "tal.linea.no_editable";
    public const string AlmacenNoDefinido = "tal.almacen.no_definido";

    // SPEC-TAL-002 §6.1 punto 4 (IT-508, OC-10): enviar.
    public const string PresupuestoSinLineas = "tal.presupuesto.sin_lineas";
    public const string PresupuestoVigenciaNoConfigurada = "tal.presupuesto.vigencia_no_configurada";
    public const string PresupuestoDesactualizado = "tal.presupuesto.desactualizado";

    // SPEC-TAL-002 §6.1 punto 4, «Autorizar» (IT-519, OC-11).
    public const string PresupuestoVersionNoVigente = "tal.presupuesto.version_no_vigente";
    public const string PresupuestoVencido = "tal.presupuesto.vencido";
    public const string AutorizacionDelCliente = "BR-TAL-004";
    public const string AutorizacionYaRegistrada = "tal.autorizacion.ya_registrada";
    public const string CargoDiagnosticoNoConfigurado = "tal.diagnostico.cargo_no_configurado";

    // SPEC-TAL-002 §6.1 punto 4, «Corregir» (IT-526, OC-13).
    public const string AutorizacionLineaConTrabajo = "tal.autorizacion.linea_con_trabajo";
    public const string AutorizacionSinLineas = "tal.autorizacion.sin_lineas";

    // SPEC-TAL-003 §6.1 puntos 4 y 5 (IT-523, OC-12): solicitar, entregar, devolver y ajustar lo requerido.
    public const string LineaNoSurtible = "BR-TAL-003";
    public const string ExcedeAutorizado = "BR-TAL-008";
    public const string DevolucionExcede = "BR-TAL-009";
    public const string SinExistencia = "BR-INV-006";
    public const string TecnicoNoAsignado = "tal.tecnico.no_asignado";
    public const string AlmacenDistinto = "tal.refaccion.almacen_distinto";
    public const string NadaPendiente = "tal.refaccion.nada_pendiente";
    public const string NoRequeridaExcede = "tal.refaccion.no_requerida_excede";
    public const string EntregaYaRegistrada = "tal.entrega_refaccion.ya_registrada";
    public const string EntregaNoValida = "tal.devolucion.entrega_no_valida";

    // SPEC-TAL-003 §6.1 puntos 4 y 6 (IT-528, OC-14): sustitución. «ya_registrada» es el código propuesto del sustitucionId repetido (§6.1 punto 1).
    public const string SustitucionMismoConcepto = "tal.sustitucion.mismo_concepto";
    public const string SustitucionNoProducto = "BR-CAT-005";
    public const string SustitucionExcedePendiente = "tal.sustitucion.excede_pendiente";
    public const string SustitucionYaRegistrada = "tal.sustitucion.ya_registrada";
    public const string PresupuestoVersionAbierta = "tal.presupuesto.version_abierta";

    // IT-530 (OC-15; SPEC-TAL-003 §6.1 puntos 4 y 8): actividades, tramos y terminar el trabajo.
    public const string ActividadYaRegistrada = "tal.actividad.ya_registrada";
    public const string ActividadTransicionInvalida = "tal.actividad.transicion_invalida";
    public const string TecnicoConActividadEnCurso = "tal.tecnico.con_actividad_en_curso";
    public const string AsignacionRequerida = "tal.asignacion.requerida";
    public const string AsignacionActividadAbierta = "tal.asignacion.actividad_abierta";
    public const string TramoTraslapado = "tal.actividad.tramo_traslapado";
    public const string TrabajoIncompleto = "tal.orden.trabajo_incompleto";
    public const string LineaConTrabajoHecho = "tal.linea.con_trabajo_hecho";

    // IT-531 (OC-16; SPEC-TAL-001 §6 «Cancelar», SPEC-TAL-004 §6.1 punto 9): cancelar la orden y clasificar lo que no regresa.
    public const string ConsumoSinClasificar = "BR-TAL-017";
    public const string ClasificadoExcedeConsumo = "BR-TAL-021";
    public const string AnticipoPendiente = "tal.orden.anticipo_pendiente";
    public const string DevolucionConsumoClasificado = "tal.devolucion.consumo_clasificado";

    /// <summary>Los códigos que responden 409 (el canal solo reconoce unos sufijos).</summary>
    public static bool EsConflicto(string codigo) =>
        codigo is OrdenYaAbierta or UnidadConOrdenAbierta or RecepcionCambio or RecepcionYaAceptada or CodigoVersionObsoleta or OrdenTransicionInvalida or BahiaCodigoRepetido or OrdenEstadoNoAdmitido
            or TecnicoYaRegistrado or AsignacionYaRegistrada or HallazgoYaPresupuestado or HallazgoYaRegistrado or HallazgoNoAbierto or PresupuestoEstadoNoValido or PresupuestoBorradorAbierto
            or PresupuestoSinBorrador or PresupuestoYaRegistrado or LineaYaRegistrada or LineaNoEditable or PresupuestoVersionNoVigente or AutorizacionYaRegistrada or EntregaYaRegistrada
            or SustitucionYaRegistrada or PresupuestoVersionAbierta or ActividadYaRegistrada or ActividadTransicionInvalida or TecnicoConActividadEnCurso
            or AsignacionActividadAbierta or CalidadYaRegistrada or CalidadYaAprobada or CierreYaRegistrado or ComplementarioYaVigente or EntregaUnidadYaRegistrada;

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) => new(CodigoDatosInvalidos, "Revise los datos: alguno no es válido.", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string que) => new(CodigoNoExiste, $"{que} no existe.");

    public static ErrorRegla VersionObsoleta(string que) => new(CodigoVersionObsoleta, $"{que} cambió desde que se consultó; vuelva a consultar.");

    public static ErrorRegla Cliente() => new(ClienteNoValido, "El cliente no existe, está inactivo, no es cliente o es «público en general» (BR-TAL-001).");

    public static ErrorRegla ClienteEstaBloqueado() => new(ClienteBloqueado, "El cliente está bloqueado para ventas.");

    public static ErrorRegla Unidad() => new(UnidadNoValida, "La unidad no existe o está de baja.");

    public static ErrorRegla OtroPropietario(Guid id, string? nombre) =>
        new(PropietarioDeLaUnidad, "La unidad pertenece a otro cliente (BR-TER-004): cambie su propietario antes de abrir la orden.")
        {
            Datos = new Dictionary<string, object?> { ["propietarioActual"] = new { id, nombre } },
        };

    public static ErrorRegla Faltantes(IReadOnlyList<DetalleError> detalle) => new(CamposObligatorios, "Faltan datos obligatorios de la recepción (BR-TAL-020).", detalle);

    public static ErrorRegla ListaFueraDeVigencia() => new(ListaNoVigente, "La lista de verificación no es la vigente para el tipo de unidad.", [new DetalleError("recepcion.listaId", "No es la lista vigente.")]);

    public static ErrorRegla ListaDuplicada() => new(ListaRepetida, "Ya hay otra lista activa para ese tipo de unidad y momento.");

    public static ErrorRegla LecturaMenorQueLaUltima(decimal ultima) =>
        new(LecturaMenor, "La lectura es menor que la última registrada: agregue la nota que lo explica.", [new DetalleError("recepcion.lecturaMenorNota", "Es obligatoria con una lectura menor.")])
        {
            Datos = new Dictionary<string, object?> { ["ultimaLectura"] = ultima },
        };

    public static ErrorRegla ConOrdenAbierta(IReadOnlyList<object> ordenes) =>
        new(UnidadConOrdenAbierta, "La unidad ya tiene una orden abierta: confirme para abrir otra.") { Datos = new Dictionary<string, object?> { ["ordenes"] = ordenes } };

    public static ErrorRegla Cita() => new(CitaNoValida, "La cita no es válida: debe estar agendada, ser de la sucursal y del mismo cliente.", [new DetalleError("citaId", "No es válida.")]);

    public static ErrorRegla YaAbierta(Guid ordenId, string? folio) =>
        new(OrdenYaAbierta, "Esa orden ya se abrió.") { Datos = new Dictionary<string, object?> { ["ordenId"] = ordenId, ["folio"] = folio } };

    public static ErrorRegla CambioDeRecepcion() => new(RecepcionCambio, "La recepción cambió mientras se firmaba: vuelva a consultarla.");

    public static ErrorRegla YaAceptada() => new(RecepcionYaAceptada, "La recepción ya está firmada y no se edita; anote lo nuevo como hallazgo o fotografía.");

    public static ErrorRegla ArchivoInvalido(string campo) =>
        new(ArchivoNoValido, "El archivo no es una imagen o PDF subido a la firma de ingreso de esta orden.", [new DetalleError(campo, "No es válido.")]);

    /// <summary>Editar o aceptar una orden entregada o cancelada: la tabla B no tiene salida desde un estado final (no se inventa otro código).</summary>
    public static ErrorRegla Cerrada(string estado) => TransicionInvalida(estado, estado);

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

    public static ErrorRegla UsuarioDeTecnicoNoValido() =>
        new(TecnicoUsuarioNoValido, "El usuario no existe, está inactivo o no es de la empresa.", [new DetalleError("usuarioId", "No es un usuario activo de la empresa.")]);

    public static ErrorRegla TecnicoRepetido() => new(TecnicoYaRegistrado, "Ese usuario ya es técnico de esta sucursal.");

    public static ErrorRegla TecnicoConTrabajo(IReadOnlyList<string> folios) =>
        new(TecnicoConTrabajoAbierto, "El técnico tiene asignaciones vigentes: ciérrelas antes de desactivarlo.") { Datos = new Dictionary<string, object?> { ["folios"] = folios } };

    public static ErrorRegla TecnicoNoActivo() => new(TecnicoInactivo, "El técnico está inactivo y no se puede asignar.", [new DetalleError("tecnicoId", "Está inactivo.")]);

    public static ErrorRegla BahiaRepetida() => new(BahiaCodigoRepetido, "Ya hay una bahía con ese código en la sucursal.", [new DetalleError("codigo", "Ya existe.")]);

    public static ErrorRegla BahiaConOrdenes(IReadOnlyList<string> folios) =>
        new(BahiaOcupada, "La bahía está ocupada por órdenes con asignación vigente: ciérrelas antes de desactivarla.") { Datos = new Dictionary<string, object?> { ["folios"] = folios } };

    public static ErrorRegla BahiaNoActiva() => new(BahiaInactiva, "La bahía está inactiva y no se puede asignar.", [new DetalleError("bahiaId", "Está inactiva.")]);

    public static ErrorRegla SinAceptacion() =>
        new(RecepcionSinAceptacion, "La recepción no tiene la aceptación del cliente ni el motivo de su falta: regístrelos antes de asignar el diagnóstico (DEC-209, D4).");

    public static ErrorRegla MotivoDeCambioRequerido() =>
        new(AsignacionMotivoRequerido, "Ya hay una asignación vigente de ese papel: indique el motivo del cambio.", [new DetalleError("motivoCambio", "Es obligatorio al reasignar.")]);

    public static ErrorRegla AsignacionRepetida(object? guardada) =>
        new(AsignacionYaRegistrada, "Esa asignación ya se registró.") { Datos = new Dictionary<string, object?> { ["asignacion"] = guardada } };

    public static ErrorRegla NoSeRetira(string papel) =>
        new(AsignacionNoRetirable, $"Solo se retira una asignación de apoyo; la de {papel} se cambia reasignando.");

    /// <summary>La operación no se admite en el estado de la orden (409). <c>estado</c> va al nivel del error, en camelCase.</summary>
    public static ErrorRegla EstadoNoAdmitido(string estado) =>
        new(OrdenEstadoNoAdmitido, $"La operación no se admite con la orden en «{EstadosDeOrden.ACamelCase(estado)}».") { Datos = new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.ACamelCase(estado) } };

    public static ErrorRegla YaPresupuestado() => new(HallazgoYaPresupuestado, "El hallazgo ya está citado en un presupuesto enviado y no se edita.");

    public static ErrorRegla HallazgoRepetido(object? guardado) => new(HallazgoYaRegistrado, "Ese hallazgo ya se registró.") { Datos = new Dictionary<string, object?> { ["hallazgo"] = guardado } };

    public static ErrorRegla HallazgoCerrado(string estado) =>
        new(HallazgoNoAbierto, $"El hallazgo está «{estado}»: solo se edita, descarta o atiende uno abierto.") { Datos = new Dictionary<string, object?> { ["estado"] = estado } };

    public static ErrorRegla PresupuestoEnEstadoNoValido(string estadoDeOrden) =>
        new(PresupuestoEstadoNoValido, $"Con la orden en «{EstadosDeOrden.ACamelCase(estadoDeOrden)}» no se crea esa versión del presupuesto.") { Datos = new Dictionary<string, object?> { ["estado"] = EstadosDeOrden.ACamelCase(estadoDeOrden) } };

    public static ErrorRegla BorradorAbierto(int version) =>
        new(PresupuestoBorradorAbierto, "La orden ya tiene una versión abierta del presupuesto.") { Datos = new Dictionary<string, object?> { ["version"] = version } };

    public static ErrorRegla SinBorrador() => new(PresupuestoSinBorrador, "La orden no tiene un presupuesto en borrador: cree una versión antes de agregar líneas.");

    public static ErrorRegla PresupuestoRepetido(object? guardado) => new(PresupuestoYaRegistrado, "Esa versión ya se creó.") { Datos = new Dictionary<string, object?> { ["presupuesto"] = guardado } };

    public static ErrorRegla PrecioNoAdmitido() =>
        new(LineaPrecioNoAdmitido, "Este tipo de línea toma el precio de lista: no admite precio convenido.", [new DetalleError("precioConvenido", "No se admite en este tipo de línea.")]);

    public static ErrorRegla ManoObraLibreNoConfigurada() =>
        new(LineaManoObraLibreNoConfigurada, "No hay concepto de mano de obra libre configurado (tal.concepto_mano_obra_libre).", [new DetalleError("conceptoId", "Elija un servicio del catálogo.")]);

    public static ErrorRegla LineaRepetida() => new(LineaYaRegistrada, "Esa línea ya se registró.");

    public static ErrorRegla LineaFueraDelBorrador() => new(LineaNoEditable, "Solo se cambia o retira una línea propuesta del borrador vigente.");

    public static ErrorRegla VersionNoEnviable(string estadoDelPresupuesto) =>
        new(PresupuestoEstadoNoValido, $"La versión está «{estadoDelPresupuesto}»: no admite esta operación.") { Datos = new Dictionary<string, object?> { ["estadoPresupuesto"] = estadoDelPresupuesto } };

    public static ErrorRegla SinLineas() => new(PresupuestoSinLineas, "El presupuesto no tiene líneas: agregue al menos una antes de enviarlo.");

    public static ErrorRegla VigenciaNoConfigurada() =>
        new(PresupuestoVigenciaNoConfigurada, "No hay vigencia de presupuestos configurada (tal.presupuesto_vigencia_dias, de 1 a 365 días): sin ella no se envía.");

    /// <summary>El total recalculado con los precios de hoy no es el que se vio: nadie presenta un total que no vio. <c>calculo</c> lleva el presupuesto recalculado (con la visibilidad de quien pide).</summary>
    public static ErrorRegla Desactualizado(object calculo) =>
        new(PresupuestoDesactualizado, "Los precios cambiaron desde que se consultó el presupuesto: revise el total nuevo y vuelva a enviarlo.") { Datos = new Dictionary<string, object?> { ["calculo"] = calculo } };

    public static ErrorRegla SinAlmacen() =>
        new(AlmacenNoDefinido, "No hay almacén de surtido: configure tal.almacen_surtido o ven.almacen_venta, o indique el almacén.", [new DetalleError("almacenId", "No hay almacén por omisión.")]);

    /// <summary>La versión no está enviada, ya no es la vigente o su huella no es la que vio el cliente: la firma no sirve. <c>versionVigente</c> es la enviada de hoy (nula si no hay).</summary>
    public static ErrorRegla VersionNoVigente(int? versionVigente) =>
        new(PresupuestoVersionNoVigente, "La versión del presupuesto no es la vigente o cambió desde que el cliente la vio: vuelva a consultarla.")
        {
            Datos = new Dictionary<string, object?> { ["versionVigente"] = versionVigente },
        };

    public static ErrorRegla Vencido() => new(PresupuestoVencido, "El presupuesto está vencido: cree una versión nueva con los precios de hoy.");

    public static ErrorRegla Autorizacion(IReadOnlyList<DetalleError> detalle) => new(AutorizacionDelCliente, "La autorización del cliente no está completa (BR-TAL-004).", detalle);

    public static ErrorRegla AutorizacionRepetida(object? existente) =>
        new(AutorizacionYaRegistrada, "Esa autorización ya se registró.") { Datos = new Dictionary<string, object?> { ["autorizacion"] = existente } };

    /// <summary>422: líneas que solo admiten la decisión que tenían (realizadas, canceladas, con sustituta viva o, para rechazarse, con consumo neto).</summary>
    public static ErrorRegla LineasConTrabajo(IReadOnlyList<Guid> lineas) =>
        new(AutorizacionLineaConTrabajo, "Hay líneas con trabajo, entregas o sustituta: solo admiten la decisión que tenían. Primero se devuelve la pieza o se ajusta lo requerido.",
            [new DetalleError("lineasRechazadas", "Solo admiten la decisión que tenían.")])
        {
            Datos = new Dictionary<string, object?> { ["lineas"] = lineas },
        };

    /// <summary>422: la corrección dejaría la orden sin ninguna línea autorizada; lo que corresponde es cancelarla.</summary>
    public static ErrorRegla SinLineasAutorizadas() =>
        new(AutorizacionSinLineas, "La corrección dejaría la orden sin ninguna línea autorizada: lo que corresponde es cancelar la orden.", [new DetalleError("lineasAutorizadas", "Debe quedar al menos una.")]);

    public static ErrorRegla EvidenciaInvalida() =>
        new(ArchivoNoValido, "La evidencia no es un archivo subido a la autorización de esta orden, o ya respalda otra autorización.", [new DetalleError("evidenciaArchivoId", "No es válido.")]);

    public static ErrorRegla NoSurtible() =>
        new(LineaNoSurtible, "Solo se surte una línea de refacción autorizada por el cliente (BR-TAL-003).", [new DetalleError("lineaId", "No es una refacción autorizada.")]);

    /// <summary>Lo entregado neto más lo no requerido más lo pedido pasaría de lo autorizado; <c>pendiente</c> va al nivel del error.</summary>
    public static ErrorRegla Excede(decimal pendiente) =>
        new(ExcedeAutorizado, "La cantidad pasa de lo autorizado pendiente de entregar (BR-TAL-008): una pieza más exige un presupuesto complementario.", [new DetalleError("cantidad", "Excede lo pendiente.")])
        {
            Datos = new Dictionary<string, object?> { ["pendiente"] = pendiente },
        };

    public static ErrorRegla DevolucionMayor(decimal devolvible) =>
        new(DevolucionExcede, "No se devuelve más de lo que queda de esa entrega (BR-TAL-009).", [new DetalleError("cantidad", "Excede lo devolvible.")])
        {
            Datos = new Dictionary<string, object?> { ["devolvible"] = devolvible },
        };

    /// <summary>Sin existencia para entregar (BR-INV-006); <c>disponible</c> es lo que la línea tiene reservado para entregar ahora.</summary>
    public static ErrorRegla SinExistenciaParaEntregar(decimal disponible) =>
        new(SinExistencia, "No hay existencia suficiente para entregar esa cantidad (BR-INV-006); la orden no cambia de estado.", [new DetalleError("cantidad", "Sin existencia.")])
        {
            Datos = new Dictionary<string, object?> { ["disponible"] = disponible },
        };

    public static ErrorRegla NoAsignado() =>
        new(TecnicoNoAsignado, "El técnico no tiene una asignación vigente en esta orden.", [new DetalleError("tecnicoId", "No está asignado a la orden.")]);

    public static ErrorRegla OtroAlmacen() =>
        new(AlmacenDistinto, "La refacción se surte del almacén de su línea; para surtir de otro, se traspasa la pieza.", [new DetalleError("almacenId", "No es el almacén de la línea.")]);

    public static ErrorRegla SinPendiente() => new(NadaPendiente, "No hay refacciones pendientes de entregar en lo pedido.");

    public static ErrorRegla NoRequeridaMayor(decimal maximo) =>
        new(NoRequeridaExcede, "Lo no requerido va de cero a lo autorizado menos lo consumido.", [new DetalleError("cantidadNoRequerida", "Excede lo que se puede dejar de requerir.")])
        {
            Datos = new Dictionary<string, object?> { ["maximo"] = maximo },
        };

    public static ErrorRegla EntregaRepetida(object? guardada) =>
        new(EntregaYaRegistrada, "Esa entrega ya estaba registrada.") { Datos = new Dictionary<string, object?> { ["entrega"] = guardada } };

    public static ErrorRegla EntregaOriginalInvalida() =>
        new(EntregaNoValida, "La entrega original no es una entrega de esta línea.", [new DetalleError("entregaOriginalId", "No es válida.")]);

    public static ErrorRegla SinAlmacenNoVendible() =>
        new(AlmacenNoDefinido, "La pieza no vendible necesita un almacén no vendible: indique almacenDestinoId o deje uno solo en la sucursal.",
            [new DetalleError("almacenDestinoId", "No hay un único almacén no vendible.")]);

    public static ErrorRegla DestinoNoValido() =>
        DatoInvalido("almacenDestinoId", "Debe ser un almacén activo y no vendible de la sucursal.");

    public static ErrorRegla MismoConcepto() =>
        new(SustitucionMismoConcepto, "La sustitución es por otro concepto: para cambiar la cantidad se ajusta lo requerido.", [new DetalleError("conceptoId", "Es el mismo concepto de la línea.")]);

    public static ErrorRegla SustitutoNoProducto() =>
        new(SustitucionNoProducto, "Una refacción se sustituye por un producto: un servicio o un concepto comercial no maneja existencias (BR-CAT-005).",
            [new DetalleError("conceptoId", "Debe ser un producto activo de la empresa.")]);

    /// <summary>La original no tiene esa cantidad pendiente (se entregó mientras tanto): primero se devuelve la pieza o se descarta el complementario. <c>lineaId</c> va al nivel del error.</summary>
    public static ErrorRegla ExcedePendiente(Guid lineaId, decimal pendiente) =>
        new(SustitucionExcedePendiente, "La línea original ya no tiene esa cantidad pendiente: primero se devuelve la pieza o se descarta el complementario.", [new DetalleError("cantidad", "Excede lo pendiente de la original.")])
        {
            Datos = new Dictionary<string, object?> { ["lineaId"] = lineaId, ["pendiente"] = pendiente },
        };

    public static ErrorRegla SustitucionRepetida(object? guardada) =>
        new(SustitucionYaRegistrada, "Esa sustitución ya estaba registrada.") { Datos = new Dictionary<string, object?> { ["sustitucion"] = guardada } };

    public static ErrorRegla VersionAbierta(int version) =>
        new(PresupuestoVersionAbierta, "Hay un complementario enviado sin respuesta: cree antes su versión siguiente.") { Datos = new Dictionary<string, object?> { ["version"] = version } };

    /// <summary>Ajustar lo requerido por debajo de lo que reemplazan las sustitutas vivas (§6.1 punto 4): la especificación no da código, va como dato inválido con <c>minimo</c>.</summary>
    public static ErrorRegla NoRequeridaMenorQueSustituida(decimal minimo) =>
        new(CodigoDatosInvalidos, "Lo no requerido no baja de lo que reemplaza una sustituta viva: para revivir la original, primero se ajusta la sustituta.",
            [new DetalleError("cantidadNoRequerida", $"No puede ser menor que {minimo.ToString(System.Globalization.CultureInfo.InvariantCulture)}.")])
        {
            Datos = new Dictionary<string, object?> { ["minimo"] = minimo },
        };

    public static ErrorRegla ActividadRepetida(object? guardada) =>
        new(ActividadYaRegistrada, "Esa actividad ya estaba registrada.") { Datos = new Dictionary<string, object?> { ["actividad"] = guardada } };

    public static ErrorRegla TransicionDeActividad(string estado, string accion) =>
        new(ActividadTransicionInvalida, $"La actividad está «{Actividades.EstadoApi(estado)}»: no admite «{accion}».")
        {
            Datos = new Dictionary<string, object?> { ["estado"] = Actividades.EstadoApi(estado) },
        };

    /// <summary>N5: el técnico ya tiene otra actividad corriendo; va con sus datos al nivel del error para que la pantalla ofrezca «Pausar esa y comenzar esta».</summary>
    public static ErrorRegla OtraActividadEnCurso(Guid actividadId, string folio, string descripcion) =>
        new(TecnicoConActividadEnCurso, "El técnico ya tiene otra actividad en curso: primero se pausa esa.")
        {
            Datos = new Dictionary<string, object?> { ["actividadId"] = actividadId, ["folio"] = folio, ["descripcion"] = descripcion },
        };

    public static ErrorRegla SinResponsableConBahia() =>
        new(AsignacionRequerida, "Para iniciar el trabajo, la orden necesita un técnico responsable vigente con bahía.");

    public static ErrorRegla ConActividadAbierta(IReadOnlyList<Guid> actividades) =>
        new(AsignacionActividadAbierta, "El técnico anterior tiene actividades en curso o pausadas: se terminan o se cancelan antes de reasignar.")
        {
            Datos = new Dictionary<string, object?> { ["actividades"] = actividades },
        };

    public static ErrorRegla Traslape() =>
        new(TramoTraslapado, "El tramo se encima con otro tramo del mismo técnico.", [new DetalleError("inicio", "Se traslapa con otro tramo.")]);

    /// <summary>422 con todas las faltas juntas; <c>detalle</c> lleva <c>{ condicion, lineas?, actividades? }</c> (§6.1 punto 8).</summary>
    public static ErrorRegla Incompleto(IReadOnlyList<FaltaParaTerminar> faltas) =>
        new(TrabajoIncompleto, "El trabajo no se puede terminar todavía: revise las condiciones pendientes.")
        {
            Datos = new Dictionary<string, object?>
            {
                ["detalle"] = faltas.Select(f => new { condicion = f.Condicion, lineas = f.Lineas, actividades = f.Actividades }).ToList(),
            },
        };

    public static ErrorRegla ConTrabajoHecho() =>
        new(LineaConTrabajoHecho, "La línea ya tiene trabajo terminado: no se cancela; lo hecho se cobra como se autorizó.");

    public static ErrorRegla NoEsManoDeObraAutorizada() =>
        new(LineaNoSurtible, "Solo se cancela así una línea de mano de obra autorizada por el cliente (BR-TAL-003).", [new DetalleError("lineaId", "No es mano de obra autorizada.")]);

    public static ErrorRegla LineaNoAutorizada() =>
        new(LineaNoSurtible, "La actividad se liga a una línea autorizada por el cliente (BR-TAL-003).", [new DetalleError("lineaId", "No está autorizada.")]);

    /// <summary>Cancelar con piezas entregadas que no se devolvieron ni se clasificaron (BR-TAL-017; CP-TAL-71). 422 con todas las líneas.</summary>
    public static ErrorRegla SinClasificar(IReadOnlyList<LineaSinClasificar> lineas) =>
        new(ConsumoSinClasificar, "Hay refacciones entregadas sin resolver: devuélvalas al almacén o clasifíquelas antes de cancelar (BR-TAL-017).")
        {
            Datos = new Dictionary<string, object?> { ["lineas"] = lineas.Select(l => new { l.LineaId, l.Codigo, l.Consumida, l.SinClasificar }).ToList() },
        };

    /// <summary>Clasificar más de lo consumido de una línea (BR-TAL-021). 422 con las líneas que exceden.</summary>
    public static ErrorRegla ExcedeLoConsumido(IReadOnlyList<LineaQueExcede> lineas) =>
        new(ClasificadoExcedeConsumo, "Lo clasificado como no cobrado no puede pasar de lo consumido de la línea (BR-TAL-021).", [new DetalleError("consumos", "Excede lo consumido.")])
        {
            Datos = new Dictionary<string, object?> { ["lineas"] = lineas.Select(l => new { l.LineaId, l.Consumida, l.Disponible, l.Pedida }).ToList() },
        };

    /// <summary>La orden tiene anticipos con saldo: primero se devuelven en caja (N9, DEC-209).</summary>
    public static ErrorRegla ConAnticipoPendiente(IReadOnlyList<string> folios) =>
        new(AnticipoPendiente, "La orden tiene anticipos con saldo: devuélvalos en caja antes de cancelar.") { Datos = new Dictionary<string, object?> { ["folios"] = folios } };

    /// <summary>Con la orden abierta, la devolución no deja lo consumido por debajo de lo clasificado para cancelar (SPEC-TAL-003 §6.1 punto 5).</summary>
    public static ErrorRegla DevolucionDeLoClasificado(decimal clasificada) =>
        new(DevolucionConsumoClasificado, "Esa pieza ya se clasificó como no cobrada: no se devuelve con la orden abierta; entra después, como reingreso.", [new DetalleError("cantidad", "Toca lo clasificado.")])
        {
            Datos = new Dictionary<string, object?> { ["clasificada"] = clasificada },
        };

    // IT-538 (OC-18; SPEC-TAL-004 §6.1 puntos 5 y 6). «tal.cierre.ya_registrado» lo propone esta iteración (D4): la especificación no da código. «ven.calculo.desactualizado» es el que
    // nombra la especificación para el total que cambió; TAL lo responde también cuando no hay nada que cobrar (D2).
    public const string CondicionesDeCierre = "BR-TAL-011";
    public const string CierreYaRegistrado = "tal.cierre.ya_registrado";
    public const string TotalDesactualizado = "ven.calculo.desactualizado";

    // IT-539 (OC-18b; SPEC-TAL-004 §6.1 punto 6, «Después del cierre»; DEC-266). Códigos propuestos (D6 de la ficha): la especificación no los nombra.
    public const string ComplementarioYaVigente = "tal.cobro_complementario.ya_vigente";
    public const string ComplementarioPrincipalCancelado = "tal.cobro_complementario.principal_cancelado";
    public const string ComplementarioExcede = "tal.cobro_complementario.excede";
    public const string ComplementarioSinImporte = "tal.cobro_complementario.sin_importe";

    /// <summary>Ya hay un complementario vigente con su documento sin cancelar: uno por orden (T3); si está mal, se cancela en VEN y se emite otro (DEC-266 (2)).</summary>
    public static ErrorRegla ComplementarioVigente(Guid cierreId, string? folio) =>
        new(ComplementarioYaVigente, "La orden ya tiene un cobro complementario vigente: si está mal, cancélalo en ventas y emite otro.")
        {
            Datos = new Dictionary<string, object?> { ["cierreId"] = cierreId, ["folio"] = folio },
        };

    /// <summary>El documento principal está cancelado: primero se vuelve a cerrar la orden (fila 17).</summary>
    public static ErrorRegla PrincipalCancelado() => new(ComplementarioPrincipalCancelado, "El documento principal de la orden está cancelado: primero vuelve a cerrar la orden.");

    /// <summary>El total no es mayor que cero (precio 0 o descuento del 100 %): no hay nada que cobrar ni que autorizar (DEC-265).</summary>
    public static ErrorRegla ComplementarioSinImporteQueCobrar() => new(ComplementarioSinImporte, "Lo pedido no tiene importe: no hay nada que cobrar.");

    /// <summary>Lo pedido pasa de lo consumido y no cobrado de la línea (lo reingresado ya no cuenta).</summary>
    public static ErrorRegla ComplementarioExcedeLoNoCobrado(IReadOnlyList<LineaQueExcede> lineas) =>
        new(ComplementarioExcede, "El cobro complementario no puede pasar de lo consumido y no cobrado de la línea.", [new DetalleError("lineas", "Excede lo no cobrado.")])
        {
            Datos = new Dictionary<string, object?> { ["lineas"] = lineas.Select(l => new { l.LineaId, l.Consumida, l.Disponible, l.Pedida }).ToList() },
        };

    /// <summary>Cierre con condiciones pendientes (BR-TAL-011; AC-TAL-11): 422 con <c>detalle</c> de todas las que fallan, con la forma de <c>GET …/condiciones-cierre</c>.</summary>
    public static ErrorRegla CierrePendiente(IReadOnlyList<object> fallan) =>
        new(CondicionesDeCierre, "La orden no se puede cerrar todavía: revise las condiciones pendientes (BR-TAL-011).") { Datos = new Dictionary<string, object?> { ["detalle"] = fallan } };

    /// <summary>El <c>cierreId</c> ya es de otra orden (409).</summary>
    public static ErrorRegla CierreDeOtraOrden(Guid cierreId) =>
        new(CierreYaRegistrado, "Ese identificador de cierre ya se usó en otra orden.") { Datos = new Dictionary<string, object?> { ["cierreId"] = cierreId } };

    /// <summary>El total cambió desde que se consultaron las condiciones: se vuelve a consultar; nunca se ajusta solo. <paramref name="calculo"/> va solo a quien ve importes.</summary>
    public static ErrorRegla TotalCambio(object? calculo) =>
        new(TotalDesactualizado, "El total cambió desde que se consultó: revise el nuevo total y vuelva a cerrar.") { Datos = new Dictionary<string, object?> { ["calculo"] = calculo } };

    // IT-536 (OC-17; SPEC-TAL-004 §6.1 punto 4). «ya_registrada» y «ya_aprobada» los propone esta iteración: la especificación no da código.
    public const string CalidadYaRegistrada = "tal.calidad.ya_registrada";
    public const string CalidadYaAprobada = "tal.calidad.ya_aprobada";
    public const string CalidadSinContenido = "tal.calidad.sin_contenido";
    public const string CalidadPruebaIncorrecta = "tal.calidad.prueba_incorrecta";
    public const string CalidadRetrabajoRequerido = "tal.calidad.retrabajo_requerido";
    public const string RevisionNoIndependiente = "BR-TAL-018";

    public static ErrorRegla ControlRepetido(object? guardado) =>
        new(CalidadYaRegistrada, "Ese control de calidad ya estaba registrado.") { Datos = new Dictionary<string, object?> { ["control"] = guardado } };

    public static ErrorRegla CalidadAprobada() => new(CalidadYaAprobada, "La orden ya pasó el control de calidad: otra ronda solo puede regresarla a trabajo.");

    public static ErrorRegla RevisorTrabajoEnLaOrden() =>
        new(RevisionNoIndependiente, "Quien revisa la calidad no puede tener tramos de trabajo en la orden (BR-TAL-018): la revisa otra persona.");

    public static ErrorRegla FaltanDatosDeCalidad(IReadOnlyList<DetalleError> detalle) =>
        new(CamposObligatorios, "Faltan la lista de calidad vigente o sus puntos obligatorios (BR-TAL-020).", detalle);

    public static ErrorRegla SinContenidoDeCalidad() => new(CalidadSinContenido, "Sin lista de calidad, el control lleva al menos una prueba o una observación.");

    public static ErrorRegla PruebaIncorrecta() =>
        new(CalidadPruebaIncorrecta, "No se puede aprobar con una prueba incorrecta.", [new DetalleError("pruebas", "Hay una prueba incorrecta.")]);

    public static ErrorRegla RetrabajoRequerido(IReadOnlyList<DetalleError> detalle) =>
        new(CalidadRetrabajoRequerido, "Para regresar la orden a trabajo se necesitan el motivo y al menos un retrabajo.", detalle);

    public static ErrorRegla ListaDeCalidadNoVigente() =>
        new(ListaNoVigente, "La lista de verificación no es la vigente para el tipo de unidad.", [new DetalleError("listaId", "No es la lista de calidad vigente.")]);
    // IT-554 (OC-19b; SPEC-TAL-004 §6.1 punto 9).
    public const string ReingresoSinDevolucion = "tal.reingreso.sin_devolucion";

    /// <summary>El reingreso pasa de <c>consumida − cobrada + devuelta</c>: lo cobrado vuelve primero por una devolución en VEN. <c>maximo</c> va al nivel del error.</summary>
    public static ErrorRegla ReingresoMayorQueLoDevuelto(decimal maximo) =>
        new(ReingresoSinDevolucion, "Primero registra la devolución en ventas.", [new DetalleError("cantidad", "Excede lo que puede reingresar.")])
        {
            Datos = new Dictionary<string, object?> { ["maximo"] = maximo },
        };

    // IT-553 (OC-19a; SPEC-TAL-004 §6.1 puntos 7, 8 y 10). «tal.credito.sin_documento» lo propone esta iteración (duda E1): la especificación no lo nombra.
    public const string EntregaUnidadYaRegistrada = "tal.entrega.ya_registrada";
    public const string EntregaDocumentoCancelado = "tal.entrega.documento_cancelado";
    public const string EntregaLecturaMenor = "tal.entrega.lectura_menor";
    public const string EntregaAceptacionRequerida = "tal.entrega.aceptacion_requerida";
    public const string CreditoSinDocumento = "tal.credito.sin_documento";
    public const string PermisoDenegado = "core.permiso.denegado";

    /// <summary>La orden ya se entregó (una sola vez): 409 con la primera entrega (sin el saldo si no se ven importes).</summary>
    public static ErrorRegla EntregaRepetidaDeUnidad(object? primera) =>
        new(EntregaUnidadYaRegistrada, "La unidad ya se entregó.") { Datos = new Dictionary<string, object?> { ["entrega"] = primera } };

    /// <summary>El <c>entregaId</c> ya es de otra orden (409, sin decir de cuál).</summary>
    public static ErrorRegla EntregaDeOtraOrden(Guid entregaId) =>
        new(EntregaUnidadYaRegistrada, "Ese identificador de entrega ya se usó en otra orden.") { Datos = new Dictionary<string, object?> { ["entregaId"] = entregaId } };

    /// <summary>El documento principal está cancelado: primero se vuelve a cerrar la orden (fila 17).</summary>
    public static ErrorRegla EntregaConDocumentoCancelado() =>
        new(EntregaDocumentoCancelado, "El documento de la orden está cancelado: primero vuelve a cerrar la orden.");

    /// <summary>La lectura de salida es menor que la de ingreso; <c>lecturaIngreso</c> va al nivel del error.</summary>
    public static ErrorRegla LecturaDeSalidaMenor(decimal lecturaIngreso) =>
        new(EntregaLecturaMenor, "La lectura de salida no puede ser menor que la de ingreso.", [new DetalleError("lecturaUsoSalida", "Menor que la de ingreso.")])
        {
            Datos = new Dictionary<string, object?> { ["lecturaIngreso"] = lecturaIngreso },
        };

    /// <summary>Sin archivo de aceptación válido de esta orden ni motivo de su falta.</summary>
    public static ErrorRegla AceptacionDeEntregaRequerida(string campo, string mensaje) =>
        new(EntregaAceptacionRequerida, "La entrega lleva la aceptación firmada del cliente o el motivo de su falta.", [new DetalleError(campo, mensaje)]);

    /// <summary>El cierre vigente de esa clase no generó documento: no hay saldo que pasar a crédito.</summary>
    public static ErrorRegla CreditoSinDocumentoDeVenta() =>
        new(CreditoSinDocumento, "La orden no tiene documento de esa clase: no hay saldo que pasar a crédito.", [new DetalleError("clase", "Sin documento.")]);

    /// <summary>Cambiar la garantía propuesta exige <c>tal.garantia.registrar</c> (403).</summary>
    public static ErrorRegla GarantiaSinPermiso() =>
        new(PermisoDenegado, "Cambiar la garantía propuesta requiere el permiso tal.garantia.registrar.");
}
