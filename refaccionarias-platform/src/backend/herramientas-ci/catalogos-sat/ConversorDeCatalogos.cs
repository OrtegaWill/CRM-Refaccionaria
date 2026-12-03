using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ExcelDataReader;

namespace Plataforma.Herramientas.CatalogosSat;

/// <summary>El archivo no tiene el diseño esperado: se detiene y se dice dónde. Nunca se adivina ni se completa un dato.</summary>
public sealed class CatalogoNoConvertibleException : Exception
{
    public CatalogoNoConvertibleException()
    {
    }

    public CatalogoNoConvertibleException(string message)
        : base(message)
    {
    }

    public CatalogoNoConvertibleException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Convierte el catálogo oficial del SAT (<c>.xls</c>) en el ZIP que carga el servidor con <c>cargar-catalogos-fiscales</c> (SPEC-FIS-001 §6.1 punto 15, DEC-176): <c>manifiesto.json</c>
/// y un CSV UTF-8 por catálogo. El archivo se lee solo como datos. El diseño de cada hoja (título, tabla de versión, encabezado en la primera columna y, a veces, un segundo renglón de
/// encabezado) se tomó del archivo publicado; las columnas se buscan por el texto del encabezado, no por su posición.
/// </summary>
public static class ConversorDeCatalogos
{
    /// <summary>El catálogo de tasas no trae columna de clave: sus renglones se numeran en el orden del archivo y su contenido va en la descripción y en los atributos.</summary>
    private const string TasaOCuota = "c_TasaOCuota";

    private const string CodigoPostal = "c_CodigoPostal";
    private const string RegimenFiscal = "c_RegimenFiscal";
    private const string UsoCfdi = "c_UsoCFDI";

    /// <summary>Los catálogos que se usan, con la longitud fija de su clave (0: variable). Una clave numérica que perdiera sus ceros no pasa.</summary>
    private static readonly (string Nombre, int Longitud)[] Catalogos =
    [
        ("c_FormaPago", 2), ("c_MetodoPago", 3), ("c_TipoDeComprobante", 1), ("c_Exportacion", 2), (RegimenFiscal, 3), (UsoCfdi, 0), ("c_ClaveProdServ", 8), ("c_ClaveUnidad", 0),
        ("c_ObjetoImp", 2), ("c_Impuesto", 3), ("c_TipoFactor", 0), (TasaOCuota, 0), ("c_TipoRelacion", 2), ("c_Periodicidad", 2), ("c_Meses", 2), ("c_Moneda", 3), (CodigoPostal, 5),
    ];

    private sealed record Celda(object? Valor, string? Formato);

    private sealed record Fila(string Clave, string Descripcion, string Desde, string Hasta, string[] Atributos);

    private sealed class Catalogo(string[] atributos)
    {
        public string[] Atributos { get; } = atributos;

        public List<Fila> Filas { get; } = [];

        public HashSet<string> Claves { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>Convierte y escribe el ZIP en <paramref name="zip"/>. Devuelve las filas por catálogo.</summary>
    public static IReadOnlyDictionary<string, int> Convertir(Stream xls, string nombreOriginal, DateOnly publicadoEn, Stream zip)
    {
        ArgumentNullException.ThrowIfNull(xls);
        ArgumentNullException.ThrowIfNull(nombreOriginal);
        ArgumentNullException.ThrowIfNull(zip);
        using var original = new MemoryStream();
        xls.CopyTo(original);
        var huella = Convert.ToHexString(SHA256.HashData(original.ToArray()));
        original.Position = 0;
        var leidos = Leer(original);
        var faltan = Catalogos.Where(c => !leidos.TryGetValue(c.Nombre, out var l) || l.Filas.Count == 0).Select(c => c.Nombre).ToList();
        if (faltan.Count > 0)
        {
            throw new CatalogoNoConvertibleException("faltan catálogos o vienen vacíos: " + string.Join(", ", faltan));
        }

        Escribir(zip, nombreOriginal, huella, publicadoEn, leidos);
        return Catalogos.ToDictionary(c => c.Nombre, c => leidos[c.Nombre].Filas.Count, StringComparer.Ordinal);
    }

    private static Dictionary<string, Catalogo> Leer(Stream flujo)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var catalogos = new Dictionary<string, Catalogo>(StringComparer.Ordinal);
        try
        {
            using var lector = ExcelReaderFactory.CreateBinaryReader(flujo, new ExcelReaderConfiguration { LeaveOpen = true });
            do
            {
                var nombre = NombreDeCatalogo(lector.Name);
                if (nombre is not null)
                {
                    LeerHoja(lector, nombre, catalogos);
                }
            }
            while (lector.NextResult());
        }
        catch (Exception ex) when (ex is not CatalogoNoConvertibleException and not OutOfMemoryException)
        {
            throw new CatalogoNoConvertibleException("el archivo no se puede leer como .xls: " + ex.Message, ex);
        }

        return catalogos;
    }

