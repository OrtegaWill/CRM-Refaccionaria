using Plataforma.Automotriz.Dominio;
using Plataforma.Compartido.Datos;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>Un concepto hallado por un número: la fuente (<c>numeroAlterno</c> o <c>parteReferencia</c>), el número tal como se capturó y el tipo de opción de su vínculo.</summary>
public sealed record ConceptoPorNumero(Guid ConceptoId, string Fuente, string Numero, string NumeroNormalizado, string? TipoOpcion);

/// <summary>Una referencia cruzada efectiva que toca al número buscado: el extremo hallado y cómo se relaciona con el buscado (BR-AUT-004).</summary>
public sealed record CruceHallado(string NumeroHallado, string NumeroHalladoNormalizado, string Relacion, string NumeroBuscadoNormalizado);

/// <summary>
/// Las consultas por número de la búsqueda, la ficha y las fuentes del mostrador. Todo número viene ya normalizado por <see cref="NormalizadorNumeroParte"/> y se
/// compara de forma binaria (BR-AUT-003). Los alternos y los vínculos son de la empresa; partes y referencias, de la empresa y de la plataforma, y las
/// referencias solo si son efectivas (BR-AUT-001). Cada consulta usa el índice de su llave y trae a lo más <see cref="Tope"/> filas.
/// </summary>
public sealed class ConsultaDeNumeros(ComandosSql sql)
{
    public const int Tope = 1000;

    private static (string Lista, (string, object?)[] Parametros) EnLista(string prefijo, IEnumerable<object> valores)
    {
        var l = valores.ToList();
        return (string.Join(", ", l.Select((_, i) => $"@{prefijo}{i}")), [.. l.Select((v, i) => ($"@{prefijo}{i}", (object?)v))]);
    }

    /// <summary>Conceptos con alguno de esos números como número alterno (nivel 4) o como parte de referencia vinculada (nivel 5). Con <paramref name="prefijo"/>, por inicio del número.</summary>
    public async Task<IReadOnlyList<ConceptoPorNumero>> ConceptosAsync(Guid empresaId, IReadOnlyCollection<string> normalizados, bool prefijo, CancellationToken cancelacion)
    {
        if (normalizados.Count == 0)
        {
            return [];
        }

        string Criterio(string columna, string pref, out (string, object?)[] parametros)
        {
            if (!prefijo)
            {
                var (lista, p) = EnLista(pref, normalizados);
                parametros = p;
                return $"{columna} IN ({lista})";
            }

            var l = normalizados.ToList();
            parametros = [.. l.Select((v, i) => ($"@{pref}{i}", (object?)(Utiles.EscaparLike(v) + "%")))];
            return "(" + string.Join(" OR ", l.Select((_, i) => $"{columna} LIKE @{pref}{i}")) + ")";
        }

        var alterno = Criterio("n.numero_normalizado", "a", out var pa);
        var alternos = await sql.ListarAsync(
            $"SELECT n.concepto_id, n.numero, n.numero_normalizado FROM aut_numero_alterno n WHERE n.empresa_id = @e AND n.activo = 1 AND {alterno} LIMIT {Tope}",
            l => new ConceptoPorNumero(l.GetGuid(0), "numeroAlterno", l.GetString(1), l.GetString(2), null), cancelacion, [("@e", empresaId), .. pa]);
        var parte = Criterio("p.numero_normalizado", "p", out var pp);
        var partes = await sql.ListarAsync(
            $"SELECT v.concepto_id, p.numero, p.numero_normalizado, v.tipo_opcion FROM aut_parte_referencia p JOIN aut_vinculo_concepto v ON v.parte_referencia_id = p.id AND v.empresa_id = @e AND v.activo = 1 "
            + $"WHERE {SqlDeAutomotriz.Visible("p")} AND {parte} LIMIT {Tope}",
            l => new ConceptoPorNumero(l.GetGuid(0), "parteReferencia", l.GetString(1), l.GetString(2), l.GetString(3)), cancelacion, [("@e", empresaId), .. pp]);
        return [.. alternos, .. partes];
    }

