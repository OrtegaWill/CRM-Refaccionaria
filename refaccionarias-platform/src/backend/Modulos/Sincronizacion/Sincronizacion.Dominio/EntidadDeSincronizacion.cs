namespace Plataforma.Sincronizacion.Dominio;

/// <summary>
/// Columnas comunes de las tablas editables de SYN (modelo-logico §1): identidad, origen y cambio. Cada cambio incrementa
/// <see cref="Version"/> para la concurrencia optimista (modelo-fisico §7). <see cref="DispositivoOrigenId"/> es la PC desde la que
/// se hizo el cambio (columna <c>dispositivo_id</c>), nula si lo hizo un comando del servidor.
/// </summary>
public abstract class EntidadDeSincronizacion
{
    public Guid Id { get; protected set; }

    public DateTimeOffset CreadoEn { get; protected set; }

    public Guid? CreadoPor { get; protected set; }

    public Guid? DispositivoOrigenId { get; protected set; }

    public DateTimeOffset? ActualizadoEn { get; protected set; }

    public Guid? ActualizadoPor { get; protected set; }

    public int Version { get; protected set; } = 1;

    protected void MarcarCreada(Guid id, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(origen);
        Id = id;
        CreadoEn = ahora;
        CreadoPor = origen.UsuarioId;
        DispositivoOrigenId = origen.DispositivoId;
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

/// <summary>Quién actúa y desde qué PC. Un comando del servidor actúa sin usuario ni PC (<see cref="Servidor"/>).</summary>
public sealed record OrigenDelCambio(Guid? UsuarioId, Guid? DispositivoId)
{
    public static OrigenDelCambio Servidor { get; } = new(null, null);
}
