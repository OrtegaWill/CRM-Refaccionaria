using System.Text;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8 (IT-072): la envoltura del adaptador convierte en <c>NoSeSabe</c> todo lo que no reconoce, nunca en <c>NoEnviado</c> (mutación 3); la referencia;
/// el candado 2 (adaptador de desarrollo fuera de desarrollo y pruebas) y el 4 (<c>simulado</c> no se elige).
/// </summary>
public sealed class ProveedorDeTimbradoPruebas
{
    private static readonly ReferenciaDeEnvio Referencia = new("0123456789abcdef0123456789abcdef");

    private static SolicitudDeTimbrado Solicitud() => SolicitudDeTimbrado.Crear(Referencia, Encoding.UTF8.GetBytes("<x/>"), "simulado");

    /// <summary>Adaptador de prueba: hace lo que se le indique en cada llamada.</summary>
    private sealed class Adaptador(Func<CancellationToken, Task<ResultadoDeTimbrado>> timbrar, bool deDesarrollo = false) : IProveedorTimbrado
    {
        public string Clave => "falso";

        public bool EsDeDesarrollo => deDesarrollo;

        public CapacidadesDeProveedor Capacidades => new(true, true, 1000, false);

        public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c) => timbrar(c);

        public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) => throw new HttpRequestException("socket");

        public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c) => Task.FromResult<ResultadoDeCancelacion>(null!);

        public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) => throw new FormatException("ilegible");

        public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) => throw new TimeoutException();

        public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) => throw new InvalidOperationException();
    }

    [Fact]
    public async Task Punto8_una_excepcion_del_adaptador_es_NoSeSabe_y_nunca_NoEnviado()
    {
        var p = new ProveedorProtegido(new Adaptador(_ => throw new HttpRequestException("conexión cortada")));

        var r = await p.TimbrarAsync(Solicitud(), CancellationToken.None);

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(r);
    }

    [Fact]
    public async Task Punto8_una_excepcion_sincrona_del_adaptador_tambien_es_NoSeSabe()
    {
        var p = new ProveedorProtegido(new Adaptador(_ => throw new InvalidOperationException("código desconocido")));

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await p.TimbrarAsync(Solicitud(), CancellationToken.None));
    }

    [Fact(Timeout = 20_000)]
    public async Task Punto8_el_tiempo_agotado_es_NoSeSabe_aunque_el_adaptador_no_respete_la_cancelacion()
    {
        var p = new ProveedorProtegido(new Adaptador(_ => Task.Delay(TimeSpan.FromMinutes(5), CancellationToken.None).ContinueWith(_ => (ResultadoDeTimbrado)new ResultadoDeTimbrado.NoEnviado("tarde"), TaskScheduler.Default)), TimeSpan.FromMilliseconds(200));

        var r = await p.TimbrarAsync(Solicitud(), CancellationToken.None);

        var noSeSabe = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(r);
        Assert.Contains("tiempo", noSeSabe.Motivo, StringComparison.Ordinal);
    }

    [Fact(Timeout = 20_000)]
    public async Task Punto8_la_interrupcion_de_quien_llama_es_NoSeSabe()
    {
        using var corte = new CancellationTokenSource();
        var p = new ProveedorProtegido(new Adaptador(async c =>
        {
            await corte.CancelAsync();
            await Task.Delay(Timeout.Infinite, c);
            return new ResultadoDeTimbrado.NoEnviado("no");
        }));

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await p.TimbrarAsync(Solicitud(), corte.Token));
    }

    [Fact]
    public async Task Punto8_lo_que_el_adaptador_afirma_pasa_igual()
    {
        var p = new ProveedorProtegido(new Adaptador(_ => Task.FromResult<ResultadoDeTimbrado>(new ResultadoDeTimbrado.NoEnviado("sin red"))));

        Assert.Equal(new ResultadoDeTimbrado.NoEnviado("sin red"), await p.TimbrarAsync(Solicitud(), CancellationToken.None));
    }

    [Fact]
    public async Task Punto8_las_demas_operaciones_tambien_caen_en_NoSeSabe()
    {
        var p = new ProveedorProtegido(new Adaptador(_ => Task.FromResult<ResultadoDeTimbrado>(null!)));

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await p.TimbrarAsync(Solicitud(), CancellationToken.None));
        Assert.IsType<ResultadoDeBusqueda.NoSeSabe>(await p.BuscarAsync(Referencia, CancellationToken.None));
        Assert.IsType<ResultadoDeCancelacion.NoSeSabe>(await p.CancelarAsync(new SolicitudDeCancelacion("U", "E", "R", 1.25m, "02", null, "simulado", Referencia, 1), CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.NoSeSabe>(await p.ConsultarEstadoAsync(new DatosDeConsulta("U", "E", "R", 1.25m, "simulado"), CancellationToken.None));
        Assert.IsType<ResultadoDeDescarga.NoSeSabe>(await p.DescargarAsync("U", TipoDeArchivo.Xml, CancellationToken.None));
        Assert.IsType<ResultadoDePrueba.NoSeSabe>(await p.ProbarAsync(CancellationToken.None));
    }

    [Fact]
    public void Punto8_la_referencia_es_el_id_en_32_hexadecimales()
    {
        var id = new Guid("0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

        Assert.Equal("0193a1b2c3d47e5f8a9b0c1d2e3f4a5b", ReferenciaDeEnvio.De(id).Valor);
        Assert.Throws<ArgumentException>(() => new ReferenciaDeEnvio("0193A1B2C3D47E5F8A9B0C1D2E3F4A5B"));
        Assert.Throws<ArgumentException>(() => new ReferenciaDeEnvio("0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b"));
    }

    [Fact]
    public void Punto8_la_solicitud_lleva_el_sha256_de_los_bytes()
    {
        var s = Solicitud();

        Assert.Equal(32, s.Sha256.Length);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData("<x/>"u8.ToArray()), s.Sha256.ToArray());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("")]
    [InlineData(null)]
    public void Candado2_fuera_de_desarrollo_y_pruebas_un_proveedor_de_desarrollo_impide_arrancar(string? entorno)
    {
        var problemas = VerificacionDeProveedores.Problemas([new Adaptador(_ => null!), new Adaptador(_ => null!, deDesarrollo: true)], entorno);

        var problema = Assert.Single(problemas);
        Assert.Contains("solo de desarrollo", problema, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Pruebas")]
    public void Candado2_en_desarrollo_y_pruebas_el_simulador_se_admite(string entorno) =>
        Assert.Empty(VerificacionDeProveedores.Problemas([new Adaptador(_ => null!, deDesarrollo: true)], entorno));

    [Fact]
    public void Candado2_sin_ningun_adaptador_el_servidor_si_arranca_en_produccion() =>
        Assert.Empty(VerificacionDeProveedores.Problemas([], "Production"));

    [Theory]
    [InlineData("simulado", false)]
    [InlineData("pruebas", true)]
    [InlineData("produccion", true)]
    [InlineData("Simulado", false)]
    [InlineData(null, false)]
    public void Candado4_simulado_no_es_elegible(string? ambiente, bool elegible) =>
        Assert.Equal(elegible, AmbientesFiscales.EsElegible(ambiente));
}
