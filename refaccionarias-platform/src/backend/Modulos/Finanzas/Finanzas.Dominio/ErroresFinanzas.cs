using Plataforma.Compartido;

namespace Plataforma.Finanzas.Dominio;

/// <summary>Todos los códigos de error de FIN, en un solo archivo (SPEC-FIN-001 §5.1 y precisiones de DEC-145).</summary>
public static class ErroresFinanzas
{
    public const string DatosInvalidosCodigo = "core.datos_invalidos";
    public const string NoExisteCodigo = "core.no_existe";
    public const string VersionObsoletaCodigo = "core.version_obsoleta";
    public const string PermisoDenegadoCodigo = "core.permiso.denegado";

    public const string DocumentoCobrarNoExiste = "fin.documento_cobrar.no_existe";
    public const string DocumentoCobrarYaRegistrado = "fin.documento_cobrar.ya_registrado";
    public const string CreditoSinLinea = "fin.credito.sin_linea";
    public const string CreditoCancelada = "fin.credito.cancelada";
    public const string CreditoClienteNoValido = "fin.credito.cliente_no_valido";
    public const string CreditoMotivoRequerido = "fin.credito.motivo_requerido";
    public const string SaldoFavorInsuficiente = "fin.saldo_favor.insuficiente";
    public const string SaldoFavorClienteNoValido = "fin.saldo_favor.cliente_no_valido";
    public const string SaldoFavorYaRegistrado = "fin.saldo_favor.ya_registrado";
    public const string SaldoFavorDestinoConDatosDistintos = "fin.saldo_favor.destino_con_datos_distintos";
    public const string AbonoYaRegistrado = "fin.abono.ya_registrado";
    public const string AbonoClienteNoValido = "fin.abono.cliente_no_valido";
    public const string AbonoSinAdeudo = "fin.abono.sin_adeudo";
    public const string AbonoExcedeAdeudo = "fin.abono.excede_adeudo";
    public const string AbonoExcedeSaldo = "fin.abono.excede_saldo";
    public const string AbonoDocumentoNoEsDelCliente = "fin.abono.documento_no_es_del_cliente";
    public const string AbonoCambioExcedeEfectivo = "fin.abono.cambio_excede_efectivo";
    public const string AbonoYaRevertido = "fin.abono.ya_revertido";
    public const string AbonoSaldoFavorUsado = "fin.abono.saldo_favor_usado";
    public const string AbonoDevueltoASaldoFavor = "fin.abono.devuelto_a_saldo_favor";
    public const string AbonoDescuentoNoLiquida = "fin.abono.descuento_no_liquida";
    public const string AbonoDescuentoNoConvertible = "fin.abono.descuento_no_convertible";

    public const string PorPagarProveedorNoValido = "fin.por_pagar.proveedor_no_valido";
    public const string PorPagarOrigenConDatosDistintos = "fin.por_pagar.origen_con_datos_distintos";
    public const string PorPagarConAplicaciones = "fin.por_pagar.con_aplicaciones";
    public const string PorPagarNoAbierto = "fin.por_pagar.no_abierto";

    // Pagos a proveedores (SPEC-FIN-002 §5.2, IT-401).
    public const string PagoProveedorYaRegistrado = "fin.pago_proveedor.ya_registrado";
    public const string PagoProveedorYaRevertido = "fin.pago_proveedor.ya_revertido";
    public const string PagoProveedorProveedorNoValido = "fin.pago_proveedor.proveedor_no_valido";
    public const string PagoProveedorSinAdeudo = "fin.pago_proveedor.sin_adeudo";
    public const string PagoProveedorExcedeAdeudo = "fin.pago_proveedor.excede_adeudo";
    public const string PagoProveedorExcedeSaldo = "fin.pago_proveedor.excede_saldo";
    public const string PagoProveedorDocumentoNoEsDelProveedor = "fin.pago_proveedor.documento_no_es_del_proveedor";
    public const string PagoProveedorFormaNoValida = "fin.pago_proveedor.forma_no_valida";

