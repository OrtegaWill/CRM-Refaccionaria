using Plataforma.Compartido;

namespace Plataforma.Ventas.Dominio;

/// <summary>Todos los códigos de error de VEN, en un solo archivo. Aquí van los que fijan los contratos de SPEC-VEN-001 a 003; las iteraciones de VEN agregan los suyos.</summary>
public static class ErroresVentas
{
    public const string CreditoModuloNoDisponible = "ven.credito.modulo_no_disponible";
    public const string SaldoFavorModuloNoDisponible = "ven.saldo_favor.modulo_no_disponible";
    public const string CalculoDesactualizado = "ven.calculo.desactualizado";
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
    public const string ReversaNoDisponible = "ven.pago.reversa_no_disponible";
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

    public static ErrorRegla PrecioYDescuentoALaVez(string campo) =>
        new(UnSoloDescuento, "Una línea no puede traer precio y descuento a mano a la vez (BR-VEN-004).", [new DetalleError(campo, "Precio y descuento a mano a la vez.")]);

    /// <summary>El total que vio la persona ya no es el del servidor. <paramref name="calculo"/> va al nivel del error y nunca trae costos.</summary>
    public static ErrorRegla Desactualizado(object calculo) =>
        new(CalculoDesactualizado, "El total cambió desde que se calculó: revise la diferencia y confirme de nuevo.") { Datos = new Dictionary<string, object?> { ["calculo"] = calculo } };

    public static ErrorRegla YaConfirmado(Guid documentoId, string? folio) =>
        new(DocumentoYaConfirmado, "Ese documento ya está confirmado con otro contenido.") { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId, ["folio"] = folio } };

    public static ErrorRegla Faltantes(object lineas) =>
        new(FaltanteSinDecidir, "Hay líneas sin existencia suficiente y sin decidir (BR-VEN-003).") { Datos = new Dictionary<string, object?> { ["lineas"] = lineas } };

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
    public static ErrorRegla ReversaPendiente() => new(ReversaNoDisponible, "La reversa de un pago llega con las cancelaciones y devoluciones (SPEC-VEN-003).");
}
