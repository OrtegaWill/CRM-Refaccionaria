using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Modulos;

/// <summary>
/// IT-037, criterio 4: un contrato cuyo módulo falta o está deshabilitado devuelve nulo (el consumidor sigue la columna «Si falta» de la matriz) y nunca lanza.
/// La misma prueba corre sobre la copia de cada módulo consumidor (VEN, POS, COM y AUT).
/// </summary>
public sealed class IntegracionesOpcionalesPruebas
{
    public interface IContratoDePrueba
    {
    }

    private sealed class Implementacion : IContratoDePrueba
    {
    }

    private sealed class Habilitados(bool habilitado) : IModulosHabilitados
    {
        public string? Consultado { get; private set; }

        public Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion)
        {
            Consultado = codigoModulo;
            return Task.FromResult(habilitado);
        }
    }

    private sealed class Contexto(SesionActual? sesion) : IContextoOperacion
    {
        public SesionActual? Sesion { get; } = sesion;
    }

    private static readonly SesionActual UnaSesion = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false);

    public static TheoryData<string> Consumidores => ["ven", "pos", "com", "aut"];

    private static async Task<object?> ObtenerAsync(string consumidor, bool conImplementacion, bool habilitado, bool conSesion, Habilitados? registro = null)
    {
        var servicios = new ServiceCollection();
        if (conImplementacion)
        {
            servicios.AddSingleton<IContratoDePrueba>(new Implementacion());
        }

        servicios.AddSingleton<IModulosHabilitados>(registro ?? new Habilitados(habilitado));
        servicios.AddSingleton<IContextoOperacion>(new Contexto(conSesion ? UnaSesion : null));
        switch (consumidor)
        {
            case "ven":
                Plataforma.Ventas.Aplicacion.IntegracionOpcionalExtensiones.AgregarIntegracionOpcional<IContratoDePrueba>(servicios, "fin");
                return await servicios.BuildServiceProvider().GetRequiredService<Plataforma.Ventas.Aplicacion.IIntegracionOpcional<IContratoDePrueba>>().ObtenerAsync(CancellationToken.None);
            case "pos":
                Plataforma.Caja.Aplicacion.IntegracionOpcionalExtensiones.AgregarIntegracionOpcional<IContratoDePrueba>(servicios, "fin");
                return await servicios.BuildServiceProvider().GetRequiredService<Plataforma.Caja.Aplicacion.IIntegracionOpcional<IContratoDePrueba>>().ObtenerAsync(CancellationToken.None);
            case "com":
                Plataforma.Compras.Aplicacion.IntegracionOpcionalExtensiones.AgregarIntegracionOpcional<IContratoDePrueba>(servicios, "fin");
                return await servicios.BuildServiceProvider().GetRequiredService<Plataforma.Compras.Aplicacion.IIntegracionOpcional<IContratoDePrueba>>().ObtenerAsync(CancellationToken.None);
            default:
                Plataforma.Automotriz.Aplicacion.IntegracionOpcionalExtensiones.AgregarIntegracionOpcional<IContratoDePrueba>(servicios, "fin");
                return await servicios.BuildServiceProvider().GetRequiredService<Plataforma.Automotriz.Aplicacion.IIntegracionOpcional<IContratoDePrueba>>().ObtenerAsync(CancellationToken.None);
        }
    }

    [Theory]
    [MemberData(nameof(Consumidores))]
    public async Task AC_IT037_4_sin_implementacion_devuelve_nulo(string consumidor)
    {
        Assert.Null(await ObtenerAsync(consumidor, conImplementacion: false, habilitado: true, conSesion: true));
        Assert.Null(await ObtenerAsync(consumidor, conImplementacion: false, habilitado: true, conSesion: false));
    }

    [Theory]
    [MemberData(nameof(Consumidores))]
    public async Task AC_IT037_4_con_el_modulo_deshabilitado_devuelve_nulo_aunque_este_cargado(string consumidor)
    {
        Assert.Null(await ObtenerAsync(consumidor, conImplementacion: true, habilitado: false, conSesion: true));
    }

    [Theory]
    [MemberData(nameof(Consumidores))]
    public async Task AC_IT037_4_con_el_modulo_habilitado_devuelve_la_implementacion_y_pregunta_por_su_codigo(string consumidor)
    {
        var registro = new Habilitados(true);

        Assert.IsType<Implementacion>(await ObtenerAsync(consumidor, true, true, true, registro));
        Assert.Equal("fin", registro.Consultado);
    }

    [Theory]
    [MemberData(nameof(Consumidores))]
    public async Task Sin_sesion_no_se_pregunta_la_habilitacion_y_se_devuelve_la_implementacion_cargada(string consumidor)
    {
        var registro = new Habilitados(false);

        Assert.IsType<Implementacion>(await ObtenerAsync(consumidor, true, false, false, registro));
        Assert.Null(registro.Consultado);
    }

    [Fact]
    public void AC_IT037_4_los_errores_de_si_falta_tienen_el_codigo_de_la_especificacion()
    {
        Assert.Equal("ven.credito.modulo_no_disponible", Plataforma.Ventas.Dominio.ErroresVentas.CreditoNoDisponible().Codigo);
        Assert.Equal("ven.saldo_favor.modulo_no_disponible", Plataforma.Ventas.Dominio.ErroresVentas.SaldoFavorNoDisponible().Codigo);
        Assert.Equal("com.inventarios.modulo_no_disponible", Plataforma.Compras.Dominio.ErroresCompras.InventariosNoDisponible().Codigo);
        Assert.Equal("pos.cobro.documento_tipo_no_valido", Plataforma.Caja.Dominio.ErroresCaja.CobroDeAbonoNoDisponible().Codigo);
        var motor = Plataforma.Automotriz.Dominio.ErroresAutomotriz.MotorRequerido([new(Guid.Empty, "motor")]);
        Assert.Equal("aut.configuracion.motor_requerido", motor.Codigo);
        Assert.Contains("motores", motor.Datos!.Keys);
    }
}
