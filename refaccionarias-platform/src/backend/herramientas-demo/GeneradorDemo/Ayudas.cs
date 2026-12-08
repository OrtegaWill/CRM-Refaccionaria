using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Lecturas comunes de las respuestas del servidor.</summary>
public static class Ayudas
{
    /// <summary>Todas las filas de una lista paginada (<c>datos</c>), página por página.</summary>
    public static async Task<List<JsonElement>> ListarTodoAsync(ContextoDeGeneracion c, string paso, string ruta, string filtro = "")
    {
        ArgumentNullException.ThrowIfNull(c);
        var filas = new List<JsonElement>();
        for (var pagina = 1; ; pagina++)
        {
            var separador = ruta.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            var respuesta = await c.Api.GetAsync(paso, $"{ruta}{separador}pagina={pagina}&tamano=200{filtro}", c.Admin);
            var datos = respuesta.Cuerpo is { ValueKind: JsonValueKind.Object } cuerpo && cuerpo.TryGetProperty("datos", out var d) ? d
                : respuesta.Cuerpo is { ValueKind: JsonValueKind.Array } arreglo ? arreglo : default;
            if (datos.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            var cantidad = 0;
            foreach (var fila in datos.EnumerateArray())
            {
                filas.Add(fila);
                cantidad++;
            }

            var total = respuesta.Cuerpo is { ValueKind: JsonValueKind.Object } c2 && c2.TryGetProperty("total", out var t) && t.TryGetInt32(out var n) ? n : filas.Count;
            if (cantidad == 0 || filas.Count >= total)
            {
                break;
            }
        }

        return filas;
    }

    public static string? Cadena(this JsonElement fila, string propiedad) =>
        fila.ValueKind == JsonValueKind.Object && fila.TryGetProperty(propiedad, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    public static Guid IdDe(this JsonElement fila, string propiedad = "id") =>
        fila.ValueKind == JsonValueKind.Object && fila.TryGetProperty(propiedad, out var p) && p.TryGetGuid(out var g) ? g : Guid.Empty;

    public static int Version(this JsonElement fila) =>
        fila.ValueKind == JsonValueKind.Object && fila.TryGetProperty("version", out var p) && p.TryGetInt32(out var v) ? v : 1;

    /// <summary>Una fila por la propiedad de texto dada, comparada sin distinguir mayúsculas.</summary>
    public static Dictionary<string, JsonElement> PorPropiedad(IEnumerable<JsonElement> filas, string propiedad)
    {
        var resultado = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var fila in filas)
        {
            if (fila.Cadena(propiedad) is { } valor)
            {
                resultado[valor] = fila;
            }
        }

        return resultado;
    }
}