    /// <summary>La hoja lleva el nombre del catálogo; el de códigos postales viene partido en <c>…_Parte_1</c>, <c>…_Parte_2</c>.</summary>
    private static string? NombreDeCatalogo(string hoja)
    {
        var nombre = hoja.StartsWith(CodigoPostal + "_Parte_", StringComparison.Ordinal) ? CodigoPostal : hoja;
        return Catalogos.Any(c => c.Nombre == nombre) ? nombre : null;
    }

    private static void LeerHoja(IExcelDataReader lector, string nombre, Dictionary<string, Catalogo> catalogos)
    {
        var hoja = lector.Name;
        var primeraColumna = nombre == TasaOCuota ? "Rango o Fijo" : nombre;
        Celda[]? encabezado = null;
        var renglon = 0;
        while (encabezado is null && renglon < 20 && lector.Read())
        {
            renglon++;
            var celdas = Celdas(lector);
            if (celdas.Length > 0 && Normalizar(celdas[0]) == Normalizar(primeraColumna))
            {
                encabezado = celdas;
            }
        }

        if (encabezado is null)
        {
            throw new CatalogoNoConvertibleException($"la hoja {hoja} no tiene el encabezado «{primeraColumna}»");
        }

        // El segundo renglón de encabezado, si existe, deja vacía la primera columna.
        var siguiente = lector.Read() ? Celdas(lector) : null;
        var segundo = siguiente is not null && Vacia(siguiente, 0) ? siguiente : [];
        renglon++;
        var mapa = new Columnas(hoja, encabezado, segundo);
        var inicio = mapa.Fecha("inicio");
        var fin = mapa.Fecha("fin");
        var descripcion = nombre switch
        {
            "c_TipoFactor" or CodigoPostal or TasaOCuota => -1,
            "c_ClaveUnidad" => mapa.Columna("Nombre"),
            _ => mapa.Columna("Descripción"),
        };
        var (fisica, moral) = nombre is RegimenFiscal or UsoCfdi ? (mapa.Columna("Física"), mapa.Columna("Moral")) : (-1, -1);
        var regimenes = nombre == UsoCfdi ? mapa.Columna("Régimen Fiscal Receptor") : -1;
        int[] deTasa = nombre == TasaOCuota
            ? [mapa.Columna("Valor mínimo"), mapa.Columna("Valor máximo"), mapa.Columna("Impuesto"), mapa.Columna("Factor"), mapa.Columna("Traslado"), mapa.Columna("Retención")]
            : [];
        string[] atributos = nombre switch
        {
            RegimenFiscal => ["fisica", "moral"],
            UsoCfdi => ["fisica", "moral", "regimenes"],
            TasaOCuota => ["tipo", "minimo", "maximo", "impuesto", "factor", "traslado", "retencion"],
            _ => [],
        };
        if (!catalogos.TryGetValue(nombre, out var catalogo))
        {
            catalogos[nombre] = catalogo = new Catalogo(atributos);
        }

        var longitud = Catalogos.First(c => c.Nombre == nombre).Longitud;
        var celdasActuales = segundo.Length == 0 ? siguiente : null;
        while (true)
        {
            if (celdasActuales is null)
            {
                if (!lector.Read())
                {
                    return;
                }

                renglon++;
                celdasActuales = Celdas(lector);
            }

            var actual = celdasActuales;
            celdasActuales = null;

            // Un renglón sin primera columna no es una clave (en blanco o continuación de celdas); tampoco el aviso que cierra una hoja partida.
            if (Vacia(actual, 0) || EsAvisoDeContinuacion(actual))
            {
                continue;
            }

            var donde = string.Create(CultureInfo.InvariantCulture, $"hoja {hoja}, renglón {renglon}");
            Fila fila;
            if (nombre == TasaOCuota)
            {
                var tipo = Texto(actual, 0, donde);
                var minimo = Texto(actual, deTasa[0], donde);
                var maximo = Texto(actual, deTasa[1], donde);
                var impuesto = Texto(actual, deTasa[2], donde);
                var factor = Texto(actual, deTasa[3], donde);
                var clave = (catalogo.Filas.Count + 1).ToString("D3", CultureInfo.InvariantCulture);
                var texto = string.Join(' ', new[] { impuesto, factor, tipo, minimo, maximo }.Where(t => t.Length > 0));
                fila = new Fila(clave, texto, Dia(actual, inicio, donde), Dia(actual, fin, donde),
                    [tipo, minimo, maximo, impuesto, factor, SiNo(actual, deTasa[4], donde), SiNo(actual, deTasa[5], donde)]);
            }
            else
            {
                var clave = Texto(actual, 0, donde);
                if (clave.Length > 20 || (longitud > 0 && clave.Length != longitud))
                {
                    throw new CatalogoNoConvertibleException($"{donde}: la clave «{clave}» no tiene la longitud de {nombre}");
                }

                string[] valores = nombre switch
                {
                    RegimenFiscal => [SiNo(actual, fisica, donde), SiNo(actual, moral, donde)],
                    UsoCfdi => [SiNo(actual, fisica, donde), SiNo(actual, moral, donde), Lista(Texto(actual, regimenes, donde))],
                    _ => [],
                };
                fila = new Fila(clave, descripcion < 0 ? clave : Texto(actual, descripcion, donde), Dia(actual, inicio, donde), Dia(actual, fin, donde), valores);
            }

            if (!catalogo.Claves.Add(fila.Clave))
            {
                throw new CatalogoNoConvertibleException($"{donde}: la clave «{fila.Clave}» está repetida en {nombre}");
            }

            catalogo.Filas.Add(fila);
        }
    }

