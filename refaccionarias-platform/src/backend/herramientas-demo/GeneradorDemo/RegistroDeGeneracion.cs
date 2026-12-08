using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Lo que el generador sabe que es secreto (contraseñas, tokens, códigos, llaves privadas) y no debe aparecer jamás en el registro ni en la salida
/// (SPEC-DEMO-001 R5). Solo vive en memoria.
/// </summary>
public sealed class Secretos
{
    private readonly HashSet<string> _valores = new(StringComparer.Ordinal);

    public string Agregar(string valor)
    {
        ArgumentException.ThrowIfNullOrEmpty(valor);
        lock (_valores)
        {
            _valores.Add(valor);
        }

        return valor;
    }

    public bool Contiene(string texto)
    {
        lock (_valores)
        {
            return _valores.Any(v => texto.Contains(v, StringComparison.Ordinal));
        }
    }

    public string[] Todos()
    {
        lock (_valores)
        {
            return [.. _valores];
        }
    }
}

/// <summary>
/// <c>generacion.log</c>: un JSON por línea con paso, ruta, estado y duración, sin cuerpos (SPEC-DEMO-001 §6.1). Además de no escribir cuerpos,
/// comprueba cada línea contra los secretos conocidos y se niega a escribir una que los contenga.
/// </summary>
public sealed class RegistroDeGeneracion : IDisposable
{
    private readonly StreamWriter _escritor;
    private readonly Secretos _secretos;
    private readonly object _candado = new();

    public RegistroDeGeneracion(string archivo, Secretos secretos)
    {
        _secretos = secretos;
        _escritor = new StreamWriter(archivo, append: false) { AutoFlush = true };
    }

    public void Escribir(string paso, string ruta, string estado, long milisegundos, string? detalle = null)
    {
        var linea = JsonSerializer.Serialize(new { paso, ruta, estado, ms = milisegundos, detalle });
        if (_secretos.Contiene(linea))
        {
            throw new InvalidOperationException("Una línea del registro contenía un secreto (R5); no se escribió.");
        }

        lock (_candado)
        {
            _escritor.WriteLine(linea);
        }
    }

    public void Dispose() => _escritor.Dispose();
}
