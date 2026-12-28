using Microsoft.AspNetCore.Server.Kestrel.Https;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Web;

/// <summary>
/// El certificado de cliente de la conexión TLS (ADR-018, decisiones 3 y 4; DEC-314). Kestrel lo pide sin exigirlo y acepta autofirmados y
/// cadenas no confiables: quién entra no lo decide una autoridad, sino la huella registrada de la PC. TLS ya probó que el cliente tiene
/// la llave privada del certificado que presentó. Esta es la única lectura de la huella en el anfitrión: sale de la conexión, nunca de un
/// encabezado ni del cuerpo.
/// </summary>
public static class HuellaDeLaConexion
{
    /// <summary>Pide el certificado de cliente sin exigirlo y no lo valida contra una autoridad ni contra listas de revocación.</summary>
    public static void Configurar(HttpsConnectionAdapterOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        opciones.ClientCertificateMode = ClientCertificateMode.AllowCertificate;
        opciones.CheckCertificateRevocation = false;
        opciones.ClientCertificateValidation = static (_, _, _) => true;
    }

    /// <returns>La huella del certificado que la conexión presentó en el saludo TLS; nula sin certificado.</returns>
    public static HuellaDeConexion? Leer(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        return HuellaDeConexion.DeCertificado(contexto.Connection.ClientCertificate);
    }
}
