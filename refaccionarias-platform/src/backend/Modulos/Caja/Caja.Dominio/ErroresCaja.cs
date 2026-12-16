using Plataforma.Compartido;

namespace Plataforma.Caja.Dominio;

/// <summary>
/// Todos los códigos de error de POS, en un solo archivo (modulo-backend). El código es el de la regla (<c>BR-POS-…</c>) cuando SPEC-POS-001 la nombra y
/// <c>pos.…</c> en los demás casos. Los datos extra de un error (<c>turnoId</c>, <c>corte</c>) van al nivel del error. Ningún error de un turno abierto revela
/// el efectivo esperado ni lo cobrado por forma de pago (corte a ciegas, FR-POS-007).
/// </summary>
public static class ErroresCaja
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string TurnoNoAbierto = "BR-POS-001";
    public const string PagoElectronicoSinReferencia = "BR-POS-002";
    public const string CajaConTurnoAbiertoRegla = "BR-POS-005";
    public const string CobroDocumentoTipoNoValido = "pos.cobro.documento_tipo_no_valido";

    public const string CodigoCajaClaveRepetida = "pos.caja.clave_repetida";
    public const string CodigoCajaDispositivoYaAsignado = "pos.caja.dispositivo_ya_asignado";
    public const string CodigoCajaDispositivoInvalido = "pos.caja.dispositivo_invalido";
    public const string CodigoCajaConTurnoAbierto = "pos.caja.con_turno_abierto";
    public const string CodigoCajaInactiva = "pos.caja.inactiva";

    /// <summary>La PC de la orden <c>reasignarPc</c> no está activa (IT-694): el código de SYN, literal, porque POS no referencia SYN.</summary>
    public const string CodigoPcNoActiva = "syn.dispositivo.transicion_invalida";

    public const string CodigoCajaNoCorrespondeALaTerminal = "pos.caja.no_corresponde_a_la_terminal";

    public const string CodigoTurnoUsuarioConTurnoAbierto = "pos.turno.usuario_con_turno_abierto";
    public const string CodigoTurnoNoAbierto = "pos.turno.no_abierto";
    public const string CodigoTurnoTransicionInvalida = "pos.turno.transicion_invalida";
    public const string CodigoTurnoMotivoRequerido = "pos.turno.motivo_requerido";
    public const string CodigoTurnoNoEsElUltimo = "pos.turno.no_es_el_ultimo";

    public const string CodigoMovimientoExcedeEfectivo = "pos.movimiento.excede_efectivo";
    public const string CodigoMovimientoMotivoRequerido = "pos.movimiento.motivo_requerido";
    public const string CodigoMovimientoYaRegistrado = "pos.movimiento.ya_registrado";

    public const string CodigoTurnoDeDiaAnterior = "pos.turno.de_dia_anterior";
    public const string CodigoPagoFormaNoValida = "pos.pago.forma_no_valida";
    public const string CodigoPagoReferenciaNoValida = "pos.pago.referencia_no_valida";
    public const string CodigoPagoYaRegistrado = "pos.pago.ya_registrado";
    public const string CodigoCobroExcedeSaldo = "pos.cobro.excede_saldo";
    public const string CodigoCambioMayorAlEfectivo = "ven.documento.cambio_mayor_al_efectivo";
    public const string CodigoDocumentoYaConfirmado = "ven.documento.ya_confirmado";

    public const string CodigoArqueoYaRegistrado = "pos.arqueo.ya_registrado";
    public const string CodigoCorteYaRegistrado = "pos.corte.ya_registrado";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-POS-001 §5.1).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste() => new(CodigoNoExiste, "El recurso no existe en esta sucursal.");

    public static ErrorRegla VersionObsoleta() => new(CodigoVersionObsoleta, "El registro cambió desde que lo leyó: vuelva a consultarlo.");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta operación en esta sucursal.");

    /// <summary>Abonos con FIN deshabilitado o ausente (matriz: «la caja no cobra abonos»).</summary>
    public static ErrorRegla CobroDeAbonoNoDisponible() =>
        new(CobroDocumentoTipoNoValido, "La caja no cobra abonos: el módulo de finanzas no está habilitado.");

    public static ErrorRegla ReversaDeAbonoNoDisponible() =>
        new(CobroDocumentoTipoNoValido, "La caja no revierte abonos: el módulo de finanzas no está habilitado.");

    public static ErrorRegla SinTurnoAbierto() => new(TurnoNoAbierto, "No hay un turno abierto del usuario: sin turno abierto no se opera la caja (BR-POS-001).");

    public static ErrorRegla CajaConTurnoAbiertoYa() => new(CajaConTurnoAbiertoRegla, "La caja ya tiene un turno abierto (BR-POS-005).");

    public static ErrorRegla CajaClaveRepetida() => new(CodigoCajaClaveRepetida, "Ya hay una caja con esa clave en la sucursal.");

    public static ErrorRegla CajaDispositivoYaAsignado() => new(CodigoCajaDispositivoYaAsignado, "Esa PC ya está asignada a otra caja.");

    /// <summary>Un solo mensaje para PC inexistente, revocada, de otra sucursal o de otra empresa: no revela que exista en otra parte (SPEC-POS-001 T8).</summary>
    public static ErrorRegla CajaDispositivoInvalido() =>
        new(CodigoCajaDispositivoInvalido, "La PC no es válida para esta sucursal.", [new DetalleError("dispositivoId", "Debe ser una PC activa de la sucursal.")]);

    public static ErrorRegla CajaConTurnoAbierto() => new(CodigoCajaConTurnoAbierto, "La caja tiene un turno abierto: no se puede desactivar ni cambiar su PC.");

    public static ErrorRegla CajaInactiva() => new(CodigoCajaInactiva, "La caja está desactivada.");

    public static ErrorRegla UsuarioConTurnoAbierto(Guid turnoId, bool deDiaAnterior) =>
        new(CodigoTurnoUsuarioConTurnoAbierto, "El usuario ya tiene un turno abierto.")
        {
            Datos = new Dictionary<string, object?> { ["turnoId"] = turnoId, ["deDiaAnterior"] = deDiaAnterior },
        };

    public static ErrorRegla TurnoNoAbiertoDelUsuario() => new(CodigoTurnoNoAbierto, "El usuario no tiene un turno abierto.");

    public static ErrorRegla TurnoTransicionInvalida(string estado) => new(CodigoTurnoTransicionInvalida, $"La operación no corresponde a un turno {estado}.");

    public static ErrorRegla CorteAjenoMotivoRequerido() => new(CodigoTurnoMotivoRequerido, "El motivo es obligatorio para cortar el turno de otra persona.");

    public static ErrorRegla TurnoMotivoRequerido() => new(CodigoTurnoMotivoRequerido, "El motivo de la reapertura es obligatorio.");

    public static ErrorRegla TurnoNoEsElUltimo() => new(CodigoTurnoNoEsElUltimo, "Solo se reabre el último turno de la caja.");

    /// <summary>Sin el monto: una persona que no ve el esperado tampoco debe poder averiguarlo por el error (FR-POS-007).</summary>
    public static ErrorRegla MovimientoExcedeEfectivo() => new(CodigoMovimientoExcedeEfectivo, "La salida o el retiro es mayor que el efectivo disponible en la caja.");

    /// <summary>Un retiro o una salida sin <c>pos.movimiento.autorizar_retiro</c> (provisional, DEC-234). 403 con el permiso que falta.</summary>
    public static ErrorRegla MovimientoRequiereAutorizacion() =>
        new(CodigoPermisoDenegado, "Un retiro o una salida de caja necesita el permiso de autorizar retiros. Pida a un supervisor o gerente que la registre.")
        { Datos = new Dictionary<string, object?> { ["permiso"] = "pos.movimiento.autorizar_retiro" } };

    public static ErrorRegla MovimientoMotivoRequerido() => new(CodigoMovimientoMotivoRequerido, "El motivo es obligatorio y debe ser un motivo de movimiento de caja vigente.");

    public static ErrorRegla TurnoDeDiaAnterior() =>
        new(CodigoTurnoDeDiaAnterior, "El turno es de un día anterior: haga el corte antes de cobrar (SPEC-POS-001 §8).");

    public static ErrorRegla PagoFormaNoValida(string campo) =>
        new(CodigoPagoFormaNoValida, "La forma de pago no existe o está inactiva.", [new DetalleError(campo, "No es una forma de pago vigente.")]);

    /// <summary>BR-POS-002: el pago electrónico sin la referencia de la terminal bancaria no se registra ni la venta se confirma.</summary>
    public static ErrorRegla PagoSinReferencia(IEnumerable<string> campos) =>
        new(PagoElectronicoSinReferencia, "El pago electrónico exige la referencia de la terminal bancaria (BR-POS-002).", [.. campos.Select(c => new DetalleError(c, "Es obligatoria para esta forma de pago."))]);

    public static ErrorRegla PagoReferenciaNoValida(string campo) =>
        new(CodigoPagoReferenciaNoValida, "La referencia parece un número de tarjeta: capture el folio de aprobación de la terminal.", [new DetalleError(campo, "No debe ser un número de tarjeta.")]);

    public static ErrorRegla PagoYaRegistrado(Guid pagoId, Guid documentoId, string? folio) =>
        new(CodigoPagoYaRegistrado, "Ese pago ya se registró.") { Datos = new Dictionary<string, object?> { ["pagoId"] = pagoId, ["documentoId"] = documentoId, ["folio"] = folio } };

    public static ErrorRegla CambioMayorAlEfectivo() => new(CodigoCambioMayorAlEfectivo, "El cambio no puede ser mayor que el efectivo recibido.");

    public static ErrorRegla DocumentoYaConfirmado(Guid documentoId, string? folio) =>
        new(CodigoDocumentoYaConfirmado, "Ese documento ya está confirmado con otro contenido o con otros pagos.")
        {
            Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId, ["folio"] = folio },
        };

    public const string CodigoReembolsoExcedePagado = "pos.reembolso.excede_pagado";
    public const string CodigoReembolsoFormaNoPermitida = "pos.reembolso.forma_no_permitida";
    public const string CodigoReembolsoExcedeEfectivo = "pos.reembolso.excede_efectivo";
    public const string CodigoReembolsoOrdenNoValido = "pos.reembolso.orden_no_valido";

    /// <summary>Nunca más de lo pagado: el pago original no tiene tanto por devolver (<c>importe - cambio - lo ya reembolsado</c>).</summary>
    public static ErrorRegla ReembolsoExcedePagado(Guid pagoId, decimal reembolsable) =>
        new(CodigoReembolsoExcedePagado, "El reembolso es mayor que lo que queda por devolver de ese pago.") { Datos = new Dictionary<string, object?> { ["pagoId"] = pagoId, ["reembolsable"] = reembolsable } };

    /// <summary>Un reembolso devuelve en la misma forma en que se pagó (SPEC-VEN-003, duda N5).</summary>
    public static ErrorRegla ReembolsoFormaNoPermitida(int renglon) =>
        new(CodigoReembolsoFormaNoPermitida, "El reembolso debe hacerse en la misma forma de pago del pago que devuelve.", [new DetalleError($"reembolsos[{renglon}].formaPagoId", "Debe ser la forma del pago original.")]);

    /// <summary>Sin el monto: el efectivo esperado de un turno abierto no se revela (corte a ciegas, FR-POS-007).</summary>
    public static ErrorRegla ReembolsoExcedeEfectivo() => new(CodigoReembolsoExcedeEfectivo, "El reembolso en efectivo es mayor que el efectivo disponible en la caja: registre una entrada de caja y reintente.");

    /// <summary>Se devuelve en el orden en que se cobró, cada pago hasta lo que pagó (SPEC-VEN-003, duda N6).</summary>
    public static ErrorRegla ReembolsoOrdenNoValido(IReadOnlyList<object> esperado) =>
        new(CodigoReembolsoOrdenNoValido, "Los reembolsos deben seguir el orden en que se cobró, cada pago hasta lo que pagó.") { Datos = new Dictionary<string, object?> { ["esperado"] = esperado } };
}
