using MySqlConnector;

namespace Plataforma.Compartido.Configuracion;

/// <summary>La cadena de conexión pide un formato de identificador distinto de <c>Binary16</c> (ADR-014 D3).</summary>
public sealed class CadenaConexionInvalidaException(string mensaje) : InvalidOperationException(mensaje);

/// <summary>
/// Impone el formato del identificador en la conexión (ADR-014 D3, ADR-004): el UUID se guarda en
/// <c>BINARY(16)</c> en orden de RFC 9562. El formato lo pone el código y no la configuración, porque la
/// cadena llega por variable de entorno y un servidor mal configurado guardaría los identificadores en
/// otro orden sin que nadie lo note.
/// </summary>
public static class CadenaConexionPlataforma
{
    /// <summary>Nombre de la opción de MySqlConnector, tal como se cita en los mensajes.</summary>
    public const string Opcion = "GuidFormat";

    /// <summary>
    /// Devuelve la cadena con <c>GuidFormat=Binary16</c>. Si ya trae esa opción la conserva; si trae otra, o
    /// <c>OldGuids=true</c>, lanza <see cref="CadenaConexionInvalidaException"/>. Una cadena vacía se devuelve vacía.
    /// </summary>
    public static string Normalizar(string? cadena)
    {
        if (string.IsNullOrWhiteSpace(cadena))
        {
            return string.Empty;
        }

        var constructor = new MySqlConnectionStringBuilder(cadena);
        if (constructor.OldGuids)
        {
            throw Rechazo("la cadena usa OldGuids=true");
        }

        if (constructor.ContainsKey(Opcion) && constructor.GuidFormat != MySqlGuidFormat.Binary16)
        {
            throw Rechazo($"la cadena pide {Opcion}={constructor.GuidFormat}");
        }

        constructor.GuidFormat = MySqlGuidFormat.Binary16;
        return constructor.ConnectionString;
    }

    /// <summary>Lanza si la cadena configurada pide otro formato; no devuelve nada. Una cadena vacía no se juzga.</summary>
    public static void Validar(string? cadena) => _ = Normalizar(cadena);

    private static CadenaConexionInvalidaException Rechazo(string motivo) =>
        new($"El identificador se guarda como BINARY(16) con {Opcion}=Binary16, pero {motivo}. Quite la opción o use {Opcion}=Binary16.");
}
