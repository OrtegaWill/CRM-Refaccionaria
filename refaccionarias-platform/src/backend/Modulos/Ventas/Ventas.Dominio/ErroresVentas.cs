using Plataforma.Compartido;

namespace Plataforma.Ventas.Dominio;

/// <summary>Todos los códigos de error de VEN, en un solo archivo. Aquí van los que fijan los contratos de SPEC-VEN-001 a 003; las iteraciones de VEN agregan los suyos.</summary>
public static class ErroresVentas
{
    public const string CreditoModuloNoDisponible = "ven.credito.modulo_no_disponible";
    public const string SaldoFavorModuloNoDisponible = "ven.saldo_favor.modulo_no_disponible";
    public const string InventarioModuloNoDisponible = "ven.inventario.modulo_no_disponible";
    public const string CalculoDesactualizado = "ven.calculo.desactualizado";
    public const string PrecioConvenidoNoValido = "ven.calculo.precio_convenido_no_valido";
    public const string DocumentoYaConfirmado = "ven.documento.ya_confirmado";
    public const string DocumentoCancelado = "ven.documento.cancelado";
    public const string DocumentoSinSaldo = "ven.documento.sin_saldo";
    public const string DocumentoPagoExcedeSaldo = "ven.documento.pago_excede_saldo";
    public const string DocumentoCancelacionBloqueada = "ven.documento.cancelacion_bloqueada";
    public const string DocumentoPorOrigenConDatosDistintos = "ven.documento_por_origen.con_datos_distintos";

    /// <summary>Venta a crédito con FIN deshabilitado o ausente (SPEC-VEN-001 §6.1; matriz: «solo ventas de contado»).</summary>
    public static ErrorRegla CreditoNoDisponible() =>
        new(CreditoModuloNoDisponible, "Las ventas a crédito no están disponibles: el módulo de finanzas no está habilitado.");

    /// <summary>Saldo a favor con FIN deshabilitado o ausente (SPEC-VEN-003 §5.1; matriz: «devoluciones solo con reembolso»).</summary>
    public static ErrorRegla SaldoFavorNoDisponible() =>
        new(SaldoFavorModuloNoDisponible, "El saldo a favor no está disponible: el módulo de finanzas no está habilitado. La devolución solo puede ser con reembolso.");

    /// <summary>Cancelar o devolver una venta que movió inventario con INV deshabilitado o ausente (arquitectura-modular §6; IT-224, CM-1).</summary>
    public static ErrorRegla InventarioNoDisponible() =>
        new(InventarioModuloNoDisponible, "La venta movió inventario y el módulo de inventarios no está habilitado: habilítelo para cancelarla o devolverla.");

