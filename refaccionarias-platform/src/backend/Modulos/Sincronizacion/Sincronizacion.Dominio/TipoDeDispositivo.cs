namespace Plataforma.Sincronizacion.Dominio;

/// <summary>Un tipo de terminal (DEC-095). Dato de referencia de la plataforma: lo trae la migración y no se edita desde la API.</summary>
public sealed class TipoDeDispositivo
{
    /// <summary>Valor de la columna de módulo que significa todos los módulos (administración).</summary>
    public const string TodosLosModulos = "*";

    private TipoDeDispositivo()
    {
    }

    public Guid Id { get; private set; }

    public string Codigo { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public DateTimeOffset CreadoEn { get; private set; }

    public int Version { get; private set; } = 1;
}

/// <summary>Un módulo que admite un tipo de terminal.</summary>
public sealed class ModuloDeTipo
{
    private ModuloDeTipo()
    {
    }

    public Guid Id { get; private set; }

    public Guid TipoId { get; private set; }

    public string Modulo { get; private set; } = string.Empty;

    public DateTimeOffset CreadoEn { get; private set; }

    public int Version { get; private set; } = 1;
}

/// <summary>Un intento fallido de activar una PC desde un origen (dirección de red) con un código. Sirve para el límite de intentos (DEC-094, DEC-112).</summary>
public sealed class IntentoDeActivacion
{
    private IntentoDeActivacion()
    {
    }

    public Guid Id { get; private set; }

    public string Origen { get; private set; } = string.Empty;

    /// <summary>Resumen del código intentado; nulo si no tenía forma de código.</summary>
    public byte[]? ResumenCodigo { get; private set; }

    public DateTimeOffset OcurridoEn { get; private set; }

    public static IntentoDeActivacion Crear(Guid id, string origen, byte[]? resumenCodigo, DateTimeOffset ahora) =>
        new() { Id = id, Origen = origen, ResumenCodigo = resumenCodigo, OcurridoEn = ahora };
}
