using System.IO.Compression;
using System.Text;
using Plataforma.Automotriz.Dominio;
using Plataforma.Compartido;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>Límites del paquete (DEC-156): parámetros de <c>Automotriz:Paquete</c>; los valores por omisión protegen de un archivo hostil.</summary>
public sealed class LimitesDePaquete
{
    public int BytesComprimidos { get; set; } = 10_000_000;

    public int BytesDescomprimidos { get; set; } = 30_000_000;

    /// <summary>Filas de todas las secciones juntas. Por encima, la carga es en segundo plano (parte 3 de IT-048).</summary>
    public int Filas { get; set; } = 5000;

    /// <summary>Tope de filas de un paquete que se carga en segundo plano (<c>Automotriz:Paquete:FilasEnSegundoPlano</c>): por encima de <see cref="Filas"/> y hasta este número.</summary>
    public int FilasEnSegundoPlano { get; set; } = 200_000;

    /// <summary>Filas que se aplican en una sola transacción en la carga de segundo plano (<c>Automotriz:Paquete:FilasPorLote</c>): acota el tiempo de cada bloqueo y la memoria de cada paso.</summary>
    public int FilasPorLote { get; set; } = 1000;

    public int LongitudDeCelda { get; set; } = 1000;

    public int Entradas { get; set; } = 20;
}

/// <summary>Una fila del CSV: su número en el archivo (el encabezado es la fila 1) y sus celdas. El índice de columnas es uno por sección, compartido por todas sus filas.</summary>
public sealed record FilaDePaquete(int Numero, IReadOnlyDictionary<string, int> Indice, string[] Celdas)
{
    public string Valor(string columna) => Indice.TryGetValue(columna, out var i) && i < Celdas.Length ? Celdas[i].Trim() : string.Empty;
}

public sealed record SeccionDePaquete(string Nombre, IReadOnlyList<string> Columnas, IReadOnlyList<FilaDePaquete> Filas);

/// <summary>
/// Lee el ZIP del paquete: un CSV por sección, UTF-8, con encabezado (DEC-156). Se defiende del archivo hostil: nombres con ruta, secciones desconocidas o
/// repetidas, demasiadas entradas, tamaño descomprimido real (no el declarado) y celdas enormes. No toca la base.
/// </summary>
public static class LectorDePaquete
{
    public const string Marcas = "marcas";
    public const string Modelos = "modelos";
    public const string Configuraciones = "configuraciones";
    public const string TiposParte = "tiposParte";
    public const string Partes = "partes";
    public const string Aplicaciones = "aplicaciones";
    public const string ReferenciasCruzadas = "referenciasCruzadas";
    public const string Sinonimos = "sinonimos";
    public const string Vinculos = "vinculos";
    public const string NumerosAlternos = "numerosAlternos";

    /// <summary>Secciones admitidas y sus columnas (las obligatorias y, después, las opcionales).</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Obligatorias, string[] Opcionales)> Secciones = new Dictionary<string, (string[], string[])>
    {
        [Marcas] = (["clave", "nombre"], []),
        [Modelos] = (["marca", "clave", "nombre"], []),
        [Configuraciones] = (["marca", "modelo", "anio"], ["motor", "region"]),
        [TiposParte] = (["clave", "nombre", "nivel"], ["padre", "dependeDeMotor"]),
        [Partes] = (["numero", "tipoParte"], ["marcaParte", "descripcion"]),
        [Aplicaciones] = (["numeroParte", "marca", "modelo", "anio", "posicion", "lado", "fuente"], ["marcaParte", "motor", "region", "nota"]),
        [ReferenciasCruzadas] = (["numeroOrigen", "numeroDestino", "tipo", "fuente"], ["nota"]),
        [Sinonimos] = (["termino"], ["tipoParte", "numeroParte", "marcaParte"]),
        [Vinculos] = (["codigoConcepto", "numeroParte", "tipoOpcion"], ["marcaParte"]),
        [NumerosAlternos] = (["codigoConcepto", "numero"], []),
    };

