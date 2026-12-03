using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// Los contextos de datos que la aplicación registró. Sirve para dejarlos limpios antes de repetir una operación: lo que un intento revertido dejó en memoria
/// (entidades leídas, agregadas o cambiadas) no debe llegar al siguiente.
/// </summary>
public sealed class ContextosDeDatos(IServiceCollection servicios)
{
    private readonly Lazy<Type[]> _tipos = new(() => [.. servicios.Select(s => s.ServiceType).Where(t => typeof(DbContext).IsAssignableFrom(t)).Distinct()]);

    public void Limpiar(IServiceProvider alcance)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        foreach (var tipo in _tipos.Value)
        {
            (alcance.GetService(tipo) as DbContext)?.ChangeTracker.Clear();
        }
    }
}

/// <summary>
/// El único reintento de la plataforma: repite la operación completa ante un bloqueo mutuo o una espera agotada de MySQL (1213 y 1205; SPEC-SYN-002 §13.1, punto 4;
/// DEC-139) o cuando otra petición ganó esa misma operación (<see cref="OperacionGanadaPorOtraException"/>). Lo usan el filtro de idempotencia del anfitrión y los módulos donde son dueños de su transacción. Reglas:
/// <list type="bullet">
/// <item>Solo reintenta el dueño externo de la transacción. Quien corre dentro de la transacción de otro deja subir el error: su dueño es el único que puede repetirlo todo.</item>
/// <item>Cada intento corre entero, desde cero, en una transacción nueva: la anterior ya se revirtió completa, así que ningún efecto se repite. Antes de repetir, la
/// operación limpia lo que el intento dejó en memoria (<see cref="IConexionOperacion.PrepararReintento"/>): los contextos de datos y la autorización anotada para la
/// bitácora. Lo que el intento acumuló para el final (los eventos) lo suelta la propia operación al revertirse.</item>
/// <item>Hay un tope de intentos y una espera corta y creciente entre ellos. Agotado el tope, el error sube y quien llama responde «reintentable».</item>
/// <item>Quien llama puede vetar la repetición (una petición que ya empezó a escribir su respuesta no se repite).</item>
/// </list>
/// </summary>
public static class ReintentoDeOperacion
{
    /// <summary>Intentos en total, contando el primero.</summary>
    public const int Intentos = 3;

    public const string NombreDelMedidor = "Plataforma.Operaciones";

    /// <summary>Cuenta cada repetición de una operación; la etiqueta <c>operacion</c> dice cuál.</summary>
    public const string ContadorDeReintentos = "plataforma.operacion.reintentos";

    /// <summary>Cuenta las operaciones que agotaron sus intentos.</summary>
    public const string ContadorDeAgotadas = "plataforma.operacion.reintentos_agotados";

    private static readonly Meter Medidor = new(NombreDelMedidor);
    private static readonly Counter<long> Reintentos = Medidor.CreateCounter<long>(ContadorDeReintentos);
    private static readonly Counter<long> Agotadas = Medidor.CreateCounter<long>(ContadorDeAgotadas);

    /// <param name="operacion">La operación del alcance.</param>
    /// <param name="nombre">Nombre de la operación para las medidas (la ruta, el módulo, la tarea).</param>
    /// <param name="intento">La operación completa; recibe el número de intento, desde 1. Debe abrir su transacción con <see cref="IConexionOperacion.EjecutarAsync{TResultado}"/>.</param>
    /// <param name="puedeRepetirse">Si devuelve falso, el error sube sin repetir.</param>
    /// <param name="cancelacion">Cancela la operación y la espera entre intentos.</param>
    public static async Task<T> EjecutarAsync<T>(
        IConexionOperacion operacion, string nombre, Func<int, CancellationToken, Task<T>> intento, Func<bool>? puedeRepetirse, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        ArgumentNullException.ThrowIfNull(intento);
        if (operacion.Transaccion is not null)
        {
            return await intento(1, cancelacion);
        }

        var etiqueta = new KeyValuePair<string, object?>("operacion", nombre);
        for (var numero = 1; ; numero++)
        {
            try
            {
                return await intento(numero, cancelacion);
            }
            catch (Exception ex) when (ErroresDeBloqueo.Es(ex) || OperacionGanadaPorOtraException.Es(ex))
            {
                if (numero >= Intentos || puedeRepetirse?.Invoke() == false)
                {
                    Agotadas.Add(1, etiqueta);
                    throw;
                }
            }

            Reintentos.Add(1, etiqueta);
            operacion.PrepararReintento();
            await Task.Delay(TimeSpan.FromMilliseconds((50 * numero) + Random.Shared.Next(0, 50)), cancelacion);
        }
    }
}
