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
/// real declare su permiso o se marque sin sesión, y que coincida con lo que su módulo declaró.
/// En esta iteración solo se declara; la evaluación del permiso llega con la sesión.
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
        }
        catch (CadenaConexionInvalidaException excepcion)
        {
            problemas.Add(excepcion.Message);
        }

        foreach (var ruta in fuente.Endpoints.OfType<RouteEndpoint>())
        {
            Verificar(ruta, lista, problemas);
        }

        if (problemas.Count > 0)
        {
            throw new ArranqueInvalidoException(problemas);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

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
        var relativa = corte < 0 ? "/" : resto[corte..];

        var modulo = modulos.FirstOrDefault(m => m.Declaracion.Codigo == codigo);
        if (modulo is null)
        {
            problemas.Add($"La ruta {patron} no pertenece a ningún módulo cargado.");
            return;
        }

        if (metadato.Acceso.Permiso is { } permiso && !modulo.Declaracion.Permisos.Contains(permiso))
        {
            problemas.Add($"La ruta {patron} usa el permiso '{permiso}', que el módulo '{codigo}' no declara.");
        }

        var metodos = ruta.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
        foreach (var metodo in metodos)
        {
            var declarada = modulo.Declaracion.Rutas.FirstOrDefault(r =>
                string.Equals(r.Metodo, metodo, StringComparison.OrdinalIgnoreCase) && r.Patron == relativa);
            if (declarada is null)
            {
                problemas.Add($"La ruta {metodo} {patron} no está en la declaración del módulo '{codigo}'.");
            }
            else if (declarada.Acceso != metadato.Acceso)
            {
                problemas.Add($"La ruta {metodo} {patron} tiene un acceso distinto al declarado por el módulo '{codigo}'.");
            }
        }
    }
}
