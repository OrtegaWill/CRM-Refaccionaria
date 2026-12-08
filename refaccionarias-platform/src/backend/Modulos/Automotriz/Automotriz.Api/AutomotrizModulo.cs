using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Automotriz.Contratos;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Automotriz.Api;

/// <summary>
/// Entrada del módulo AUT para el anfitrión (SPEC-AUT-001; IT-037 lo deja registrado y vacío). Las iteraciones de AUT agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/aut</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class AutomotrizModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionAutomotriz.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Integración opcional (arquitectura-modular §4): INV puede faltar o estar deshabilitado; ver IntegracionesOpcionalesDeAutomotriz.
        servicios.AgregarIntegracionOpcional<IExistencias>("inv");
        servicios.AgregarIntegracionOpcional<IExistenciaEnRed>("inv");

        servicios.AddScoped<RegistroDeCambios>();
        servicios.AddScoped<ConsultarVehiculos>();
        servicios.AddScoped<AdministrarAplicaciones>();
        servicios.AddScoped<AdministrarReferenciasCruzadas>();
        servicios.AddScoped<AdministrarVinculos>();
        servicios.AddScoped<AdministrarNumerosAlternos>();
        servicios.AddScoped<AdministrarVehiculoDeUnidad>();
        servicios.AddSingleton(configuracion.GetSection("Automotriz:Paquete").Get<LimitesDePaquete>() ?? new LimitesDePaquete());
        servicios.AddScoped<AdministrarVersiones>();
        servicios.AddScoped<CargaEnSegundoPlano>();
        servicios.AddHostedService<ProcesadorDeVersiones>();
        servicios.AddScoped<ConsultaDeNumeros>();
        servicios.AddScoped<IExistenciaDeSucursal, ExistenciaDeSucursal>();
        servicios.AddScoped<IExistenciaEnRedDeFicha, ExistenciaEnRedDeFicha>();
        servicios.AddScoped<BuscarPartes>();
        servicios.AddScoped<ConsultarFicha>();

        // Las cuatro fuentes que AUT aporta a la búsqueda general de CAT; CAT no conoce a AUT (SPEC-AUT-001 §5.1, «IFuenteBusqueda»).
        foreach (var fuente in new[] { FuenteDeBusquedaDeAutomotriz.NumeroAlterno, FuenteDeBusquedaDeAutomotriz.ParteReferencia, FuenteDeBusquedaDeAutomotriz.ReferenciaCruzada, FuenteDeBusquedaDeAutomotriz.Sinonimo })
        {
            servicios.AddScoped<IFuenteBusqueda>(p => new FuenteDeBusquedaDeAutomotriz(
                fuente, p.GetRequiredService<ConsultaDeNumeros>(), p.GetRequiredService<ConsultarVehiculos>(), p.GetRequiredService<Plataforma.Core.Contratos.IModulosHabilitados>(),
                p.GetRequiredService<Plataforma.Core.Contratos.IContextoOperacion>()));
        }
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeNavegacion.Mapear(grupo);
        RutasDeAplicaciones.Mapear(grupo);
        RutasDeReferenciasYVinculos.Mapear(grupo);
        RutasDeVehiculoDeUnidad.Mapear(grupo);
        RutasDeVersiones.Mapear(grupo);
        RutasDeBusqueda.Mapear(grupo);
    }
}
