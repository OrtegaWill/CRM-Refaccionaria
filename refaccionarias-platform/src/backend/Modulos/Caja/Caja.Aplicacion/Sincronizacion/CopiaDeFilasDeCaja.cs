using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using static Plataforma.Caja.Aplicacion.Sincronizacion.TablasDeCajaReplicadas;

namespace Plataforma.Caja.Aplicacion.Sincronizacion;

/// <summary>
/// Lo que el central hace con las <c>filas</c> de un evento <c>pos.*</c> (SPEC-SYN-002 §7.3; IT-833): cada fila se copia tal como la dejó la sucursal (importes, ids de los
/// renglones del corte, <c>creado_por</c> y la auditoría), sin recalcular nada. Sin <c>filas</c> (eventos anteriores a IT-833) el aplicador sigue su ruta con el cuerpo.
/// </summary>
internal static class CopiaDeFilasDeCaja
{
    /// <summary>Si <c>filas</c> trae la tabla raíz del tipo con la fila del hecho: solo entonces el aplicador las usa.</summary>
    public static bool Trae(SobreDeEvento sobre, JsonElement cuerpo, Tabla raiz, Guid id, out JsonElement filas)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        ArgumentNullException.ThrowIfNull(raiz);
        filas = default;
        if (!cuerpo.TryGetProperty("filas", out var f) || f.ValueKind != JsonValueKind.Object || Buscar(f, raiz, id) is null)
        {
            return false;
        }

        // Después de las revisiones de dueño del aplicador: una fila de otra sucursal se escribiría con la sucursal equivocada.
        foreach (var propiedad in f.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Array))
        {
            if (propiedad.Value.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("sucursal_id", out var s) || s.ValueKind != JsonValueKind.String || s.GetGuid() != sobre.SucursalId))
            {
                throw new FilasDeOtraSucursalException();
            }
        }

        filas = f;
        return true;
    }

    public static JsonElement? Buscar(JsonElement filas, Tabla tabla, Guid id) =>
        Lista(filas, tabla).Where(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String && i.GetGuid() == id)
            .Select(x => (JsonElement?)x).FirstOrDefault();

    public static List<JsonElement> Lista(JsonElement filas, Tabla tabla) =>
        filas.TryGetProperty(tabla.Nombre, out var lista) && lista.ValueKind == JsonValueKind.Array ? [.. lista.EnumerateArray()] : [];

    /// <summary>Solo las tablas del tipo; si no, el motivo del error. La sucursal de las filas (BR-CORE-002) se revisa en <see cref="Trae"/>, después de los dueños.</summary>
    public static string? Revisar(SobreDeEvento sobre, JsonElement filas)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!PorTipo.TryGetValue(sobre.Tipo, out var definicion))
        {
            return $"{sobre.Tipo} no lleva filas.";
        }

        foreach (var propiedad in filas.EnumerateObject())
        {
            var tabla = definicion.Permitidas.FirstOrDefault(t => t.Nombre == propiedad.Name);
            if (tabla is null || propiedad.Value.ValueKind != JsonValueKind.Array)
            {
                return $"{sobre.Tipo} trae filas de una tabla que POS no aplica en este evento: {propiedad.Name}.";
            }
        }

        return null;
    }

    /// <summary>
    /// El cuerpo y la fila dicen lo mismo en lo que se pide (ausente es nulo): importes, llaves y versión. Si no, el evento está alterado o mal formado.
    /// </summary>
    public static bool Coinciden(JsonElement cuerpo, JsonElement fila, params (string Propiedad, string Columna)[] pares)
    {
        foreach (var (propiedad, columna) in pares)
        {
            var enCuerpo = cuerpo.TryGetProperty(propiedad, out var a) && a.ValueKind != JsonValueKind.Null ? a : (JsonElement?)null;
            var enFila = fila.TryGetProperty(columna, out var b) && b.ValueKind != JsonValueKind.Null ? b : (JsonElement?)null;
            if (enCuerpo is null || enFila is null)
            {
                if (enCuerpo is not null || enFila is not null)
                {
                    return false;
                }

                continue;
            }

            var igual = enCuerpo.Value.ValueKind == JsonValueKind.Number && enFila.Value.ValueKind == JsonValueKind.Number
                ? enCuerpo.Value.GetDecimal() == enFila.Value.GetDecimal()
                : string.Equals(enCuerpo.Value.ToString(), enFila.Value.ToString(), StringComparison.OrdinalIgnoreCase);
            if (!igual)
            {
                return false;
            }
        }

        return true;
    }

    public static string Insertar(Tabla tabla) =>
        $"INSERT INTO {tabla.Nombre} (empresa_id, {string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES (@e, {string.Join(", ", tabla.Columnas.Select((_, i) => $"@c{i}"))})";

    public static (string, object?)[] Parametros(Tabla tabla, JsonElement fila, Guid empresa) =>
        [("@e", empresa), .. tabla.Columnas.Select((c, i) => ($"@c{i}", Valor(c, fila)))];

    public static async Task InsertarAsync(ComandosSql sql, Guid empresa, Tabla tabla, JsonElement fila, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(Insertar(tabla), ct, Parametros(tabla, fila, empresa));
}

/// <summary>Una fila de <c>filas</c> es de otra sucursal que la del sobre: el evento va a error, sin escribir.</summary>
internal sealed class FilasDeOtraSucursalException : Exception
{
}
