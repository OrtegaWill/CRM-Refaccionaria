using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// La huella del borrador de un ámbito (enmienda de la política de precios E3, DEC-282; IT-688): SHA-256, en hexadecimal minúsculo, de
/// <c>ambito\n</c> seguido, por cada bloque en el orden de registro de las secciones, de <c>ambitoDelBloque:resumenHexDelContenido\n</c>. El resumen del
/// contenido es el mismo de cada parte del índice (SHA-256 del contenido en UTF-8). No lleva número, autor ni fecha: dos personas que miran el mismo borrador
/// ven la misma huella. F2 la reutiliza al publicar, sobre la misma lectura que publica.
/// </summary>
public static class HuellaDelBorrador
{
    public static string Calcular(string ambito, IReadOnlyList<BloqueDeVersion> bloques)
    {
        ArgumentNullException.ThrowIfNull(ambito);
        ArgumentNullException.ThrowIfNull(bloques);
        var texto = new StringBuilder(ambito).Append('\n');
        foreach (var bloque in bloques)
        {
            _ = texto.Append(bloque.Ambito).Append(':').Append(TomarLineaBase.Hex(TomarLineaBase.ResumenDe(bloque.Contenido))).Append('\n');
        }

        return TomarLineaBase.Hex(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }
}

/// <summary>Lo que se exportó del borrador: los bloques en el orden de registro y lo que una sección no pudo exportar (los faltantes de 422 <c>syn.version.no_publicable</c>).</summary>
public sealed record ExportacionDelBorrador(IReadOnlyList<BloqueDeVersion> Bloques, IReadOnlyList<DetalleError> Faltantes)
{
    /// <summary>Exporta las secciones del ámbito, igual que <see cref="PublicarVersion"/>: una <see cref="InvalidOperationException"/> es un faltante, no una falla.</summary>
    public static async Task<ExportacionDelBorrador> ExportarAsync(IEnumerable<ISeccionDeVersion> delAmbito, Guid empresaId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(delAmbito);
        var bloques = new List<BloqueDeVersion>();
        var faltantes = new List<DetalleError>();
        foreach (var seccion in delAmbito)
        {
            try
            {
                bloques.Add(await seccion.ExportarAsync(empresaId, ct));
            }
            catch (InvalidOperationException ex)
            {
                faltantes.Add(new DetalleError(seccion.GetType().Name, ex.Message));
            }
        }

        return new ExportacionDelBorrador(bloques, faltantes);
    }
}

/// <summary>La versión contra la que se compara el borrador: la última publicada del ámbito.</summary>
public sealed record BaseDeComparacion(long Numero, DateTimeOffset PublicadaEn);

/// <summary>Las diferencias del borrador (E4): huella (nula si hay faltantes: no se podría publicar), base (nula si no hay ninguna publicada), secciones y faltantes.</summary>
public sealed record DiferenciasDelBorrador(
    string Ambito, string? HuellaDelBorrador, BaseDeComparacion? Base, IReadOnlyList<DiferenciasDeSeccion> Secciones, IReadOnlyList<DetalleError> Faltantes);

/// <summary>Una versión publicada en la lista del portal.</summary>
public sealed record VersionDelPortalDto(long Numero, string Nota, long Tamano, long? RestauradaDe, DateTimeOffset PublicadaEn, Guid PublicadaPor);

/// <summary>Lo que una sucursal informó de una versión (activa o rechazada con motivo, y cuándo); estado nulo si todavía no informa nada.</summary>
public sealed record VersionEnSucursalDto(Guid SucursalId, string? Estado, string? Motivo, DateTimeOffset? ActualizadoEn);

/// <summary>
/// Lecturas del borrador y de las versiones para el portal (enmienda de la política de precios E3, E4, E5 «Otras rutas» y E9; IT-688). Nada escribe: ni
/// número, ni versión, ni bitácora. La empresa llega ya cruzada con el alcance por la ruta, y toda consulta SQL filtra por ella.
/// </summary>
public sealed class ConsultarBorradorDeVersion(IConexionOperacion operacion, IEnumerable<ISeccionDeVersion> secciones, IEnumerable<IDiferenciasDeSeccion> comparadores)
{
    /// <summary>Los permisos de costo de las secciones del ámbito: la ruta los evalúa con alcance de empresa y pasa los concedidos.</summary>
    public IReadOnlyList<string> PermisosDeCosto(string ambito) =>
        [.. comparadores.Where(c => c.Ambito == ambito).Select(c => c.PermisoDeCosto).OfType<string>().Distinct(StringComparer.Ordinal)];

