using System.Globalization;
using Plataforma.Compartido;

namespace Plataforma.Crm.Dominio;

/// <summary>Reglas puras de etapas y oportunidades (SPEC-CRM-002 §4, §6 y §7): tipos, estados y validación de datos. Sin base de datos ni reloj.</summary>
public static class ReglasDeOportunidades
{
    public const int MaximoTitulo = 200;
    public const int MaximoNombreDeEtapa = 80;
    public const decimal MaximoMonto = 999_999_999_999.99m;

    public const string EtapaAbierta = "abierta";
    public const string EtapaGanada = "ganada";
    public const string EtapaPerdida = "perdida";

    public const string EstadoAbierta = "abierta";
    public const string EstadoGanada = "ganada";
    public const string EstadoPerdida = "perdida";

    /// <summary>El tipo de motivo de CORE para perder una oportunidad (SC-035, T-10).</summary>
    public const string TipoDeMotivoPerdida = "crm.oportunidad.perdida";

    public static readonly IReadOnlyList<string> TiposDeEtapa = [EtapaAbierta, EtapaGanada, EtapaPerdida];

    /// <summary>El estado de una oportunidad en una etapa de ese tipo.</summary>
    public static string EstadoDeTipo(string tipoDeEtapa) => tipoDeEtapa;

    public static void Probabilidad(string campo, int? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is < 0 or > 100)
        {
            errores.Add(new DetalleError(campo, "Va de 0 a 100."));
        }
    }

    /// <summary>Monto obligatorio, de 0 a <see cref="MaximoMonto"/> y con a lo más dos decimales.</summary>
    public static decimal Monto(decimal? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is null)
        {
            errores.Add(new DetalleError("montoEstimado", "Es obligatorio."));
            return 0m;
        }

        if (valor < 0m || valor > MaximoMonto || decimal.Round(valor.Value, 2) != valor)
        {
            errores.Add(new DetalleError("montoEstimado", "Va de 0 a 999999999999.99, con dos decimales como máximo."));
            return 0m;
        }

        return valor.Value;
    }

    /// <summary>Moneda obligatoria: código de tres letras mayúsculas. No hay tipo de cambio.</summary>
    public static string Moneda(string? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var limpio = (valor ?? string.Empty).Trim();
        if (limpio.Length != 3 || !limpio.All(c => c is >= 'A' and <= 'Z'))
        {
            errores.Add(new DetalleError("moneda", "Es un código de tres letras mayúsculas."));
        }

        return limpio;
    }

    public static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
