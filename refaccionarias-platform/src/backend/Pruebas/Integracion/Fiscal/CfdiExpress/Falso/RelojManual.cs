using Plataforma.Compartido;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;

/// <summary>Reloj de las pruebas del falso del proveedor: nunca espera de verdad, solo avanza cuando la prueba lo ordena.</summary>
public sealed class RelojManual(DateTimeOffset inicio) : IReloj
{
    private long _ticks = inicio.UtcTicks;

    public DateTimeOffset Ahora => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public void Avanzar(TimeSpan lapso) => Interlocked.Add(ref _ticks, lapso.Ticks);
}
