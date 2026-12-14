using System.Globalization;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// La sección de CAT de la versión de ámbito <c>empresa</c> (SPEC-SYN-002 §5, §7.2, §8.5; IT-518): conceptos, clasificaciones, unidades, impuestos, listas,
/// precios, márgenes mínimos y equivalencias de la empresa, con un solo número junto con CORE (T3). <c>ExportarAsync</c> corre en el central;
/// <c>ValidarAsync</c> y <c>ActivarAsync</c> en la sucursal e ignoran los bloques de otra sección. Activar escribe solo las filas distintas, en el orden
/// de <see cref="CapturaDeCatalogo.Tablas"/>, y nunca borra conceptos, precios ni clasificaciones: lo que la sucursal creó por su cuenta se queda.
/// Las ventas en curso no cambian: cada línea guarda su copia (BR-VEN-007, BR-CAT-002).
/// </summary>
public sealed class SeccionDeVersionDeCatalogo(ComandosSql sql, IReloj reloj, IConfiguracionDeEmpresa empresas) : ISeccionDeVersion
{
    public string Ambito => "empresa";

    public async Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion)
    {
        if (await empresas.PreciosConImpuestoAsync(empresaId, cancelacion) is null)
        {
            throw new InvalidOperationException("cat.version.empresa_no_existe: la empresa no existe.");
        }

        // SPEC-CAT-003 §8 (T-3; IT-546): con un código repetido sin resolver, la sucursal rechazaría toda la versión; no se publica (422 syn.version.no_publicable).
        var repetidos = await sql.ContarAsync(
            "SELECT (SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = @e AND revision_motivo = 'codigo_repetido') "
            + "+ (SELECT COUNT(*) FROM cat_codigo WHERE empresa_id = @e AND revision_motivo = 'codigo_repetido')",
            cancelacion, ("@e", empresaId));
        if (repetidos > 0)
        {
            throw new InvalidOperationException($"cat.version.codigos_repetidos: hay {repetidos} códigos repetidos de altas urgentes por resolver.");
        }

        return new BloqueDeVersion(Ambito, await CapturaDeCatalogo.EscribirAsync(sql, empresaId, cancelacion));
    }

    public async Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(bloque.Contenido);
        }
        catch (JsonException)
        {
            // El bloque de otra sección también es JSON; uno que no lo es no es de nadie, y CORE ya lo reporta.
            return [];
        }

        using (documento)
        {
            if (!EsDeCatalogo(documento.RootElement))
            {
                return [];
            }

            var motivos = new Motivos();
            if (BloqueDeCatalogo.Leer(documento.RootElement, motivos) is { } leido)
            {
                await new ValidadorDeCatalogo(sql).ValidarAsync(leido, motivos, cancelacion);
            }

            return motivos.Lista;
        }
    }

    public async Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        using var documento = JsonDocument.Parse(bloque.Contenido);
        if (!EsDeCatalogo(documento.RootElement))
        {
            return;
        }

        var motivos = new Motivos();
        var leido = BloqueDeCatalogo.Leer(documento.RootElement, motivos)
            ?? throw new InvalidOperationException(string.Join("; ", motivos.Lista));
        await new AplicadorDeCatalogo(sql, reloj, empresas).AplicarAsync(leido, cancelacion);
    }

    internal static bool EsDeCatalogo(JsonElement raiz) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("seccion", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() == CapturaDeCatalogo.Seccion;
}

/// <summary>Los motivos de rechazo, con tope para que el de un bloque muy malo no sea enorme.</summary>
internal sealed class Motivos
{
    private const int Tope = 50;
    private readonly List<string> _lista = [];
    private int _omitidos;

    public void Agregar(string motivo)
    {
        if (_lista.Count < Tope)
        {
            _lista.Add(motivo);
        }
        else
        {
            _omitidos++;
        }
    }

    public bool Hay => _lista.Count > 0;

    public IReadOnlyList<string> Lista => _omitidos == 0 ? _lista : [.. _lista, $"cat.version.mas_motivos: {_omitidos} más"];
}

/// <summary>Un bloque de CAT ya leído: su empresa y, por lista, las filas con los tipos de la base.</summary>
internal sealed class BloqueDeCatalogo
{
    public required Guid EmpresaId { get; init; }

    public required Dictionary<string, List<object?[]>> Filas { get; init; }

