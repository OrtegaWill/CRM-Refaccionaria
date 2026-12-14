using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio.Licencias;

namespace Plataforma.Core.Aplicacion.Licencias;

/// <summary>Una fila de <c>core_licencia</c> y, si su archivo verifica hoy, la licencia que trae.</summary>
internal sealed record LicenciaGuardada(Guid Id, long NumeroGuardado, string Archivo, string Estado, Licencia? Licencia);

/// <summary>
/// Lo que rige para una organización, siempre desde los archivos firmados (SPEC-SYN-004 §5.4; IT-599, punto 4): cada archivo se verifica de nuevo, con las
/// llaves anuladas que traen todos los archivos guardados que verifican. Rige la activa; si no verifica, la sustituida más reciente que sí («dañada»); si
/// ninguna, sin licencia. <see cref="Anterior"/> es la siguiente que verifica, de número menor (D2).
/// </summary>
internal sealed record LicenciaVigente(
    Licencia? Actual, Licencia? Anterior, bool Danada, IReadOnlyCollection<string> Anuladas, long? NumeroMayor, IReadOnlyList<LicenciaGuardada> Guardadas)
{
    public static async Task<LicenciaVigente> CargarAsync(ComandosSql sql, VerificadorDeLicencia verificador, Guid organizacionId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id, numero, archivo, estado FROM core_licencia WHERE organizacion_id = @o AND estado IN ('activa', 'sustituida') ORDER BY numero DESC, id",
            l => (Id: l.GetGuid(0), Numero: l.GetInt64(1), Archivo: l.GetString(2), Estado: l.GetString(3)),
            ct,
            ("@o", organizacionId));

        // Primera vuelta: qué archivos verifican por sí solos y qué llaves anuladas traen (su lista ya la firmó una raíz).
        var anuladas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fila in filas)
        {
            if (verificador.Verificar(fila.Archivo, new ContextoDeVerificacion(organizacionId, null, [])).EsValida)
            {
                anuladas.UnionWith(AnuladasDe(fila.Archivo));
            }
        }

        var guardadas = filas
            .Select(f => new LicenciaGuardada(f.Id, f.Numero, f.Archivo, f.Estado, verificador.Verificar(f.Archivo, new ContextoDeVerificacion(organizacionId, null, anuladas)).Licencia))
            .ToList();
        var validas = guardadas.Where(g => g.Licencia is not null).OrderByDescending(g => g.Licencia!.Numero).ToList();
        var activa = guardadas.FirstOrDefault(g => g.Estado == "activa");
        LicenciaGuardada? actual = activa?.Licencia is not null ? activa : validas.FirstOrDefault(g => g.Estado == "sustituida");
        var anterior = actual is null ? null : validas.FirstOrDefault(g => g.Licencia!.Numero < actual.Licencia!.Numero);
        var danada = activa is not null && activa.Licencia is null;
        return new LicenciaVigente(
            actual?.Licencia, anterior?.Licencia, danada, anuladas, validas.Count == 0 ? null : validas.Max(g => g.Licencia!.Numero), guardadas);
    }

    /// <summary>SHA-256 del archivo en UTF-8, en hexadecimal minúsculo.</summary>
    public static string Resumen(string archivo) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(archivo)));

    private static IEnumerable<string> AnuladasDe(string archivo)
    {
        try
        {
            using var sobre = JsonDocument.Parse(archivo);
            if (!sobre.RootElement.TryGetProperty("anuladas", out var lista) || lista.ValueKind != JsonValueKind.Object
                || !lista.TryGetProperty("documento", out var documento) || documento.ValueKind != JsonValueKind.String)
            {
                return [];
            }

            using var interno = JsonDocument.Parse(Base64Url.DecodeFromChars(documento.GetString()));
            return interno.RootElement.TryGetProperty("llaves", out var llaves) && llaves.ValueKind == JsonValueKind.Array
                ? [.. llaves.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()!)]
                : [];
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return [];
        }
    }
}
