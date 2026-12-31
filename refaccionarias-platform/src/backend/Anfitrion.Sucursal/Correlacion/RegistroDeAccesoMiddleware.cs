using System.Diagnostics;
using System.Text.RegularExpressions;
namespace Plataforma.Anfitrion.Sucursal.Registro;

/// <summary>
/// Un registro de acceso propio por petición (NFR-OBS-01): método, ruta sin cadena de consulta, estado y duración,
/// con la correlación. No depende del nivel de registro de <c>Microsoft.*</c>. Nunca incluye cadena de consulta,
/// encabezados ni cuerpos (NFR-OBS-04). Va dentro del ámbito de correlación y fuera del manejo de errores, para
/// ver también el 500 que ese manejo produce.
/// </summary>
public sealed class RegistroDeAccesoMiddleware(RequestDelegate siguiente, ILoggerFactory fabrica)
{
    /// <summary>Categoría fija del registro de acceso; la configuración de niveles de la plataforma la deja en Information.</summary>
    public const string Categoria = "Plataforma.Anfitrion.Sucursal.Acceso";

    private const int LargoMaximoRuta = 200;
    private const string MarcadorFicha = "{ficha}";

    /// <summary>
    /// La ficha de descarga del móvil (SPEC-SYN-001 §5) es un secreto de un solo uso que viaja en la ruta: desde el tramo
    /// que sigue a <c>/syn/activacion/movil/</c> todo se sustituye por un marcador (IT-1173, NFR-OBS-04). Por segmentos y sin
    /// distinguir mayúsculas, como el enrutado, y con barras repetidas (<c>movil//ficha</c>); <c>movilidad</c> o <c>movil-x</c> no coinciden.
    /// La barra codificada <c>%2F</c> cuenta como barra en todo el tramo: el servidor la deja así en la ruta y la petición responde 404,
    /// pero la ficha seguiría viva y en claro en el registro (IT-1210). Solo decide qué se oculta: lo demás se registra como llegó.
    /// El primer separador va sin <c>+</c>: el patrón no está anclado y con <c>+</c> se reintenta desde cada barra, en tiempo cuadrático (IT-1293).
    /// </summary>
    private static readonly Regex FichaDeMovil = new(
        @"((?:/|%2F)syn(?:/|%2F)+activacion(?:/|%2F)+movil(?:/|%2F)+)(?!/|%2F).+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        TimeSpan.FromMilliseconds(50));

    /// <summary>
    /// Segunda red (IT-1293): la ficha se oculta por su forma, venga tras el separador que venga (<c>%5C</c>, <c>;</c>, espacio…), sin él
    /// o con el prefijo mal escrito; una lista de separadores no se puede cerrar. Tiene 64 hexadecimales; desde 48 se oculta, porque una
    /// ficha recortada es adivinable, y así también cae con el <c>5C</c> o el <c>20</c> pegados delante. Un GUID sin guiones o un SHA-1 no llegan.
    /// </summary>
    private static readonly Regex FormaDeFicha = new("[0-9A-Fa-f]{48,}", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));

    private readonly ILogger _registro = fabrica.CreateLogger(Categoria);

    public async Task InvokeAsync(HttpContext contexto)
    {
        var inicio = Stopwatch.GetTimestamp();
        var estado = StatusCodes.Status500InternalServerError;
        try
        {
            await siguiente(contexto);
            estado = contexto.Response.StatusCode;
        }
        finally
        {
            var ruta = EnmascararFicha(contexto.Request.Path.Value ?? string.Empty);
            if (ruta.Length > LargoMaximoRuta)
            {
                ruta = ruta[..LargoMaximoRuta];
            }

            _registro.LogInformation(
                "Acceso {Metodo} {Ruta} {Estado} {DuracionMs}ms",
                contexto.Request.Method,
                ruta,
                estado,
                Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }
    }

    /// <summary>
    /// Sustituye la ficha de descarga del móvil por un marcador; la usan el registro de acceso, el de errores y los ámbitos de registro (IT-1173).
    /// Recibe la ruta completa: recortar antes dejaría un comienzo de ficha que la regla de forma ya no reconoce (IT-1293).
    /// </summary>
    internal static string EnmascararFicha(string ruta)
    {
        try
        {
            return FormaDeFicha.Replace(FichaDeMovil.Replace(ruta, "$1" + MarcadorFicha), MarcadorFicha);
        }
        catch (RegexMatchTimeoutException)
        {
            return MarcadorFicha;
        }
    }
}

/// <summary>
/// Fábrica de registradores que sustituye la ficha en el ámbito <c>RequestPath</c> que Microsoft.AspNetCore.Hosting abre
/// en toda petición (IT-1173, NFR-OBS-04), incluido su texto para <c>IncludeScopes</c>. Los demás ámbitos (correlación, identificador de petición) pasan intactos.
/// </summary>
internal sealed class FabricaDeRegistroSinFicha(ILoggerFactory interna) : ILoggerFactory
{
    public void AddProvider(ILoggerProvider provider) => interna.AddProvider(provider);

    public ILogger CreateLogger(string categoryName) => new RegistradorSinFicha(interna.CreateLogger(categoryName));

    public void Dispose() => interna.Dispose();

    private sealed class RegistradorSinFicha(ILogger interno) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> pares
                && pares.FirstOrDefault(p => p.Key == "RequestPath").Value is string ruta)
            {
                var limpia = RegistroDeAccesoMiddleware.EnmascararFicha(ruta);
                if (!string.Equals(limpia, ruta, StringComparison.Ordinal))
                {
                    var copia = pares.Select(p => p.Key == "RequestPath" ? new KeyValuePair<string, object?>(p.Key, limpia) : p).ToList();
                    var texto = state.ToString()?.Replace(ruta, limpia, StringComparison.Ordinal) ?? limpia;
                    return interno.BeginScope(new AmbitoSinFicha(copia, texto));
                }
            }

            return interno.BeginScope(state);
        }

        public bool IsEnabled(LogLevel logLevel) => interno.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            interno.Log(logLevel, eventId, state, exception, formatter);
    }
}

/// <summary>El ámbito ya sin ficha: los mismos pares y el mismo texto que el original, con la ruta enmascarada.</summary>
internal sealed class AmbitoSinFicha(IReadOnlyList<KeyValuePair<string, object?>> pares, string texto) : IReadOnlyList<KeyValuePair<string, object?>>
{
    public int Count => pares.Count;

    public KeyValuePair<string, object?> this[int index] => pares[index];

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => pares.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => texto;
}
