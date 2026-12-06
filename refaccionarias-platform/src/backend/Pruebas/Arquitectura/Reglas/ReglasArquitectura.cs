using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NetArchTest.Rules;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>Resultado de una regla: cumple, o la lista de lo que la viola.</summary>
public sealed record ResultadoRegla(string Regla, IReadOnlyList<string> Violaciones)
{
    public bool Cumple => Violaciones.Count == 0;

    public override string ToString() => Cumple ? $"{Regla}: cumple" : $"{Regla}: {string.Join("; ", Violaciones)}";
}

/// <summary>
/// Reglas de arquitectura de arquitectura-modular §2 (NFR-MAN-01, NFR-MAN-02). Cada regla recibe el prefijo raíz
/// de los espacios de nombres (<c>Plataforma</c> en el código real) para poder correrse también sobre casos
/// deliberadamente incorrectos y demostrar que la prueba falla.
/// </summary>
public static partial class ReglasArquitectura
{
    private static readonly string[] CapasInternas = ["Dominio", "Aplicacion", "Infraestructura", "Api"];

    /// <summary>Espacio de nombres raíz del módulo. NetArchTest compara espacios de nombres completos, sin punto final.</summary>
    private static string Ns(string raiz, ModuloDef modulo) => $"{raiz}.{modulo.Nombre}";

    private static List<string> Violan(IEnumerable<Assembly> ensamblados, string origen, string[] prohibidos)
    {
        if (prohibidos.Length == 0)
        {
            return [];
        }

        var resultado = Types.InAssemblies(ensamblados)
            .That().ResideInNamespaceStartingWith(origen)
            .ShouldNot().HaveDependencyOnAny(prohibidos)
            .GetResult();
        return [.. resultado.FailingTypeNames ?? []];
    }

    /// <summary>(a) Un módulo solo referencia de otro su proyecto de contratos.</summary>
    public static ResultadoRegla SoloContratosAjenos(IEnumerable<Assembly> ensamblados, string raiz, ModuloDef modulo)
    {
        var ajenos = TablaDeModulos.Todos.Where(m => m != modulo)
            .SelectMany(m => CapasInternas.Select(capa => $"{raiz}.{m.Nombre}.{capa}"))
            .ToArray();
        return new ResultadoRegla($"(a) {modulo.Nombre} solo usa contratos ajenos", Violan(ensamblados, Ns(raiz, modulo), ajenos));
    }

    /// <summary>(b) Un módulo solo depende de los módulos del grafo permitido (directos o transitivos).</summary>
    public static ResultadoRegla SoloGrafoPermitido(IEnumerable<Assembly> ensamblados, string raiz, ModuloDef modulo)
    {
        var permitidos = TablaDeModulos.Permitidos(modulo);
        var prohibidos = TablaDeModulos.Todos
            .Where(m => m != modulo && !permitidos.Contains(m.Codigo))
            .Select(m => Ns(raiz, m))
            .ToArray();
        return new ResultadoRegla($"(b) {modulo.Nombre} solo depende del grafo permitido", Violan(ensamblados, Ns(raiz, modulo), prohibidos));
    }

    /// <summary>(d) Dominio y aplicación no dependen de infraestructura ni de la API.</summary>
    public static ResultadoRegla CapasLimpias(IEnumerable<Assembly> ensamblados, string raiz, ModuloDef modulo)
    {
        var ns = Ns(raiz, modulo);
        string[] prohibidos = [ns + ".Infraestructura", ns + ".Api"];
        var lista = ensamblados.ToList();
        var violaciones = Violan(lista, ns + ".Dominio", prohibidos);
        violaciones.AddRange(Violan(lista, ns + ".Aplicacion", prohibidos));
        return new ResultadoRegla($"(d) {modulo.Nombre}: dominio y aplicación no dependen de infraestructura ni de la API", violaciones);
    }

    public static IReadOnlyList<Type> TiposDe(IEnumerable<Assembly> ensamblados, string prefijoEspacio) =>
        [.. ensamblados.SelectMany(a => a.GetTypes()).Where(t => t.Namespace?.StartsWith(prefijoEspacio, StringComparison.Ordinal) == true)];

    // ---- (c) el núcleo no conoce el giro ----

