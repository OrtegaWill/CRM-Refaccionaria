namespace Plataforma.Core.Dominio;

/// <summary>
/// Columnas comunes de las tablas de CORE (modelo-logico §1): identidad, origen y cambio. Cada cambio incrementa
/// <see cref="Version"/> y guarda quién y cuándo, para la concurrencia optimista (modelo-fisico §7).
/// </summary>
public abstract class EntidadDeCore
{
    public Guid Id { get; protected set; }

    public DateTimeOffset CreadoEn { get; protected set; }

    public Guid? CreadoPor { get; protected set; }

    public Guid? DispositivoId { get; protected set; }

    public DateTimeOffset? ActualizadoEn { get; protected set; }

    public Guid? ActualizadoPor { get; protected set; }

    public int Version { get; protected set; } = 1;

    protected void MarcarCreada(Guid id, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(origen);
        Id = id;
        CreadoEn = ahora;
        CreadoPor = origen.UsuarioId;
        DispositivoId = origen.DispositivoId;
        Version = 1;
    }

    protected void MarcarCambiada(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(origen);
        ActualizadoEn = ahora;
        ActualizadoPor = origen.UsuarioId;
        Version++;
    }
}