    /// <summary>Las hojas partidas terminan con un renglón «Continúa en …», solo en la primera columna.</summary>
    private static bool EsAvisoDeContinuacion(Celda[] celdas) =>
        Normalizar(celdas[0]).StartsWith("continuaen", StringComparison.Ordinal) && Enumerable.Range(1, celdas.Length - 1).All(i => Vacia(celdas, i));

    private sealed class Columnas(string hoja, Celda[] encabezado, Celda[] segundo)
    {
        private readonly string[] _primero = [.. encabezado.Select(Normalizar)];
        private readonly string[] _segundo = [.. segundo.Select(Normalizar)];

        public int Columna(string titulo)
        {
            var buscado = Normalizar(titulo);
            var indice = Array.IndexOf(_primero, buscado);
            indice = indice < 0 ? Array.IndexOf(_segundo, buscado) : indice;
            return indice >= 0 ? indice : throw new CatalogoNoConvertibleException($"la hoja {hoja} no tiene la columna «{titulo}»");
        }

        /// <summary>
        /// La columna de inicio o fin de vigencia: el SAT la escribe de varias formas (<c>Fecha inicio de vigencia</c>, <c>Fecha de fin de vigencia</c>, <c>FechaFinVigencia</c>). Las 17
        /// hojas que se usan traen las dos: sin la de fin, una clave vencida pasaría por vigente, así que la conversión se detiene.
        /// </summary>
        public int Fecha(string cual) =>
            Array.FindIndex(_primero, t => t == $"fecha{cual}vigencia" || t == $"fecha{cual}devigencia" || t == $"fechade{cual}devigencia") is var indice and >= 0
                ? indice
                : throw new CatalogoNoConvertibleException($"la hoja {hoja} no tiene la fecha de {cual} de vigencia");
    }

    private static Celda[] Celdas(IExcelDataReader lector)
    {
        var celdas = new Celda[lector.FieldCount];
        for (var i = 0; i < celdas.Length; i++)
        {
            var valor = lector.GetValue(i);
            celdas[i] = new Celda(valor, valor is null ? null : lector.GetNumberFormatString(i));
        }

        return celdas;
    }

    private static bool Vacia(Celda[] celdas, int i) => i < 0 || i >= celdas.Length || celdas[i].Valor is null || celdas[i].Valor is string s && string.IsNullOrWhiteSpace(s);

