using System.Collections.Concurrent;
using System.Security.Cryptography;
using Plataforma.Compartido;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>
/// <see cref="IEntregaUnica"/> en la memoria del proceso: nada va a disco, a la base ni al registro. Un archivo sale de la memoria al
/// descargarse, o al vencer aunque nadie lo pida (lo borra su temporizador). Un reinicio del servidor también lo pierde: se pide otro código.
/// </summary>
public sealed class EntregaUnicaEnMemoria(IReloj reloj) : IEntregaUnica, IDisposable
{
    private sealed record Deposito(ArchivoDeEntrega Archivo, DateTimeOffset VenceEn);

    private readonly ConcurrentDictionary<string, Deposito> _depositos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Timer> _temporizadores = new(StringComparer.Ordinal);

    public string Depositar(ArchivoDeEntrega archivo)
    {
        ArgumentNullException.ThrowIfNull(archivo);
        var ficha = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _depositos[ficha] = new Deposito(archivo, reloj.Ahora + IEntregaUnica.Vigencia);
        _temporizadores[ficha] = new Timer(_ => Olvidar(ficha), null, IEntregaUnica.Vigencia, Timeout.InfiniteTimeSpan);
        return ficha;
    }

    public ArchivoDeEntrega? Retirar(string ficha)
    {
        ArgumentNullException.ThrowIfNull(ficha);

        // TryRemove es atómico: de dos descargas a la vez, solo una recibe el archivo.
        if (!_depositos.TryRemove(ficha, out var deposito))
        {
            return null;
        }

        QuitarTemporizador(ficha);
        if (deposito.VenceEn > reloj.Ahora)
        {
            return deposito.Archivo;
        }

        CryptographicOperations.ZeroMemory(deposito.Archivo.Bytes);
        return null;
    }

    public void Dispose()
    {
        foreach (var ficha in _depositos.Keys)
        {
            Olvidar(ficha);
        }
    }

    private void Olvidar(string ficha)
    {
        if (_depositos.TryRemove(ficha, out var deposito))
        {
            CryptographicOperations.ZeroMemory(deposito.Archivo.Bytes);
        }

        QuitarTemporizador(ficha);
    }

    private void QuitarTemporizador(string ficha)
    {
        if (_temporizadores.TryRemove(ficha, out var temporizador))
        {
            temporizador.Dispose();
        }
    }
}
