using System.Diagnostics;

namespace Plataforma.Core.Aplicacion.Licencias;

/// <summary>
/// Opciones de las licencias (<c>Plataforma:Licencias</c>, SPEC-SYN-004 §7 y §9.3; IT-599, D1 y D6). Los umbrales llevan los valores de prueba de la
/// especificación y son técnicos, no comerciales. Las llaves raíz públicas (SPKI base64) no están en el código ni en el repositorio (N7): sin ellas,
/// ninguna licencia verifica y la instalación responde 422.
/// </summary>
public sealed class OpcionesDeLicencia
{
    public const string Seccion = "Plataforma:Licencias";

    /// <summary>Llaves raíz públicas: la principal y la de reserva.</summary>
    public IList<string> RaicesPublicas { get; } = [];

    /// <summary>Cuánto puede ir el reloj por debajo de la mayor hora vista sin avisar (§9.3; valor de prueba: 24 horas).</summary>
    public int ToleranciaDeAtrasoHoras { get; set; } = 24;

    /// <summary>Días que se suman a los operados para creer un salto hacia adelante (§9.3; valor de prueba: 7).</summary>
    public int MargenDeSaltoDias { get; set; } = 7;

    /// <summary>Desde cuántos días antes de <c>hasta</c> se avisa (§7; valor de prueba: 15).</summary>
    public int DiasDeAviso { get; set; } = 15;

    /// <summary>Minutos tras arrancar antes de la primera lectura periódica del reloj.</summary>
    public int MinutosAntesDeLaPrimeraLectura { get; set; } = 5;

    /// <summary>Minutos entre una lectura periódica del reloj y la siguiente.</summary>
    public int MinutosEntreLecturas { get; set; } = 60;
}

/// <summary>Un contador que no depende del reloj del equipo (IT-599, D3): lo que lleva encendido este proceso, y un identificador de este arranque.</summary>
public interface IRelojMonotonico
{
    /// <summary>Distinto en cada arranque del servidor: si cambia, el tiempo entre lecturas no se puede medir y no se suma.</summary>
    Guid Arranque { get; }

    TimeSpan Transcurrido { get; }
}

/// <summary>El contador del proceso (<see cref="Stopwatch"/>), que no se mueve si alguien cambia el reloj.</summary>
public sealed class RelojMonotonicoDelProceso : IRelojMonotonico
{
    private readonly long _inicio = Stopwatch.GetTimestamp();

    public Guid Arranque { get; } = Guid.NewGuid();

    public TimeSpan Transcurrido => Stopwatch.GetElapsedTime(_inicio);
}
