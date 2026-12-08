using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;

namespace Plataforma.Crm.Dominio;

/// <summary>Compras en un periodo: el tercero tiene al menos una compra con fecha local de <c>Desde</c> a <c>Hasta</c>, ambas incluidas.</summary>
public sealed record ComprasEnPeriodo(DateOnly Desde, DateOnly Hasta);

/// <summary>Criterios de un segmento, esquema versión 1 (SPEC-CRM-002 §6 punto 6). Entre criterios, todos; dentro de uno, basta un valor. Un criterio nulo no filtra.</summary>
public sealed record CriteriosDeSegmento(IReadOnlyList<Guid>? Clasificaciones, IReadOnlyList<string>? Roles, bool? ConUnidades, ComprasEnPeriodo? Compras)
{
    public bool UsaCompras => Compras is not null;
}

/// <summary>
/// Validación del JSON de criterios (SPEC-CRM-002 §6 punto 6 y §7). Solo se admiten las claves del esquema; cualquier otra («zona», etiquetas libres) es
/// <c>crm.segmento.criterio_no_valido</c>. Lo que se guarda es la forma canónica construida aquí, nunca el texto recibido.
/// </summary>
public static class ReglasDeSegmentos
{
    public const int VersionDeEsquema = 1;
    public const int MaximoNombre = 120;
    public const int MaximoDeValores = 50;
    public static readonly IReadOnlyList<string> RolesAdmitidos = ["cliente", "proveedor", "prospecto"];

    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static CriteriosDeSegmento? Validar(JsonElement? crudo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (crudo is not { ValueKind: JsonValueKind.Object } objeto)
        {
            errores.Add(new DetalleError("criterios", "Debe ser un objeto con la versión del esquema."));
            return null;
        }

        var antes = errores.Count;
        var version = false;
        IReadOnlyList<Guid>? clasificaciones = null;
        IReadOnlyList<string>? roles = null;
        bool? unidades = null;
        ComprasEnPeriodo? compras = null;
        foreach (var p in objeto.EnumerateObject())
        {
            switch (p.Name)
            {
                case "version":
                    if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var v) && v == VersionDeEsquema)
                    {
                        version = true;
                    }
                    else
                    {
                        errores.Add(new DetalleError("criterios.version", $"La versión de esquema admitida es {VersionDeEsquema}."));
                    }

                    break;
                case "clasificaciones":
                    clasificaciones = Lista(p.Value, "criterios.clasificaciones", Identificador, "identificadores", errores);
                    break;
                case "roles":
                    roles = Lista(p.Value, "criterios.roles", Rol, "roles: cliente, proveedor o prospecto", errores);
                    break;
                case "conUnidades":
                    if (p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        unidades = p.Value.GetBoolean();
                    }
                    else
                    {
                        errores.Add(new DetalleError("criterios.conUnidades", "Es verdadero o falso."));
                    }

                    break;
                case "compras":
                    compras = Compras(p.Value, errores);
                    break;
                default:
                    errores.Add(new DetalleError("criterios." + p.Name, "Criterio desconocido: se admiten clasificaciones, roles, conUnidades y compras."));
                    break;
            }
        }

        if (!version && errores.Count == antes)
        {
            errores.Add(new DetalleError("criterios.version", "Es obligatoria."));
        }

        return errores.Count > antes ? null : new CriteriosDeSegmento(clasificaciones, roles, unidades, compras);
    }

    private static List<T>? Lista<T>(JsonElement valor, string campo, Func<JsonElement, (bool Valido, T Valor)> convertir, string esperado, List<DetalleError> errores)
    {
        var lista = new List<T>();
        if (valor.ValueKind != JsonValueKind.Array || valor.GetArrayLength() is 0 or > MaximoDeValores)
        {
            errores.Add(new DetalleError(campo, $"Es una lista de 1 a {MaximoDeValores} {esperado}."));
            return null;
        }

        foreach (var e in valor.EnumerateArray())
        {
            var (valido, t) = convertir(e);
            if (!valido)
            {
                errores.Add(new DetalleError(campo, $"Contiene un valor que no es de {esperado}."));
                return null;
            }

            if (!lista.Contains(t))
            {
                lista.Add(t);
            }
        }

        return lista;
    }

    private static (bool, Guid) Identificador(JsonElement e) => e.ValueKind == JsonValueKind.String && Guid.TryParse(e.GetString(), out var g) && g != Guid.Empty ? (true, g) : (false, Guid.Empty);

    private static (bool, string) Rol(JsonElement e) => e.ValueKind == JsonValueKind.String && e.GetString() is { } r && RolesAdmitidos.Contains(r) ? (true, r) : (false, string.Empty);

    private static ComprasEnPeriodo? Compras(JsonElement valor, List<DetalleError> errores)
    {
        if (valor.ValueKind != JsonValueKind.Object)
        {
            errores.Add(new DetalleError("criterios.compras", "Es un objeto con desde y hasta."));
            return null;
        }

        DateOnly? desde = null;
        DateOnly? hasta = null;
        var antes = errores.Count;
        foreach (var p in valor.EnumerateObject())
        {
            DateOnly? dia = p.Value.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(p.Value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            switch (p.Name)
            {
                case "desde":
                    desde = dia;
                    break;
                case "hasta":
                    hasta = dia;
                    break;
                default:
                    errores.Add(new DetalleError("criterios.compras." + p.Name, "Solo se admiten desde y hasta."));
                    break;
            }

            if (dia is null && p.Name is "desde" or "hasta")
            {
                errores.Add(new DetalleError("criterios.compras." + p.Name, "Es una fecha AAAA-MM-DD."));
            }
        }

        if (errores.Count > antes)
        {
            return null;
        }

        if (desde is null || hasta is null || desde > hasta)
        {
            errores.Add(new DetalleError("criterios.compras", "Lleva desde y hasta, y desde no puede ser posterior a hasta."));
            return null;
        }

        return new ComprasEnPeriodo(desde.Value, hasta.Value);
    }

    /// <summary>La forma canónica que se guarda: versión, y solo los criterios presentes, en orden fijo.</summary>
    public static string Canonico(CriteriosDeSegmento c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var d = new SortedDictionary<string, object?>(StringComparer.Ordinal) { ["version"] = VersionDeEsquema };
        if (c.Clasificaciones is not null)
        {
            d["clasificaciones"] = c.Clasificaciones.Order().ToList();
        }

        if (c.Roles is not null)
        {
            d["roles"] = c.Roles.Order(StringComparer.Ordinal).ToList();
        }

        if (c.ConUnidades is not null)
        {
            d["conUnidades"] = c.ConUnidades;
        }

        if (c.Compras is not null)
        {
            d["compras"] = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["desde"] = c.Compras.Desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["hasta"] = c.Compras.Hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            };
        }

        return JsonSerializer.Serialize(d, Opciones);
    }
}
