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
    public const string CodigoCajaConTurnoAbierto = "pos.caja.con_turno_abierto";
    public const string CodigoCajaInactiva = "pos.caja.inactiva";
    public const string CodigoCajaNoCorrespondeALaTerminal = "pos.caja.no_corresponde_a_la_terminal";

    public const string CodigoTurnoUsuarioConTurnoAbierto = "pos.turno.usuario_con_turno_abierto";
    public const string CodigoTurnoNoAbierto = "pos.turno.no_abierto";
    public const string CodigoTurnoTransicionInvalida = "pos.turno.transicion_invalida";
    public const string CodigoTurnoMotivoRequerido = "pos.turno.motivo_requerido";
    public const string CodigoTurnoNoEsElUltimo = "pos.turno.no_es_el_ultimo";

    public const string CodigoMovimientoExcedeEfectivo = "pos.movimiento.excede_efectivo";
    public const string CodigoMovimientoMotivoRequerido = "pos.movimiento.motivo_requerido";
    public const string CodigoMovimientoYaRegistrado = "pos.movimiento.ya_registrado";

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

    public static ErrorRegla SinTurnoAbierto() => new(TurnoNoAbierto, "No hay un turno abierto del usuario: sin turno abierto no se opera la caja (BR-POS-001).");

    public static ErrorRegla CajaConTurnoAbiertoYa() => new(CajaConTurnoAbiertoRegla, "La caja ya tiene un turno abierto (BR-POS-005).");

    public static ErrorRegla CajaClaveRepetida() => new(CodigoCajaClaveRepetida, "Ya hay una caja con esa clave en la sucursal.");

    public static ErrorRegla CajaDispositivoYaAsignado() => new(CodigoCajaDispositivoYaAsignado, "Esa PC ya está asignada a otra caja.");

    public static ErrorRegla CajaConTurnoAbierto() => new(CodigoCajaConTurnoAbierto, "La caja tiene un turno abierto: no se puede desactivar ni cambiar su PC.");

    public static ErrorRegla CajaInactiva() => new(CodigoCajaInactiva, "La caja está desactivada.");

    public static ErrorRegla UsuarioConTurnoAbierto(Guid turnoId, bool deDiaAnterior) =>
        new(CodigoTurnoUsuarioConTurnoAbierto, "El usuario ya tiene un turno abierto.")
        {
            Datos = new Dictionary<string, object?> { ["turnoId"] = turnoId, ["deDiaAnterior"] = deDiaAnterior },
        };

    public static ErrorRegla TurnoNoAbiertoDelUsuario() => new(CodigoTurnoNoAbierto, "El usuario no tiene un turno abierto.");

    public static ErrorRegla TurnoTransicionInvalida(string estado) => new(CodigoTurnoTransicionInvalida, $"La operación no corresponde a un turno {estado}.");

    public static ErrorRegla TurnoMotivoRequerido() => new(CodigoTurnoMotivoRequerido, "El motivo de la reapertura es obligatorio.");

    public static ErrorRegla TurnoNoEsElUltimo() => new(CodigoTurnoNoEsElUltimo, "Solo se reabre el último turno de la caja.");

    /// <summary>Sin el monto: una persona que no ve el esperado tampoco debe poder averiguarlo por el error (FR-POS-007).</summary>
    public static ErrorRegla MovimientoExcedeEfectivo() => new(CodigoMovimientoExcedeEfectivo, "La salida o el retiro es mayor que el efectivo disponible en la caja.");

    public static ErrorRegla MovimientoMotivoRequerido() => new(CodigoMovimientoMotivoRequerido, "El motivo es obligatorio y debe ser un motivo de movimiento de caja vigente.");
}
