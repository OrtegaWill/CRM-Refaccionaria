using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>Los catálogos del SAT que FIS usa (SPEC-FIS-001 §6.1 punto 15). Un archivo de carga debe traer todos.</summary>
public static class CatalogosDelSat
{
    public const string FormaPago = "c_FormaPago";
    public const string MetodoPago = "c_MetodoPago";
    public const string TipoDeComprobante = "c_TipoDeComprobante";
    public const string Exportacion = "c_Exportacion";
    public const string RegimenFiscal = "c_RegimenFiscal";
    public const string UsoCfdi = "c_UsoCFDI";
    public const string ClaveProdServ = "c_ClaveProdServ";
    public const string ClaveUnidad = "c_ClaveUnidad";
    public const string ObjetoImp = "c_ObjetoImp";
    public const string Impuesto = "c_Impuesto";
    public const string TipoFactor = "c_TipoFactor";
    public const string TasaOCuota = "c_TasaOCuota";
    public const string TipoRelacion = "c_TipoRelacion";
    public const string Periodicidad = "c_Periodicidad";
    public const string Meses = "c_Meses";
    public const string Moneda = "c_Moneda";
    public const string CodigoPostal = "c_CodigoPostal";

    public static IReadOnlyList<string> Todos { get; } =
        [FormaPago, MetodoPago, TipoDeComprobante, Exportacion, RegimenFiscal, UsoCfdi, ClaveProdServ, ClaveUnidad, ObjetoImp, Impuesto, TipoFactor, TasaOCuota, TipoRelacion, Periodicidad, Meses, Moneda, CodigoPostal];

    /// <summary>
    /// Atributos que la herramienta de conversión normaliza en las columnas del SAT y que la validación del receptor lee (punto 6): <c>fisica</c> y <c>moral</c> valen <c>1</c> o
    /// <c>0</c> en <c>c_RegimenFiscal</c> y <c>c_UsoCFDI</c>; <c>regimenes</c> es la lista de claves de régimen receptor del uso, separadas por coma.
    /// </summary>
    public const string AtributoFisica = "fisica";

    public const string AtributoMoral = "moral";
    public const string AtributoRegimenes = "regimenes";
}

public enum EstadoDeClave
{
    Vigente,
    Vencida,
    NoExiste,
}

public sealed record VersionDeCatalogo(Guid Id, string NombreArchivo, DateOnly PublicadoEn, DateTimeOffset? CargadoEn, int Filas);

public sealed record ValorDeCatalogo(string Catalogo, string Clave, string Descripcion, DateOnly? VigenteDesde, DateOnly? VigenteHasta, IReadOnlyDictionary<string, string> Atributos);

public sealed record EvaluacionDeClave(EstadoDeClave Estado, ValorDeCatalogo? Valor);