    /// <summary>Las referencias cruzadas efectivas que tocan a esos números, en los dos sentidos: una consulta por extremo, cada una con su índice, sin filas espejo.</summary>
    public async Task<IReadOnlyList<CruceHallado>> CrucesAsync(Guid empresaId, IReadOnlyCollection<string> normalizados, CancellationToken cancelacion)
    {
        if (normalizados.Count == 0)
        {
            return [];
        }

        var buscados = normalizados.ToHashSet(StringComparer.Ordinal);
        var (lista, p) = EnLista("n", normalizados);
        var comunes = $"FROM aut_referencia_cruzada r {SqlDeAutomotriz.UnirVersionActiva("r", "va")} WHERE {SqlDeAutomotriz.Visible("r")} AND {SqlDeAutomotriz.Efectiva("r", "va")}";
        const string Columnas = "r.numero_origen, r.numero_origen_normalizado, r.numero_destino, r.numero_destino_normalizado, r.tipo, r.direccion";
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} {comunes} AND r.numero_origen_normalizado IN ({lista}) UNION SELECT {Columnas} {comunes} AND r.numero_destino_normalizado IN ({lista}) LIMIT {Tope}",
            l => (Origen: l.GetString(0), OrigenN: l.GetString(1), Destino: l.GetString(2), DestinoN: l.GetString(3), Tipo: l.GetString(4), Direccion: l.GetString(5)),
            cancelacion, [("@e", empresaId), .. p]);
        var cruces = new List<CruceHallado>();
        foreach (var f in filas)
        {
            if (buscados.Contains(f.OrigenN))
            {
                cruces.Add(new CruceHallado(f.Destino, f.DestinoN, RelacionesDeCruce.Desde(f.Tipo, f.Direccion, buscadoEsOrigen: true), f.OrigenN));
            }

            if (buscados.Contains(f.DestinoN))
            {
                cruces.Add(new CruceHallado(f.Origen, f.OrigenN, RelacionesDeCruce.Desde(f.Tipo, f.Direccion, buscadoEsOrigen: false), f.DestinoN));
            }
        }

        return cruces;
    }

    /// <summary>
    /// Conceptos cuya parte de referencia es de un tipo o es una parte que nombra un sinónimo del texto (una palabra o el texto completo). Un sinónimo no crea
    /// partes ni conceptos: solo lleva el texto a las partes que ya existen.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ConceptosPorSinonimoAsync(Guid empresaId, string texto, CancellationToken cancelacion)
    {
        var terminos = texto.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Append(texto)
            .Select(t => NormalizadorNumeroParte.Normalizar(t)).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (terminos.Count == 0)
        {
            return [];
        }

        var (lista, p) = EnLista("t", terminos);
        return await sql.ListarAsync(SqlPorSinonimo(lista), l => l.GetGuid(0), cancelacion, [("@e", empresaId), .. p]);
    }

    /// <summary>
    /// La sentencia de <see cref="ConceptosPorSinonimoAsync"/>, con <paramref name="lista"/> como los parámetros de los términos. Pública para revisar su plan.
    /// Dos ramas, una por destino del sinónimo, cada una parte del índice del término y llega a los vínculos por el de la parte (IT-363): un <c>OR</c> entre dos
    /// subconsultas obligaba a recorrer todos los vínculos de la empresa. El <c>UNION</c> sobre el identificador del vínculo deja cada vínculo una sola vez; el
    /// <c>DISTINCT</c> de cada rama evita que dos sinónimos hacia lo mismo gasten el tope.
    /// </summary>
    public static string SqlPorSinonimo(string lista)
    {
        string Rama(string union) =>
            $"(SELECT DISTINCT v.id, v.concepto_id FROM aut_sinonimo s JOIN aut_parte_referencia pr ON {union} AND {SqlDeAutomotriz.Visible("pr")} "
            + "JOIN aut_vinculo_concepto v ON v.parte_referencia_id = pr.id AND v.empresa_id = @e AND v.activo = 1 "
            + $"WHERE {SqlDeAutomotriz.Visible("s")} AND s.activo = 1 AND s.termino_normalizado IN ({lista}) LIMIT {Tope})";

        return $"SELECT u.concepto_id FROM ({Rama("pr.id = s.parte_referencia_id")} UNION {Rama("pr.tipo_parte_id = s.tipo_parte_id")}) u LIMIT {Tope}";
    }
}
