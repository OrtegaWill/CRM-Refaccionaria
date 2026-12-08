using System.Text;

namespace Plataforma.Herramientas.AsignacionFiscal;

/// <summary>Uso incorrecto o archivo ilegible: termina con código 2 y un mensaje sin datos del archivo.</summary>
public sealed class UsoIncorrectoException : Exception
{
    public UsoIncorrectoException(string mensaje) : base(mensaje) { }
}

/// <summary>Tabla leída de un CSV: encabezado normalizado (minúsculas, sin espacios) y filas.</summary>
public sealed class TablaCsv
{
    private readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);

    public TablaCsv(IReadOnlyList<string> encabezado, IReadOnlyList<IReadOnlyList<string>> filas)
    {
        Encabezado = encabezado;
        Filas = filas;
        for (var i = 0; i < encabezado.Count; i++)
        {
            _indices.TryAdd(encabezado[i], i);
        }
    }

    public IReadOnlyList<string> Encabezado { get; }

    public IReadOnlyList<IReadOnlyList<string>> Filas { get; }

    public bool Tiene(string columna) => _indices.ContainsKey(columna);

    /// <summary>Valor recortado de la columna, o cadena vacía si la columna o la celda no existen.</summary>
    public string Valor(IReadOnlyList<string> fila, string columna) =>
        _indices.TryGetValue(columna, out var i) && i < fila.Count ? fila[i].Trim() : string.Empty;
}

public static class LectorCsv
{
    public static TablaCsv Leer(string texto)
    {
        var filas = Analizar(texto);
        if (filas.Count == 0)
        {
            throw new UsoIncorrectoException("El archivo CSV no tiene encabezado.");
        }

        var encabezado = filas[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
        return new TablaCsv(encabezado, filas.Skip(1).Select(f => (IReadOnlyList<string>)f).ToList());
    }

    public static TablaCsv LeerArchivo(string ruta, string nombre)
    {
        if (!File.Exists(ruta))
        {
            throw new UsoIncorrectoException($"No existe el archivo de {nombre}.");
        }

        try
        {
            return Leer(File.ReadAllText(ruta, new UTF8Encoding(false)));
        }
        catch (UsoIncorrectoException e)
        {
            throw new UsoIncorrectoException($"{nombre}: {e.Message}");
        }
        catch (IOException)
        {
            throw new UsoIncorrectoException($"No se pudo leer el archivo de {nombre}.");
        }
        catch (UnauthorizedAccessException)
        {
            throw new UsoIncorrectoException($"No se pudo leer el archivo de {nombre}.");
        }
    }

    /// <summary>RFC 4180: comillas, comas y saltos de línea dentro de comillas; BOM inicial; filas vacías se omiten.</summary>
    private static List<List<string>> Analizar(string texto)
    {
        var filas = new List<List<string>>();
        var fila = new List<string>();
        var campo = new StringBuilder();
        var entreComillas = false;
        var hayContenido = false;
        var inicio = texto.Length > 0 && texto[0] == '﻿' ? 1 : 0;

        void CerrarCampo()
        {
            fila.Add(campo.ToString());
            campo.Clear();
        }

        void CerrarFila()
        {
            CerrarCampo();
            if (hayContenido || fila.Any(c => c.Length > 0))
            {
                filas.Add(fila);
            }

            fila = [];
            hayContenido = false;
        }

        for (var i = inicio; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    campo.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreComillas = false;
                }
                else
                {
                    campo.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    entreComillas = true;
                    hayContenido = true;
                    break;
                case ',':
                    CerrarCampo();
                    break;
                case '\r':
                    break;
                case '\n':
                    CerrarFila();
                    break;
                default:
                    campo.Append(c);
                    break;
            }
        }

        if (entreComillas)
        {
            throw new UsoIncorrectoException("Comillas sin cerrar.");
        }

        if (campo.Length > 0 || fila.Count > 0 || hayContenido)
        {
            CerrarFila();
        }

        return filas;
    }
}

public static class EscritorCsv
{
    public static string Escribir(IReadOnlyList<string> encabezado, IEnumerable<IReadOnlyList<string>> filas)
    {
        var sb = new StringBuilder();
        Linea(sb, encabezado);
        foreach (var f in filas)
        {
            Linea(sb, f);
        }

        return sb.ToString();
    }

    /// <summary>Escribe el archivo como UTF-8; con BOM si el destino se abre en Excel (la hoja del contador).</summary>
    public static void EscribirArchivo(string ruta, string contenido, bool conBom) =>
        File.WriteAllText(ruta, contenido, new UTF8Encoding(conBom));

    private static void Linea(StringBuilder sb, IReadOnlyList<string> campos)
    {
        for (var i = 0; i < campos.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(Campo(campos[i]));
        }

        sb.Append('\n');
    }

    private static string Campo(string valor)
    {
        var requiere = valor.Length > 0 && (valor.Contains(',', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal)
            || valor.Contains('\n', StringComparison.Ordinal) || valor.Contains('\r', StringComparison.Ordinal) || char.IsWhiteSpace(valor[0])
            || char.IsWhiteSpace(valor[^1]));
        return requiere ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : valor;
    }
}