    private static readonly UTF8Encoding Utf8Estricto = new(false, true);

    public static Resultado<IReadOnlyList<SeccionDePaquete>> Leer(byte[] contenido, LimitesDePaquete limites, int? tope = null)
    {
        var maximoDeFilas = tope ?? limites.Filas;
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentNullException.ThrowIfNull(limites);
        if (contenido.Length == 0)
        {
            return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido("está vacío"));
        }

        if (contenido.Length > limites.BytesComprimidos)
        {
            return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoDemasiadoGrande($"pasa de {limites.BytesComprimidos} bytes"));
        }

        try
        {
            using var zip = new ZipArchive(new MemoryStream(contenido, false), ZipArchiveMode.Read, false, Utf8Estricto);
            if (zip.Entries.Count == 0 || zip.Entries.Count > limites.Entradas)
            {
                return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido($"debe traer de 1 a {limites.Entradas} archivos"));
            }

            var vistas = new HashSet<string>(StringComparer.Ordinal);
            var secciones = new List<SeccionDePaquete>();
            long descomprimido = 0;
            var filas = 0;
            foreach (var entrada in zip.Entries)
            {
                var nombre = entrada.FullName;
                if (!nombre.EndsWith(".csv", StringComparison.Ordinal) || nombre.IndexOfAny(['/', '\\', ':', '\0']) >= 0 || nombre.Contains("..", StringComparison.Ordinal))
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido("los nombres deben ser «<sección>.csv», sin rutas"));
                }

                var seccion = nombre[..^4];
                if (!Secciones.ContainsKey(seccion))
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido($"la sección «{seccion}» no se conoce"));
                }

                if (!vistas.Add(seccion))
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido($"la sección «{seccion}» viene repetida"));
                }

                var restante = limites.BytesDescomprimidos - descomprimido;
                var bytes = LeerAcotado(entrada, restante);
                if (bytes is null)
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoDemasiadoGrande($"descomprimido pasa de {limites.BytesDescomprimidos} bytes"));
                }

                descomprimido += bytes.Length;
                var texto = Utf8Estricto.GetString(bytes);
                if (texto.Length > 0 && texto[0] == '﻿')
                {
                    texto = texto[1..];
                }

                var (obligatorias, opcionales) = Secciones[seccion];
                var analizado = Csv(texto, limites.LongitudDeCelda, maximoDeFilas + 1, obligatorias.Length + opcionales.Length, out var error);
                if (analizado is null)
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(error!.Contains("celda", StringComparison.Ordinal)
                        ? ErroresAutomotriz.ArchivoDemasiadoGrande($"{seccion}: {error}")
                        : error.Contains("filas", StringComparison.Ordinal)
                            ? ErroresAutomotriz.ArchivoDemasiadoGrande($"un paquete admite hasta {maximoDeFilas} filas")
                        : ErroresAutomotriz.ArchivoNoValido($"{seccion}: {error}"));
                }

                if (analizado.Count == 0)
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido($"{seccion}: falta el encabezado"));
                }

                var encabezado = analizado[0].Select(c => c.Trim()).ToArray();
                var indice = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var columna in encabezado)
                {
                    if (!obligatorias.Contains(columna) && !opcionales.Contains(columna))
                    {
                        return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido($"{seccion}: la columna «{(columna.Length > 40 ? columna[..40] : columna)}» no se conoce"));
                    }

                    if (!indice.TryAdd(columna, indice.Count))
                    {
                        return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido($"{seccion}: la columna «{columna}» viene repetida"));
                    }
                }

                var datos = new List<FilaDePaquete>(analizado.Count - 1);
                for (var i = 1; i < analizado.Count; i++)
                {
                    var celdas = new string[encabezado.Length];
                    for (var c = 0; c < celdas.Length; c++)
                    {
                        celdas[c] = c < analizado[i].Count ? analizado[i][c] : string.Empty;
                    }

                    datos.Add(new FilaDePaquete(i + 1, indice, celdas));
                }

                filas += datos.Count;
                if (filas > maximoDeFilas)
                {
                    return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(
                        ErroresAutomotriz.ArchivoDemasiadoGrande($"un paquete admite hasta {maximoDeFilas} filas"));
                }

                secciones.Add(new SeccionDePaquete(seccion, encabezado, datos));
            }

            return Resultado.Correcto<IReadOnlyList<SeccionDePaquete>>(secciones);
        }
        catch (InvalidDataException)
        {
            return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido("no es un ZIP legible"));
        }
        catch (ArgumentException)
        {
            return Resultado.Fallo<IReadOnlyList<SeccionDePaquete>>(ErroresAutomotriz.ArchivoNoValido("un nombre o un CSV no está en UTF-8"));
        }
    }

    /// <summary>Lee la entrada contando los bytes reales; nulo si pasa del límite (la longitud que declara el ZIP no es de fiar).</summary>
    private static byte[]? LeerAcotado(ZipArchiveEntry entrada, long maximo)
    {
        if (entrada.Length > maximo)
        {
            return null;
        }

        using var flujo = entrada.Open();
        using var memoria = new MemoryStream((int)Math.Min(entrada.Length, maximo));
        var bufer = new byte[16384];
        int n;
        while ((n = flujo.Read(bufer, 0, bufer.Length)) > 0)
        {
            if (memoria.Length + n > maximo)
            {
                return null;
            }

            memoria.Write(bufer, 0, n);
        }

        return memoria.ToArray();
    }

    /// <summary>CSV con comillas dobles y coma; ignora las líneas en blanco. Nulo con el motivo si una celda es enorme o las comillas no cierran.</summary>
    internal static List<List<string>>? Csv(string texto, int maximoCelda, int maximoFilas, int maximoColumnas, out string? error)
    {
        error = null;
        var filas = new List<List<string>>();
        var fila = new List<string>();
        var celda = new StringBuilder();
        var entreComillas = false;
        var hayContenido = false;
        for (var i = 0; i < texto.Length; i++)
        {
            var ch = texto[i];
            if (celda.Length > maximoCelda)
            {
                error = $"una celda pasa de {maximoCelda} caracteres";
                return null;
            }

            if (entreComillas)
            {
                if (ch == '"')
                {
                    if (i + 1 < texto.Length && texto[i + 1] == '"')
                    {
                        celda.Append('"');
                        i++;
                    }
                    else
                    {
                        entreComillas = false;
                    }
                }
                else
                {
                    celda.Append(ch);
                }

                continue;
            }

            switch (ch)
            {
                case '"' when celda.Length == 0:
                    entreComillas = true;
                    hayContenido = true;
                    break;
                case ',':
                    if (fila.Count + 1 >= maximoColumnas)
                    {
                        error = $"una fila trae más de {maximoColumnas} columnas";
                        return null;
                    }

                    fila.Add(celda.ToString());
                    celda.Clear();
                    hayContenido = true;
                    break;
                case '\r':
                    break;
                case '\n':
                    if (!CerrarFila(filas, fila, celda, hayContenido, maximoFilas))
                    {
                        error = "tiene demasiadas filas";
                        return null;
                    }

                    fila = [];
                    hayContenido = false;
                    break;
                default:
                    celda.Append(ch);
                    hayContenido = true;
                    break;
            }
        }

        if (entreComillas)
        {
            error = "unas comillas no se cierran";
            return null;
        }

        if (!CerrarFila(filas, fila, celda, hayContenido, maximoFilas))
        {
            error = "tiene demasiadas filas";
            return null;
        }

        return filas;
    }

    private static bool CerrarFila(List<List<string>> filas, List<string> fila, StringBuilder celda, bool hayContenido, int maximo)
    {
        if (!hayContenido && celda.Length == 0 && fila.Count == 0)
        {
            return true;
        }

        fila.Add(celda.ToString());
        celda.Clear();
        filas.Add(fila);
        return filas.Count <= maximo;
    }
}
