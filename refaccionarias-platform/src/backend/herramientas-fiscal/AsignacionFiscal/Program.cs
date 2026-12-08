using System.Globalization;

namespace Plataforma.Herramientas.AsignacionFiscal;

/// <summary>Punto de entrada (clase propia, no instrucciones de nivel superior; mismo estilo que herramientas-demo).</summary>
public static class Entrada
{
    public const int Correcto = 0;
    public const int ConProblemas = 1;
    public const int UsoIncorrecto = 2;

    public static int Main(string[] args) => Ejecutar(args, Console.Out, Console.Error, DateOnly.FromDateTime(DateTime.Today));

    public static int Ejecutar(string[] args, TextWriter salida, TextWriter errores, DateOnly hoy)
    {
        try
        {
            if (args.Length == 0)
            {
                throw new UsoIncorrectoException("Comandos: hoja-contador, expandir, reporte.");
            }

            return args[0] switch
            {
                "hoja-contador" => HojaContador(Opciones.Leer(args, ["catalogo", "salida"], []), salida),
                "expandir" => ExpandirCatalogo(
                    Opciones.Leer(args, ["catalogo", "hoja", "excepciones", "catalogo-sat-productos", "catalogo-sat-unidades", "salida"], ["fecha"]), salida, hoy),
                "reporte" => ReportarCatalogo(Opciones.Leer(args, ["catalogo-con-datos-fiscales"], ["catalogo-sat-productos", "catalogo-sat-unidades", "familias", "salida", "fecha"]), salida, hoy),
                _ => throw new UsoIncorrectoException("Comando desconocido. Comandos: hoja-contador, expandir, reporte."),
            };
        }
        catch (UsoIncorrectoException e)
        {
            errores.WriteLine(e.Message);
            return UsoIncorrecto;
        }
        catch (IOException)
        {
            errores.WriteLine("No se pudo leer o escribir un archivo.");
            return UsoIncorrecto;
        }
        catch (UnauthorizedAccessException)
        {
            errores.WriteLine("Sin permiso para leer o escribir un archivo.");
            return UsoIncorrecto;
        }
    }

    private static int HojaContador(Opciones o, TextWriter salida)
    {
        var tabla = LectorCsv.LeerArchivo(o.Requerida("catalogo"), "el catálogo");
        var grupos = Agrupador.Agrupar(LectorDeCatalogo.Leer(tabla));
        var filas = grupos.Select(g => (IReadOnlyList<string>)
        [
            g.Nombre,
            Num(g.Cantidad),
            Ejemplo(g, 0),
            Ejemplo(g, 1),
            Ejemplo(g, 2),
            string.Empty,
            string.Empty,
            string.Empty,
            g.Inferida ? "familia inferida, revisar" : string.Empty,
        ]).ToList();
        var carpeta = Directory.CreateDirectory(o.Requerida("salida")).FullName;
        EscritorCsv.EscribirArchivo(
            Path.Combine(carpeta, "hoja-por-familia.csv"),
            EscritorCsv.Escribir(["familia", "cantidad", "ejemplo1", "ejemplo2", "ejemplo3", Columnas.Clave, Columnas.Unidad, Columnas.Tasa, "nota"], filas),
            conBom: true);
        EscritorCsv.EscribirArchivo(
            Path.Combine(carpeta, "excepciones-por-producto.csv"),
            EscritorCsv.Escribir(["codigo", Columnas.Clave, Columnas.Unidad, Columnas.Tasa], []),
            conBom: true);
        salida.WriteLine($"Productos: {tabla.Filas.Count}. Familias: {grupos.Count} (inferidas: {grupos.Count(g => g.Inferida)}).");
        return Entrada.Correcto;
    }

    private static int ExpandirCatalogo(Opciones o, TextWriter salida, DateOnly hoy)
    {
        var fecha = o.Fecha(hoy);
        var productos = LectorDeCatalogo.Leer(LectorCsv.LeerArchivo(o.Requerida("catalogo"), "el catálogo"));
        var hoja = LectorCsv.LeerArchivo(o.Requerida("hoja"), "la hoja por familia");
        var excepciones = LectorCsv.LeerArchivo(o.Requerida("excepciones"), "el archivo de excepciones");
        var sat = CatalogoSat.Cargar(o.Requerida("catalogo-sat-productos"), "el catálogo SAT de productos");
        var unidades = CatalogoSat.Cargar(o.Requerida("catalogo-sat-unidades"), "el catálogo SAT de unidades");
        var r = Expansion.Expandir(productos, hoja, excepciones, sat, unidades, fecha);

        var carpeta = Directory.CreateDirectory(o.Requerida("salida")).FullName;
        EscritorCsv.EscribirArchivo(Path.Combine(carpeta, "catalogo-con-datos-fiscales.csv"), EscritorCsv.Escribir(Columnas.Plantilla, r.Filas), conBom: false);
        EscritorCsv.EscribirArchivo(
            Path.Combine(carpeta, "familia-por-producto.csv"),
            EscritorCsv.Escribir(["codigo", "familia"], r.Familias.Select(f => (IReadOnlyList<string>)[f.Codigo, f.Familia])),
            conBom: false);
        EscritorCsv.EscribirArchivo(
            Path.Combine(carpeta, "problemas-de-expansion.csv"),
            EscritorCsv.Escribir(["codigo", "campo", "valor", "motivo", "origen"], r.Problemas.Select(p => (IReadOnlyList<string>)[p.Codigo, p.Campo, p.Valor, Columnas.Motivo(p.Motivo), p.Origen])),
            conBom: false);
        salida.WriteLine($"Productos: {r.Filas.Count}. Problemas: {r.Problemas.Count} (huecos: {r.Problemas.Count(p => p.Motivo == MotivoProblema.Hueco)}). Familias de la hoja sin productos: {r.FamiliasSinProductos}.");
        return r.Problemas.Count == 0 ? Entrada.Correcto : Entrada.ConProblemas;
    }