    public List<object?[]> De(string lista) => Filas[lista];

    public HashSet<Guid> Ids(string lista) => [.. Filas[lista].Select(f => (Guid)f[0]!)];

    /// <summary>Lee el bloque; si el formato no sirve agrega el motivo y devuelve nulo.</summary>
    public static BloqueDeCatalogo? Leer(JsonElement raiz, Motivos motivos)
    {
        if (!raiz.TryGetProperty("formato", out var formato) || formato.ValueKind != JsonValueKind.Number || !formato.TryGetInt32(out var f) || f != CapturaDeCatalogo.Formato)
        {
            motivos.Agregar("cat.version.formato_no_soportado");
            return null;
        }

        // Una lista opcional (agregada a formato 1) que no viene se lee vacía; si viene, debe ser lista.
        var faltan = CapturaDeCatalogo.Tablas
            .Where(t => raiz.TryGetProperty(t.Lista, out var l) ? l.ValueKind != JsonValueKind.Array : !t.Opcional)
            .Select(t => t.Lista).ToList();
        if (faltan.Count > 0)
        {
            motivos.Agregar("cat.version.formato_invalido: faltan " + string.Join(", ", faltan));
            return null;
        }

        try
        {
            var empresa = Guid.ParseExact(raiz.GetProperty("empresaId").GetString()!, "D");
            var filas = CapturaDeCatalogo.Tablas.ToDictionary(
                t => t.Lista,
                t => raiz.TryGetProperty(t.Lista, out var l) ? l.EnumerateArray().Select(e => CapturaDeCatalogo.DesdeJson(t.Columnas, e)).ToList() : []);
            return new BloqueDeCatalogo { EmpresaId = empresa, Filas = filas };
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or JsonException or ArgumentNullException or OverflowException)
        {
            motivos.Agregar("cat.version.formato_invalido: " + ex.GetType().Name);
            return null;
        }
    }
}

/// <summary>Referencias, llaves y ciclos que el bloque debe cumplir (SPEC-SYN-002 §8.5 punto 2), comunes a validar y activar.</summary>
internal static class ReglasDelBloque
{
    /// <summary>Referencias dentro del bloque: lista, columna y lista destino. La moneda de la lista es de CORE y se comprueba al activar.</summary>
    public static readonly (string Lista, string Columna, string Destino)[] Referencias =
    [
        ("conversiones", "desdeUnidadId", "unidades"), ("conversiones", "haciaUnidadId", "unidades"),
        ("categorias", "padreId", "categorias"),
        ("conceptos", "categoriaId", "categorias"), ("conceptos", "marcaId", "marcas"), ("conceptos", "unidadMedidaId", "unidades"), ("conceptos", "sustitutoId", "conceptos"),
        ("servicios", "conceptoId", "conceptos"), ("codigos", "conceptoId", "conceptos"),
        ("conceptoImpuestos", "conceptoId", "conceptos"), ("conceptoImpuestos", "impuestoId", "impuestos"),
        ("precios", "conceptoId", "conceptos"), ("precios", "listaPrecioId", "listas"),
        ("margenes", "conceptoId", "conceptos"), ("margenes", "categoriaId", "categorias"),
        ("equivalencias", "conceptoId", "conceptos"), ("equivalencias", "equivalenteId", "conceptos"),
        ("politicas", "listaPrecioId", "listas"), ("politicas", "categoriaId", "categorias"),
    ];

    /// <summary>
    /// Las monedas de las listas que no son la de la plataforma: una lista solo se crea en MXN (DEC-116 punto 2, la misma regla que la ruta de listas). La
    /// moneda es un catálogo de plataforma de CORE con identificador fijo, así que no hace falta leer sus tablas.
    /// </summary>
    public static IEnumerable<Guid> MonedasNoValidas(BloqueDeCatalogo b)
    {
        var i = CapturaDeCatalogo.Tabla("listas").Indice("monedaId");
        return b.De("listas").Select(f => (Guid)f[i]!).Where(m => m != MonedasDeCatalogo.Mxn).Distinct();
    }

    /// <summary>Las tablas que se apuntan a sí mismas: se escriben en orden topológico (el padre o el sustituto antes).</summary>
    public static readonly Dictionary<string, string> AutoReferencias = new(StringComparer.Ordinal) { ["categorias"] = "padreId", ["conceptos"] = "sustitutoId" };

