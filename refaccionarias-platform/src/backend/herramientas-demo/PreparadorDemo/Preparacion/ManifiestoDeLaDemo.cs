using System.Text.Json;

namespace Plataforma.Herramientas.PreparadorDemo.Preparacion;

/// <summary>Un usuario del manifiesto (SPEC-DEMO-001 §6.2).</summary>
public sealed record UsuarioDelManifiesto(string NombreAcceso, string Rol, bool Activo);

/// <summary>Lo que el preparador usa del manifiesto (SPEC-DEMO-001 §6.2): organización, sucursal y usuarios. El manifiesto no lleva secretos.</summary>
public sealed record ManifiestoDeLaDemo(string Organizacion, string CodigoDeSucursal, string NombreDeSucursal, IReadOnlyList<UsuarioDelManifiesto> Usuarios)
{
    public const int Formato = 1;

    /// <summary>Lee el manifiesto; devuelve el error de uso o nulo.</summary>
    public static (ManifiestoDeLaDemo? Manifiesto, string? Error) Leer(string archivo)
    {
        ArgumentNullException.ThrowIfNull(archivo);
        if (!File.Exists(archivo))
        {
            return (null, "No existe el manifiesto: " + archivo);
        }

        try
        {
            using var documento = JsonDocument.Parse(File.ReadAllBytes(archivo));
            var raiz = documento.RootElement;
            if (!raiz.TryGetProperty("formato", out var formato) || formato.ValueKind != JsonValueKind.Number || formato.GetInt32() != Formato)
            {
                return (null, $"El manifiesto no es del formato {Formato}.");
            }

            var organizacion = Texto(raiz, "organizacion", "nombre");
            var codigo = Texto(raiz, "sucursal", "codigo");
            var sucursal = Texto(raiz, "sucursal", "nombre");
            if (organizacion is null || codigo is null || sucursal is null)
            {
                return (null, "Al manifiesto le falta organizacion.nombre, sucursal.codigo o sucursal.nombre.");
            }

            if (!raiz.TryGetProperty("usuarios", out var lista) || lista.ValueKind != JsonValueKind.Array)
            {
                return (null, "Al manifiesto le falta la lista de usuarios.");
            }

            var usuarios = new List<UsuarioDelManifiesto>();
            foreach (var fila in lista.EnumerateArray())
            {
                var nombre = fila.TryGetProperty("nombreAcceso", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                var rol = fila.TryGetProperty("rol", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
                if (string.IsNullOrWhiteSpace(nombre) || rol is null || !fila.TryGetProperty("activo", out var a) || a.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return (null, "Un usuario del manifiesto no tiene nombreAcceso, rol o activo.");
                }

                if (usuarios.Exists(u => string.Equals(u.NombreAcceso, nombre, StringComparison.OrdinalIgnoreCase)))
                {
                    return (null, "El manifiesto repite el usuario " + nombre + ".");
                }

                usuarios.Add(new UsuarioDelManifiesto(nombre, rol, a.GetBoolean()));
            }

            return usuarios.Exists(u => u.Activo)
                ? (new ManifiestoDeLaDemo(organizacion, codigo, sucursal, usuarios), null)
                : (null, "El manifiesto no tiene usuarios activos.");
        }
        catch (JsonException)
        {
            return (null, "El manifiesto no es JSON válido.");
        }
    }

    private static string? Texto(JsonElement raiz, string objeto, string campo) =>
        raiz.TryGetProperty(objeto, out var o) && o.ValueKind == JsonValueKind.Object && o.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()
            : null;
}
