using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Api;

/// <summary>
/// Entrada del módulo VEN para el anfitrión (SPEC-VEN-001 a 003; IT-037 lo deja registrado y vacío). Las iteraciones de VEN agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/ven</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class VentasModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionVentas.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Integraciones opcionales (arquitectura-modular §4): INV y FIN pueden faltar o estar deshabilitados; ver IntegracionesOpcionalesDeVentas.
        servicios.AgregarIntegracionOpcional<IMovimientosPorDocumento>("inv");
        servicios.AgregarIntegracionOpcional<IReservas>("inv");
        servicios.AgregarIntegracionOpcional<IExistencias>("inv");
        servicios.AgregarIntegracionOpcional<ICredito>("fin");
        servicios.AgregarIntegracionOpcional<ISaldosFavor>("fin");
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
    }
}
