using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Valores de la sesión y de las contraseñas, bajo <c>Plataforma:Sesion</c> (variables <c>Plataforma__Sesion__*</c>). Los
/// valores por omisión son valores de prueba: la vida de los tokens, los minutos de bloqueo y la política de contraseña son
/// datos PENDIENTES del negocio (SPEC-CORE-001 §12; metodologia-sdd §5, regla 4) y deben definirse antes de liberar.
/// Las iteraciones de la derivación son la decisión P3 de IT-005; las pruebas pueden bajarlas por configuración.
/// </summary>
public sealed class OpcionesDeSesion
{
    public const string Seccion = "Plataforma:Sesion";

    /// <summary>Piso de las iteraciones: por debajo, la derivación no frena a nadie ni en pruebas.</summary>
    public const int IteracionesMinimas = 1000;

    /// <summary>Valor de prueba (IT-005 P2).</summary>
    public int VidaAccesoMinutos { get; set; } = 15;

    /// <summary>Valor de prueba: doce horas (IT-005 P2).</summary>
    public int VidaRenovacionMinutos { get; set; } = 12 * 60;

    /// <summary>Valor de prueba (IT-005 P4).</summary>
    public int BloqueoMinutos { get; set; } = 15;

    /// <summary>PBKDF2-HMAC-SHA256: 600,000 es la recomendación de OWASP (IT-005 P3).</summary>
    public int IteracionesContrasena { get; set; } = 600_000;

    /// <summary>Valor de prueba (IT-005 P7); la política definitiva es un parámetro de SPEC-CORE-002.</summary>
    public int LongitudMinimaContrasena { get; set; } = PoliticaDeContrasena.LongitudMinimaPorOmision;

    /// <summary>Rechazos de acceso que una terminal puede dejar escritos en cada ventana (IT-005, m1). Valor de prueba.</summary>
    public int RechazosPorVentana { get; set; } = 20;

    /// <summary>Largo de la ventana del límite de rechazos, en segundos. Valor de prueba.</summary>
    public int VentanaDeRechazosSegundos { get; set; } = 60;

    public TimeSpan VentanaDeRechazos => TimeSpan.FromSeconds(VentanaDeRechazosSegundos);

    public TimeSpan VidaAcceso => TimeSpan.FromMinutes(VidaAccesoMinutos);

    public TimeSpan VidaRenovacion => TimeSpan.FromMinutes(VidaRenovacionMinutos);

    public TimeSpan Bloqueo => TimeSpan.FromMinutes(BloqueoMinutos);

    /// <returns>Los problemas de la configuración; vacío si es válida.</returns>
    public IReadOnlyList<string> Validar()
    {
        var problemas = new List<string>();
        if (VidaAccesoMinutos < 1)
        {
            problemas.Add($"{Seccion}:VidaAccesoMinutos debe ser al menos 1.");
        }

        if (VidaRenovacionMinutos < VidaAccesoMinutos)
        {
            problemas.Add($"{Seccion}:VidaRenovacionMinutos no puede ser menor que VidaAccesoMinutos.");
        }

        if (BloqueoMinutos < 1)
        {
            problemas.Add($"{Seccion}:BloqueoMinutos debe ser al menos 1.");
        }

        if (IteracionesContrasena < IteracionesMinimas || IteracionesContrasena > DerivacionDeContrasena.MaximoIteraciones)
        {
            problemas.Add($"{Seccion}:IteracionesContrasena debe estar entre {IteracionesMinimas} y {DerivacionDeContrasena.MaximoIteraciones}.");
        }

        if (LongitudMinimaContrasena < 1 || LongitudMinimaContrasena > PoliticaDeContrasena.LongitudMaxima)
        {
            problemas.Add($"{Seccion}:LongitudMinimaContrasena debe estar entre 1 y {PoliticaDeContrasena.LongitudMaxima}.");
        }

        if (RechazosPorVentana < 1)
        {
            problemas.Add($"{Seccion}:RechazosPorVentana debe ser al menos 1.");
        }

        if (VentanaDeRechazosSegundos < 1)
        {
            problemas.Add($"{Seccion}:VentanaDeRechazosSegundos debe ser al menos 1.");
        }

        return problemas;
    }
}

/// <summary>Valida la configuración de la sesión al arrancar: un valor fuera de rango impide arrancar, con el motivo en el registro.</summary>
public sealed class ValidadorDeOpcionesDeSesion : Microsoft.Extensions.Options.IValidateOptions<OpcionesDeSesion>
{
    public Microsoft.Extensions.Options.ValidateOptionsResult Validate(string? name, OpcionesDeSesion options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var problemas = options.Validar();
        return problemas.Count == 0
            ? Microsoft.Extensions.Options.ValidateOptionsResult.Success
            : Microsoft.Extensions.Options.ValidateOptionsResult.Fail(problemas);
    }
}
