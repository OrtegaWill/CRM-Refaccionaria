using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Anfitrion.Sucursal.Arranque;

/// <summary>El servidor no puede arrancar con la declaración de módulos o de rutas incumplida.</summary>
public sealed class ArranqueInvalidoException(IReadOnlyList<string> problemas)
    : InvalidOperationException("El arranque se detuvo: " + string.Join(" | ", problemas))
{
    public IReadOnlyList<string> Problemas { get; } = problemas;
}

/// <summary>
/// Da acceso a las rutas realmente mapeadas. La aplicación web las guarda en su propia fuente de datos,
/// que el contenedor de servicios no ve, por eso el anfitrión se la entrega aquí al construirse.
/// </summary>
public sealed class FuenteDeRutas
{
    private IEndpointRouteBuilder? _constructor;

    internal void Asignar(IEndpointRouteBuilder constructor) => _constructor = constructor;

    public IEnumerable<Endpoint> Endpoints =>
        (_constructor ?? throw new InvalidOperationException("La fuente de rutas no se asignó."))
        .DataSources.SelectMany(d => d.Endpoints);
}

/// <summary>
/// Primera verificación del arranque (SPEC-CORE-001 §9): valida el grafo de módulos, el formato del identificador en la cadena de conexión (ADR-014 D3) y exige que toda ruta
/// real declare su permiso o se marque sin sesión (DEC-067: la ruta se declara una sola vez, al mapearla, con
/// <c>.ConPermiso(...)</c> o <c>.SinSesion()</c>) y que el permiso exista en la declaración de su módulo.
/// Por ahora solo se declara; la evaluación del permiso llega con la sesión. La marca de lectura histórica solo va en rutas GET fuera de
/// CORE y SYN (D-12; DEC-212).
/// </summary>
public sealed class VerificadorArranque(IEnumerable<IModulo> modulos, FuenteDeRutas fuente, IConfiguration configuracion) : IHostedService
{
    private const string Prefijo = "/api/v1/";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var lista = modulos.ToList();
        ValidadorModulos.Validar(lista.Select(m => m.Declaracion));

        var problemas = new List<string>();
        try
        {
            CadenaConexionPlataforma.Validar(configuracion[ClavesConfiguracion.CadenaConexion]);
            CadenaConexionPlataforma.Validar(configuracion[CuentasDeBaseDeDatos.CadenaMigrar]);
        }
        catch (CadenaConexionInvalidaException excepcion)
        {
            problemas.Add(excepcion.Message);
        }

        problemas.AddRange(VerificarRutas(fuente.Endpoints.OfType<RouteEndpoint>(), lista));

        if (problemas.Count > 0)
        {
            throw new ArranqueInvalidoException(problemas);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Los problemas de declaración de las rutas dadas; vacío si todas cumplen. Lo usa el arranque y lo prueban las pruebas de la marca.</summary>
    public static IReadOnlyList<string> VerificarRutas(IEnumerable<RouteEndpoint> rutas, IReadOnlyList<IModulo> modulos)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        ArgumentNullException.ThrowIfNull(modulos);
        var lista = modulos.ToList();
        var problemas = new List<string>();
        foreach (var ruta in rutas)
        {
            Verificar(ruta, lista, problemas);
        }

        return problemas;
    }

    private static void Verificar(RouteEndpoint ruta, List<IModulo> modulos, List<string> problemas)
    {
        var patron = ruta.RoutePattern.RawText ?? string.Empty;
        var metadato = ruta.Metadata.GetMetadata<MetadatoAcceso>();

        if (metadato is null || !metadato.Acceso.EsValido)
        {
            problemas.Add($"La ruta {patron} no declara permiso ni se marca sin sesión.");
            return;
        }

        if (!patron.StartsWith(Prefijo, StringComparison.Ordinal))
        {
            problemas.Add($"La ruta {patron} está fuera de {Prefijo}{{modulo}}.");
            return;
        }

        var resto = patron[Prefijo.Length..];
        var corte = resto.IndexOf('/', StringComparison.Ordinal);
        var codigo = corte < 0 ? resto : resto[..corte];

        var modulo = modulos.FirstOrDefault(m => m.Declaracion.Codigo == codigo);
        if (modulo is null)
        {
            problemas.Add($"La ruta {patron} no pertenece a ningún módulo cargado.");
            return;
        }

        if (metadato.Acceso.Permiso is { } permiso && !PermisosUsables.PuedeUsar(modulo.Declaracion, permiso, modulos.Select(m => m.Declaracion)))
        {
            problemas.Add($"La ruta {patron} usa el permiso '{permiso}', que el módulo '{codigo}' no declara.");
        }

        VerificarLecturaHistorica(ruta, patron, codigo, problemas);
    }

    /// <summary>
    /// La marca de lectura histórica (D-12; DEC-212) solo cabe en una ruta que admite únicamente <c>GET</c>, y no en CORE ni SYN, que no se
    /// deshabilitan. Con la marca mal puesta el servidor no arranca.
    /// </summary>
    private static void VerificarLecturaHistorica(RouteEndpoint ruta, string patron, string codigo, List<string> problemas)
    {
        if (ruta.Metadata.GetMetadata<MetadatoLecturaHistorica>() is null)
        {
            return;
        }

        var metodos = ruta.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
        if (metodos.Count != 1 || !HttpMethods.IsGet(metodos[0]))
        {
            problemas.Add($"La ruta {patron} lleva la marca de lectura histórica y no es solo GET ({string.Join(", ", metodos)}).");
        }

        if (codigo is "core" or "syn")
        {
            problemas.Add($"La ruta {patron} lleva la marca de lectura histórica y su módulo '{codigo}' no se deshabilita.");
        }
    }
}