    public Task<Resultado<DiferenciasDelBorrador>> DiferenciasAsync(
        Guid empresaId, string? ambito, IReadOnlySet<string> costosConcedidos, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(costosConcedidos);
        ArgumentNullException.ThrowIfNull(pagina);
        if (AmbitoInvalido(ambito) is { } error)
        {
            return Task.FromResult(Resultado.Fallo<DiferenciasDelBorrador>(error));
        }

        var delAmbito = secciones.Where(s => s.Ambito == ambito).ToList();
        var suyos = comparadores.Where(c => c.Ambito == ambito).ToList();
        return operacion.EjecutarAsync(
            async ct =>
            {
                var exportado = await ExportacionDelBorrador.ExportarAsync(delAmbito, empresaId, ct);
                var faltantes = delAmbito.Count == 0 ? [new DetalleError("ambito", "Ningún módulo publica este ámbito.")] : exportado.Faltantes;
                var sql = new ComandosSql(operacion);

                // La base es la ÚLTIMA publicada del ámbito (la de mayor número; un restaurar también cuenta), siempre de la empresa.
                var ultima = await sql.PrimeroAsync(
                    "SELECT id, numero, creado_en FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a ORDER BY numero DESC LIMIT 1",
                    l => new { Id = l.GetGuid(0), Base = new BaseDeComparacion(l.GetInt64(1), ComandosSql.Fecha(l, 2)) }, ct, ("@e", empresaId), ("@a", ambito));
                var publicados = ultima is null
                    ? []
                    : await sql.ListarAsync(
                        "SELECT p.ambito, p.contenido FROM syn_version_publicada_parte p JOIN syn_version_publicada v ON v.id = p.version_id "
                        + "WHERE v.id = @id AND v.empresa_id = @e ORDER BY p.numero",
                        l => new BloqueDeVersion(l.GetString(0), l.GetString(1)), ct, ("@id", ultima.Id), ("@e", empresaId));

                var porSeccion = new Dictionary<string, BloqueDeVersion>(StringComparer.Ordinal);
                for (var i = 0; i < publicados.Count; i++)
                {
                    _ = porSeccion.TryAdd(NombreDeSeccion(publicados[i], i), publicados[i]);
                }

                var diferencias = new List<DiferenciasDeSeccion>(exportado.Bloques.Count);
                for (var i = 0; i < exportado.Bloques.Count; i++)
                {
                    var borrador = exportado.Bloques[i];
                    var nombre = NombreDeSeccion(borrador, i);
                    var publicado = porSeccion.GetValueOrDefault(nombre);
                    DiferenciasDeSeccion? encontrada = null;
                    foreach (var comparador in suyos)
                    {
                        var consulta = new ConsultaDeDiferencias(comparador.PermisoDeCosto is not { } p || costosConcedidos.Contains(p), pagina.Pagina, pagina.Tamano);
                        if ((encontrada = await comparador.CompararAsync(publicado, borrador, consulta, ct)) is not null)
                        {
                            break;
                        }
                    }

                    diferencias.Add(encontrada ?? new DiferenciasDeSeccion(nombre, ComparacionGenerica.Comparar(publicado?.Contenido, borrador.Contenido)));
                }

                var huella = faltantes.Count == 0 ? HuellaDelBorrador.Calcular(ambito!, exportado.Bloques) : null;
                return Resultado.Correcto(new DiferenciasDelBorrador(ambito!, huella, ultima?.Base, diferencias, faltantes));
            },
            cancelacion);
    }

    /// <summary>Las versiones publicadas del ámbito, de la más nueva a la más vieja (el número es único por empresa y ámbito: orden total).</summary>
    public Task<Resultado<PaginaDeDatos<VersionDelPortalDto>>> VersionesAsync(Guid empresaId, string? ambito, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        if (AmbitoInvalido(ambito) is { } error)
        {
            return Task.FromResult(Resultado.Fallo<PaginaDeDatos<VersionDelPortalDto>>(error));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var total = await sql.ContarAsync("SELECT COUNT(*) FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a", ct, ("@e", empresaId), ("@a", ambito));
                var filas = await sql.ListarAsync(
                    "SELECT numero, nota, tamano, restaurada_de, creado_en, creado_por FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a "
                    + "ORDER BY numero DESC LIMIT @limite OFFSET @saltar",
                    l => new VersionDelPortalDto(l.GetInt64(0), l.GetString(1), l.GetInt64(2), l.IsDBNull(3) ? null : l.GetInt64(3), ComandosSql.Fecha(l, 4), l.GetGuid(5)),
                    ct, ("@e", empresaId), ("@a", ambito), ("@limite", pagina.Tamano), ("@saltar", pagina.Saltar));
                return Resultado.Correcto(new PaginaDeDatos<VersionDelPortalDto>(filas, pagina.Pagina, pagina.Tamano, (int)total));
            },
            cancelacion);
    }

