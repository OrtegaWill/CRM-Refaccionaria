using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Una fila de datos del archivo: <c>Numero</c> es el renglón de la hoja (el encabezado es el 1).</summary>
internal sealed class FilaDeArchivo(int numero, IReadOnlyDictionary<string, int> columnas, IReadOnlyList<string> celdas)
{
    public int Numero => numero;

    /// <summary>Hay contenido más allá de la última columna del encabezado.</summary>
    public bool SobranCeldas => celdas.Skip(columnas.Count).Any(c => !string.IsNullOrWhiteSpace(c));

    /// <summary>El valor recortado, o nulo si la columna no viene o la celda está vacía.</summary>
    public string? this[string columna] =>
        columnas.TryGetValue(columna, out var i) && i < celdas.Count && !string.IsNullOrWhiteSpace(celdas[i]) ? celdas[i].Trim() : null;
}

internal sealed record ArchivoPreparado(string Nombre, IReadOnlyList<FilaDeArchivo> Filas);

/// <summary>
/// La plantilla CSV propia de la importación de terceros (SPEC-TER-001 §14.4; copia del lector de CAT, que TER no puede referenciar): UTF-8 con o sin
/// BOM o Windows-1252, separador coma o punto y coma según el encabezado y comillas según RFC 4180.
/// </summary>
public static class LectorDePlantillaDeTerceros
{
    public const int FilasMaximas = 50_000;
    public const int BytesMaximos = 5 * 1024 * 1024;

    public const string MensajeDeExcel = "Excel directo no se lee: abra el archivo en Excel y guárdelo como «CSV (delimitado por comas)», luego súbalo.";

    public static IReadOnlyList<string> Columnas { get; } =
    [
        "clave_externa", "nombre", "tipo_persona", "nombre_comercial", "identificador_fiscal", "roles", "clasificacion",
        "contacto_nombre", "contacto_puesto", "telefono", "telefono_alterno", "correo",
        "direccion_tipo", "calle", "numero_exterior", "numero_interior", "colonia", "municipio", "estado", "codigo_postal", "pais", "referencias",
        "lista_precio", "descuento_porcentaje", "descuento_tope", "descuento_desde", "descuento_hasta",
        "condiciones_pago", "plazo_entrega_dias", "moneda",
    ];

    internal static IReadOnlyList<string> ColumnasDeCondiciones { get; } =
        ["lista_precio", "descuento_porcentaje", "descuento_tope", "descuento_desde", "descuento_hasta", "condiciones_pago", "plazo_entrega_dias", "moneda"];

    private static readonly string[] Obligatorias = ["clave_externa", "nombre", "roles"];

    /// <summary>Solo los encabezados, en UTF-8 con marca BOM para que Excel respete los acentos.</summary>
    public static byte[] Plantilla() => [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes(string.Join(',', Columnas) + "\r\n")];

    public static string Huella(byte[] contenido) => Convert.ToHexStringLower(SHA256.HashData(contenido));

