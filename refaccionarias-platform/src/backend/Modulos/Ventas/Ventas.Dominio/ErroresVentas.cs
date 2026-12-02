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
}
