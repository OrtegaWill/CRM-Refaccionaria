using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Las listas de la demostración (IT-588, DEC-270): catálogo, terceros, personal y textos inventados y verosímiles, en <c>Datos/*.json</c> junto al
/// ejecutable, para editarlos sin tocar el código. Nada es dato real: marcas y números de parte inventados, correos en <c>example.com</c>.
/// </summary>
public sealed class DatosDeLaDemo
{
    private static readonly Lazy<DatosDeLaDemo> Instancia = new(() => Leer(Path.Combine(AppContext.BaseDirectory, "Datos")));

    public static DatosDeLaDemo Actual => Instancia.Value;

    public required JsonElement Catalogo { get; init; }

    public required JsonElement Terceros { get; init; }

    public required JsonElement Textos { get; init; }

    public static DatosDeLaDemo Leer(string carpeta)
    {
        static JsonElement Abrir(string ruta)
        {
            using var documento = JsonDocument.Parse(File.ReadAllText(ruta));
            return documento.RootElement.Clone();
        }

        return new DatosDeLaDemo
        {
            Catalogo = Abrir(Path.Combine(carpeta, "catalogo.json")),
            Terceros = Abrir(Path.Combine(carpeta, "terceros.json")),
            Textos = Abrir(Path.Combine(carpeta, "textos.json")),
        };
    }

    /// <summary>Un texto de <c>textos.json</c> por ruta con puntos (<c>taller.motivos</c>…).</summary>
    public string Texto(string ruta) => Nodo(Textos, ruta).GetString() ?? throw new InvalidDataException("Texto vacío: " + ruta);

    public string[] Lista(string ruta) => [.. Nodo(Textos, ruta).EnumerateArray().Select(e => e.GetString()!)];

    public string Tercero(string ruta) => Nodo(Terceros, ruta).GetString() ?? throw new InvalidDataException("Texto vacío: " + ruta);

    public string[] ListaDeTerceros(string ruta) => [.. Nodo(Terceros, ruta).EnumerateArray().Select(e => e.GetString()!)];

    /// <summary>El nombre de la persona de un usuario (<c>personal.&lt;acceso&gt;</c>).</summary>
    public string Persona(string acceso) => Textos.GetProperty("personal").GetProperty(acceso).GetString()!;

    /// <summary>Dos descripciones de motivo para un tipo declarado por los módulos: por palabra clave del tipo, o las de omisión.</summary>
    public string[] MotivosDe(string tipo)
    {
        var motivos = Textos.GetProperty("motivos");
        foreach (var p in motivos.EnumerateObject().Where(p => !p.Name.StartsWith('_')))
        {
            if (tipo.Contains(p.Name, StringComparison.OrdinalIgnoreCase))
            {
                return [.. p.Value.EnumerateArray().Select(e => e.GetString()!)];
            }
        }

        return [.. motivos.GetProperty("_por_omision").EnumerateArray().Select(e => e.GetString()!)];
    }

    private static JsonElement Nodo(JsonElement raiz, string ruta)
    {
        var actual = raiz;
        foreach (var parte in ruta.Split('.'))
        {
            actual = actual.GetProperty(parte);
        }

        return actual;
    }
}
