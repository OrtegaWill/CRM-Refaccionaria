using Plataforma.Compartido;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// El único reemplazo que el generador hace al servidor (SPEC-DEMO-001 R2): un reloj que el generador avanza y nunca retrocede (R3).
/// Los identificadores UUIDv7 y todas las fechas de negocio salen de aquí.
/// </summary>
public sealed class RelojDeGeneracion : IReloj
{
    private readonly object _candado = new();
    private DateTimeOffset _ahora;

    public RelojDeGeneracion(DateTimeOffset inicio) => _ahora = inicio;

    public DateTimeOffset Ahora
    {
        get
        {
            lock (_candado)
            {
                return _ahora;
            }
        }
    }

    /// <summary>Avanza el reloj; un valor negativo es un error de programación.</summary>
    public void Avanzar(TimeSpan lapso)
    {
        if (lapso < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lapso), "El reloj de generación no retrocede (R3).");
        }

        lock (_candado)
        {
            _ahora += lapso;
        }
    }

    /// <summary>Lleva el reloj a un instante posterior o igual al actual.</summary>
    public void IrA(DateTimeOffset instante)
    {
        lock (_candado)
        {
            if (instante < _ahora)
            {
                throw new ArgumentOutOfRangeException(nameof(instante), "El reloj de generación no retrocede (R3).");
            }

            _ahora = instante;
        }
    }
}