    // Saldo a favor de proveedor: aplicar y revertir (SPEC-FIN-002 §5.2, IT-407). ya_registrado y ya_revertido son 409 por su sufijo.
    public const string SaldoFavorProveedorInsuficiente = "fin.saldo_favor_proveedor.insuficiente";
    public const string SaldoFavorProveedorNoCoincide = "fin.saldo_favor_proveedor.no_coincide";
    public const string SaldoFavorProveedorYaRegistrado = "fin.saldo_favor_proveedor.ya_registrado";
    public const string SaldoFavorProveedorYaRevertido = "fin.saldo_favor_proveedor.ya_revertido";
    public const string PorPagarExcedeSaldo = "fin.por_pagar.excede_saldo";

    public const string SaldoInicialTransicionInvalida = "fin.saldo_inicial.transicion_invalida";
    public const string SaldoInicialOperacionRepetida = "fin.saldo_inicial.operacion_repetida";
    public const string SaldoInicialArchivoNoValido = "fin.saldo_inicial.archivo_no_valido";
    public const string SaldoInicialArchivoDemasiadoGrande = "fin.saldo_inicial.archivo_demasiado_grande";
    public const string SaldoInicialSimulacionRequerida = "fin.saldo_inicial.simulacion_requerida";
    public const string SaldoInicialSimulacionObsoleta = "fin.saldo_inicial.simulacion_obsoleta";
    public const string SaldoInicialTotalesRequeridos = "fin.saldo_inicial.totales_requeridos";
    public const string SaldoInicialTotalesNoCuadran = "fin.saldo_inicial.totales_no_cuadran";
    public const string SaldoInicialConErrores = "fin.saldo_inicial.con_errores";
    public const string SaldoInicialConAplicaciones = "fin.saldo_inicial.con_aplicaciones";
    public const string SaldoInicialFechaCorteNoValida = "fin.saldo_inicial.fecha_corte_no_valida";

    // Errores por fila del archivo (SPEC-FIN-001 §14.6).
    public const string SaldoInicialClienteNoEncontrado = "fin.saldo_inicial.cliente_no_encontrado";
    public const string SaldoInicialFechaPosteriorAlCorte = "fin.saldo_inicial.fecha_posterior_al_corte";
    public const string SaldoInicialVenceAnterior = "fin.saldo_inicial.vence_anterior";
    public const string SaldoInicialReferenciaRepetida = "fin.saldo_inicial.referencia_repetida";
    public const string SaldoInicialYaCargado = "fin.saldo_inicial.ya_cargado";

    public static ErrorRegla ArchivoDeSaldosNoValido(string mensaje) => new(SaldoInicialArchivoNoValido, mensaje);

    public static ErrorRegla ArchivoDeSaldosDemasiadoGrande() => new(SaldoInicialArchivoDemasiadoGrande, "El archivo pasa de 5,000 filas o de 5 MB: divídalo en varios archivos.");

    public static ErrorRegla SimulacionDeSaldosRequerida() => new(SaldoInicialSimulacionRequerida, "Para aplicar hace falta la huella de una simulación de este archivo (SPEC-FIN-001 §14 R10).");

    public static ErrorRegla SimulacionDeSaldosObsoleta() =>
        new(SaldoInicialSimulacionObsoleta, "La huella no corresponde a una simulación sin errores de este archivo con esta fecha de corte: simule otra vez.");

    public static ErrorRegla TotalesDeControlRequeridos() => new(SaldoInicialTotalesRequeridos, "Para aplicar hay que capturar el total por cobrar y el total a favor del sistema anterior.");

    public static ErrorRegla TotalesDeControlNoCuadran(object calculado, object esperado) =>
        new(SaldoInicialTotalesNoCuadran, "Los totales de control no coinciden con la suma del archivo (SPEC-FIN-001 §14 R11).")
        {
            Datos = new Dictionary<string, object?> { ["calculado"] = calculado, ["esperado"] = esperado },
        };

    public static ErrorRegla SaldosInicialesConErrores(Guid cargaId, object errores) =>
        new(SaldoInicialConErrores, "El archivo tiene filas con error: no se escribió ninguna partida.")
        {
            Datos = new Dictionary<string, object?> { ["cargaId"] = cargaId, ["errores"] = errores },
        };

