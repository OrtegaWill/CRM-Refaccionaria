using System.Diagnostics;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// Candado 1 del simulador (SPEC-FIS-001 §6.1 punto 8, IT-072): el anfitrión publicado en <c>Release</c>, como lo publica el empaquetador del instalador, no contiene el ensamblado
/// <c>Plataforma.Fiscal.Simulador</c>. Publica de verdad en una carpeta temporal; no usa la base.
/// Cuando la corrida ya es de <c>Release</c> (como en la CI) publica lo que esa compilación dejó (<c>--no-build</c>): recompilar la solución dentro de la prueba agotaba su tiempo y reescribía las salidas en uso.
/// </summary>
public sealed class PaqueteSinSimuladorPruebas : IDisposable
{
    private readonly string _salida = Directory.CreateTempSubdirectory("paquete-sin-simulador-").FullName;

    public void Dispose() => Directory.Delete(_salida, recursive: true);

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
        var inicio = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } dotnet ? dotnet : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        // Sin nodos ni servidores de compilación que sobrevivan: heredarían la salida redirigida y la lectura no terminaría nunca.
        inicio.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        inicio.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        foreach (var argumento in new[] { "publish", proyecto, "-c", "Release", "-p:DebugType=None", "-p:DebugSymbols=false", "-o", _salida, "--nologo", "-v", "quiet", "-nodeReuse:false", "-p:UseSharedCompilation=false" }.Concat(Compilacion))
        {
            inicio.ArgumentList.Add(argumento);
        }

        using var proceso = Process.Start(inicio)!;
        var salida = proceso.StandardOutput.ReadToEndAsync();
        var errores = proceso.StandardError.ReadToEndAsync();
        try
        {
            using var tope = new CancellationTokenSource(TimeSpan.FromSeconds(420));
            await proceso.WaitForExitAsync(tope.Token);
        }
        catch (OperationCanceledException)
        {
            proceso.Kill(entireProcessTree: true);
            throw;
        }

        Assert.True(proceso.ExitCode == 0, await salida + await errores);
        var ensamblados = Directory.EnumerateFiles(_salida, "Plataforma.*.dll").Select(Path.GetFileName).ToList();
        Assert.Contains("Plataforma.Fiscal.Api.dll", ensamblados);
        Assert.DoesNotContain(ensamblados, e => e!.Contains("Simulador", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Plataforma.Fiscal.Simulador", await File.ReadAllTextAsync(Path.Combine(_salida, "Plataforma.Anfitrion.Sucursal.deps.json")), StringComparison.Ordinal);
    }
}
