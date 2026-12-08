using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// El volumen de los datos maestros (SPEC-DEMO-001 §4). La «propuesta» es la de la especificación; el volumen definitivo es la decisión DEMO-D1
/// y puede venir en un archivo JSON con las mismas propiedades.
/// </summary>
public sealed record Volumen
{
    public int Productos { get; init; } = 600;

    public int Categorias { get; init; } = 12;

    public int Marcas { get; init; } = 15;

    public int Proveedores { get; init; } = 8;

    public int Clientes { get; init; } = 40;

    public int ClientesConCredito { get; init; } = 8;

    public int ClientesInactivos { get; init; } = 3;

    public int ProductosAgotados { get; init; } = 16;

    public int ProductosBajoMinimo { get; init; } = 32;

    public int ProductosInactivos { get; init; } = 12;

    public int ProductosDeAltoValor { get; init; } = 10;

    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static Volumen Propuesta { get; } = new();

    public static Volumen Leer(string volumen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(volumen);
        return volumen == "propuesta" ? Propuesta : JsonSerializer.Deserialize<Volumen>(File.ReadAllText(volumen), Opciones) ?? Propuesta;
    }
}
