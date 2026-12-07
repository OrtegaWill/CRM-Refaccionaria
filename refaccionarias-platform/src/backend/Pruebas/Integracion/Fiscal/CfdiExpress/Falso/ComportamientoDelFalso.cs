namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;

public enum TipoDeComportamiento
{
    /// <summary>202 con <c>status: "stamping"</c>; el timbre se da cuando la prueba llama a <c>Resolver</c> (R1).</summary>
    EnProceso202,

    /// <summary>202 con <c>stamping</c> y <c>needsReconciliation: true</c>, saldo reservado (R2).</summary>
    Reconciliacion202,

    /// <summary>400 <c>validation_error</c>, con subcódigo opcional (R2).</summary>
    Validacion400,

    /// <summary>422 <c>sat_rejected</c> con el código SAT que pone la prueba en el detalle (R2).</summary>
    SatRechazo422,

    /// <summary>500 <c>internal_error</c>; «a veces sí timbró» (R2, R9): con <c>ConTimbre</c> el documento queda timbrado.</summary>
    Interno500,

    /// <summary>503 <c>pac_unavailable</c>, reintentable con la misma llave (R1, R2).</summary>
    NoDisponible503,

    /// <summary>429 <c>rate_limited</c> con <c>Retry-After</c>; no procesa la petición (R2, R9).</summary>
    Limite429,

    /// <summary>402 <c>insufficient_credits</c> (R7); no procesa la petición.</summary>
    SinSaldo402,

    /// <summary>La conexión se corta después de abrirse; con <c>ConTimbre</c> el documento ya se timbró (respuesta perdida).</summary>
    Corte,

    /// <summary>Cancelación: 202 con <c>cancel_pending</c> (R6).</summary>
    CancelacionPendiente,

    /// <summary>Cancelación: 422 <c>sat_rejected</c> con <c>satStatus</c> y, si viene, <c>satMessage</c> (R6).</summary>
    CancelacionRechazada,
}

/// <summary>Lo que el falso hará con la siguiente petición de su tipo; si la cola está vacía, responde lo normal (201 o 202 <c>cancelled</c>).</summary>
public sealed record ComportamientoDelFalso(TipoDeComportamiento Tipo)
{
    public string? Codigo { get; init; }

    public string? Detalle { get; init; }

    public int RetryAfterSegundos { get; init; }

    public bool ConTimbre { get; init; }

    public static ComportamientoDelFalso EnProceso() => new(TipoDeComportamiento.EnProceso202);

    public static ComportamientoDelFalso Reconciliacion() => new(TipoDeComportamiento.Reconciliacion202);

    public static ComportamientoDelFalso Validacion(string? subcodigo = null) => new(TipoDeComportamiento.Validacion400) { Codigo = subcodigo };

    public static ComportamientoDelFalso SatRechazo(string codigoSat, string detalle) => new(TipoDeComportamiento.SatRechazo422) { Codigo = codigoSat, Detalle = detalle };

    public static ComportamientoDelFalso Interno(bool conTimbre) => new(TipoDeComportamiento.Interno500) { ConTimbre = conTimbre };

    public static ComportamientoDelFalso NoDisponible(bool conTimbre = false) => new(TipoDeComportamiento.NoDisponible503) { ConTimbre = conTimbre };

    public static ComportamientoDelFalso Limite(int retryAfterSegundos) => new(TipoDeComportamiento.Limite429) { RetryAfterSegundos = retryAfterSegundos };

    public static ComportamientoDelFalso SinSaldo() => new(TipoDeComportamiento.SinSaldo402);

    public static ComportamientoDelFalso CorteDeConexion(bool conTimbre) => new(TipoDeComportamiento.Corte) { ConTimbre = conTimbre };

    public static ComportamientoDelFalso CancelacionEnEspera() => new(TipoDeComportamiento.CancelacionPendiente);

    public static ComportamientoDelFalso CancelacionNegada(string satStatus, string? satMessage = null) =>
        new(TipoDeComportamiento.CancelacionRechazada) { Codigo = satStatus, Detalle = satMessage };
}
