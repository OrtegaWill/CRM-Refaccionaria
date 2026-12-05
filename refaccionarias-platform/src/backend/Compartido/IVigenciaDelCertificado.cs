namespace Plataforma.Compartido;

/// <summary>
/// Hasta cuándo vale el certificado con el que el anfitrión sirve HTTPS (DEC-212, N-04). Lo da el anfitrión, que es quien lo abre al
/// arrancar; quien lo consume no lee archivos ni almacenes. Nulo cuando no hay certificado propio configurado (desarrollo).
/// </summary>
public interface IVigenciaDelCertificado
{
    DateTimeOffset? VenceEn { get; }
}