    private static int ReportarCatalogo(Opciones o, TextWriter salida, DateOnly hoy)
    {
        var catalogo = LectorCsv.LeerArchivo(o.Requerida("catalogo-con-datos-fiscales"), "el catálogo con datos fiscales");
        var productosSat = o.Opcional("catalogo-sat-productos") is { } p ? CatalogoSat.Cargar(p, "el catálogo SAT de productos") : null;
        var unidadesSat = o.Opcional("catalogo-sat-unidades") is { } u ? CatalogoSat.Cargar(u, "el catálogo SAT de unidades") : null;
        var familias = o.Opcional("familias") is { } f ? LectorCsv.LeerArchivo(f, "el archivo de familias") : null;
        var r = Reporte.Generar(catalogo, familias, productosSat, unidadesSat, o.Fecha(hoy));

        if (o.Opcional("salida") is { } carpetaSalida)
        {
            var carpeta = Directory.CreateDirectory(carpetaSalida).FullName;
            EscritorCsv.EscribirArchivo(
                Path.Combine(carpeta, "reporte-detalle.csv"),
                EscritorCsv.Escribir(["codigo", "campo", "valor", "motivo"], r.Detalle.Select(d => (IReadOnlyList<string>)[d.Codigo, d.Campo, d.Valor, Columnas.Motivo(d.Motivo)])),
                conBom: false);
            EscritorCsv.EscribirArchivo(Path.Combine(carpeta, "reporte-por-familia.csv"), EscritorCsv.Escribir(Reporte.EncabezadoPorFamilia, r.PorFamilia), conBom: false);
        }

        salida.WriteLine($"Productos: {r.Productos}. Huecos: {r.Huecos}. Claves inválidas o vencidas: {r.Invalidas}. Tasas fuera de lista: {r.TasasFueraDeLista}. Códigos duplicados: {r.Duplicados}.");
        if (productosSat is null || unidadesSat is null)
        {
            salida.WriteLine("Sin catálogo SAT: solo se validó el formato de las claves.");
        }

        return r.Total == 0 ? Entrada.Correcto : Entrada.ConProblemas;
    }

    private static string Ejemplo(GrupoFamilia g, int i) => i < g.Productos.Count ? g.Productos[i].Nombre : string.Empty;

    private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Opciones <c>--nombre valor</c>; una opción desconocida, repetida o sin valor es uso incorrecto.</summary>
public sealed class Opciones
{
    private readonly Dictionary<string, string> _valores = new(StringComparer.Ordinal);

    public static Opciones Leer(string[] args, string[] requeridas, string[] opcionales)
    {
        var o = new Opciones();
        for (var i = 1; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new UsoIncorrectoException("Opción sin valor o mal escrita.");
            }

            var nombre = args[i][2..];
            if (!requeridas.Contains(nombre) && !opcionales.Contains(nombre))
            {
                throw new UsoIncorrectoException($"Opción desconocida: --{nombre}.");
            }

            if (!o._valores.TryAdd(nombre, args[i + 1]))
            {
                throw new UsoIncorrectoException($"Opción repetida: --{nombre}.");
            }
        }

        var falta = requeridas.FirstOrDefault(r => !o._valores.ContainsKey(r));
        return falta is null ? o : throw new UsoIncorrectoException($"Falta la opción --{falta}.");
    }

    public string Requerida(string nombre) => _valores[nombre];

    public string? Opcional(string nombre) => _valores.GetValueOrDefault(nombre);

    public DateOnly Fecha(DateOnly porOmision) =>
        Opcional("fecha") is not { } f ? porOmision
        : DateOnly.TryParseExact(f, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw new UsoIncorrectoException("--fecha debe ser AAAA-MM-DD.");
}
