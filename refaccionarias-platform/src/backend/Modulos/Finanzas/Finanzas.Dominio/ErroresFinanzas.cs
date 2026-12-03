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

    public static ErrorRegla SaldoFavorDelAbonoUsado(decimal usado) =>
        new(AbonoSaldoFavorUsado, "El saldo a favor que generó este abono ya se usó: primero hay que deshacer la venta o aplicación que lo consumió.")
        {
            Datos = new Dictionary<string, object?> { ["usado"] = usado },
        };
}
