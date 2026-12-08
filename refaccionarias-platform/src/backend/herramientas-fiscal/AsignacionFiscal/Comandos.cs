namespace Plataforma.Herramientas.AsignacionFiscal;

public sealed record Problema(string Codigo, string Campo, string Valor, MotivoProblema Motivo, string Origen);

public static class Columnas
{
    public const string Clave = "clave_prod_serv_sat";
    public const string Unidad = "clave_unidad_sat";
    public const string Tasa = "tasa_iva";

    public static readonly string[] Fiscales = [Clave, Unidad, Tasa];

    /// <summary>Columnas de la plantilla de captura (docs/propuestas/fis/plantilla-captura-productos.csv).</summary>
    public static readonly string[] Plantilla =
        ["codigo", "nombre", "tipo", "unidad", Clave, Unidad, Tasa, "precio_lista", "costo", "existencia_inicial"];

    public static string Motivo(MotivoProblema m) => m switch
    {
        MotivoProblema.Hueco => "falta",
        MotivoProblema.Formato => "formato_invalido",
        MotivoProblema.NoExiste => "no_existe_en_catalogo_sat",
        MotivoProblema.Vencida => "vencida",
        MotivoProblema.AunNoVigente => "aun_no_vigente",
        MotivoProblema.TasaFueraDeLista => "tasa_fuera_de_lista",
        MotivoProblema.CodigoDuplicado => "codigo_duplicado",
        _ => "excepcion_sin_producto",
    };
}

public sealed record ResultadoDeExpansion(
    IReadOnlyList<IReadOnlyList<string>> Filas,
    IReadOnlyList<(string Codigo, string Familia)> Familias,
    IReadOnlyList<Problema> Problemas,
    int FamiliasSinProductos);

public static class Expansion
{
    /// <summary>Aplica la hoja por familia; las excepciones mandan sobre la familia; cada clave se valida y la inválida no se escribe.</summary>
    public static ResultadoDeExpansion Expandir(
        IReadOnlyList<Producto> productos, TablaCsv hoja, TablaCsv excepciones, CatalogoSat productosSat, CatalogoSat unidadesSat, DateOnly fecha)
    {
        var porFamilia = LeerPorLlave(hoja, "familia", "la hoja por familia", Texto.Normalizar);
        var porCodigo = LeerPorLlave(excepciones, "codigo", "el archivo de excepciones", c => c.Trim());
        var problemas = new List<Problema>();
        var filas = new List<IReadOnlyList<string>>();
        var familias = new List<(string, string)>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var familiasUsadas = new HashSet<string>(StringComparer.Ordinal);

        foreach (var p in productos)
        {
            var (clave, nombre, _) = Agrupador.FamiliaDe(p);
            familiasUsadas.Add(clave);
            var valores = new Dictionary<string, string>(StringComparer.Ordinal) { [Columnas.Clave] = string.Empty, [Columnas.Unidad] = string.Empty, [Columnas.Tasa] = string.Empty };
            var origen = "sin_asignar";
            if (porFamilia.TryGetValue(clave, out var deFamilia))
            {
                origen = "familia";
                foreach (var c in Columnas.Fiscales)
                {
                    valores[c] = deFamilia.Valor(c);
                }
            }

            if (porCodigo.TryGetValue(p.Codigo, out var deExcepcion))
            {
                foreach (var c in Columnas.Fiscales.Where(c => deExcepcion.Valor(c).Length > 0))
                {
                    valores[c] = deExcepcion.Valor(c);
                    origen = "excepcion";
                }
            }

            if (!vistos.Add(p.Codigo))
            {
                problemas.Add(new Problema(p.Codigo, "codigo", string.Empty, MotivoProblema.CodigoDuplicado, origen));
            }

            ValidarYAnotar(p.Codigo, valores, origen, productosSat, unidadesSat, fecha, problemas);
            filas.Add([p.Codigo, p.Nombre, p.Tipo, p.Unidad, valores[Columnas.Clave], valores[Columnas.Unidad], valores[Columnas.Tasa], string.Empty, string.Empty, string.Empty]);
            familias.Add((p.Codigo, nombre));
        }

        var codigos = new HashSet<string>(productos.Select(p => p.Codigo), StringComparer.OrdinalIgnoreCase);
        problemas.AddRange(porCodigo.Keys.Where(k => !codigos.Contains(k))
            .Select(k => new Problema(k, "codigo", string.Empty, MotivoProblema.ExcepcionSinProducto, "excepcion")));
        return new ResultadoDeExpansion(filas, familias, problemas, porFamilia.Keys.Count(k => !familiasUsadas.Contains(k)));
    }

    private static void ValidarYAnotar(
        string codigo, Dictionary<string, string> valores, string origen, CatalogoSat productosSat, CatalogoSat unidadesSat, DateOnly fecha, List<Problema> problemas)
    {
        foreach (var campo in Columnas.Fiscales)
        {
            var valor = valores[campo];
            MotivoProblema? motivo;
            if (valor.Length == 0)
            {
                motivo = MotivoProblema.Hueco;
            }
            else if (campo == Columnas.Tasa)
            {
                var tasa = ValidadorFiscal.NormalizarTasa(valor);
                motivo = tasa is null ? MotivoProblema.TasaFueraDeLista : null;
                valores[campo] = tasa ?? valor;
            }
            else
            {
                motivo = campo == Columnas.Clave
                    ? ValidadorFiscal.ValidarClaveProducto(valor, productosSat, fecha)
                    : ValidadorFiscal.ValidarClaveUnidad(valor, unidadesSat, fecha);
            }

            if (motivo is { } m)
            {
                problemas.Add(new Problema(codigo, campo, valor, m, origen));
                valores[campo] = string.Empty;
            }
        }
    }