/// <summary>Lectura de la versión vigente de los catálogos. Una clave vale si está en esa versión y la fecha cae en su vigencia (punto 15).</summary>
public sealed class ConsultaDeCatalogos(ComandosSql sql)
{
    public async Task<VersionDeCatalogo?> VigenteAsync(CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT id, nombre_archivo, publicado_en, cargado_en, filas FROM fis_catalogo_version WHERE estado = 'vigente'",
            l => new VersionDeCatalogo(l.GetGuid(0), l.GetString(1), DateOnly.FromDateTime(l.GetDateTime(2)), Utiles.FechaONula(l, 3), l.GetInt32(4)), cancelacion));

    /// <summary>Evalúa cada clave contra la versión: vigente en <paramref name="fecha"/>, vencida (o aún no vigente) o inexistente.</summary>
    public async Task<IReadOnlyDictionary<string, EvaluacionDeClave>> EvaluarAsync(
        Guid versionId, string catalogo, IReadOnlyCollection<string> claves, DateOnly fecha, CancellationToken cancelacion)
    {
        var resultado = new Dictionary<string, EvaluacionDeClave>(StringComparer.Ordinal);
        var distintas = claves.Distinct(StringComparer.Ordinal).ToList();
        foreach (var lote in distintas.Chunk(500))
        {
            var lista = string.Join(", ", lote.Select((_, i) => "@c" + i.ToString(CultureInfo.InvariantCulture)));
            var parametros = lote.Select((c, i) => ("@c" + i.ToString(CultureInfo.InvariantCulture), (object?)c)).ToArray().Con(("@v", versionId), ("@cat", catalogo));
            var filas = await sql.ListarAsync(
                $"SELECT clave, descripcion, vigente_desde, vigente_hasta, CAST(atributos AS CHAR) FROM fis_catalogo_valor WHERE version_id = @v AND catalogo = @cat AND clave IN ({lista})",
                l => new ValorDeCatalogo(catalogo, l.GetString(0), l.GetString(1), Utiles.DiaONulo(l, 2), Utiles.DiaONulo(l, 3), LeerAtributos(Utiles.TextoONulo(l, 4))),
                cancelacion, parametros);
            foreach (var valor in filas)
            {
                var vigente = (valor.VigenteDesde is null || valor.VigenteDesde <= fecha) && (valor.VigenteHasta is null || valor.VigenteHasta >= fecha);
                resultado[valor.Clave] = new EvaluacionDeClave(vigente ? EstadoDeClave.Vigente : EstadoDeClave.Vencida, valor);
            }
        }

        foreach (var clave in distintas.Where(c => !resultado.ContainsKey(c)))
        {
            resultado[clave] = new EvaluacionDeClave(EstadoDeClave.NoExiste, null);
        }

        return resultado;
    }

    public async Task<EvaluacionDeClave> EvaluarUnaAsync(Guid versionId, string catalogo, string clave, DateOnly fecha, CancellationToken cancelacion) =>
        (await EvaluarAsync(versionId, catalogo, [clave], fecha, cancelacion))[clave];

    public async Task<IReadOnlyDictionary<string, int>> ConteoAsync(Guid versionId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT catalogo, COUNT(*) FROM fis_catalogo_valor WHERE version_id = @v GROUP BY catalogo", l => (l.GetString(0), l.GetInt32(1)), cancelacion, ("@v", versionId)))
        .ToDictionary(t => t.Item1, t => t.Item2, StringComparer.Ordinal);

    public async Task<(IReadOnlyList<ValorDeCatalogo> Datos, long Total)> BuscarAsync(
        Guid versionId, string catalogo, string? texto, DateOnly? vigenteEn, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var condicion = "version_id = @v AND catalogo = @cat";
        var parametros = new List<(string, object?)> { ("@v", versionId), ("@cat", catalogo) };
        if (!string.IsNullOrWhiteSpace(texto))
        {
            condicion += " AND (clave LIKE @q OR descripcion LIKE @q)";
            parametros.Add(("@q", "%" + texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%"));
        }

        if (vigenteEn is { } dia)
        {
            condicion += " AND (vigente_desde IS NULL OR vigente_desde <= @dia) AND (vigente_hasta IS NULL OR vigente_hasta >= @dia)";
            parametros.Add(("@dia", Utiles.Dia(dia)));
        }

        var total = await sql.ContarAsync($"SELECT COUNT(*) FROM fis_catalogo_valor WHERE {condicion}", cancelacion, [.. parametros]);
        var datos = await sql.ListarAsync(
            $"SELECT clave, descripcion, vigente_desde, vigente_hasta, CAST(atributos AS CHAR) FROM fis_catalogo_valor WHERE {condicion} ORDER BY clave LIMIT @tam OFFSET @salto",
            l => new ValorDeCatalogo(catalogo, l.GetString(0), l.GetString(1), Utiles.DiaONulo(l, 2), Utiles.DiaONulo(l, 3), LeerAtributos(Utiles.TextoONulo(l, 4))),
            cancelacion, [.. parametros, ("@tam", pagina.Tamano), ("@salto", (pagina.Pagina - 1) * pagina.Tamano)]);
        return (datos, total);
    }

    private static IReadOnlyDictionary<string, string> LeerAtributos(string? json) =>
        string.IsNullOrEmpty(json) ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
}

/// <summary>Una versión de catálogos cargada, o la razón por la que no se cargó.</summary>
public sealed record ResultadoDeCarga(Guid VersionId, string Estado, int Filas, bool SinCambios);

/// <summary>
/// Carga de los catálogos del SAT (SPEC-FIS-001 §6.1 punto 15). El ZIP lo produce la herramienta de conversión fuera del servidor: <c>manifiesto.json</c> con
/// <c>archivoOriginal</c>, <c>sha256</c> del original, <c>publicadoEn</c> (AAAA-MM-DD) y, por catálogo, <c>catalogo</c>, <c>archivo</c>, <c>filas</c> y <c>sha256</c> del CSV; y un CSV UTF-8 por
/// catálogo con encabezado <c>clave,descripcion,vigente_desde,vigente_hasta</c> y, después, las columnas de atributos (van a <c>atributos</c>). Crea una versión <c>cargando</c>, inserta por lotes,
/// compara filas y SHA-256 y, en una sola transacción, la vuelve <c>vigente</c> y la anterior <c>reemplazada</c>. Repetir el mismo archivo no hace nada; un fallo deja la anterior vigente.
/// </summary>
public sealed class CargadorDeCatalogos(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const int TamanoDeLote = 500;

    private sealed record CatalogoLeido(string Nombre, IReadOnlyList<FilaDeCatalogo> Filas);

    private sealed record FilaDeCatalogo(string Clave, string Descripcion, DateOnly? Desde, DateOnly? Hasta, string? Atributos);

    private sealed record ArchivoLeido(string Original, byte[] Sha256, DateOnly PublicadoEn, IReadOnlyList<CatalogoLeido> Catalogos);

    /// <param name="alTerminarLote">Gancho de las pruebas de interrupción: se llama tras confirmar cada lote con el número de lote.</param>
    public async Task<Resultado<ResultadoDeCarga>> CargarAsync(Stream zip, Action<int>? alTerminarLote, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(zip);
        var leido = Leer(zip);
        if (!leido.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeCarga>(leido.Error!);
        }

        var archivo = leido.Valor;
        var total = archivo.Catalogos.Sum(c => c.Filas.Count);
        var existente = Utiles.Primero(await sql.ListarAsync(
            "SELECT id, estado, filas FROM fis_catalogo_version WHERE sha256 = @h", l => (Id: l.GetGuid(0), Estado: l.GetString(1), Filas: l.GetInt32(2)).ToTuple(), cancelacion, ("@h", archivo.Sha256)));
        if (existente is { Item2: "vigente" or "reemplazada" })
        {
            return Resultado.Correcto(new ResultadoDeCarga(existente.Item1, existente.Item2, existente.Item3, SinCambios: true));
        }

        var versionId = existente?.Item1 ?? identificadores.Nuevo();
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = existente is null
                        ? await sql.EjecutarAsync(
                            "INSERT INTO fis_catalogo_version (id, nombre_archivo, sha256, publicado_en, estado, filas, creado_en, version) VALUES (@id, @n, @h, @p, 'cargando', 0, @ahora, 1)",
                            ct, ("@id", versionId), ("@n", archivo.Original), ("@h", archivo.Sha256), ("@p", Utiles.Dia(archivo.PublicadoEn)), ("@ahora", ahora))
                        : await sql.EjecutarAsync("UPDATE fis_catalogo_version SET estado = 'cargando', actualizado_en = @ahora WHERE id = @id", ct, ("@id", versionId), ("@ahora", ahora));
                    return Resultado.Correcto();
                },
                cancelacion);

            var numeroDeLote = 0;
            foreach (var catalogo in archivo.Catalogos)
            {
                foreach (var lote in catalogo.Filas.Chunk(TamanoDeLote))
                {
                    await InsertarLoteAsync(versionId, catalogo.Nombre, lote, ahora, cancelacion);
                    alTerminarLote?.Invoke(++numeroDeLote);
                }
            }

            var conteo = await new ConsultaDeCatalogos(sql).ConteoAsync(versionId, cancelacion);
            foreach (var catalogo in archivo.Catalogos.Where(c => conteo.GetValueOrDefault(c.Nombre) != c.Filas.Count))
            {
                throw new InvalidOperationException($"El catálogo {catalogo.Nombre} quedó con {conteo.GetValueOrDefault(catalogo.Nombre)} filas de {catalogo.Filas.Count}.");
            }

            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await sql.EjecutarAsync("UPDATE fis_catalogo_version SET estado = 'reemplazada', actualizado_en = @ahora WHERE estado = 'vigente' AND id <> @id", ct, ("@id", versionId), ("@ahora", ahora));
                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_catalogo_version SET estado = 'vigente', filas = @f, cargado_en = @ahora, actualizado_en = @ahora WHERE id = @id", ct, ("@id", versionId), ("@f", total), ("@ahora", ahora));
                    return Resultado.Correcto();
                },
                cancelacion);
            return Resultado.Correcto(new ResultadoDeCarga(versionId, "vigente", total, SinCambios: false));
        }
