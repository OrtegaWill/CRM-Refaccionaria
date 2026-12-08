using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Api;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// Configuración y registro del adaptador (SPEC-FIS-002 §5.3; <c>docs/herramientas/pac-sandbox.md</c>; IT-416). Claves y valores escritos aquí (L4). Ninguna llave: solo rutas ficticias.
/// </summary>
public sealed class ConfiguracionDeCfdiExpressPruebas
{
    private static IConfiguration Config(params (string Clave, string Valor)[] valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>("Plataforma:Fiscal:CfdiExpress:" + v.Clave, v.Valor))).Build();

    private static readonly (string, string)[] Completa =
    [
        ("UrlBase", "https://cfdi.prueba.invalid/"), ("ArchivoDeLlave", "/ruta/ficticia/llave"), ("Ambiente", "test"), ("VigenciaClaveHoras", "72"),
    ];

    [Fact]
    public void Completa_da_las_opciones_con_la_direccion_de_la_configuracion_y_margen_de_10_minutos_por_omision()
    {
        var (o, problemas) = OpcionesDeCfdiExpress.Leer(Config(Completa));

        Assert.Empty(problemas);
        Assert.Equal(new Uri("https://cfdi.prueba.invalid/"), o!.UrlBase);
        Assert.Equal(("/ruta/ficticia/llave", "test", TimeSpan.FromHours(72), TimeSpan.FromMinutes(10)), (o.ArchivoDeLlave, o.Ambiente, o.Vigencia, o.Margen));
        Assert.Equal(TimeSpan.FromMinutes(25), OpcionesDeCfdiExpress.Leer(Config([.. Completa, ("MargenVigenciaMinutos", "25")])).Opciones!.Margen);
    }

    [Theory]
    [InlineData("UrlBase", "http://cfdi.prueba.invalid/")]
    [InlineData("UrlBase", "")]
    [InlineData("ArchivoDeLlave", " ")]
    [InlineData("Ambiente", "live")]
    [InlineData("Ambiente", "pruebas")]
    [InlineData("VigenciaClaveHoras", "")]
    [InlineData("VigenciaClaveHoras", "0")]
    [InlineData("MargenVigenciaMinutos", "4320")]
    [InlineData("MargenVigenciaMinutos", "-1")]
    public void Un_valor_que_falta_o_no_sirve_no_da_opciones_y_el_problema_no_repite_el_valor(string clave, string valor)
    {
        var config = Config([.. Completa.Where(c => c.Item1 != clave), (clave, valor)]);

        var (o, problemas) = OpcionesDeCfdiExpress.Leer(config);

        Assert.Null(o);
        var problema = Assert.Single(problemas);
        Assert.StartsWith(clave + ":", problema, StringComparison.Ordinal);
        if (valor.Trim().Length > 2)
        {
            Assert.DoesNotContain(valor, problema, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Sin_vigencia_no_hay_opciones()
    {
        Assert.Null(OpcionesDeCfdiExpress.Leer(Config([.. Completa.Where(c => c.Item1 != "VigenciaClaveHoras")])).Opciones);
    }

    [Fact]
    public void Apagado_por_omision_no_se_registra_y_encendido_con_configuracion_completa_si()
    {
        static ServiceCollection Registrar(IConfiguration c)
        {
            var s = new ServiceCollection();
            FiscalModulo.RegistrarCfdiExpress(s, c);
            return s;
        }

        Assert.False(OpcionesDeCfdiExpress.EstaActivo(Config(Completa)));
        Assert.Empty(Registrar(Config(Completa)));
        Assert.Empty(Registrar(Config([.. Completa, ("Activo", "false")])));
        Assert.Empty(Registrar(Config([.. Completa.Where(c => c.Item1 != "UrlBase"), ("Activo", "true")])));

        var encendido = Registrar(Config([.. Completa, ("Activo", "true")]));
        Assert.Contains(encendido, d => d.ServiceType == typeof(IProveedorTimbrado) && d.Lifetime == ServiceLifetime.Singleton);
        Assert.Contains(encendido, d => d.ServiceType == typeof(IComprobanteGuardado));
    }

    [Theory]
    [InlineData("sk_live_", false)]
    [InlineData("pk_test_", false)]
    [InlineData("sk_test_", true)]
    public void La_llave_se_lee_del_archivo_y_solo_se_admite_la_de_pruebas(string prefijo, bool admitida)
    {
        var archivo = Path.Combine(Path.GetTempPath(), "it416-" + Guid.NewGuid().ToString("N"));
        var llave = prefijo + Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12));
        File.WriteAllText(archivo, llave + "\n");
        try
        {
            var (leida, problema) = new LectorDeLlave(archivo, "test").Leer();
            Assert.Equal(admitida ? llave : null, leida);
            Assert.True(admitida == (problema is null));
            Assert.DoesNotContain(prefijo, problema ?? string.Empty, StringComparison.Ordinal);
            Assert.Null(new LectorDeLlave(archivo, "live").Leer().Llave);
        }
        finally
        {
            File.Delete(archivo);
        }

        Assert.Equal((null, "No se pudo leer el archivo de la llave del proveedor."), new LectorDeLlave(archivo, "test").Leer());
    }

    [Fact]
    public void CP_FIS_129a_la_clave_de_cancelacion_es_referencia_guion_c_n()
    {
        Assert.Equal("6f1e2c3a4b5d4e6f8a9b0c1d2e3f4a5b-c3", AdaptadorDeCfdiExpress.ClaveDeCancelacion(new ReferenciaDeEnvio("6f1e2c3a4b5d4e6f8a9b0c1d2e3f4a5b"), 3));
    }

    [Fact]
    public void Busqueda_y_comparacion_usan_lo_guardado()
    {
        var guardado = new ComprobanteBuscado("FX", "1001", "XAXX010101000", 2417.63m);
        var recurso = new RecursoDelProveedor("inv_1", "stamped", false, "FX", "1001", "XAXX010101000", 2417.63m, false, null, null, null, null, null, null);

        Assert.True(ClasificadorDeRespuestas.EsNuestro(recurso, guardado));
        Assert.False(ClasificadorDeRespuestas.EsNuestro(recurso with { Total = 2417.64m }, guardado));
        Assert.False(ClasificadorDeRespuestas.EsNuestro(recurso with { ReceptorRfc = "XEXX010101000" }, guardado));
        Assert.False(ClasificadorDeRespuestas.EsNuestro(recurso with { Livemode = null }, guardado));
    }
}