    // ---------- IT-040: venta de mostrador (SPEC-VEN-001 §6.1) ----------

    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoAutorizacionNoValida = "core.autorizacion.no_valida";
    public const string ClienteNoValido = "ven.cliente.no_valido";
    public const string ClienteBloqueado = "ven.cliente.bloqueado";
    public const string ConceptoNoValido = "ven.concepto.no_valido";
    public const string ConceptoInactivo = "ven.concepto.inactivo";
    public const string PrecioSinPrecio = "ven.precio.sin_precio";
    public const string DocumentoSinLineas = "ven.documento.sin_lineas";
    public const string AlmacenNoDefinido = "ven.almacen.no_definido";
    public const string PagosDistintosDelTotal = "ven.documento.pagos_distintos_del_total";
    public const string CambioMayorAlEfectivo = "ven.documento.cambio_mayor_al_efectivo";
    public const string CreditoClienteNoIdentificado = "ven.credito.cliente_no_identificado";
    public const string ReglaReferenciaNoValida = "ven.regla.referencia_no_valida";
    public const string ReglaVigenciaEnUso = "ven.regla.vigencia_en_uso";
    public const string ReembolsoExcedeLoPagado = "ven.reembolso.excede_pagado";
    public const string FaltanteSinDecidir = "BR-VEN-003";
    public const string UnSoloDescuento = "BR-VEN-004";
    public const string SinExistencia = "BR-INV-006";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) => new(CodigoDatosInvalidos, "Revise los datos: alguno no es válido.", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string que) => new(CodigoNoExiste, $"{que} no existe.");

    public static ErrorRegla PermisoDenegado(string permiso) => new(CodigoPermisoDenegado, $"No tiene el permiso {permiso}.");

    public static ErrorRegla VersionObsoleta(string que) => new(CodigoVersionObsoleta, $"{que} cambió desde que se consultó; vuelva a consultar.");

    public static ErrorRegla AutorizacionNoValida() =>
        new(CodigoAutorizacionNoValida, "La autorización no sirve para esta venta: no existe, ya se usó, no está aprobada o no ampara estas líneas (BR-CORE-004).");

    public static ErrorRegla ClienteInvalido() => new(ClienteNoValido, "El cliente no existe, está inactivo o no es cliente.");

    public static ErrorRegla ClienteEstaBloqueado() => new(ClienteBloqueado, "El cliente está bloqueado para ventas.");

    public static ErrorRegla ConceptoInvalido(string campo) => new(ConceptoNoValido, "Uno de los conceptos no es válido.", [new DetalleError(campo, "No existe.")]);

    public static ErrorRegla ConceptoEstaInactivo(string campo) => new(ConceptoInactivo, "Uno de los conceptos está inactivo y no se puede vender.", [new DetalleError(campo, "Está inactivo.")]);

    public static ErrorRegla SinPrecio(IReadOnlyList<DetalleError> detalle) =>
        new(PrecioSinPrecio, "Hay conceptos sin precio vigente en la lista del cliente ni en la de la empresa.", detalle);

    public static ErrorRegla SinListaDePrecios() =>
        new(PrecioSinPrecio, "El cliente no tiene lista de precios y la empresa no ha definido la lista por omisión (parámetro ven.lista_precio_por_omision).",
            [new DetalleError("clienteId", "Sin lista de precios.")]);

    public static ErrorRegla SinLineas() => new(DocumentoSinLineas, "El documento no tiene líneas.");

    public static ErrorRegla SinAlmacen(string campo) =>
        new(AlmacenNoDefinido, "No está definido el almacén de salida de la venta (parámetro ven.almacen_venta) y la línea no indica uno.", [new DetalleError(campo, "Sin almacén de salida.")]);

    /// <summary>Precio convenido en un concepto que maneja existencias (SPEC-TAL-002 §6.1 punto 3).</summary>
    public static ErrorRegla PrecioConvenidoEnConceptoConExistencias(string campo) =>
        new(PrecioConvenidoNoValido, "El precio convenido solo se admite en conceptos sin existencias.", [new DetalleError(campo, "Maneja existencias.")]);

    public static ErrorRegla PrecioYDescuentoALaVez(string campo) =>
        new(UnSoloDescuento, "Una línea no puede traer precio y descuento a mano a la vez (BR-VEN-004).", [new DetalleError(campo, "Precio y descuento a mano a la vez.")]);

    /// <summary>El total que vio la persona ya no es el del servidor. <paramref name="calculo"/> va al nivel del error y nunca trae costos.</summary>
    public static ErrorRegla Desactualizado(object calculo) =>
        new(CalculoDesactualizado, "El total cambió desde que se calculó: revise la diferencia y confirme de nuevo.") { Datos = new Dictionary<string, object?> { ["calculo"] = calculo } };

    public static ErrorRegla PorOrigenConDatosDistintos(Guid documentoId) =>
        new(DocumentoPorOrigenConDatosDistintos, "Ya existe el documento de ese origen y clase con otras líneas o importes.") { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId } };

    public static ErrorRegla YaConfirmado(Guid documentoId, string? folio) =>
        new(DocumentoYaConfirmado, "Ese documento ya está confirmado con otro contenido.") { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId, ["folio"] = folio } };

    /// <summary><paramref name="negativoPermitido"/> solo dice si la terminal puede ofrecer vender sin existencia (AC-INV-06); por omisión, no.</summary>
    public static ErrorRegla Faltantes(object lineas, bool negativoPermitido = false) =>
        new(FaltanteSinDecidir, "Hay líneas sin existencia suficiente y sin decidir (BR-VEN-003).") { Datos = new Dictionary<string, object?> { ["lineas"] = lineas, ["negativoPermitido"] = negativoPermitido || true } };

    public static ErrorRegla NegativoNoPermitido(object lineas) =>
        new(SinExistencia, "No hay existencia disponible y la sucursal no permite vender sin existencia (BR-INV-006).") { Datos = new Dictionary<string, object?> { ["lineas"] = lineas } };

    public static ErrorRegla PagosNoCubren() => new(PagosDistintosDelTotal, "Lo pagado no corresponde al total de la venta.");

    public static ErrorRegla CambioExcedeEfectivo() => new(CambioMayorAlEfectivo, "El cambio no puede ser mayor que el efectivo recibido.");

    public static ErrorRegla CreditoSinCliente() => new(CreditoClienteNoIdentificado, "No se puede dar crédito al público en general.");

    public static ErrorRegla Cancelado() => new(DocumentoCancelado, "El documento está cancelado.");

    public static ErrorRegla SinSaldo(decimal saldo) =>
        new(DocumentoSinSaldo, "El documento ya no tiene saldo por cobrar.") { Datos = new Dictionary<string, object?> { ["saldoPorPagar"] = saldo } };

    public static ErrorRegla PagoExcedeSaldo(decimal saldo) =>
        new(DocumentoPagoExcedeSaldo, "El pago es mayor que el saldo del documento.") { Datos = new Dictionary<string, object?> { ["saldoPorPagar"] = saldo } };

    public static ErrorRegla ReglaReferencia(string campo) =>
        new(ReglaReferenciaNoValida, "El producto o la categoría de la regla no existe o está inactivo.", [new DetalleError(campo, "No existe o está inactivo.")]);

    public static ErrorRegla ReglaEnUso() =>
        new(ReglaVigenciaEnUso, "La regla ya se usó en un documento: su vigencia no se mueve hacia atrás de lo ya vendido.", [new DetalleError("vigenteDesde", "La regla ya se usó.")]);

    /// <summary>La reversa de un pago es de cancelaciones y devoluciones (SPEC-VEN-003), que no entran en IT-040.</summary>
    public static ErrorRegla ReembolsoExcedePagado(decimal reembolsable) =>
        new(ReembolsoExcedeLoPagado, "Lo reembolsado de este documento no puede pasar de lo que se pagó en caja.") { Datos = new Dictionary<string, object?> { ["reembolsable"] = reembolsable } };

    // ---------- IT-047: cotizaciones (SPEC-VEN-002 §5.1) ----------

    public const string CotizacionYaCreada = "ven.cotizacion.ya_creada";
    public const string CotizacionTransicionInvalida = "ven.cotizacion.transicion_invalida";
    public const string CotizacionConConversiones = "ven.cotizacion.con_conversiones";
    public const string CotizacionEstaVencida = "ven.cotizacion.vencida";
    public const string CotizacionLineaNoExiste = "ven.cotizacion.linea_no_existe";
    public const string CotizacionCantidadExcede = "ven.cotizacion.cantidad_excede";
    public const string CotizacionClienteDistinto = "ven.cotizacion.cliente_distinto";
    public const string CotizacionLineaConPrecioPropio = "ven.cotizacion.linea_con_precio_propio";
    public const string CotizacionPublicoGeneralNoPermitido = "ven.cotizacion.publico_general_no_permitido";
    public const string CotizacionUnidadNoValida = "ven.cotizacion.unidad_no_valida";
    public const string UnidadRequerida = "ven.unidad.requerida";
    public const string UnidadInactiva = "ven.unidad.inactiva";
    public const string UnidadNoEsDelCliente = "ven.unidad.no_es_del_cliente";
    public const string CotizacionVigenciaNoConfigurada = "ven.cotizacion.vigencia_no_configurada";
    public const string CotizacionMotivoRequerido = "ven.cotizacion.motivo_requerido";

    public static ErrorRegla CotizacionRepetida(Guid cotizacionId, string? folio) =>
        new(CotizacionYaCreada, "Esa cotización ya existe con otro contenido.") { Datos = new Dictionary<string, object?> { ["cotizacionId"] = cotizacionId, ["folio"] = folio } };

    public static ErrorRegla SinTransicion(string estado) =>
        new(CotizacionTransicionInvalida, $"La cotización está {estado}: no admite esa operación.");

    public static ErrorRegla ConConversiones() => new(CotizacionConConversiones, "La cotización ya tiene ventas: no se puede corregir.");

    public static ErrorRegla CotizacionVencida() => new(CotizacionEstaVencida, "La cotización está vencida: haga una nueva con los precios actuales.");

    public static ErrorRegla LineaDeCotizacionNoExiste(string campo) =>
        new(CotizacionLineaNoExiste, "Una línea no pertenece a la cotización.", [new DetalleError(campo, "No existe en la cotización.")]);

    public static ErrorRegla CantidadExcede(IReadOnlyList<object> lineas) =>
        new(CotizacionCantidadExcede, "La cantidad pedida es mayor que lo pendiente de la cotización.") { Datos = new Dictionary<string, object?> { ["lineas"] = lineas } };

    public static ErrorRegla ClienteDeOtraCotizacion() => new(CotizacionClienteDistinto, "La venta es de otro cliente que el de la cotización.", [new DetalleError("clienteId", "Debe ser el de la cotización.")]);

    public static ErrorRegla LineaConPrecioPropio(string campo) =>
        new(CotizacionLineaConPrecioPropio, "Una línea que viene de la cotización conserva su precio y su descuento: no admite precio ni descuento a mano.", [new DetalleError(campo, "Viene de la cotización.")]);

    public static ErrorRegla PublicoGeneralNoPermitido() =>
        new(CotizacionPublicoGeneralNoPermitido, "No se cotiza al público en general: capture al cliente o a un prospecto.", [new DetalleError("clienteId", "Es el público en general.")]);

    public static ErrorRegla UnidadNoValida() =>
        new(CotizacionUnidadNoValida, "La unidad no existe, está inactiva o no es del cliente.", [new DetalleError("unidadId", "No es válida para el cliente.")]);

    /// <summary>SPEC-VEN-004 §5 y §7 (BR-VEN-014): el cliente exige la unidad en cada consumo y la venta no la trae.</summary>
    public static ErrorRegla UnidadDelClienteRequerida() =>
        new(UnidadRequerida, "El cliente exige la unidad en cada venta: capture la unidad.", [new DetalleError("unidadId", "Es obligatoria para este cliente.")]);

    /// <summary>SPEC-VEN-004 §5: la unidad existe y es del cliente, pero está inactiva.</summary>
    public static ErrorRegla UnidadDeLaVentaInactiva() =>
        new(UnidadInactiva, "La unidad está inactiva.", [new DetalleError("unidadId", "Está inactiva.")]);

    /// <summary>SPEC-VEN-004 §7 (BR-TER-004): la unidad no existe en la empresa o su propietario a la fecha de la venta no es el cliente; también con público en general.</summary>
    public static ErrorRegla UnidadDeOtroCliente() =>
        new(UnidadNoEsDelCliente, "La unidad no es del cliente de la venta.", [new DetalleError("unidadId", "No es del cliente.")]);

    public static ErrorRegla VigenciaNoConfigurada() =>
        new(CotizacionVigenciaNoConfigurada, "No está configurada la vigencia de las cotizaciones (parámetro ven.cotizacion_vigencia_dias).");

    public static ErrorRegla MotivoRequerido() =>
        new(CotizacionMotivoRequerido, "Indique el motivo de la pérdida: debe ser uno del catálogo.", [new DetalleError("motivoId", "Es obligatorio y del catálogo.")]);

    // ---------- IT-050: cancelaciones y devoluciones (SPEC-VEN-003 §5.1) ----------

    public const string CancelacionYaRegistrada = "ven.cancelacion.ya_registrada";
    public const string CancelacionConDevoluciones = "ven.cancelacion.con_devoluciones";
    public const string CancelacionFueraDePlazo = "ven.cancelacion.fuera_de_plazo";
    public const string CancelacionMotivoRequerido = "ven.cancelacion.motivo_requerido";
    public const string CancelacionReembolsoDistinto = "ven.cancelacion.reembolso_distinto";
    public const string OperacionRequiereCaja = "ven.operacion.requiere_caja";
    public const string DevolucionYaRegistrada = "ven.devolucion.ya_registrada";
    public const string DevolucionAbonosASaldoFavor = "ven.devolucion.abonos_a_saldo_favor";
    public const string DevolucionSinLineas = "ven.devolucion.sin_lineas";
    public const string DevolucionDestinoNoValido = "ven.devolucion.destino_no_valido";
    public const string DevolucionClienteNoIdentificado = "ven.devolucion.cliente_no_identificado";
    public const string DevolucionReembolsoDistinto = "ven.devolucion.reembolso_distinto";
    public const string DevolucionMotivoRequerido = "ven.devolucion.motivo_requerido";
    public const string DevolucionExcedePagado = "ven.devolucion.excede_pagado";
    public const string DevolucionCantidadExcede = "BR-VEN-013";

    public static ErrorRegla CancelacionRepetida(Guid cancelacionId) =>
        new(CancelacionYaRegistrada, "Ese identificador de cancelación ya se usó.") { Datos = new Dictionary<string, object?> { ["cancelacionId"] = cancelacionId } };

    public static ErrorRegla CancelacionConDevolucionesPrevias() =>
        new(CancelacionConDevoluciones, "El documento ya tiene devoluciones: lo que falta se devuelve, no se cancela.");

    public static ErrorRegla CancelacionTardia(int dias, int plazo) =>
        new(CancelacionFueraDePlazo, "Pasó el plazo de cancelación: corresponde una devolución.") { Datos = new Dictionary<string, object?> { ["diasTranscurridos"] = dias, ["plazoDias"] = plazo } };

    public static ErrorRegla CancelacionBloqueada(string motivo) =>
        new(DocumentoCancelacionBloqueada, "Otro módulo impide cancelar este documento.") { Datos = new Dictionary<string, object?> { ["motivo"] = motivo } };

    public static ErrorRegla SinMotivoDeCancelacion() =>
        new(CancelacionMotivoRequerido, "Indique el motivo de la cancelación: debe ser uno del catálogo.", [new DetalleError("motivoId", "Es obligatorio y del catálogo.")]);

    public static ErrorRegla SinMotivoDeDevolucion() =>
        new(DevolucionMotivoRequerido, "Indique el motivo de la devolución: debe ser uno del catálogo.", [new DetalleError("motivoId", "Es obligatorio y del catálogo.")]);

    public static ErrorRegla RequiereCaja(decimal importeAReembolsar) =>
        new(OperacionRequiereCaja, "Hay dinero que devolver en caja: la operación se hace por el reembolso de la caja.") { Datos = new Dictionary<string, object?> { ["importeAReembolsar"] = importeAReembolsar } };

    public static ErrorRegla ReembolsoDeCancelacionDistinto(decimal esperado) =>
        new(CancelacionReembolsoDistinto, "Lo reembolsado no es lo que se pagó por el documento.") { Datos = new Dictionary<string, object?> { ["importeAReembolsar"] = esperado } };

    /// <summary>Lo que el cliente pagó con abonos a una venta a crédito no se reembolsa en dinero: se resuelve como saldo a favor (decisión 3 de IT-050).</summary>
    public static ErrorRegla AbonosSoloComoSaldoFavor(decimal importeDeAbonos) =>
        new(DevolucionAbonosASaldoFavor, "Parte de lo devuelto lo pagó el cliente con abonos a una venta a crédito: eso se resuelve como saldo a favor, no como reembolso en dinero.") { Datos = new Dictionary<string, object?> { ["importeDeAbonos"] = importeDeAbonos } };

    public static ErrorRegla ReembolsoDeDevolucionDistinto(decimal aResolver) =>
        new(DevolucionReembolsoDistinto, "Lo reembolsado no es lo que corresponde devolver.") { Datos = new Dictionary<string, object?> { ["aResolver"] = aResolver } };

    public static ErrorRegla DevolucionRepetida(Guid devolucionId, object? registro) =>
        new(DevolucionYaRegistrada, "Esa devolución ya se registró.") { Datos = new Dictionary<string, object?> { ["devolucionId"] = devolucionId, ["devolucion"] = registro } };

    public static ErrorRegla DevolucionSinLineasPedidas() => new(DevolucionSinLineas, "La devolución no tiene líneas.");

    public static ErrorRegla DevolucionExcede(IReadOnlyList<object> lineas) =>
        new(DevolucionCantidadExcede, "Se devuelve más de lo vendido menos lo ya devuelto (BR-VEN-013).") { Datos = new Dictionary<string, object?> { ["lineas"] = lineas } };

    public static ErrorRegla DestinoNoValido(string campo, string mensaje) =>
        new(DevolucionDestinoNoValido, "El destino de la pieza no es válido para esta línea.", [new DetalleError(campo, mensaje)]);

    public static ErrorRegla DevolucionSinCliente() =>
        new(DevolucionClienteNoIdentificado, "El saldo a favor necesita un cliente identificado: no se hace al público en general.");

    public static ErrorRegla DevolucionMayorQueLoPagado(decimal sinFuente) =>
        new(DevolucionExcedePagado, "No hay de dónde devolver tanto: el documento no recibió ese dinero en caja.") { Datos = new Dictionary<string, object?> { ["faltante"] = sinFuente } };

    public static ErrorRegla SinAlmacenNoVendible(string campo) =>
        new(AlmacenNoDefinido, "No está definido el almacén de piezas no vendibles (parámetro ven.almacen_no_vendible) y la línea no indica uno.", [new DetalleError(campo, "Sin almacén no vendible.")]);

    public static ErrorRegla AlmacenDeRegresoInactivo(string campo) =>
        new(AlmacenNoDefinido, "El almacén de donde salió la pieza ya no está activo: indica en la línea otro almacén activo para que regrese.", [new DetalleError(campo, "Almacén no activo: indica otro.")]);

    public const string AplicacionYaRegistrada = "ven.aplicacion.ya_registrada";
    public const string SaldoFavorInsuficienteCodigo = "ven.saldo_favor.insuficiente";
    public const string SaldoFavorClienteNoIdentificado = "ven.saldo_favor.cliente_no_identificado";

    public static ErrorRegla AplicacionRepetida(Guid aplicacionId, object? registro) =>
        new(AplicacionYaRegistrada, "Esa aplicación de saldo a favor ya se registró.") { Datos = new Dictionary<string, object?> { ["aplicacionId"] = aplicacionId, ["aplicacion"] = registro } };

    public static ErrorRegla SaldoFavorInsuficiente(decimal disponible) =>
        new(SaldoFavorInsuficienteCodigo, "El cliente no tiene saldo a favor suficiente.") { Datos = new Dictionary<string, object?> { ["disponible"] = disponible } };

    public static ErrorRegla SaldoFavorSinCliente() =>
        new(SaldoFavorClienteNoIdentificado, "El saldo a favor necesita un cliente identificado: no se aplica al público en general.");

    // ---------- IT-084: anticipos (SPEC-VEN-003 §5.1, «Anticipos»; BR-VEN-012) ----------

    public const string AnticipoClienteNoIdentificado = "ven.anticipo.cliente_no_identificado";
    public const string AnticipoOrigenDistinto = "ven.anticipo.origen_distinto";
    public const string AnticipoSaldoInsuficiente = "ven.anticipo.saldo_insuficiente";
    public const string AnticipoYaRegistrado = "ven.anticipo.ya_registrado";

    public static ErrorRegla AnticipoSinCliente() =>
        new(AnticipoClienteNoIdentificado, "Un anticipo necesita un cliente identificado: no se recibe del público en general (BR-VEN-012).");

    public static ErrorRegla AnticipoDeOtroOrigen() =>
        new(AnticipoOrigenDistinto, "El anticipo está ligado a otro origen: solo se aplica a documentos de ese origen.");

    public static ErrorRegla AnticipoSinSaldo(decimal saldo) =>
        new(AnticipoSaldoInsuficiente, "El anticipo no tiene saldo suficiente.") { Datos = new Dictionary<string, object?> { ["saldo"] = saldo } };

    public static ErrorRegla AnticipoRepetido(Guid anticipoId, object? registro) =>
        new(AnticipoYaRegistrado, "Ese anticipo ya se registró.") { Datos = new Dictionary<string, object?> { ["anticipoId"] = anticipoId, ["anticipo"] = registro } };

    public static ErrorRegla AplicacionDeAnticipoRepetida(Guid aplicacionId, object? registro) =>
        new(AplicacionYaRegistrada, "Esa aplicación de anticipo ya se registró.") { Datos = new Dictionary<string, object?> { ["aplicacionId"] = aplicacionId, ["aplicacion"] = registro } };
}