    /// <summary>
    /// El texto de una celda. Muchas claves vienen como número con formato de ceros (<c>00</c>, <c>000</c>): se rellenan según ese formato. Las tasas se escriben tal como vienen,
    /// sin redondear.
    /// </summary>
    private static string Texto(Celda[] celdas, int i, string donde)
    {
        if (Vacia(celdas, i))
        {
            return string.Empty;
        }

        var celda = celdas[i];
        return celda.Valor switch
        {
            string s => s.Trim(),
            double d when celda.Formato is { Length: > 1 } f && f.All(c => c == '0') && double.IsInteger(d) => ((long)d).ToString("D" + f.Length.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            int n => n.ToString(CultureInfo.InvariantCulture),
            _ => throw new CatalogoNoConvertibleException($"{donde}, columna {i + 1}: tipo de celda inesperado"),
        };
    }

    private static string Dia(Celda[] celdas, int i, string donde)
    {
        if (Vacia(celdas, i))
        {
            return string.Empty;
        }

        return celdas[i].Valor is DateTime fecha
            ? fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : throw new CatalogoNoConvertibleException($"{donde}, columna {i + 1}: se esperaba una fecha y viene «{celdas[i].Valor}»");
    }

    private static string SiNo(Celda[] celdas, int i, string donde) => Normalizar(Texto(celdas, i, donde)) switch
    {
        "si" => "1",
        "no" => "0",
        _ => throw new CatalogoNoConvertibleException($"{donde}, columna {i + 1}: se esperaba Sí o No"),
    };

    private static string Lista(string texto) => string.Join(',', texto.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    private static string Normalizar(Celda celda) => celda.Valor is string s ? Normalizar(s) : string.Empty;

    /// <summary>Minúsculas, sin acentos, espacios ni guiones bajos. Sin depender de la cultura (el servidor corre con globalización invariante).</summary>
    private static string Normalizar(string texto)
    {
        var salida = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (char.IsWhiteSpace(c) || c == '_')
            {
                continue;
            }

            _ = salida.Append(char.ToLowerInvariant(c) switch { 'á' => 'a', 'é' => 'e', 'í' => 'i', 'ó' => 'o', 'ú' => 'u', var otro => otro });
        }

        return salida.ToString();
    }

    private static void Escribir(Stream destino, string nombreOriginal, string huella, DateOnly publicadoEn, Dictionary<string, Catalogo> leidos)
    {
        // Fecha fija en las entradas: el mismo archivo da el mismo ZIP.
        var sello = new DateTimeOffset(publicadoEn.Year, publicadoEn.Month, publicadoEn.Day, 0, 0, 0, TimeSpan.Zero);
        using var zip = new ZipArchive(destino, ZipArchiveMode.Create, leaveOpen: true);
        var manifiesto = new List<object>();
        foreach (var (nombre, _) in Catalogos)
        {
            var catalogo = leidos[nombre];
            var csv = new StringBuilder();
            Renglon(csv, ["clave", "descripcion", "vigente_desde", "vigente_hasta", .. catalogo.Atributos]);
            foreach (var f in catalogo.Filas)
            {
                Renglon(csv, [f.Clave, f.Descripcion, f.Desde, f.Hasta, .. f.Atributos]);
            }

            var bytes = Encoding.UTF8.GetBytes(csv.ToString());
            Entrada(zip, nombre + ".csv", sello, bytes);
            manifiesto.Add(new { catalogo = nombre, archivo = nombre + ".csv", filas = catalogo.Filas.Count, sha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
        }

        Entrada(zip, "manifiesto.json", sello, JsonSerializer.SerializeToUtf8Bytes(
            new { archivoOriginal = nombreOriginal, sha256 = huella, publicadoEn = publicadoEn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), catalogos = manifiesto }));
    }

    private static void Renglon(StringBuilder csv, string[] campos) =>
        _ = csv.AppendJoin(',', campos.Select(c => "\"" + c.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"")).Append('\n');

    private static void Entrada(ZipArchive zip, string nombre, DateTimeOffset sello, byte[] contenido)
    {
        var entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal);
        entrada.LastWriteTime = sello;
        using var salida = entrada.Open();
        salida.Write(contenido);
    }
}
