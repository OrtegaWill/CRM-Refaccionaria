using System.Diagnostics;
using System.Globalization;
using System.Text;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// Candado 1 del simulador (SPEC-FIS-001 §6.1 punto 8, IT-072): el anfitrión publicado en <c>Release</c>, como lo publica el empaquetador del instalador, no contiene el ensamblado
/// <c>Plataforma.Fiscal.Simulador</c>. Publica de verdad en una carpeta temporal; no usa la base.
/// Cuando la corrida ya es de <c>Release</c> (como en la CI) publica lo que esa compilación dejó (<c>--no-build</c>): recompilar la solución dentro de la prueba agotaba su tiempo y reescribía las salidas en uso.
/// Todas las esperas tienen límite, también la de la salida redirigida: un proceso descendiente que herede las tuberías las deja abiertas aunque <c>publish</c> ya haya terminado.
/// </summary>
public sealed class PaqueteSinSimuladorPruebas : IDisposable
{
    private static readonly TimeSpan TopeDelProceso = TimeSpan.FromSeconds(360);
    private static readonly TimeSpan TopeDeLaSalida = TimeSpan.FromSeconds(15);

    private readonly string _salida = Directory.CreateTempSubdirectory("paquete-sin-simulador-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_salida, recursive: true);
        }
        catch (IOException)
        {
            // Un descendiente aún escribe: la carpeta temporal se queda y no tapa el resultado de la prueba.
        }
    }

    /// <summary>En una corrida de <c>Debug</c> no hay salida de <c>Release</c> que reutilizar y publicar compila.</summary>
#if DEBUG
    private static readonly string[] Compilacion = [];
#else
    private static readonly string[] Compilacion = ["--no-build"];
#endif

    [Fact(Timeout = 480_000)]
    public async Task CP_FIS_candado1_el_anfitrion_publicado_en_Release_no_lleva_el_simulador()
    {
        var proyecto = Path.Combine(RaizDelRepositorio.Raiz(), "src", "backend", "Anfitrion.Sucursal", "Plataforma.Anfitrion.Sucursal.csproj");

        // En un hilo del grupo, fuera del contexto de xUnit: el límite actúa aunque los hilos de las pruebas estén ocupados.
        var (codigo, informe) = await Task.Run(() => Publicar(proyecto, _salida));

        Assert.True(codigo == 0, informe);
        var ensamblados = Directory.EnumerateFiles(_salida, "Plataforma.*.dll").Select(Path.GetFileName).ToList();
        Assert.Contains("Plataforma.Fiscal.Api.dll", ensamblados);
        Assert.DoesNotContain(ensamblados, e => e!.Contains("Simulador", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Plataforma.Fiscal.Simulador", await File.ReadAllTextAsync(Path.Combine(_salida, "Plataforma.Anfitrion.Sucursal.deps.json")), StringComparison.Ordinal);
    }

    /// <summary>Publica el proyecto. Devuelve el código de salida (nulo si hubo que matar el proceso) y lo que alcanzó a escribir.</summary>
    private static async Task<(int? Codigo, string Informe)> Publicar(string proyecto, string destino)
    {
        var inicio = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } dotnet ? dotnet : "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,

            // El SDK se elige por el directorio de trabajo: aquí rige el global.json del servidor, se invoque `dotnet test` desde donde se invoque.
            WorkingDirectory = Path.Combine(RaizDelRepositorio.Raiz(), "src", "backend"),
        };

        // `dotnet test` deja en el entorno las rutas de MSBuild de su propio SDK; heredadas, el hijo mezclaría los destinos de ese SDK con el suyo (MSB4216, MSB4027).
        foreach (var variable in inicio.Environment.Keys.Where(EsDelSdkDelPadre).ToList())
        {
            inicio.Environment.Remove(variable);
        }

        // Sin nodos ni servidores de compilación que sobrevivan: heredarían la salida redirigida.
        inicio.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        inicio.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        inicio.Environment["UseSharedCompilation"] = "false";
        foreach (var argumento in new[] { "publish", proyecto, "-c", "Release", "-p:DebugType=None", "-p:DebugSymbols=false", "-o", destino, "--nologo", "-v", "minimal", "--disable-build-servers", "-nodeReuse:false", "-p:UseSharedCompilation=false" }.Concat(Compilacion))
        {
            inicio.ArgumentList.Add(argumento);
        }

        var reloj = Stopwatch.StartNew();
        using var proceso = Process.Start(inicio)!;
        proceso.StandardInput.Close();
        var texto = new StringBuilder();
        var lecturas = Task.WhenAll(Task.Run(() => Copiar(proceso.StandardOutput, texto)), Task.Run(() => Copiar(proceso.StandardError, texto)));

        int? codigo = null;
        using (var tope = new CancellationTokenSource(TopeDelProceso))
        {
            try
            {
                await proceso.WaitForExitAsync(tope.Token).ConfigureAwait(false);
                codigo = proceso.ExitCode;
            }
            catch (OperationCanceledException)
            {
                Anotar(texto, $"dotnet publish no terminó en {TopeDelProceso.TotalSeconds} s y se mató. Procesos dotnet vivos: {ProcesosDotnet()}");
                proceso.Kill(entireProcessTree: true);
            }
        }

        try
        {
            await lecturas.WaitAsync(TopeDeLaSalida).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Anotar(texto, $"La salida seguía abierta {TopeDeLaSalida.TotalSeconds} s después: la retiene un proceso descendiente. Procesos dotnet vivos: {ProcesosDotnet()}");
        }

        Anotar(texto, $"Código de salida: {codigo?.ToString(CultureInfo.InvariantCulture) ?? "ninguno"}; {reloj.Elapsed.TotalSeconds:F0} s.");
        lock (texto)
        {
            return (codigo, texto.ToString());
        }
    }

    private static bool EsDelSdkDelPadre(string variable) =>
        variable.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase)
        || variable.StartsWith("DOTNET_MSBUILD_SDK_RESOLVER_", StringComparison.OrdinalIgnoreCase)
        || variable.Equals("DOTNET_HOST_PATH", StringComparison.OrdinalIgnoreCase);

    /// <summary>Copia por trozos, para conservar lo escrito aunque la tubería nunca se cierre.</summary>
    private static async Task Copiar(StreamReader origen, StringBuilder destino)
    {
        var trozo = new char[4096];
        int leidos;
        while ((leidos = await origen.ReadAsync(trozo.AsMemory()).ConfigureAwait(false)) > 0)
        {
            lock (destino)
            {
                destino.Append(trozo, 0, leidos);
            }
        }
    }

    private static void Anotar(StringBuilder texto, string linea)
    {
        lock (texto)
        {
            texto.AppendLine().AppendLine(linea);
        }
    }

    /// <summary>Identificador y línea de comandos (solo en Linux) de cada proceso <c>dotnet</c>.</summary>
    private static string ProcesosDotnet() => string.Join(" | ", Process.GetProcessesByName("dotnet").Select(p =>
    {
        using (p)
        {
            try
            {
                var comando = OperatingSystem.IsLinux() ? File.ReadAllText($"/proc/{p.Id}/cmdline").Replace('\0', ' ') : string.Empty;
                return $"{p.Id} {comando[..Math.Min(comando.Length, 200)]}";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return $"{p.Id}";
            }
        }
    }));
}
