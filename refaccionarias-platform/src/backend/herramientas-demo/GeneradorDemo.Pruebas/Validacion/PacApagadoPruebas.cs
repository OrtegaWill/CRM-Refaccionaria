using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// Hallazgo m9 (R9): el servidor registra el adaptador del PAC con la configuración que ve antes de <c>Build()</c>. Un <c>appsettings.Demo.json</c>
/// junto al ejecutable con el PAC activo y completo no debe registrarlo en el anfitrión de generación.
/// </summary>
[Collection("GeneradorDemo")]
public sealed class PacApagadoPruebas : IAsyncLifetime
{
    private readonly MySqlDeLasPruebas _mysql = new();

    public Task InitializeAsync() => _mysql.InitializeAsync();

    public Task DisposeAsync() => _mysql.DisposeAsync();

    [Fact(Timeout = 240_000)]
    public async Task M9_Un_appsettings_con_el_PAC_activo_junto_al_ejecutable_no_registra_el_adaptador()
    {
        var baseDemo = await _mysql.CrearBaseAsync("pac");
        var archivo = Path.Combine(AppContext.BaseDirectory, "appsettings.Demo.json");
        await File.WriteAllTextAsync(archivo,
            "{\"Plataforma\":{\"Fiscal\":{\"CfdiExpress\":{\"Activo\":true,\"UrlBase\":\"https://pac.demo.invalid\",\"ArchivoDeLlave\":\"llave-demo.txt\",\"Ambiente\":\"test\",\"VigenciaClaveHoras\":\"72\"}}}}");
        try
        {
            var migraciones = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "..", "database", "migrations"));
            await using var anfitrion = new AnfitrionDeGeneracion(_mysql.CadenaDe(baseDemo), migraciones, new RelojDeGeneracion(new DateTimeOffset(2026, 9, 1, 14, 0, 0, TimeSpan.Zero)));
            Assert.Null(anfitrion.Services.GetService<IComprobanteGuardado>());
        }
        finally
        {
            File.Delete(archivo);
        }
    }
}
