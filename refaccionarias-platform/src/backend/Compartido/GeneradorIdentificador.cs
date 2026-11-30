namespace Plataforma.Compartido;

/// <summary>Genera identificadores globales de entidades (ADR-004).</summary>
public interface IGeneradorIdentificador
{
    Guid Nuevo();
}

/// <summary>
/// UUID versión 7 (RFC 9562): 48 bits de milisegundos Unix, versión, un contador de 12 bits
/// y 62 bits aleatorios. Dentro de un mismo proceso los valores son estrictamente crecientes
/// (en orden de bytes) aunque el reloj se detenga o retroceda; el contador sustituye a la
/// parte aleatoria alta. Es seguro con hilos concurrentes.
/// </summary>
public sealed class GeneradorIdentificador(IReloj reloj) : IGeneradorIdentificador
{
    private const int MaximoContador = 0xFFF;

    private readonly object _candado = new();
    private long _ultimoMilisegundo = -1;
    private int _contador;

    public Guid Nuevo()
    {
        long milisegundo;
        int contador;
        lock (_candado)
        {
            var ahora = reloj.Ahora.ToUnixTimeMilliseconds();
            if (ahora > _ultimoMilisegundo)
            {
                _ultimoMilisegundo = ahora;
                _contador = Random.Shared.Next(0, (MaximoContador + 1) / 2);
            }
            else if (_contador < MaximoContador)
            {
                _contador++;
            }
            else
            {
                // El contador se agotó dentro del mismo milisegundo, o el reloj retrocedió:
                // se avanza un milisegundo lógico para no repetir ni bajar.
                _ultimoMilisegundo++;
                _contador = 0;
            }

            milisegundo = _ultimoMilisegundo;
            contador = _contador;
        }

        Span<byte> bytes = stackalloc byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes[8..]);
        bytes[0] = (byte)(milisegundo >> 40);
        bytes[1] = (byte)(milisegundo >> 32);
        bytes[2] = (byte)(milisegundo >> 24);
        bytes[3] = (byte)(milisegundo >> 16);
        bytes[4] = (byte)(milisegundo >> 8);
        bytes[5] = (byte)milisegundo;
        bytes[6] = (byte)(0x70 | (contador >> 8));
        bytes[7] = (byte)contador;
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
