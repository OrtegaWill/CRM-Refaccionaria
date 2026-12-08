using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>Hallazgos m9 (configuración junto al ejecutable, PAC apagado) y m10 (servidor MySQL local o declarado). Sin base: se niegan antes de conectar.</summary>
public sealed class ProteccionesPruebas : IDisposable
{
    private const string Local = "Server=127.0.0.1;Port=3306;User ID=demo;Password=x";
    private static readonly Dictionary<string, string?> SinEntorno = [];
    private readonly string _carpeta = Directory.CreateTempSubdirectory("demo-prot-").FullName;

    public void Dispose()
    {
        Directory.Delete(_carpeta, true);
    }

    private Opciones Opciones() => new("demo_prot", 1, 7, new DateOnly(2026, 12, 8), "propuesta", Path.Combine(_carpeta, "salida"), false, null);

    [Fact(Timeout = 30_000)]
    public async Task M9_Un_appsettings_junto_al_ejecutable_hace_que_el_generador_se_niegue_sin_crear_nada()
    {
        await File.WriteAllTextAsync(Path.Combine(_carpeta, "appsettings.Production.json"), "{\"Plataforma\":{\"Fiscal\":{\"CfdiExpress\":{\"Activo\":true}}}}");
        var errores = new StringWriter();
        var codigo = await new Generador(Opciones(), Local, TextWriter.Null, errores, SinEntorno, _carpeta).EjecutarAsync();
        Assert.Equal(3, codigo);
        Assert.Contains("appsettings.Production.json", errores.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_carpeta, "salida")));
    }

    [Fact(Timeout = 30_000)]
    public async Task M9_Sin_archivos_de_configuracion_no_hay_rechazo_y_el_PAC_queda_apagado_antes_de_Build()
    {
        await File.WriteAllTextAsync(Path.Combine(_carpeta, "otro.json"), "{}");
        Assert.Empty(Protecciones.ArchivosDeConfiguracion(_carpeta));
        Assert.Contains(("Plataforma:Fiscal:CfdiExpress:Activo", "false"), AnfitrionDeGeneracion.Fiscales);
    }

    [Theory(Timeout = 30_000)]
    [InlineData("Server=localhost;Port=3307;User ID=a;Password=b", null)]
    [InlineData("Server=127.0.0.1;Port=33306;User ID=a;Password=b", null)]
    [InlineData("Server=::1;User ID=a;Password=b", null)]
    [InlineData("Server=mysql-demo;Port=3310;User ID=a;Password=b", "mysql-demo:3310")]
    public async Task M10_Servidor_local_o_declarado_se_admite(string cadena, string? declarado)
    {
        await Task.Yield();
        Assert.Null(Protecciones.ServidorNoPermitido(cadena, declarado));
    }

    [Theory(Timeout = 30_000)]
    [InlineData("Server=10.20.30.40;Port=3306;User ID=a;Password=secreta1", null)]
    [InlineData("Server=mysql-demo;Port=3311;User ID=a;Password=secreta1", "mysql-demo:3310")]
    [InlineData("Server=otro;Port=3310;User ID=a;Password=secreta1", "mysql-demo:3310")]
    [InlineData("Server=localhost,10.20.30.40;User ID=a;Password=secreta1", null)]
    public async Task M10_Servidor_remoto_no_declarado_hace_que_el_generador_se_niegue(string cadena, string? declarado)
    {
        var entorno = new Dictionary<string, string?> { [Generador.VariableDeServidorDeclarado] = declarado };
        var errores = new StringWriter();
        var codigo = await new Generador(Opciones(), cadena, TextWriter.Null, errores, entorno, _carpeta).EjecutarAsync();
        Assert.Equal(3, codigo);
        Assert.DoesNotContain("secreta1", errores.ToString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_carpeta, "salida")));
    }
}
