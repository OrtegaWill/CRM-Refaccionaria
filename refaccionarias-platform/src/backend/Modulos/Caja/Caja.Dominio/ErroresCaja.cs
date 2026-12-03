using Plataforma.Compartido;

namespace Plataforma.Caja.Dominio;

/// <summary>Todos los códigos de error de POS, en un solo archivo. Aquí van los que fijan los contratos de SPEC-POS-001; las iteraciones de POS agregan los suyos.</summary>
public static class ErroresCaja
{
    public const string TurnoNoAbierto = "BR-POS-001";
    public const string PagoElectronicoSinReferencia = "BR-POS-002";
    public const string CobroDocumentoTipoNoValido = "pos.cobro.documento_tipo_no_valido";

    /// <summary>Abono o reversa de abono con FIN deshabilitado o ausente (matriz: «la caja no cobra abonos»).</summary>
    public static ErrorRegla CobroDeAbonoNoDisponible() =>
        new(CobroDocumentoTipoNoValido, "La caja no cobra abonos: el módulo de finanzas no está habilitado.");
}