    private static Dictionary<string, TablaFila> LeerPorLlave(TablaCsv tabla, string columnaLlave, string nombre, Func<string, string> normalizar)
    {
        foreach (var c in Columnas.Fiscales.Append(columnaLlave))
        {
            if (!tabla.Tiene(c))
            {
                throw new UsoIncorrectoException($"Falta la columna {c} en {nombre}.");
            }
        }

        var resultado = new Dictionary<string, TablaFila>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < tabla.Filas.Count; i++)
        {
            var llave = normalizar(tabla.Valor(tabla.Filas[i], columnaLlave));
            if (llave.Length == 0)
            {
                continue;
            }

            if (!resultado.TryAdd(llave, new TablaFila(tabla, tabla.Filas[i])))
            {
                throw new UsoIncorrectoException($"Llave repetida en {nombre} (línea {i + 2}).");
            }
        }

        return resultado;
    }

    private sealed record TablaFila(TablaCsv Tabla, IReadOnlyList<string> Fila)
    {
        public string Valor(string columna) => Tabla.Valor(Fila, columna);
    }
}

public sealed record ResultadoDeReporte(
    int Productos, int Huecos, int Invalidas, int Duplicados, int TasasFueraDeLista,
    IReadOnlyList<Problema> Detalle, IReadOnlyList<IReadOnlyList<string>> PorFamilia)
{
    public int Total => Huecos + Invalidas + Duplicados + TasasFueraDeLista;
}

public static class Reporte
{
    public static readonly string[] EncabezadoPorFamilia = ["familia", "productos", "completos", "con_huecos", "con_claves_invalidas"];

    public static ResultadoDeReporte Generar(
        TablaCsv catalogo, TablaCsv? familias, CatalogoSat? productosSat, CatalogoSat? unidadesSat, DateOnly fecha)
    {
        foreach (var c in Columnas.Fiscales.Append("codigo"))
        {
            if (!catalogo.Tiene(c))
            {
                throw new UsoIncorrectoException($"Falta la columna {c} en el catálogo con datos fiscales.");
            }
        }

        var familiaDe = familias is null || !familias.Tiene("codigo") || !familias.Tiene("familia")
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : familias.Filas.GroupBy(f => familias.Valor(f, "codigo"), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => familias.Valor(g.First(), "familia"), StringComparer.OrdinalIgnoreCase);

        var detalle = new List<Problema>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int huecos = 0, invalidas = 0, duplicados = 0, tasas = 0;
        var resumen = new SortedDictionary<string, int[]>(StringComparer.Ordinal);

        foreach (var fila in catalogo.Filas)
        {
            var codigo = catalogo.Valor(fila, "codigo");
            var antes = detalle.Count;
            if (!vistos.Add(codigo))
            {
                duplicados++;
                detalle.Add(new Problema(codigo, "codigo", string.Empty, MotivoProblema.CodigoDuplicado, string.Empty));
            }

            var conHueco = false;
            var conInvalida = false;
            foreach (var campo in Columnas.Fiscales)
            {
                var valor = catalogo.Valor(fila, campo);
                MotivoProblema? motivo = valor.Length == 0 ? MotivoProblema.Hueco : campo switch
                {
                    Columnas.Clave => ValidadorFiscal.ValidarClaveProducto(valor, productosSat, fecha),
                    Columnas.Unidad => ValidadorFiscal.ValidarClaveUnidad(valor, unidadesSat, fecha),
                    _ => ValidadorFiscal.NormalizarTasa(valor) is null ? MotivoProblema.TasaFueraDeLista : null,
                };
                if (motivo is not { } m)
                {
                    continue;
                }

                detalle.Add(new Problema(codigo, campo, valor, m, string.Empty));
                if (m == MotivoProblema.Hueco)
                {
                    huecos++;
                    conHueco = true;
                }
                else if (m == MotivoProblema.TasaFueraDeLista)
                {
                    tasas++;
                    conInvalida = true;
                }
                else
                {
                    invalidas++;
                    conInvalida = true;
                }
            }

            var familia = familiaDe.TryGetValue(codigo, out var f) ? f : "(sin familia)";
            if (!resumen.TryGetValue(familia, out var r))
            {
                resumen[familia] = r = new int[4];
            }

            r[0]++;
            r[1] += detalle.Count == antes ? 1 : 0;
            r[2] += conHueco ? 1 : 0;
            r[3] += conInvalida ? 1 : 0;
        }

        var porFamilia = resumen.Select(kv => (IReadOnlyList<string>)[kv.Key, Num(kv.Value[0]), Num(kv.Value[1]), Num(kv.Value[2]), Num(kv.Value[3])]).ToList();
        return new ResultadoDeReporte(catalogo.Filas.Count, huecos, invalidas, duplicados, tasas, detalle, porFamilia);
    }

    private static string Num(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