#pragma warning disable CA1031 // Cualquier fallo deja la versión anterior vigente y esta como fallida; se reintenta con el mismo archivo.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await sql.EjecutarAsync("UPDATE fis_catalogo_version SET estado = 'fallida', actualizado_en = @ahora WHERE id = @id AND estado = 'cargando'", ct, ("@id", versionId), ("@ahora", ahora));
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return Resultado.Fallo<ResultadoDeCarga>(ErroresFiscales.CatalogoArchivoNoValido("la carga no terminó; la versión anterior sigue vigente"));
        }
#pragma warning restore CA1031
    }

    private async Task InsertarLoteAsync(Guid versionId, string catalogo, FilaDeCatalogo[] lote, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var valores = new List<string>();
        var parametros = new List<(string, object?)> { ("@v", versionId), ("@cat", catalogo), ("@ahora", ahora) };
        for (var i = 0; i < lote.Length; i++)
        {
            var s = i.ToString(CultureInfo.InvariantCulture);
            valores.Add($"(@id{s}, @v, @cat, @k{s}, @d{s}, @vd{s}, @vh{s}, @a{s}, @ahora)");
            parametros.AddRange([
                ("@id" + s, identificadores.Nuevo()), ("@k" + s, lote[i].Clave), ("@d" + s, lote[i].Descripcion),
                ("@vd" + s, lote[i].Desde is { } d ? Utiles.Dia(d) : null), ("@vh" + s, lote[i].Hasta is { } h ? Utiles.Dia(h) : null), ("@a" + s, lote[i].Atributos)]);
        }

        // INSERT IGNORE: un reintento del mismo archivo salta lo ya insertado (la clave única es versión, catálogo y clave); esta cuenta no actualiza valores.
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO fis_catalogo_valor (id, version_id, catalogo, clave, descripcion, vigente_desde, vigente_hasta, atributos, creado_en) VALUES " + string.Join(", ", valores),
                    ct, [.. parametros]);
                return Resultado.Correcto();
            },
            cancelacion);
    }

    private static Resultado<ArchivoLeido> Leer(Stream flujo)
    {
        try
        {
            using var zip = new ZipArchive(flujo, ZipArchiveMode.Read, leaveOpen: true);
            var entrada = zip.GetEntry("manifiesto.json");
            if (entrada is null)
            {
                return Malo("falta manifiesto.json");
            }

            using var documento = JsonDocument.Parse(entrada.Open());
            var raiz = documento.RootElement;
            var original = raiz.GetProperty("archivoOriginal").GetString();
            var sha = raiz.GetProperty("sha256").GetString();
            var publicado = DateOnly.ParseExact(raiz.GetProperty("publicadoEn").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(original) || sha is null || sha.Length != 64)
            {
                return Malo("el manifiesto no trae el nombre original ni el SHA-256");
            }

            var catalogos = new List<CatalogoLeido>();
            foreach (var elemento in raiz.GetProperty("catalogos").EnumerateArray())
            {
                var nombre = elemento.GetProperty("catalogo").GetString() ?? string.Empty;
                if (!CatalogosDelSat.Todos.Contains(nombre, StringComparer.Ordinal) || catalogos.Any(c => c.Nombre == nombre))
                {
                    return Malo($"catálogo desconocido o repetido: {nombre}");
                }

                var archivoCsv = zip.GetEntry(elemento.GetProperty("archivo").GetString() ?? string.Empty);
                if (archivoCsv is null)
                {
                    return Malo($"falta el archivo de {nombre}");
                }

                using var memoria = new MemoryStream();
                using (var origen = archivoCsv.Open())
                {
                    origen.CopyTo(memoria);
                }

                if (!string.Equals(Utiles.CadenaDeHex(SHA256.HashData(memoria.ToArray())), elemento.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                {
                    return Malo($"el SHA-256 de {nombre} no coincide");
                }

                var filas = LeerCsv(Encoding.UTF8.GetString(memoria.ToArray()));
                if (filas is null || filas.Count != elemento.GetProperty("filas").GetInt32())
                {
                    return Malo($"las filas de {nombre} no coinciden con el manifiesto");
                }

                catalogos.Add(new CatalogoLeido(nombre, filas));
            }

            var faltan = CatalogosDelSat.Todos.Where(c => catalogos.All(l => l.Nombre != c)).ToList();
            return faltan.Count > 0 ? Malo("faltan catálogos: " + string.Join(", ", faltan)) : Resultado.Correcto(new ArchivoLeido(original, Convert.FromHexString(sha), publicado, catalogos));
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return Malo("el ZIP o el manifiesto no se pueden leer");
        }
    }

    private static Resultado<ArchivoLeido> Malo(string motivo) => Resultado.Fallo<ArchivoLeido>(ErroresFiscales.CatalogoArchivoNoValido(motivo));

    /// <summary>CSV con comillas dobles (RFC 4180). Devuelve nulo si el encabezado no es el esperado o una fila no es válida.</summary>
    private static List<FilaDeCatalogo>? LeerCsv(string texto)
    {
        var registros = DividirCsv(texto);
        if (registros.Count == 0 || registros[0].Count < 4 || !registros[0].Take(4).SequenceEqual(["clave", "descripcion", "vigente_desde", "vigente_hasta"], StringComparer.Ordinal))
        {
            return null;
        }

        var encabezado = registros[0];
        var filas = new List<FilaDeCatalogo>();
        foreach (var campos in registros.Skip(1))
        {
            if (campos.Count != encabezado.Count || string.IsNullOrWhiteSpace(campos[0]) || campos[0].Length > 20)
            {
                return null;
            }

            if (!TryDia(campos[2], out var desde) || !TryDia(campos[3], out var hasta))
            {
                return null;
            }

            var atributos = new Dictionary<string, string>();
            for (var i = 4; i < encabezado.Count; i++)
            {
                if (campos[i].Length > 0)
                {
                    atributos[encabezado[i]] = campos[i];
                }
            }

            filas.Add(new FilaDeCatalogo(campos[0], campos[1].Length > 500 ? campos[1][..500] : campos[1], desde, hasta, atributos.Count == 0 ? null : JsonSerializer.Serialize(atributos)));
        }

        return filas;
    }

    private static bool TryDia(string texto, out DateOnly? dia)
    {
        dia = null;
        if (texto.Length == 0)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            return false;
        }

        dia = d;
        return true;
    }

    private static List<List<string>> DividirCsv(string texto)
    {
        var registros = new List<List<string>>();
        var campos = new List<string>();
        var actual = new StringBuilder();
        var entreComillas = false;
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    _ = actual.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreComillas = false;
                }
                else
                {
                    _ = actual.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    entreComillas = true;
                    break;
                case ',':
                    campos.Add(actual.ToString());
                    _ = actual.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    campos.Add(actual.ToString());
                    _ = actual.Clear();
                    registros.Add(campos);
                    campos = [];
                    break;
                default:
                    _ = actual.Append(c);
                    break;
            }
        }

        if (actual.Length > 0 || campos.Count > 0)
        {
            campos.Add(actual.ToString());
            registros.Add(campos);
        }

        return registros;
    }
}