    /// <summary>
    /// Las llaves únicas de una fila, tal como las compara MySQL: <c>clave</c> de clasificaciones y listas es binaria; <c>codigo</c> del concepto y
    /// <c>valor</c> del código usan la intercalación sin acentos ni mayúsculas. En precios, una sola vigencia abierta y un solo inicio activo por concepto y lista.
    /// </summary>
    public static IEnumerable<string> Llaves(TablaCat t, object?[] f)
    {
        string V(string columna) => Convert.ToString(f[t.Indice(columna)], CultureInfo.InvariantCulture) ?? string.Empty;
        switch (t.Lista)
        {
            case "unidades" or "impuestos" or "marcas" or "categorias" or "listas":
                yield return "clave:" + V("clave");
                break;
            case "conceptos":
                yield return "codigo:" + SinAcentos(V("codigo"));
                break;
            case "codigos":
                yield return "valor:" + SinAcentos(V("valor"));
                break;
            case "servicios":
                yield return "concepto:" + V("conceptoId");
                break;
            case "conversiones":
                yield return V("desdeUnidadId") + ">" + V("haciaUnidadId");
                break;
            case "conceptoImpuestos":
                yield return V("conceptoId") + "+" + V("impuestoId");
                break;
            case "margenes":
                yield return f[t.Indice("conceptoId")] is null ? "categoria:" + V("categoriaId") : "concepto:" + V("conceptoId");
                break;
            case "equivalencias":
                yield return V("conceptoId") + "~" + V("equivalenteId");
                break;
            case "politicas":
                // Una por (lista, categoría; nula = toda la lista), como uq_cat_politica_precio_sucursal_empresa_lista_alcance (IT-607 D4: otro id con la misma llave se rechaza).
                yield return "politica:" + V("listaPrecioId") + "/" + (f[t.Indice("categoriaId")] is null ? "lista" : V("categoriaId"));
                break;
            case "precios" when V("estado") == "activo":
                if (f[t.Indice("vigenteHasta")] is null)
                {
                    yield return "abierto:" + V("conceptoId") + "/" + V("listaPrecioId");
                }

                yield return "inicio:" + V("conceptoId") + "/" + V("listaPrecioId") + "/" + ((DateTime)f[t.Indice("vigenteDesde")]!).ToString("O", CultureInfo.InvariantCulture);
                break;
            default:
                break;
        }
    }

    private static string SinAcentos(string texto)
    {
        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        {
            _ = sb.Append(c);
        }

        return sb.ToString().ToUpperInvariant();
    }

    /// <summary>Las filas en orden topológico por <paramref name="columna"/>; nulo si hay un ciclo (devuelve en <paramref name="ciclo"/> una fila del ciclo).</summary>
    public static List<object?[]>? Ordenar(TablaCat t, List<object?[]> filas, string columna, out Guid ciclo)
    {
        ciclo = Guid.Empty;
        var indice = t.Indice(columna);
        var porId = filas.ToDictionary(f => (Guid)f[0]!);
        var estado = new Dictionary<Guid, int>();
        var orden = new List<object?[]>(filas.Count);
        foreach (var inicio in filas)
        {
            // Recorrido iterativo: las cadenas de sustitución pueden ser largas.
            var pila = new Stack<(Guid Id, bool Salida)>();
            pila.Push(((Guid)inicio[0]!, false));
            while (pila.Count > 0)
            {
                var (id, salida) = pila.Pop();
                if (salida)
                {
                    estado[id] = 2;
                    orden.Add(porId[id]);
                    continue;
                }

                if (estado.TryGetValue(id, out var e))
                {
                    if (e == 1)
                    {
                        ciclo = id;
                        return null;
                    }

                    continue;
                }

                estado[id] = 1;
                pila.Push((id, true));
                if (porId[id][indice] is Guid padre && porId.ContainsKey(padre))
                {
                    if (estado.TryGetValue(padre, out var ep) && ep == 1)
                    {
                        ciclo = padre;
                        return null;
                    }

                    if (!estado.ContainsKey(padre))
                    {
                        pila.Push((padre, false));
                    }
                }
            }
        }

        return orden;
    }

