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
/// llaves anuladas que traen todos los archivos guardados que verifican. Rige la activa; si no verifica o falta, la copia buena en disco si verifica y es
/// más nueva que la sustituida más reciente que verifica (§10; IT-627); si no, esa sustituida («dañada»); si ninguna, sin licencia. La copia solo se lee
/// cuando la activa no verifica o falta (IT-627, D2) y entonces cuenta también para «el número solo sube». <see cref="Anterior"/> es la siguiente que
/// verifica, de número menor (D2).
/// </summary>
internal sealed record LicenciaVigente(
    Licencia? Actual, Licencia? Anterior, bool Danada, IReadOnlyCollection<string> Anuladas, long? NumeroMayor, IReadOnlyList<LicenciaGuardada> Guardadas)
{
    public static async Task<LicenciaVigente> CargarAsync(
        ComandosSql sql, VerificadorDeLicencia verificador, Guid organizacionId, Func<string?> leerCopia, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id, numero, archivo, estado FROM core_licencia WHERE organizacion_id = @o AND estado IN ('activa', 'sustituida') ORDER BY numero DESC, id",
            l => (Id: l.GetGuid(0), Numero: l.GetInt64(1), Archivo: l.GetString(2), Estado: l.GetString(3)),
            ct,
            ("@o", organizacionId));

        // Primera vuelta: qué archivos verifican por sí solos y qué llaves anuladas traen (su lista ya la firmó una raíz).
        var anuladas = new HashSet<string>(StringComparer.Ordinal);
        var activaVerificaSola = false;
        foreach (var fila in filas)
        {
            if (verificador.Verificar(fila.Archivo, new ContextoDeVerificacion(organizacionId, null, [])).EsValida)
            {
                anuladas.UnionWith(AnuladasDe(fila.Archivo));
                activaVerificaSola |= fila.Estado == "activa";
            }
        }

        // La copia en disco, solo si la activa no verifica o falta: la base sigue mandando (IT-627, D2). Sus anuladas cuentan como las de cualquier archivo.
        var copia = activaVerificaSola ? null : leerCopia();
        if (copia is not null && verificador.Verificar(copia, new ContextoDeVerificacion(organizacionId, null, [])).EsValida)
        {
            anuladas.UnionWith(AnuladasDe(copia));
        }

        var guardadas = filas
            .Select(f => new LicenciaGuardada(f.Id, f.Numero, f.Archivo, f.Estado, verificador.Verificar(f.Archivo, new ContextoDeVerificacion(organizacionId, null, anuladas)).Licencia))
            .ToList();
        var deCopia = copia is null ? null : verificador.Verificar(copia, new ContextoDeVerificacion(organizacionId, null, anuladas)).Licencia;
        var validas = guardadas.Where(g => g.Licencia is not null).Select(g => g.Licencia!).ToList();
        var activa = guardadas.FirstOrDefault(g => g.Estado == "activa");
        Licencia? actual;
        if (activa?.Licencia is not null)
        {
            actual = activa.Licencia;
        }
        else
        {
            var sustituida = guardadas.Where(g => g.Estado == "sustituida" && g.Licencia is not null).Select(g => g.Licencia!).MaxBy(l => l.Numero);
            actual = deCopia is not null && (sustituida is null || deCopia.Numero > sustituida.Numero) ? deCopia : sustituida;
        }

        if (deCopia is not null)
        {
            validas.Add(deCopia);
        }

        var anterior = actual is null ? null : validas.Where(l => l.Numero < actual.Numero).MaxBy(l => l.Numero);
        var danada = activa is not null && activa.Licencia is null;
        return new LicenciaVigente(actual, anterior, danada, anuladas, validas.Count == 0 ? null : validas.Max(l => l.Numero), guardadas);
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
