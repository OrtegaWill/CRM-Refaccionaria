using System.Text.Json;
using Plataforma.Herramientas.GeneradorDemo.Historial;
using Plataforma.Herramientas.GeneradorDemo.Paquete;
using Plataforma.Herramientas.GeneradorDemo.Validacion;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>Menores de la revisión del ciclo 1 de IT-444 que se prueban sin base: m2 (diferencia de corte del plan) y m5 (cliente.cnf). Literales propios (L4).</summary>
public sealed class MenoresDelCiclo1Pruebas
{
    private static JsonElement Solicitud(string accion, decimal valor) =>
        JsonElement.Parse($$"""{"accion":"{{accion}}","valorSolicitado":{{valor.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""");

    [Fact]
    public void M2_Solo_se_autoriza_la_diferencia_de_corte_del_plan()
    {
        Assert.True(OperacionesDeCaja.DiferenciaPrevista(true, Solicitud("pos.corte.autorizar_diferencia", 20m)));
        Assert.False(OperacionesDeCaja.DiferenciaPrevista(false, Solicitud("pos.corte.autorizar_diferencia", 20m)));
        Assert.False(OperacionesDeCaja.DiferenciaPrevista(true, Solicitud("pos.corte.autorizar_diferencia", 35.5m)));
        Assert.False(OperacionesDeCaja.DiferenciaPrevista(true, Solicitud("ven.credito.exceder_limite", 20m)));
        Assert.False(OperacionesDeCaja.DiferenciaPrevista(true, JsonElement.Parse("""{"accion":"pos.corte.autorizar_diferencia"}""")));
    }

    [Fact]
    public void M5_Cliente_cnf_duplica_la_barra_invertida_y_rechaza_comillas_y_saltos()
    {
        var conBarra = Volcador.OpcionesDeCliente("demo_rol", "a\\b", "127.0.0.1", 3307);
        Assert.Equal("[client]\nuser=\"demo_rol\"\npassword=\"a\\\\b\"\nhost=\"127.0.0.1\"\nport=3307\n", conBarra);
        Assert.Null(Volcador.OpcionesDeCliente("demo_rol", "a\"b", "127.0.0.1", 3307));
        Assert.Null(Volcador.OpcionesDeCliente("demo_rol", "ab\npassword=x", "127.0.0.1", 3307));
        Assert.Null(Volcador.OpcionesDeCliente("demo\"rol", "ab", "127.0.0.1", 3307));
        Assert.Null(Volcador.OpcionesDeCliente("demo_rol", "ab", "local\rhost", 3307));
    }

    [Theory]
    [InlineData("FALLA", false)]
    [InlineData("FALLA", true)]
    public async Task M3_Volcar_no_vuelca_sin_verificar_datos_en_PASA(string veredicto, bool conModulo)
    {
        var salida = Directory.CreateTempSubdirectory("demo-m3-").FullName;
        try
        {
            IReadOnlyList<ResultadoDeRegla> servidor = conModulo ? [new ResultadoDeRegla("verificar-datos.inv.saldos", "x", 3, 0, [])] : [];
            var informe = new InformeDeValidacion(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 7), [], servidor, veredicto);
            var errores = new StringWriter();
            var codigo = await Volcador.VolcarAsync("Server=127.0.0.1;Port=3399;User ID=demo_rol;Password=x", "demo_m3", salida, salida, errores, () => Task.FromResult(informe), default);
            Assert.Equal(5, codigo);
            Assert.False(File.Exists(Path.Combine(salida, Volcador.ArchivoDeVolcado)));
            Assert.False(File.Exists(Path.Combine(salida, Volcador.ArchivoDeManifiesto)));
            Assert.Contains("no se vuelca", errores.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(salida, true);
        }
    }
}
