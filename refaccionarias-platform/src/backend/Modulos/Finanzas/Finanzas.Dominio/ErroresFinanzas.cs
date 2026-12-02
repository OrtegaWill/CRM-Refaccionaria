using Plataforma.Compartido;

namespace Plataforma.Finanzas.Dominio;

/// <summary>Todos los códigos de error de FIN, en un solo archivo (SPEC-FIN-001 §5.1). Solo los que fijan los contratos; la iteración de FIN agrega los suyos aquí.</summary>
public static class ErroresFinanzas
{
    public const string DocumentoCobrarNoExiste = "fin.documento_cobrar.no_existe";
    public const string CreditoSinLinea = "fin.credito.sin_linea";
    public const string CreditoCancelada = "fin.credito.cancelada";
    public const string CreditoClienteNoValido = "fin.credito.cliente_no_valido";
    public const string SaldoFavorInsuficiente = "fin.saldo_favor.insuficiente";
    public const string AbonoYaRevertido = "fin.abono.ya_revertido";
    public const string AbonoSaldoFavorUsado = "fin.abono.saldo_favor_usado";

    public static ErrorRegla SinLineaDeCredito() => new(CreditoSinLinea, "El cliente no tiene una línea de crédito.");
}