    /// <summary>Las filas locales que la activación quita: las de una tabla que se reemplaza por conjunto, de un padre que el bloque trae, que el bloque ya no tiene.</summary>
    public static bool SeQuita(TablaCat t, object?[] local, BloqueDeCatalogo b, HashSet<Guid> idsDelBloque, Dictionary<string, HashSet<Guid>> padres)
    {
        if (t.Reemplaza is not { } columna || idsDelBloque.Contains((Guid)local[0]!))
        {
            return false;
        }

        var destino = Referencias.First(r => r.Lista == t.Lista && r.Columna == columna).Destino;
        if (!padres.TryGetValue(destino, out var ids))
        {
            ids = b.Ids(destino);
            padres[destino] = ids;
        }

        return local[t.Indice(columna)] is Guid p && ids.Contains(p);
    }
}

/// <summary>Valida un bloque de CAT contra sí mismo y contra la base de la sucursal, sin escribir nada.</summary>
internal sealed class ValidadorDeCatalogo(ComandosSql sql)
{
    public async Task ValidarAsync(BloqueDeCatalogo b, Motivos motivos, CancellationToken ct)
    {
        var padres = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
        foreach (var t in CapturaDeCatalogo.Tablas)
        {
            var filas = b.De(t.Lista);
            foreach (var f in filas.Where(f => (Guid)f[1]! != b.EmpresaId))
            {
                motivos.Agregar($"cat.version.otra_empresa: {t.Lista} {f[0]}");
            }

            foreach (var repetido in filas.GroupBy(f => (Guid)f[0]!).Where(g => g.Count() > 1))
            {
                motivos.Agregar($"cat.version.id_repetido: {t.Lista} {repetido.Key}");
            }
        }

        foreach (var moneda in ReglasDelBloque.MonedasNoValidas(b))
        {
            motivos.Agregar("cat.version.moneda_no_valida: " + moneda);
        }

        foreach (var (lista, columna, destino) in ReglasDelBloque.Referencias)
        {
            var t = CapturaDeCatalogo.Tabla(lista);
            var i = t.Indice(columna);
            var ids = b.Ids(destino);
            foreach (var f in b.De(lista).Where(f => f[i] is Guid r && !ids.Contains(r)))
            {
                motivos.Agregar($"cat.version.referencia_faltante: {lista}.{columna} {f[i]}");
            }
        }

        if (motivos.Hay)
        {
            return;
        }

        foreach (var (lista, columna) in ReglasDelBloque.AutoReferencias)
        {
            if (ReglasDelBloque.Ordenar(CapturaDeCatalogo.Tabla(lista), b.De(lista), columna, out var ciclo) is null)
            {
                motivos.Agregar($"cat.version.ciclo: {lista} {ciclo}");
            }
        }

        foreach (var t in CapturaDeCatalogo.Tablas)
        {
            var ids = b.Ids(t.Lista);

            // Un identificador que en la base es de otra empresa no se toca, aunque el bloque lo traiga con la empresa propia (BR-CORE-001).
            var ajenos = await sql.ListarAsync($"SELECT id FROM {t.Tabla} WHERE empresa_id <> @e", l => l.GetGuid(0), ct, ("@e", b.EmpresaId));
            foreach (var id in ajenos.Where(ids.Contains))
            {
                motivos.Agregar($"cat.version.otra_empresa: {t.Lista} {id}");
            }

            // Llaves únicas: en el bloque y contra las filas locales que siguen después de activar (las que el bloque no trae ni se quitan).
            var vistas = new HashSet<string>(StringComparer.Ordinal);
            foreach (var llave in b.De(t.Lista).SelectMany(f => ReglasDelBloque.Llaves(t, f)).Where(l => !vistas.Add(l)))
            {
                motivos.Agregar($"cat.version.clave_repetida: {t.Lista} {llave}");
            }

            var locales = await CapturaDeCatalogo.LeerAsync(sql, t, b.EmpresaId, ct);
            foreach (var llave in locales
                .Where(f => !ids.Contains((Guid)f[0]!) && !ReglasDelBloque.SeQuita(t, f, b, ids, padres))
                .SelectMany(f => ReglasDelBloque.Llaves(t, f))
                .Where(vistas.Contains))
            {
                motivos.Agregar($"cat.version.clave_repetida: {t.Lista} {llave} (fila local)");
            }
        }
    }
}