    /// <summary>
    /// Lo que cada sucursal visible informó de la versión <paramref name="numero"/> (D2: quien solo ve unas sucursales, solo recibe esas), en el orden de
    /// <paramref name="visibles"/>. Versión de otra empresa o inexistente: 404 <c>core.no_existe</c>, como todo lo ajeno en el portal (E9).
    /// </summary>
    public Task<Resultado<IReadOnlyList<VersionEnSucursalDto>>> SucursalesAsync(
        Guid empresaId, string? ambito, long numero, IReadOnlyList<Guid> visibles, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(visibles);
        if (AmbitoInvalido(ambito) is { } error)
        {
            return Task.FromResult(Resultado.Fallo<IReadOnlyList<VersionEnSucursalDto>>(error));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                if (await sql.ContarAsync(
                    "SELECT COUNT(*) FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a AND numero = @n", ct, ("@e", empresaId), ("@a", ambito), ("@n", numero)) == 0)
                {
                    return Resultado.Fallo<IReadOnlyList<VersionEnSucursalDto>>(ErroresSincronizacion.NoExiste("Versión"));
                }

                var informadas = (await sql.ListarAsync(
                    "SELECT sucursal_id, estado, motivo, actualizado_en FROM syn_version_sucursal WHERE empresa_id = @e AND ambito = @a AND numero = @n ORDER BY sucursal_id",
                    l => new VersionEnSucursalDto(l.GetGuid(0), l.GetString(1), ComandosSql.TextoONulo(l, 2), ComandosSql.Fecha(l, 3)),
                    ct, ("@e", empresaId), ("@a", ambito), ("@n", numero))).ToDictionary(v => v.SucursalId);
                return Resultado.Correcto<IReadOnlyList<VersionEnSucursalDto>>(
                    [.. visibles.Select(s => informadas.GetValueOrDefault(s) ?? new VersionEnSucursalDto(s, null, null, null))]);
            },
            cancelacion);
    }

    private static ErrorRegla? AmbitoInvalido(string? ambito) =>
        AmbitosDeVersion.Es(ambito) ? null : ErroresSincronizacion.DatosInvalidos([new DetalleError("ambito", "Debe ser empresa o automotriz.")]);

    /// <summary>El nombre de la sección de un bloque: su campo <c>seccion</c>; si no lo trae, su lugar (<c>parteN</c>).</summary>
    internal static string NombreDeSeccion(BloqueDeVersion bloque, int indice)
    {
        try
        {
            using var documento = JsonDocument.Parse(bloque.Contenido);
            if (documento.RootElement.ValueKind == JsonValueKind.Object
                && documento.RootElement.TryGetProperty("seccion", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() is { Length: > 0 } nombre)
            {
                return nombre;
            }
        }
        catch (JsonException)
        {
            // Un bloque que no es JSON se identifica por su lugar.
        }

        return "parte" + (indice + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Respaldo genérico de SYN para las secciones sin comparador (E4): en cada lista del bloque, las filas se identifican por su <c>id</c> (o, si no lo traen,
/// por su texto) y se cuentan las que aparecen, cambian o desaparecen. Un bloque que no es JSON cuenta como un cambio si su texto es distinto.
/// </summary>
public static class ComparacionGenerica
{
    public static ResumenDeDiferencias Comparar(string? publicado, string borrador)
    {
        ArgumentNullException.ThrowIfNull(borrador);
        var antes = Filas(publicado);
        var despues = Filas(borrador);
        if (antes is null || despues is null)
        {
            return publicado == borrador ? new(0, 0, 0) : publicado is null ? new(1, 0, 0) : new(0, 1, 0);
        }

        int altas = 0, cambios = 0;
        foreach (var (llave, texto) in despues)
        {
            if (!antes.TryGetValue(llave, out var anterior))
            {
                altas++;
            }
            else if (!string.Equals(anterior, texto, StringComparison.Ordinal))
            {
                cambios++;
            }
        }

        var bajas = antes.Keys.Count(k => !despues.ContainsKey(k));
        return new ResumenDeDiferencias(altas, cambios, bajas);
    }

    /// <summary>Las filas del bloque por «lista/id»; vacío si no hay bloque; nulo si no es un objeto JSON.</summary>
    private static Dictionary<string, string>? Filas(string? contenido)
    {
        var filas = new Dictionary<string, string>(StringComparer.Ordinal);
        if (contenido is null)
        {
            return filas;
        }

        try
        {
            using var documento = JsonDocument.Parse(contenido);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var lista in documento.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Array))
            {
                foreach (var fila in lista.Value.EnumerateArray())
                {
                    var texto = fila.GetRawText();
                    var id = fila.ValueKind == JsonValueKind.Object && fila.TryGetProperty("id", out var i) ? i.GetRawText() : texto;
                    _ = filas.TryAdd(lista.Name + "/" + id, texto);
                }
            }

            return filas;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