    /// <summary>Palabras del giro que no pueden aparecer en CORE (NFR-MAN-02, CLAUDE.md regla 2). Se comparan palabras completas, sin acentos.</summary>
    public static IReadOnlySet<string> PalabrasProhibidas { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        // Venta (arquitectura-core.md §1: producto, venta, vehículo, parte, orden de servicio, factura)
        "venta", "ventas",
        // Producto, parte y refacción
        "producto", "productos", "parte", "partes", "autoparte", "autopartes", "refaccion", "refacciones",
        "refaccionaria", "refaccionarias", "oem", "aftermarket", "llanta", "llantas", "balata", "balatas",
        "amortiguador", "amortiguadores", "carroceria", "chasis", "kilometraje", "odometro",
        // Vehículo
        "vehiculo", "vehiculos", "vehicular", "vehiculares", "automovil", "automoviles", "automotriz", "automotrices",
        "automotor", "automotores", "camioneta", "camionetas", "vin", "placa", "placas",
        // Taller
        "taller", "talleres", "mecanico", "mecanicos", "mecanica",
        // Fiscal de México
        "cfdi", "sat", "rfc", "pac", "timbre", "timbres", "timbrado", "timbrar", "timbrada", "timbrados",
        "factura", "facturas", "facturar", "facturado", "facturada", "facturados", "facturadas", "facturando",
        "facturan", "facture", "facturacion", "facturaciones", "autofactura", "autofacturas", "autofacturacion",
    };

    private const string ConAcento = "áéíóúüñÁÉÍÓÚÜÑ";
    private const string SinAcento = "aeiouunAEIOUUN";

    [GeneratedRegex("[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+")]
    private static partial Regex Palabra();

    public static IReadOnlyList<string> Palabras(string texto)
    {
        // Sin Normalize: con InvariantGlobalization no descompone los acentos.
        var sinAcentos = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            var i = ConAcento.IndexOf(c, StringComparison.Ordinal);
            sinAcentos.Append(i < 0 ? c : SinAcento[i]);
        }

