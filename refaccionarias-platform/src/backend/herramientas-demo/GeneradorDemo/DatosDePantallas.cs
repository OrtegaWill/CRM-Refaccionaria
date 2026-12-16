using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Los textos y listas de las pantallas que antes quedaban vacías (IT-719, DEC-270): <c>Datos/complementos.json</c>, junto al ejecutable.
/// Son datos de la demostración inventados, nunca semillas del producto.
/// </summary>
public sealed class DatosDePantallas
{
    private static readonly Lazy<DatosDePantallas> Instancia = new(() => Leer(Path.Combine(AppContext.BaseDirectory, "Datos", "complementos.json")));

    public static DatosDePantallas Actual => Instancia.Value;

    public required JsonElement Raiz { get; init; }

    public static DatosDePantallas Leer(string archivo) => new() { Raiz = JsonElement.Parse(File.ReadAllText(archivo)) };

    /// <summary>Los elementos de un arreglo por ruta con puntos (<c>ubicaciones.piso</c>).</summary>
    public IReadOnlyList<JsonElement> Lista(string ruta) => [.. Nodo(ruta).EnumerateArray()];

    public string[] Textos(string ruta) => [.. Nodo(ruta).EnumerateArray().Select(e => e.GetString()!)];

    public string Texto(string ruta) => Nodo(ruta).GetString() ?? throw new InvalidDataException("Texto vacío: " + ruta);

    public decimal Numero(string ruta) => Nodo(ruta).GetDecimal();

    public JsonElement Nodo(string ruta)
    {
        var actual = Raiz;
        foreach (var parte in ruta.Split('.'))
        {
            actual = actual.GetProperty(parte);
        }

        return actual;
    }
}