    /// <summary>Un archivo UTF-8 válido nunca se lee como Windows-1252.</summary>
    internal static string Decodificar(byte[] contenido)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(contenido);
        }
        catch (ArgumentException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(contenido);
        }
    }

    /// <summary>Todos los renglones, también los vacíos, para que el número de renglón sea el de la hoja.</summary>
    internal static List<List<string>> Leer(string texto)
    {
        if (texto.Length > 0 && texto[0] == '﻿')
        {
            texto = texto[1..];
        }

        var primeraLinea = texto.Split('\n', 2)[0];
        var separador = primeraLinea.Count(c => c == ';') > primeraLinea.Count(c => c == ',') ? ';' : ',';
        var filas = new List<List<string>>();
        var fila = new List<string>();
        var celda = new StringBuilder();
        var entreComillas = false;
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    _ = celda.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreComillas = false;
                }
                else
                {
                    _ = celda.Append(c);
                }
            }
            else if (c == '"')
            {
                entreComillas = true;
            }
            else if (c == separador)
            {
                fila.Add(celda.ToString());
                _ = celda.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                {
                    i++;
                }

                fila.Add(celda.ToString());
                _ = celda.Clear();
                filas.Add(fila);
                fila = [];
            }
            else
            {
                _ = celda.Append(c);
            }
        }

        if (celda.Length > 0 || fila.Count > 0)
        {
            fila.Add(celda.ToString());
            filas.Add(fila);
        }

        return filas;
    }

    /// <summary>Las comprobaciones del archivo completo (§14.6 punto 1): si falla una, se rechaza sin registrar filas.</summary>
    internal static Resultado<ArchivoPreparado> Preparar(string? nombreArchivo, byte[]? contenido)
    {
        static Resultado<ArchivoPreparado> NoValido(string mensaje) => Resultado.Fallo<ArchivoPreparado>(ErroresTerceros.ImportacionArchivoNoValido(mensaje));
        if (contenido is null || contenido.Length == 0)
        {
            return NoValido("El archivo está vacío.");
        }

        if (contenido.Length > BytesMaximos)
        {
            return Resultado.Fallo<ArchivoPreparado>(ErroresTerceros.ImportacionArchivoGrande(FilasMaximas));
        }

        var nombre = Path.GetFileName(nombreArchivo ?? string.Empty);
        nombre = string.IsNullOrWhiteSpace(nombre) ? "importacion.csv" : (nombre.Length > 255 ? nombre[^255..] : nombre);
        // Un .xlsx (o cualquier archivo comprimido, que empieza con «PK») no se lee: se pide guardarlo como CSV.
        if (nombre.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || nombre.EndsWith(".xls", StringComparison.OrdinalIgnoreCase)
            || (contenido.Length >= 4 && contenido[0] == (byte)'P' && contenido[1] == (byte)'K' && contenido[2] == 3 && contenido[3] == 4))
        {
            return NoValido(MensajeDeExcel);
        }

        if (!nombre.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return NoValido("Solo se admite la plantilla CSV (se abre y se guarda desde Excel).");
        }

        var renglones = Leer(Decodificar(contenido));
        if (renglones.Count == 0 || renglones[0].All(string.IsNullOrWhiteSpace))
        {
            return NoValido("El archivo no trae encabezado.");
        }

        var encabezado = renglones[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
        // Excel puede dejar columnas vacías al final del encabezado.
        while (encabezado.Count > 0 && encabezado[^1].Length == 0)
        {
            encabezado.RemoveAt(encabezado.Count - 1);
        }

        if (Obligatorias.FirstOrDefault(o => !encabezado.Contains(o)) is { } falta)
        {
            return NoValido($"Falta la columna «{falta}».");
        }

        if (encabezado.Any(c => !Columnas.Contains(c)))
        {
            return NoValido("Hay una columna desconocida: descargue la plantilla. Columnas: " + string.Join(", ", Columnas) + ".");
        }

        if (encabezado.Distinct().Count() != encabezado.Count)
        {
            return NoValido("Hay una columna repetida.");
        }

        var indices = encabezado.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i, StringComparer.Ordinal);
        var filas = new List<FilaDeArchivo>();
        for (var i = 1; i < renglones.Count; i++)
        {
            if (renglones[i].Any(c => !string.IsNullOrWhiteSpace(c)))
            {
                filas.Add(new FilaDeArchivo(i + 1, indices, renglones[i]));
            }
        }

        if (filas.Count == 0)
        {
            return NoValido("El archivo no trae filas de datos.");
        }

        return filas.Count > FilasMaximas
            ? Resultado.Fallo<ArchivoPreparado>(ErroresTerceros.ImportacionArchivoGrande(FilasMaximas))
            : Resultado.Correcto(new ArchivoPreparado(nombre, filas));
    }
}
