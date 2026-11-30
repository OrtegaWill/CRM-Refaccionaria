namespace Plataforma.Compartido;

/// <summary>Fuente de la hora. El servidor fija las fechas; las pruebas la sustituyen.</summary>
public interface IReloj
{
    DateTimeOffset Ahora { get; }
}

/// <summary>Reloj real, en hora universal.</summary>
public sealed class RelojSistema : IReloj
{
    public DateTimeOffset Ahora => DateTimeOffset.UtcNow;
}
