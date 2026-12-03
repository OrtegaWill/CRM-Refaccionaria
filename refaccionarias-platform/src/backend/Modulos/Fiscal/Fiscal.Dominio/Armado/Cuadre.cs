namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>Un impuesto de una línea en trabajo. <see cref="Tasa"/> en millonésimas de fracción; los exentos llevan factor «Exento», tasa 0 y monto 0.</summary>
internal sealed class ImpuestoEnTrabajo
{
    public required string Impuesto { get; init; }

    public required string TipoFactor { get; init; }

    public required long Tasa { get; init; }

    public long Monto { get; set; }

    public bool EsTasa => string.Equals(TipoFactor, "Tasa", StringComparison.Ordinal);
}

/// <summary>Una línea en trabajo: todo en millonésimas. <c>Base = Importe − Descuento</c>.</summary>
internal sealed class LineaEnTrabajo
{
    public required int Indice { get; init; }

    public required long Cantidad { get; init; }

    public long Importe { get; set; }

    public long Descuento { get; set; }

    public long Base { get; set; }

    public required List<ImpuestoEnTrabajo> Impuestos { get; init; }

    public long Ajuste { get; set; }

    public LineaEnTrabajo Copia() => new()
    {
        Indice = Indice,
        Cantidad = Cantidad,
        Importe = Importe,
        Descuento = Descuento,
        Base = Base,
        Ajuste = Ajuste,
        Impuestos = [.. Impuestos.Select(i => new ImpuestoEnTrabajo { Impuesto = i.Impuesto, TipoFactor = i.TipoFactor, Tasa = i.Tasa, Monto = i.Monto })],
    };
}

/// <summary>El resultado del cuadre: el error en centavos antes de ajustar y, si hubo, la línea movida y cuánto.</summary>
internal sealed record ResultadoDeCuadre(bool Cuadra, long ErrorEnCentavos, int? Linea, long Movimiento);

/// <summary>
/// Cuadre de centavos (SPEC-FIS-001 §6.1 punto 10, F8): el total del CFDI es siempre el de la venta. Mueve el importe y el descuento de una línea (paso 1) o la base de una
/// línea (paso 2), nunca el total. Las líneas ya traen sus importes; el método los modifica en su lugar.
/// </summary>
internal static class Cuadre
{
    public static long TotalEnCentavos(IReadOnlyList<LineaEnTrabajo> lineas)
    {
        var a = lineas.Sum(l => l.Importe);
        var b = lineas.Sum(l => l.Descuento);
        var grupos = Grupos(lineas);
        var impuestos = grupos.Where(g => g.Key.Factor == "Tasa").Sum(g => Micros.Centavos(g.Value.Importe));
        return Micros.Centavos(a) - Micros.Centavos(b) + impuestos;
    }

    public static Dictionary<(string Impuesto, string Factor, long Tasa), (long Base, long Importe)> Grupos(IEnumerable<LineaEnTrabajo> lineas)
    {
        var grupos = new Dictionary<(string, string, long), (long, long)>();
        foreach (var l in lineas)
        {
            foreach (var i in l.Impuestos)
            {
                var clave = (i.Impuesto, i.TipoFactor, i.Tasa);
                grupos.TryGetValue(clave, out var actual);
                grupos[clave] = (actual.Item1 + l.Base, actual.Item2 + i.Monto);
            }
        }

        return grupos;
    }

