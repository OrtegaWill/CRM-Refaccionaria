using System.Security;
using System.Text;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Aplicacion.Transversales;

namespace Plataforma.Core.Aplicacion.Licencias;

/// <summary>
/// La última copia buena de la licencia en disco (SPEC-SYN-004 §10, fila 1; IT-627): un archivo por organización en
/// <c>&lt;Plataforma:Archivos:Ruta&gt;/licencia/</c>, con los bytes exactos que se instalaron. Se escribe aparte y se renombra, para que nunca quede a
/// medias. Si no se puede escribir o leer, se registra y se sigue: ni falla la instalación ni se limita nada (IT-627, punto 5). La copia no se confía
/// por estar en disco: se verifica como cualquier archivo (<see cref="LicenciaVigente"/>).
/// </summary>
internal static partial class CopiaDeLicencia
{
    public static string Ruta(OpcionesDeArchivos opciones, Guid organizacion) =>
        Path.Combine(opciones.Ruta, "licencia", organizacion.ToString("N") + ".lic");

    /// <summary>Escribe la copia tras instalar con éxito (también el mismo archivo otra vez). Nunca lanza.</summary>
    public static void Guardar(OpcionesDeArchivos opciones, Guid organizacion, string archivo, ILogger registro)
    {
        string? temporal = null;
        try
        {
            var ruta = Ruta(opciones, organizacion);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            temporal = ruta + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var flujo = new FileStream(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                flujo.Write(Encoding.UTF8.GetBytes(archivo));
                flujo.Flush(flushToDisk: true);
            }

            File.Move(temporal, ruta, overwrite: true);
            temporal = null;
        }
        catch (Exception ex) when (EsDeDisco(ex))
        {
            LogNoSeEscribio(registro, ex);
        }
        finally
        {
            if (temporal is not null)
            {
                Borrar(temporal);
            }
        }
    }

    /// <summary>Los bytes de la copia como texto, o nulo si no hay o no se pudo leer. Nunca lanza.</summary>
    public static string? Leer(OpcionesDeArchivos opciones, Guid organizacion, ILogger registro)
    {
        try
        {
            var ruta = Ruta(opciones, organizacion);
            return File.Exists(ruta) ? Encoding.UTF8.GetString(File.ReadAllBytes(ruta)) : null;
        }
        catch (Exception ex) when (EsDeDisco(ex))
        {
            LogNoSeLeyo(registro, ex);
            return null;
        }
    }

    private static bool EsDeDisco(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException;

    private static void Borrar(string ruta)
    {
        try
        {
            File.Delete(ruta);
        }
        catch (Exception ex) when (EsDeDisco(ex))
        {
            // Un temporal que no se pudo borrar no afecta: la copia buena es la que tiene el nombre final.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo escribir la copia de la licencia en disco; la instalación sigue.")]
    private static partial void LogNoSeEscribio(ILogger registro, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo leer la copia de la licencia en disco; se sigue sin ella.")]
    private static partial void LogNoSeLeyo(ILogger registro, Exception ex);
}
