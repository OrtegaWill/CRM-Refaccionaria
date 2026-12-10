using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>El ZIP de catálogos del SAT no se pudo localizar, no coincide con su huella declarada o la carga lo rechazó (IT-471, DEC-252). Sale con el código de falla de ruta.</summary>
public sealed class CatalogosSatNoCargadosException(string mensaje) : Exception(mensaje)
{
}

/// <summary>
/// IT-471 (orden de Ortega, 2026-12-09): cada base DEMO generada trae los catálogos del SAT (SPEC-FIS-001 §6.1 punto 15, DEC-252). La carga usa el mismo
/// <see cref="CargadorDeCatalogos"/> que el comando <c>cargar-catalogos-fiscales</c> del instalador (sin reactivar), así que repetirla sobre la misma base,
/// o correr después el comando del instalador, no cambia nada. Solo son datos de catálogo: lo fiscal sigue apagado.
/// </summary>
public static partial class CatalogosSatDeLaDemo
{
    public const string VariableDeRuta = "PLATAFORMA_DEMO_CATALOGOS";
    public const string NombreDelZip = "catalogos-sat.zip";
    public const string NombreDelOrigen = "ORIGEN.md";

    /// <summary>Los 17 catálogos de la entrega (SPEC-FIS-001 §6.1 punto 15).</summary>
    public const int CatalogosEsperados = 17;

    [GeneratedRegex(@"SHA-256 del ZIP\*{0,2}:\*{0,2}\s*`([0-9A-Fa-f]{64})`", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LineaDeHuella();

    /// <summary>La ruta del ZIP: la explícita, la de la variable de entorno o la del repositorio, junto a <c>database/migrations</c> (<c>instalador/catalogos</c>).</summary>
    public static string? Localizar(string? explicita, string? deEntorno, string migraciones)
    {
        if (!string.IsNullOrWhiteSpace(explicita))
        {
            return explicita;
        }

        if (!string.IsNullOrWhiteSpace(deEntorno))
        {
            return deEntorno;
        }

        var raiz = Directory.GetParent(Path.GetFullPath(migraciones).TrimEnd(Path.DirectorySeparatorChar, '/'))?.Parent;
        return raiz is null ? null : Path.Combine(raiz.FullName, "instalador", "catalogos", NombreDelZip);
    }

    /// <summary>La huella SHA-256 que declara <c>ORIGEN.md</c> para el ZIP (minúsculas), o nulo si el texto no la trae.</summary>
    public static string? HuellaDeclarada(string origen)
    {
        ArgumentNullException.ThrowIfNull(origen);
        var m = LineaDeHuella().Match(origen);
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    /// <summary>Comprueba la huella del ZIP contra la de <c>ORIGEN.md</c> (su vecino) y devuelve el motivo del rechazo, o nulo si coincide.</summary>
    public static async Task<string?> VerificarHuellaAsync(string zip, CancellationToken cancelacion)
    {
        if (!File.Exists(zip))
        {
            return "No existe el ZIP de catálogos del SAT; indíquelo con --catalogos o " + VariableDeRuta + ".";
        }

        var origen = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(zip))!, NombreDelOrigen);
        if (!File.Exists(origen))
        {
            return "Falta " + NombreDelOrigen + " junto al ZIP de catálogos: sin su huella declarada no se carga.";
        }

        var declarada = HuellaDeclarada(await File.ReadAllTextAsync(origen, cancelacion));
        if (declarada is null)
        {
            return NombreDelOrigen + " no declara «SHA-256 del ZIP»: no se carga.";
        }

        await using var archivo = File.OpenRead(zip);
        var real = Convert.ToHexStringLower(await SHA256.HashDataAsync(archivo, cancelacion));
        return real == declarada ? null : "La huella SHA-256 del ZIP de catálogos no coincide con la de " + NombreDelOrigen + ": no se carga.";
    }

    /// <summary>Carga el ZIP en la base que sirve <paramref name="servicios"/>; lanza <see cref="CatalogosSatNoCargadosException"/> si no coincide la huella o la carga se rechaza.</summary>
    public static async Task<ResultadoDeCarga> CargarAsync(IServiceProvider servicios, string zip, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        if (await VerificarHuellaAsync(zip, cancelacion) is { } rechazo)
        {
            throw new CatalogosSatNoCargadosException(rechazo);
        }

        await using var alcance = servicios.CreateAsyncScope();
        await using var archivo = File.OpenRead(zip);
        var resultado = await alcance.ServiceProvider.GetRequiredService<CargadorDeCatalogos>().CargarSinReactivarAsync(archivo, cancelacion);
        return resultado.EsCorrecto
            ? resultado.Valor
            : throw new CatalogosSatNoCargadosException($"No se cargaron los catálogos del SAT ({resultado.Error!.Codigo}).");
    }
}
