using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Valores de la sesión, los bloqueos y las contraseñas, bajo <c>Plataforma:Sesion</c> (variables <c>Plataforma__Sesion__*</c>).
/// Los valores por omisión son los de DEC-085 y SC-008: acceso de 10 horas en total, contraseña de 4 a 8 caracteres, cinco fallos
/// seguidos bloquean 15 minutos, tres bloqueos en un día exigen al administrador y la contraseña temporal vence a las 48 horas.
/// Las iteraciones de la derivación son la decisión P3 de IT-005; las pruebas pueden bajarlas por configuración.
/// </summary>
public sealed class OpcionesDeSesion
{
    public const string Seccion = "Plataforma:Sesion";

    /// <summary>Piso de las iteraciones: por debajo, la derivación no frena a nadie ni en pruebas.</summary>
    public const int IteracionesMinimas = 1000;

    /// <summary>
    /// Vida de cada token de acceso, en minutos: 15. Se renueva hasta el tope de la sesión (IT-015, opción B: un token copiado
    /// sirve poco tiempo).
    /// </summary>
    public int VidaAccesoMinutos { get; set; } = 15;

    /// <summary>
    /// Tope de la sesión completa, en minutos, contado desde que se abre: 600, diez horas (DEC-085). Es el <c>renovacionVenceEn</c>
    /// que ve el cliente y ninguna renovación lo extiende.
    /// </summary>
    public int VidaRenovacionMinutos { get; set; } = 10 * 60;

    /// <summary>Minutos que dura el bloqueo temporal (DEC-085): 15.</summary>
    public int BloqueoMinutos { get; set; } = 15;

    /// <summary>Fallos seguidos que producen un bloqueo (DEC-085): 5.</summary>
    public int IntentosMaximos { get; set; } = 5;

    /// <summary>Bloqueos en un mismo día que exigen al administrador (DEC-085): 3.</summary>
    public int BloqueosPorDia { get; set; } = 3;

    /// <summary>Horas de vigencia de una contraseña temporal, la del alta y la del restablecimiento (DEC-085): 48.</summary>
    public int VigenciaTemporalHoras { get; set; } = 48;

    /// <summary>PBKDF2-HMAC-SHA256: 600,000 es la recomendación de OWASP (IT-005 P3).</summary>
    public int IteracionesContrasena { get; set; } = 600_000;

    /// <summary>Largo mínimo de una contraseña nueva (DEC-085): 4.</summary>
    public int LongitudMinimaContrasena { get; set; } = PoliticaDeContrasena.LongitudMinimaPorOmision;

    /// <summary>Largo máximo de una contraseña nueva (DEC-085): 8. Nunca pasa de <see cref="PoliticaDeContrasena.LongitudMaxima"/>.</summary>
    public int LongitudMaximaContrasena { get; set; } = PoliticaDeContrasena.LongitudMaximaPorOmision;

    /// <summary>Rechazos de acceso que una terminal puede dejar escritos en cada ventana (IT-005, m1). Valor de prueba.</summary>
    public int RechazosPorVentana { get; set; } = 20;

    /// <summary>Largo de la ventana del límite de rechazos, en segundos. Valor de prueba.</summary>
    public int VentanaDeRechazosSegundos { get; set; } = 60;

    public TimeSpan VentanaDeRechazos => TimeSpan.FromSeconds(VentanaDeRechazosSegundos);

    public TimeSpan VidaAcceso => TimeSpan.FromMinutes(VidaAccesoMinutos);

    public TimeSpan VidaRenovacion => TimeSpan.FromMinutes(VidaRenovacionMinutos);

    public TimeSpan Bloqueo => TimeSpan.FromMinutes(BloqueoMinutos);

    public TimeSpan VigenciaTemporal => TimeSpan.FromHours(VigenciaTemporalHoras);

    public PoliticaDeBloqueo PoliticaDeBloqueo => new(IntentosMaximos, Bloqueo, BloqueosPorDia);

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

        if (IntentosMaximos < 1)
        {
            problemas.Add($"{Seccion}:IntentosMaximos debe ser al menos 1.");
        }

        if (BloqueosPorDia < 1)
        {
            problemas.Add($"{Seccion}:BloqueosPorDia debe ser al menos 1.");
        }

        if (VigenciaTemporalHoras < 1)
        {
            problemas.Add($"{Seccion}:VigenciaTemporalHoras debe ser al menos 1.");
        }

        if (IteracionesContrasena < IteracionesMinimas || IteracionesContrasena > DerivacionDeContrasena.MaximoIteraciones)
        {
            problemas.Add($"{Seccion}:IteracionesContrasena debe estar entre {IteracionesMinimas} y {DerivacionDeContrasena.MaximoIteraciones}.");
        }

        if (LongitudMinimaContrasena < 1 || LongitudMinimaContrasena > PoliticaDeContrasena.LongitudMaxima)
        {
            problemas.Add($"{Seccion}:LongitudMinimaContrasena debe estar entre 1 y {PoliticaDeContrasena.LongitudMaxima}.");
        }

        if (LongitudMaximaContrasena < LongitudMinimaContrasena || LongitudMaximaContrasena > PoliticaDeContrasena.LongitudMaxima)
        {
            problemas.Add($"{Seccion}:LongitudMaximaContrasena debe estar entre LongitudMinimaContrasena y {PoliticaDeContrasena.LongitudMaxima}.");
        }

        // La contraseña temporal mide 8 caracteres y debe cumplir la política: con un mínimo mayor o un máximo menor, ninguna temporal
        // (alta o restablecimiento) serviría (IT-015, m2).
        if (LongitudMinimaContrasena > GeneradorDeContrasenaTemporal.Longitud || LongitudMaximaContrasena < GeneradorDeContrasenaTemporal.Longitud)
        {
            problemas.Add(
                $"{Seccion}: LongitudMinimaContrasena debe ser a lo más {GeneradorDeContrasenaTemporal.Longitud} y LongitudMaximaContrasena al menos {GeneradorDeContrasenaTemporal.Longitud}, "
                + $"porque la contraseña temporal mide {GeneradorDeContrasenaTemporal.Longitud} caracteres (hoy: mínimo {LongitudMinimaContrasena}, máximo {LongitudMaximaContrasena}).");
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