/// <summary>
/// Escribe un bloque de CAT ya validado en la transacción de la activación: compara cada fila con la de la base en su forma canónica y solo inserta o
/// actualiza las distintas (§8.5 punto 3); repetir el mismo bloque no toca nada ni sube ninguna <c>version</c>. Lo que la base rechaza (llave repetida,
/// referencia rota, regla de la tabla) o una moneda o empresa que falta se convierten en <see cref="InvalidOperationException"/>: la versión queda
/// rechazada con su motivo y sigue la anterior (§8.5 punto 4), en vez de reintentarse sin fin.
/// </summary>
internal sealed class AplicadorDeCatalogo(ComandosSql sql, IReloj reloj, IConfiguracionDeEmpresa empresas)
{
    private const int Lote = 100;

    public async Task AplicarAsync(BloqueDeCatalogo b, CancellationToken ct)
    {
        // La empresa es de CORE y puede llegar en el bloque de CORE de esta misma versión, que se activa antes (CoreModulo se registra antes que CAT).
        if (await empresas.PreciosConImpuestoAsync(b.EmpresaId, ct) is null)
        {
            throw new InvalidOperationException("cat.version.referencia_faltante: empresa " + b.EmpresaId);
        }

        var monedas = ReglasDelBloque.MonedasNoValidas(b).ToList();
        if (monedas.Count > 0)
        {
            throw new InvalidOperationException("cat.version.moneda_no_valida: " + string.Join(", ", monedas));
        }

        // Defensa: SYN solo activa lo validado, pero una fila de otra empresa nunca se escribe aunque el bloque llegue sin validar (BR-CORE-001).
        if (CapturaDeCatalogo.Tablas.SelectMany(t => b.De(t.Lista)).Any(f => (Guid)f[1]! != b.EmpresaId))
        {
            throw new InvalidOperationException("cat.version.otra_empresa: el bloque trae filas de otra empresa.");
        }

        var ahora = reloj.Ahora;
        try
        {
            var padres = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
            foreach (var t in CapturaDeCatalogo.Tablas)
            {
                await AplicarTablaAsync(t, b, padres, ahora, ct);
            }
        }
        catch (MySqlException ex) when (ex.Number is 1062 or 1451 or 1452 or 3819)
        {
            throw new InvalidOperationException("cat.version.activacion_rechazada: " + ex.Message, ex);
        }
    }

    private async Task AplicarTablaAsync(TablaCat t, BloqueDeCatalogo b, Dictionary<string, HashSet<Guid>> padres, DateTimeOffset ahora, CancellationToken ct)
    {
        var filas = b.De(t.Lista);
        var ids = b.Ids(t.Lista);
        var locales = await CapturaDeCatalogo.LeerAsync(sql, t, b.EmpresaId, ct);
        var existentes = new Dictionary<Guid, string>(locales.Count);
        foreach (var local in locales)
        {
            if (ReglasDelBloque.SeQuita(t, local, b, ids, padres))
            {
                _ = await sql.EjecutarAsync($"DELETE FROM {t.Tabla} WHERE id = @id AND empresa_id = @e", ct, ("@id", local[0]), ("@e", b.EmpresaId));
            }
            else
            {
                existentes[(Guid)local[0]!] = CapturaDeCatalogo.Canonica(t.Columnas, local);
            }
        }

        if (ReglasDelBloque.AutoReferencias.TryGetValue(t.Lista, out var columna))
        {
            if (t.Lista == "conceptos")
            {
                await LiberarCodigosAsync(t, filas, locales, b.EmpresaId, ct);
            }

            var orden = ReglasDelBloque.Ordenar(t, filas, columna, out var ciclo)
                ?? throw new InvalidOperationException($"cat.version.ciclo: {t.Lista} {ciclo}");
            foreach (var f in orden)
            {
                if (!existentes.TryGetValue((Guid)f[0]!, out var actual))
                {
                    await InsertarAsync(t, [f], ahora, ct);
                }
                else if (actual != CapturaDeCatalogo.Canonica(t.Columnas, f))
                {
                    await ActualizarAsync(t, f, b.EmpresaId, ahora, ct);
                }
            }

            return;
        }

        var cambian = filas.Where(f => existentes.TryGetValue((Guid)f[0]!, out var actual) && actual != CapturaDeCatalogo.Canonica(t.Columnas, f)).ToList();
        if (t.Lista == "precios")
        {
            // Primero los precios que dejan de estar abiertos (se cierran o se cancelan): así el que se abre no choca con la llave de un solo precio abierto.
            var estado = t.Indice("estado");
            var hasta = t.Indice("vigenteHasta");
            cambian = [.. cambian.OrderBy(f => (string)f[estado]! == "activo" && f[hasta] is null ? 1 : 0)];
        }

        foreach (var f in cambian)
        {
            if (t.Reemplaza is null)
            {
                await ActualizarAsync(t, f, b.EmpresaId, ahora, ct);
            }
            else
            {
                // Las tablas que CAT reemplaza por conjunto no se actualizan (la cuenta de operar solo puede insertar y borrar en ellas, TablasDeCatalogo):
                // la fila distinta se quita y se inserta de nuevo con su mismo identificador.
                _ = await sql.EjecutarAsync($"DELETE FROM {t.Tabla} WHERE id = @id AND empresa_id = @e", ct, ("@id", f[0]), ("@e", b.EmpresaId));
                _ = existentes.Remove((Guid)f[0]!);
            }
        }

        foreach (var lote in filas.Where(f => !existentes.ContainsKey((Guid)f[0]!)).Chunk(Lote))
        {
            await InsertarAsync(t, lote, ahora, ct);
        }
    }