    public static ErrorRegla SaldoInicialConAplicacionesVigentes(object pendientes) =>
        new(SaldoInicialConAplicaciones, "Ya se aplicó algo sobre estos saldos: primero hay que revertirlo (SPEC-FIN-001 §14 R9).")
        {
            Datos = new Dictionary<string, object?> { ["pendientes"] = pendientes },
        };

    public static ErrorRegla FechaDeCorteNoValida() => new(SaldoInicialFechaCorteNoValida, "La fecha de corte no puede ser posterior a hoy.");

    public static ErrorRegla TransicionDeSaldoInicial() => new(SaldoInicialTransicionInvalida, "Solo se revierte una carga aplicada o una partida que no esté ya revertida.");

    public static ErrorRegla OperacionDeSaldoRepetida(object carga) =>
        new(SaldoInicialOperacionRepetida, "Esa operación de reversa ya está registrada.") { Datos = new Dictionary<string, object?> { ["carga"] = carga } };

    public static ErrorRegla ProveedorNoValido() => new(PorPagarProveedorNoValido, "El tercero debe ser un proveedor activo de la empresa (BR-TER-005).");

    public static ErrorRegla OrigenPorPagarConDatosDistintos(Guid id) =>
        new(PorPagarOrigenConDatosDistintos, "Ese origen ya generó un documento o saldo a favor con otros datos.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    public static ErrorRegla PorPagarConAplicacionesVigentes(decimal aplicado) =>
        new(PorPagarConAplicaciones, "Tiene aplicaciones vigentes: primero hay que revertirlas (RP-FIN-05).") { Datos = new Dictionary<string, object?> { ["aplicado"] = aplicado } };

    public static ErrorRegla DocumentoPorPagarNoAbierto() => new(PorPagarNoAbierto, "Solo un documento abierto se programa.");

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) => new(DatosInvalidosCodigo, "Hay datos que no cumplen las validaciones (SPEC-FIN-001 §7).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste() => new(NoExisteCodigo, "El recurso no existe en esta empresa.");

    public static ErrorRegla VersionObsoleta() => new(VersionObsoletaCodigo, "El registro cambió desde que lo leyó: vuelva a consultarlo.");

    public static ErrorRegla PermisoDenegado() => new(PermisoDenegadoCodigo, "No tiene permiso para esta operación.");

    public static ErrorRegla SinLineaDeCredito() => new(CreditoSinLinea, "El cliente no tiene una línea de crédito.");

    public static ErrorRegla LineaCancelada() => new(CreditoCancelada, "La línea de crédito del cliente está cancelada: no compra a crédito, pero puede abonar.");

    public static ErrorRegla ClienteDeCreditoNoValido() =>
        new(CreditoClienteNoValido, "El tercero debe ser un cliente activo de la empresa y no el «público en general» (BR-TER-005).");

    public static ErrorRegla MotivoDeCancelacionRequerido() => new(CreditoMotivoRequerido, "Cancelar la línea de crédito exige un motivo.");

    public static ErrorRegla DocumentoPorCobrarNoExiste() => new(DocumentoCobrarNoExiste, "La venta no tiene un documento por cobrar.");

    public static ErrorRegla DocumentoYaRegistrado(Guid documentoPorCobrarId) =>
        new(DocumentoCobrarYaRegistrado, "Ese documento de venta ya tiene un documento por cobrar con otro cliente o importe.")
        {
            Datos = new Dictionary<string, object?> { ["id"] = documentoPorCobrarId },
        };

    public static ErrorRegla SaldoFavorInsuficienteDe(decimal disponible) =>
        new(SaldoFavorInsuficiente, "El saldo a favor del cliente no alcanza para el importe pedido.")
        {
            Datos = new Dictionary<string, object?> { ["disponible"] = disponible },
        };

    public static ErrorRegla SaldoFavorClienteInvalido() => new(SaldoFavorClienteNoValido, "El saldo a favor es de un cliente identificado de la empresa, no del «público en general».");

    public static ErrorRegla SaldoFavorYaRegistradoConOtrosDatos(Guid id) =>
        new(SaldoFavorYaRegistrado, "Ese origen ya generó un saldo a favor con otro cliente o importe.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    public static ErrorRegla DestinoConDatosDistintos() =>
        new(SaldoFavorDestinoConDatosDistintos, "Ese destino ya consumió saldo a favor por otro importe o de otro cliente.");

    public static ErrorRegla AbonoYaRegistradoConRegistro(object abono) =>
        new(AbonoYaRegistrado, "Ese abono ya está registrado.") { Datos = new Dictionary<string, object?> { ["abono"] = abono } };

    public static ErrorRegla AbonoClienteInvalido() => new(AbonoClienteNoValido, "El abono es de un cliente identificado de la empresa.");

    public static ErrorRegla AbonoSinDeuda() =>
        new(AbonoSinAdeudo, "El cliente no tiene documentos abiertos: para dejar el importe a su favor indique el excedente «saldoFavor».");

    public static ErrorRegla AbonoMayorQueLaDeuda(decimal adeudo, decimal sobrante) =>
        new(AbonoExcedeAdeudo, "El abono es mayor que lo adeudado: indique si el excedente es saldo a favor o cambio (SPEC-FIN-001 duda N2).")
        {
            Datos = new Dictionary<string, object?> { ["adeudo"] = adeudo, ["sobrante"] = sobrante },
        };

    public static ErrorRegla AbonoMayorQueElSaldo(Guid documentoPorCobrarId, decimal saldo) =>
        new(AbonoExcedeSaldo, "Un documento ya no debe tanto como se pretende aplicar: vuelva a consultar.")
        {
            Datos = new Dictionary<string, object?> { ["documentoPorCobrarId"] = documentoPorCobrarId, ["saldo"] = saldo },
        };

    public static ErrorRegla DocumentoDeOtroCliente(Guid documentoPorCobrarId) =>
        new(AbonoDocumentoNoEsDelCliente, "El documento por cobrar no es del cliente del abono.") { Datos = new Dictionary<string, object?> { ["documentoPorCobrarId"] = documentoPorCobrarId } };

    public static ErrorRegla CambioMayorQueElEfectivo(decimal cambio, decimal efectivo) =>
        new(AbonoCambioExcedeEfectivo, "El cambio solo sale de lo recibido en efectivo: un pago electrónico nunca genera cambio.")
        {
            Datos = new Dictionary<string, object?> { ["cambio"] = cambio, ["efectivo"] = efectivo },
        };

    public static ErrorRegla AbonoRevertidoYa(Guid abonoId) =>
        new(AbonoYaRevertido, "El abono ya fue revertido.") { Datos = new Dictionary<string, object?> { ["abonoId"] = abonoId } };

    public static ErrorRegla AbonoDevueltoASaldoFavorPor(decimal importe) =>
        new(AbonoDevueltoASaldoFavor, "No se puede revertir este abono: una devolución ya convirtió en saldo a favor dinero abonado a uno de sus documentos, y revertirlo volvería a cobrar mercancía devuelta (BR-FIN-003).")
        {
            Datos = new Dictionary<string, object?> { ["importe"] = importe },
        };

    public static ErrorRegla DescuentoNoLiquida(decimal saldoTotal, decimal descuento, decimal aCobrar) =>
        new(AbonoDescuentoNoLiquida, "El descuento solo se otorga al liquidar por completo los documentos incluidos: el pago más el descuento deben dejarlos en cero (SPEC-FIN-001 §15).")
        {
            Datos = new Dictionary<string, object?> { ["saldoTotal"] = saldoTotal, ["descuento"] = descuento, ["aCobrar"] = aCobrar },
        };

    public static ErrorRegla DescuentoNoConvertible(decimal importe) =>
        new(AbonoDescuentoNoConvertible, "Parte de lo que se pide a saldo a favor fue un descuento por liquidación, no dinero: solo lo abonado en dinero puede pasar a saldo a favor. Para devolver más, primero se revierte el abono.")
        {
            Datos = new Dictionary<string, object?> { ["importe"] = importe },
        };

    public static ErrorRegla SaldoFavorDelAbonoUsado(decimal usado) =>
        new(AbonoSaldoFavorUsado, "El saldo a favor que generó este abono ya se usó: primero hay que deshacer la venta o aplicación que lo consumió.")
        {
            Datos = new Dictionary<string, object?> { ["usado"] = usado },
        };

    public static ErrorRegla PagoYaRegistradoConRegistro(object pago) =>
        new(PagoProveedorYaRegistrado, "Ese pago ya está registrado.") { Datos = new Dictionary<string, object?> { ["pago"] = pago } };

    public static ErrorRegla PagoYaRevertidoConRegistro(object pago) =>
        new(PagoProveedorYaRevertido, "Ese pago ya fue revertido.") { Datos = new Dictionary<string, object?> { ["pago"] = pago } };

    public static ErrorRegla PagoProveedorInvalido() => new(PagoProveedorProveedorNoValido, "El tercero debe ser un proveedor activo de la empresa (BR-TER-005).");

    public static ErrorRegla PagoSinAdeudo() => new(PagoProveedorSinAdeudo, "El proveedor no tiene documentos abiertos en esta sucursal.");

    public static ErrorRegla PagoMayorQueElAdeudo(decimal adeudo) =>
        new(PagoProveedorExcedeAdeudo, "El pago es mayor que lo que se debe al proveedor: no hay excedente ni anticipo (BR-FIN-003, UC-FIN-03).")
        {
            Datos = new Dictionary<string, object?> { ["adeudo"] = adeudo },
        };

    public static ErrorRegla PagoMayorQueElSaldo(Guid documentoPorPagarId, decimal saldo) =>
        new(PagoProveedorExcedeSaldo, "Un documento ya no debe tanto como se pretende aplicar: vuelva a consultar.")
        {
            Datos = new Dictionary<string, object?> { ["documentoPorPagarId"] = documentoPorPagarId, ["saldo"] = saldo },
        };

    public static ErrorRegla DocumentoDeOtroProveedor(Guid documentoPorPagarId) =>
        new(PagoProveedorDocumentoNoEsDelProveedor, "El documento por pagar no es del proveedor, o no es de la sucursal de la sesión (DN-22).")
        {
            Datos = new Dictionary<string, object?> { ["documentoPorPagarId"] = documentoPorPagarId },
        };

    public static ErrorRegla FormaDePagoNoValida() => new(PagoProveedorFormaNoValida, "La forma de pago no existe, no está activa o no es de pagos a proveedores.");

    public static ErrorRegla SaldoFavorDeProveedorInsuficiente(decimal saldo) =>
        new(SaldoFavorProveedorInsuficiente, "El saldo a favor no alcanza para ese importe: vuelva a consultar.") { Datos = new Dictionary<string, object?> { ["saldo"] = saldo } };

    public static ErrorRegla DocumentoPorPagarExcedeSaldo(Guid documentoPorPagarId, decimal saldo) =>
        new(PorPagarExcedeSaldo, "El documento por pagar debe menos de lo que se pretende aplicar: vuelva a consultar.")
        {
            Datos = new Dictionary<string, object?> { ["documentoPorPagarId"] = documentoPorPagarId, ["saldo"] = saldo },
        };

    public static ErrorRegla SaldoFavorNoCoincide() =>
        new(SaldoFavorProveedorNoCoincide, "El saldo a favor y el documento por pagar deben existir, ser del mismo proveedor y de la sucursal de la sesión (DN-22).");

    public static ErrorRegla SaldoFavorYaRegistradoConRegistro(object aplicacion) =>
        new(SaldoFavorProveedorYaRegistrado, "Esa aplicación de saldo a favor ya está registrada.") { Datos = new Dictionary<string, object?> { ["aplicacion"] = aplicacion } };

    public static ErrorRegla SaldoFavorYaRevertidoConRegistro(object aplicacion) =>
        new(SaldoFavorProveedorYaRevertido, "Esa aplicación de saldo a favor ya fue revertida.") { Datos = new Dictionary<string, object?> { ["aplicacion"] = aplicacion } };
}
