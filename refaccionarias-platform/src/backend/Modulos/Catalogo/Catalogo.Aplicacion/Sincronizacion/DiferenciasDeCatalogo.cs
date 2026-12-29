using System.Globalization;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Diferencias del bloque de CAT del borrador frente al de la última versión publicada (enmienda de la política de precios E4, DEC-282; IT-688). Solo lee
/// los dos bloques: no toca la base. Da el resumen (altas, cambios y bajas por <c>id</c> en cada lista) y el detalle <c>cat</c>: conceptos nuevos y
/// desactivados, precios que cambian (por concepto y lista, el precio activo de vigencia más reciente) con su proporción, y políticas de precio de sucursal
/// que cambian. Las listas largas se paginan con la página que da la ruta (con tope). Sin <c>cat.costo.consultar</c> no sale ningún costo: ni el costo de
/// referencia en el detalle, ni el conteo de un concepto cuyo único cambio es el costo, ni los márgenes mínimos (BR del costo, DEC-195).
/// </summary>
public sealed class DiferenciasDeCatalogo : IDiferenciasDeSeccion
{
    public string Ambito => "empresa";

    public string? PermisoDeCosto => PermisosDeCatalogo.CostoConsultar;

    public Task<DiferenciasDeSeccion?> CompararAsync(BloqueDeVersion? publicado, BloqueDeVersion borrador, ConsultaDeDiferencias consulta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(borrador);
        ArgumentNullException.ThrowIfNull(consulta);
        var despues = Leer(borrador);
        if (despues is null)
        {
            // No es de CAT (o no se puede leer): SYN lo compara con otra sección o con el respaldo genérico.
            return Task.FromResult<DiferenciasDeSeccion?>(null);
        }

        var antes = publicado is null ? null : Leer(publicado);
        return Task.FromResult<DiferenciasDeSeccion?>(new DiferenciasDeSeccion(CapturaDeCatalogo.Seccion, Resumen(antes, despues, consulta.VeCosto), Detalle(antes, despues, consulta)));
    }