    /// <summary>
    /// Antes de escribir los conceptos, los que cambian de código dejan el viejo (uno temporal, su identificador): así otro lo puede tomar en la misma versión, como al
    /// unir un alta urgente, donde el sustituto se escribe antes que la pieza unida (SPEC-CAT-003 §8, CP-10; IT-549). La actualización que sigue pone el definitivo.
    /// </summary>
    private async Task LiberarCodigosAsync(TablaCat t, List<object?[]> filas, IReadOnlyList<object?[]> locales, Guid empresa, CancellationToken ct)
    {
        var codigo = t.Indice("codigo");
        var nuevos = filas.ToDictionary(f => (Guid)f[0]!, f => (string)f[codigo]!);
        foreach (var local in locales)
        {
            var id = (Guid)local[0]!;
            if (nuevos.TryGetValue(id, out var nuevo) && !string.Equals(nuevo, (string)local[codigo]!, StringComparison.Ordinal))
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE cat_concepto SET codigo = @t WHERE id = @id AND empresa_id = @e", ct, ("@t", id.ToString("N", CultureInfo.InvariantCulture)), ("@id", id), ("@e", empresa));
            }
        }
    }

    private async Task InsertarAsync(TablaCat t, object?[][] filas, DateTimeOffset ahora, CancellationToken ct)
    {
        var columnas = string.Join(", ", t.Columnas.Select(c => c.Db));
        var parametros = new List<(string, object?)> { ("@ahora", ahora) };
        var valores = new List<string>(filas.Length);
        for (var n = 0; n < filas.Length; n++)
        {
            var nombres = new List<string>(t.Columnas.Length);
            for (var i = 0; i < t.Columnas.Length; i++)
            {
                var nombre = $"@p{n}_{i}";
                nombres.Add(nombre);
                parametros.Add((nombre, filas[n][i]));
            }

            valores.Add($"({string.Join(", ", nombres)}, @ahora, 1)");
        }

        _ = await sql.EjecutarAsync($"INSERT INTO {t.Tabla} ({columnas}, creado_en, version) VALUES {string.Join(", ", valores)}", ct, [.. parametros]);
    }

    private async Task ActualizarAsync(TablaCat t, object?[] f, Guid empresa, DateTimeOffset ahora, CancellationToken ct)
    {
        // La empresa no cambia (el validador lo exige y el WHERE lo asegura): se escriben las columnas de datos.
        var asignaciones = string.Join(", ", t.Columnas.Skip(2).Select((c, i) => $"{c.Db} = @c{i}"));
        var parametros = t.Columnas.Skip(2).Select((c, i) => ($"@c{i}", f[i + 2])).Append(("@id", f[0])).Append(("@e", (object?)empresa)).Append(("@ahora", ahora)).ToArray();
        _ = await sql.EjecutarAsync(
            $"UPDATE {t.Tabla} SET {asignaciones}, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e", ct, parametros);
    }
}
