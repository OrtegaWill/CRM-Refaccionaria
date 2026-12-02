using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Automotriz.Contratos;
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
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
    }
}