    internal static BloqueDeCatalogo? Leer(BloqueDeVersion bloque)
    {
        try
        {
            using var documento = JsonDocument.Parse(bloque.Contenido);
            return SeccionDeVersionDeCatalogo.EsDeCatalogo(documento.RootElement) ? BloqueDeCatalogo.Leer(documento.RootElement, new Motivos()) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly int CostoDelConcepto = CapturaDeCatalogo.Tabla("conceptos").Indice("costoReferencia");

    /// <summary>La fila en su forma canónica; sin el permiso, el costo de referencia del concepto no cuenta.</summary>
    private static string Canonica(TablaCat t, object?[] fila, bool veCosto)
    {
        if (!veCosto && t.Lista == "conceptos")
        {
            fila = (object?[])fila.Clone();
            fila[CostoDelConcepto] = null;
        }

        return CapturaDeCatalogo.Canonica(t.Columnas, fila);
    }

    private static ResumenDeDiferencias Resumen(BloqueDeCatalogo? antes, BloqueDeCatalogo despues, bool veCosto)
    {
        int altas = 0, cambios = 0, bajas = 0;
        foreach (var t in CapturaDeCatalogo.Tablas.Where(t => veCosto || t.Lista != "margenes"))
        {
            var previas = (antes?.De(t.Lista) ?? []).ToDictionary(f => (Guid)f[0]!, f => Canonica(t, f, veCosto));
            var nuevas = despues.De(t.Lista).ToDictionary(f => (Guid)f[0]!, f => Canonica(t, f, veCosto));
            foreach (var (id, texto) in nuevas)
            {
                if (!previas.TryGetValue(id, out var anterior))
                {
                    altas++;
                }
                else if (!string.Equals(anterior, texto, StringComparison.Ordinal))
                {
                    cambios++;
                }
            }

            bajas += previas.Keys.Count(id => !nuevas.ContainsKey(id));
        }

        return new ResumenDeDiferencias(altas, cambios, bajas);
    }

    private static object Detalle(BloqueDeCatalogo? antes, BloqueDeCatalogo despues, ConsultaDeDiferencias consulta)
    {
        var conceptos = CapturaDeCatalogo.Tabla("conceptos");
        int id = 0, codigo = conceptos.Indice("codigo"), nombre = conceptos.Indice("nombre"), estado = conceptos.Indice("estado");
        var previos = (antes?.De("conceptos") ?? []).ToDictionary(f => (Guid)f[id]!);
        var actuales = despues.De("conceptos").ToDictionary(f => (Guid)f[id]!);
        var nuevos = actuales.Values.Where(f => !previos.ContainsKey((Guid)f[id]!)).OrderBy(f => (Guid)f[id]!).ToList();
        var desactivados = previos.Values
            .Where(f => (string)f[estado]! == "activo" && (!actuales.TryGetValue((Guid)f[id]!, out var a) || (string)a[estado]! != "activo"))
            .Select(f => actuales.GetValueOrDefault((Guid)f[id]!) ?? f)
            .OrderBy(f => (Guid)f[id]!).ToList();

        object Concepto(object?[] f) => consulta.VeCosto
            ? new { id = f[id], codigo = f[codigo], nombre = f[nombre], estado = f[estado], costoReferencia = f[CostoDelConcepto] }
            : new { id = f[id], codigo = f[codigo], nombre = f[nombre], estado = f[estado] };

        var (precios, proporcion) = Precios(antes, despues);
        var saltar = new ParametrosDePagina(Math.Max(consulta.Pagina, 1), consulta.Tamano).Saltar;
        return new
        {
            conceptosNuevos = nuevos.Skip(saltar).Take(consulta.Tamano).Select(Concepto),
            conceptosDesactivados = desactivados.Skip(saltar).Take(consulta.Tamano).Select(Concepto),
            precios = precios.Skip(saltar).Take(consulta.Tamano),
            politicas = Politicas(antes, despues),
            proporcionDePreciosQueCambian = proporcion,
            pagina = new
            {
                pagina = consulta.Pagina,
                tamano = consulta.Tamano,
                totalConceptosNuevos = nuevos.Count,
                totalConceptosDesactivados = desactivados.Count,
                totalPrecios = precios.Count,
            },
        };
    }

    /// <summary>El concepto del precio, para que la pantalla lo muestre sin otra consulta.</summary>
    private sealed record ConceptoDelPrecio(string Codigo, string Nombre);

    private sealed record PrecioQueCambia(
        Guid ConceptoId, ConceptoDelPrecio? Concepto, Guid ListaPrecioId, decimal? Anterior, decimal? Nuevo, decimal? VariacionPct, DateTimeOffset? VigenteDesde);

    /// <summary>Por concepto y lista, el precio activo de vigencia más reciente de cada bloque; cambia si su importe es otro o si aparece o desaparece.</summary>
    private static (List<PrecioQueCambia> Lista, decimal Proporcion) Precios(BloqueDeCatalogo? antes, BloqueDeCatalogo despues)
    {
        var conceptos = CapturaDeCatalogo.Tabla("conceptos");
        int codigo = conceptos.Indice("codigo"), nombre = conceptos.Indice("nombre");
        var nombres = new Dictionary<Guid, ConceptoDelPrecio>();
        foreach (var f in (antes?.De("conceptos") ?? []).Concat(despues.De("conceptos")))
        {
            nombres[(Guid)f[0]!] = new ConceptoDelPrecio((string)f[codigo]!, (string)f[nombre]!);
        }

        var previos = Vigentes(antes);
        var actuales = Vigentes(despues);
        var pares = previos.Keys.Union(actuales.Keys).OrderBy(k => k.Concepto).ThenBy(k => k.Lista).ToList();
        var lista = new List<PrecioQueCambia>();
        foreach (var par in pares)
        {
            var anterior = previos.TryGetValue(par, out var a) ? a.Importe : (decimal?)null;
            var nuevo = actuales.TryGetValue(par, out var n) ? n.Importe : (decimal?)null;
            if (anterior != nuevo)
            {
                var variacion = anterior is > 0m && nuevo is { } v ? Math.Round((v - anterior.Value) / anterior.Value * 100m, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
                lista.Add(new PrecioQueCambia(
                    par.Concepto, nombres.GetValueOrDefault(par.Concepto), par.Lista, anterior, nuevo, variacion, nuevo is null ? null : new DateTimeOffset(n.Desde, TimeSpan.Zero)));
            }
        }

        return (lista, ProporcionDePreciosQueCambian(lista.Count, pares.Count));
    }

    /// <summary>
    /// Proporción de precios que cambian: FRACCIÓN de 0 a 1 (no porcentaje), con cuatro decimales redondeados lejos de cero, de los pares concepto × lista
    /// cuyo precio vigente cambia (otro importe, o aparece o desaparece) sobre todos los pares de los dos bloques. Sin pares, 0. IT-704 la reutiliza.
    /// </summary>
    internal static decimal ProporcionDePreciosQueCambian(int queCambian, int pares) =>
        pares <= 0 ? 0m : Math.Round((decimal)queCambian / pares, 4, MidpointRounding.AwayFromZero);

    internal static Dictionary<(Guid Concepto, Guid Lista), (decimal Importe, DateTime Desde)> Vigentes(BloqueDeCatalogo? bloque)
    {
        var t = CapturaDeCatalogo.Tabla("precios");
        int concepto = t.Indice("conceptoId"), lista = t.Indice("listaPrecioId"), importe = t.Indice("importe"), desde = t.Indice("vigenteDesde"), estado = t.Indice("estado");
        return (bloque?.De("precios") ?? [])
            .Where(f => (string)f[estado]! == "activo")
            .GroupBy(f => ((Guid)f[concepto]!, (Guid)f[lista]!))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(f => (DateTime)f[desde]!).ThenByDescending(f => (Guid)f[0]!).Select(f => ((decimal)f[importe]!, (DateTime)f[desde]!)).First());
    }

    /// <summary>Las políticas de precio de sucursal que aparecen, cambian o desaparecen, por lista y categoría (nula = toda la lista).</summary>
    private static List<object> Politicas(BloqueDeCatalogo? antes, BloqueDeCatalogo despues)
    {
        var t = CapturaDeCatalogo.Tabla("politicas");
        int lista = t.Indice("listaPrecioId"), categoria = t.Indice("categoriaId"), min = t.Indice("variacionMinPct"), max = t.Indice("variacionMaxPct");
        int activa = t.Indice("activa"), desde = t.Indice("vigenteDesde");
        Dictionary<(Guid, Guid?), object?[]> PorLlave(BloqueDeCatalogo? b) =>
            (b?.De("politicas") ?? []).GroupBy(f => ((Guid)f[lista]!, (Guid?)f[categoria])).ToDictionary(g => g.Key, g => g.First());
        object? Valores(object?[]? f) => f is null ? null : new { min = (decimal)f[min]!, max = (decimal)f[max]!, activa = (bool)f[activa]! };
        string Firma(object?[]? f) => f is null ? string.Empty : string.Join("|", f[min], f[max], f[activa], ((DateTime)f[desde]!).ToString("O", CultureInfo.InvariantCulture));

        var previas = PorLlave(antes);
        var actuales = PorLlave(despues);
        return
        [
            .. previas.Keys.Union(actuales.Keys)
                .OrderBy(k => k.Item1).ThenBy(k => k.Item2 ?? Guid.Empty)
                .Select(k => (Llave: k, Antes: previas.GetValueOrDefault(k), Despues: actuales.GetValueOrDefault(k)))
                .Where(p => !string.Equals(Firma(p.Antes), Firma(p.Despues), StringComparison.Ordinal))
                .Select(p => (object)new
                {
                    listaPrecioId = p.Llave.Item1,
                    categoriaId = p.Llave.Item2,
                    antes = Valores(p.Antes),
                    despues = Valores(p.Despues),
                    vigenteDesde = new DateTimeOffset((DateTime)(p.Despues ?? p.Antes)![desde]!, TimeSpan.Zero),
                }),
        ];
    }
}