    public static ResultadoDeCuadre Ajustar(IReadOnlyList<LineaEnTrabajo> lineas, long totalDeLaVenta, int? topeEnCentavos)
    {
        var e = totalDeLaVenta - TotalEnCentavos(lineas);
        if (e == 0)
        {
            return new ResultadoDeCuadre(true, 0, null, 0);
        }

        if (topeEnCentavos is null || Math.Abs(e) > topeEnCentavos.Value)
        {
            return new ResultadoDeCuadre(false, e, null, 0);
        }

        var tope = topeEnCentavos.Value * Micros.Centavo;
        var a = lineas.Sum(l => l.Importe);
        var b = lineas.Sum(l => l.Descuento);

        if (lineas.Any(l => l.Descuento > 0))
        {
            var candidatos = Ordenar([Micros.Sube(a), Micros.Sube(b), -Micros.Baja(a), -Micros.Baja(b)]);
            foreach (var x in candidatos)
            {
                if (Micros.Centavos(a + x) - Micros.Centavos(b + x) + SumaDeGrupos(lineas) != totalDeLaVenta)
                {
                    continue;
                }

                var linea = lineas.Where(l => l.Descuento > 0 && l.Descuento + x >= 0)
                    .OrderByDescending(l => l.Base).ThenBy(l => l.Indice).FirstOrDefault();
                if (linea is null)
                {
                    continue;
                }

                linea.Importe += x;
                linea.Descuento += x;
                linea.Ajuste = x;
                return new ResultadoDeCuadre(true, e, linea.Indice, x);
            }
        }

        foreach (var linea in lineas.OrderByDescending(l => l.Base).ThenBy(l => l.Indice))
        {
            foreach (var x in CandidatosDeBase(lineas, linea, a))
            {
                if (Math.Abs(x) > tope || linea.Base + x <= 0)
                {
                    continue;
                }

                var prueba = linea.Copia();
                MoverBase(prueba, x);
                var conPrueba = lineas.Select(l => l.Indice == linea.Indice ? prueba : l).ToList();
                if (TotalEnCentavos(conPrueba) != totalDeLaVenta)
                {
                    continue;
                }

                MoverBase(linea, x);
                linea.Ajuste = x;
                return new ResultadoDeCuadre(true, e, linea.Indice, x);
            }
        }

        return new ResultadoDeCuadre(false, e, null, 0);
    }

    private static long SumaDeGrupos(IReadOnlyList<LineaEnTrabajo> lineas) =>
        Grupos(lineas).Where(g => g.Key.Factor == "Tasa").Sum(g => Micros.Centavos(g.Value.Importe));

    private static void MoverBase(LineaEnTrabajo linea, long x)
    {
        linea.Base += x;
        linea.Importe += x;
        foreach (var i in linea.Impuestos.Where(i => i.EsTasa))
        {
            i.Monto = Micros.Impuesto(linea.Base, i.Tasa);
        }
    }

    private static List<long> CandidatosDeBase(IReadOnlyList<LineaEnTrabajo> lineas, LineaEnTrabajo linea, long a)
    {
        var lista = new List<long> { Micros.Sube(a), Micros.Sube(a) + Micros.Centavo, -Micros.Baja(a), -Micros.Baja(a) - Micros.Centavo, 1, -1 };
        var grupos = Grupos(lineas);
        foreach (var i in linea.Impuestos.Where(i => i.EsTasa && i.Tasa > 0))
        {
            var g = grupos[(i.Impuesto, i.TipoFactor, i.Tasa)].Importe;
            var minimo = i.Monto + Micros.Sube(g);
            var maximo = i.Monto - Micros.Baja(g);

            // La menor base con base × tasa ≥ minimo − 0.5 µ, y la mayor con base × tasa < maximo + 0.5 µ (mitad hacia arriba).
            var menor = Micros.Techo((minimo * Micros.Peso) - (Micros.Peso / 2), i.Tasa);
            var mayor = Micros.Techo((maximo * Micros.Peso) + (Micros.Peso / 2), i.Tasa) - 1;
            lista.Add(menor - linea.Base);
            lista.Add(mayor - linea.Base);
        }

        return Ordenar(lista);
    }

    /// <summary>De menor a mayor valor absoluto; en empate, el positivo primero. Sin repetidos.</summary>
    private static List<long> Ordenar(IEnumerable<long> candidatos) =>
        [.. candidatos.Distinct().OrderBy(Math.Abs).ThenByDescending(x => x)];
}