        return [.. Palabra().Matches(sinAcentos.ToString()).Select(m => m.Value.ToLowerInvariant())];
    }

    /// <summary>Palabras prohibidas que aparecen en <paramref name="texto"/> (un identificador, una línea, un archivo).</summary>
    public static IReadOnlyList<string> BuscarGiro(string texto)
    {
        var palabras = Palabras(texto);
        var halladas = palabras.Where(PalabrasProhibidas.Contains).ToList();
        for (var i = 0; i + 2 < palabras.Count; i++)
        {
            if (palabras[i] is "orden" or "ordenes" && palabras[i + 1] == "de" && palabras[i + 2] == "servicio")
            {
                halladas.Add("orden de servicio");
            }
        }

        for (var i = 0; i + 1 < palabras.Count; i++)
        {
            if (palabras[i] is "orden" or "ordenes" && palabras[i + 1] == "servicio")
            {
                halladas.Add("orden servicio");
            }
        }

        return halladas;
    }

    /// <summary>Nombres de espacios, tipos y miembros de los tipos bajo <paramref name="prefijoEspacio"/>.</summary>
    public static ResultadoRegla NombresSinGiro(IEnumerable<Assembly> ensamblados, string prefijoEspacio)
    {
        const BindingFlags Todo = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var violaciones = new List<string>();
        foreach (var tipo in TiposDe(ensamblados, prefijoEspacio))
        {
            var nombres = new List<string> { tipo.FullName ?? tipo.Name };
            nombres.AddRange(tipo.GetMembers(Todo).Select(m => $"{tipo.FullName}.{m.Name}"));
            foreach (var nombre in nombres)
            {
                violaciones.AddRange(BuscarGiro(nombre).Select(p => $"'{p}' en {nombre}"));
            }
        }

        return new ResultadoRegla("(c) nombres del núcleo sin giro", violaciones);
    }

    /// <summary>
    /// Única excepción de la regla (c) (IT-388, DEC-159): los nombres de los roles de origen de la segunda entrega, que son datos de la matriz de permisos y no lógica, viven en un guion
    /// de CORE con el patrón de <c>core/0012</c>. Se quita del texto solo esa lista exacta de nombres y solo en ese archivo; cualquier otra mención del giro, ahí o en otro archivo, falla.
    /// </summary>
    public static IReadOnlyList<(string Archivo, string[] Nombres)> RolesDeOrigenDelGiro { get; } =
        [("core/0016_roles_semilla_de_la_segunda_entrega.sql", ["Jefe de taller", "Mecánico"])];

    /// <summary>Código fuente y guiones SQL de una carpeta: ni el nombre de los archivos ni su texto mencionan el giro.</summary>
    public static ResultadoRegla ArchivosSinGiro(string carpeta)
    {
        var violaciones = new List<string>();
        if (Directory.Exists(carpeta))
        {
            var archivos = Directory.EnumerateFiles(carpeta, "*.*", SearchOption.AllDirectories)
                .Where(a => a.EndsWith(".cs", StringComparison.Ordinal) || a.EndsWith(".sql", StringComparison.Ordinal))
                .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                         && !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
            foreach (var archivo in archivos)
            {
                violaciones.AddRange(BuscarGiro(Path.GetFileName(archivo)).Select(p => $"'{p}' en el nombre de {archivo}"));
                var texto = File.ReadAllText(archivo);
                foreach (var nombre in RolesDeOrigenDelGiro.Where(r => archivo.Replace('\\', '/').EndsWith("/" + r.Archivo, StringComparison.Ordinal)).SelectMany(r => r.Nombres))
                {
                    texto = texto.Replace($"'{nombre}'", "''", StringComparison.Ordinal);
                }

                violaciones.AddRange(BuscarGiro(texto).Distinct().Select(p => $"'{p}' en {archivo}"));
            }
        }

        return new ResultadoRegla("(c) archivos del núcleo sin giro", violaciones);
    }

    // ---- (e) los permisos de las rutas están declarados (hueco 5 de SC-010) ----

    /// <summary>
    /// Todo permiso usado en una ruta de un módulo está declarado en su <see cref="Plataforma.Compartido.Modulos.ModuloDeclaracion"/>, y
    /// toda ruta declara una de las tres formas de acceso. Mapea las rutas reales de cada módulo sobre un enrutador vacío, sin servidor.
    /// </summary>
    public static ResultadoRegla PermisosDeRutasDeclarados(IEnumerable<Plataforma.Compartido.Modulos.IModulo> modulos)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        var lista = modulos.ToList();
        var violaciones = new List<string>();

        // Se construye el anfitrión real (sin iniciarlo) con los módulos dados, para que el enrutador conozca los tipos de los
        // manejadores; las rutas que se revisan son las que de verdad se mapearían.
        var aplicacion = Plataforma.Anfitrion.Sucursal.AnfitrionSucursal.Construir(Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(), lista);
        var rutas = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
            .GetRequiredService<Plataforma.Anfitrion.Sucursal.Arranque.FuenteDeRutas>(aplicacion.Services).Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>().ToList();
        foreach (var modulo in lista)
        {
            var prefijo = $"/api/v1/{modulo.Declaracion.Codigo}/";
            var delModulo = rutas.Where(r => r.RoutePattern.RawText?.StartsWith(prefijo, StringComparison.Ordinal) == true).ToList();
            foreach (var ruta in delModulo)
            {
                var patron = ruta.RoutePattern.RawText;
                var acceso = ruta.Metadata.GetMetadata<Plataforma.Compartido.Modulos.MetadatoAcceso>()?.Acceso;
                if (acceso is null || !acceso.EsValido)
                {
                    violaciones.Add($"La ruta {patron} del módulo '{modulo.Declaracion.Codigo}' no declara su acceso.");
                }
                else if (acceso.Permiso is { } permiso && !Plataforma.Compartido.Modulos.PermisosUsables.PuedeUsar(modulo.Declaracion, permiso, lista.Select(m => m.Declaracion)))
                {
                    violaciones.Add($"La ruta {patron} usa el permiso '{permiso}', que el módulo '{modulo.Declaracion.Codigo}' no declara.");
                }
            }
        }

        // Un módulo recién registrado puede no tener rutas todavía (IT-037); la regla solo sería vacía si ninguno las tuviera.
        if (rutas.Count == 0)
        {
            violaciones.Add("Ningún módulo mapeó ninguna ruta: la regla no vigilaría nada.");
        }

        return new ResultadoRegla("(e) todo permiso usado en una ruta está declarado por su módulo", violaciones);
    }

    /// <summary>Carpeta <c>refaccionarias-platform</c>, la que contiene <c>src</c> y <c>database</c>.</summary>
    public static string RaizDePlataforma()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "Plataforma.sln")))
        {
            directorio = directorio.Parent;
        }

        return directorio?.Parent?.Parent?.FullName ?? throw new InvalidOperationException("No se encontró Plataforma.sln hacia arriba.");
    }
}
