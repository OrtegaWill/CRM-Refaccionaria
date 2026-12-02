using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Caja.Aplicacion;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>
/// Entrada del módulo POS para el anfitrión (SPEC-POS-001; IT-037 lo deja registrado y vacío). Las iteraciones de POS agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/pos</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class CajaModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCaja.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Integración opcional (arquitectura-modular §4): FIN puede faltar o estar deshabilitado; ver IntegracionesOpcionalesDeCaja.
        servicios.AgregarIntegracionOpcional<IAbonos>("fin");

        // Lo que CORE aún no ofrece como contrato (efectivo, zona horaria): implementación provisional que se reemplaza sin tocar los casos de uso.
        servicios.TryAddSingleton<IFormasDePago, FormasDePagoProvisionales>();
        servicios.TryAddSingleton<IZonaDeLaEmpresa, ZonaDeLaEmpresaProvisional>();
        servicios.AddScoped<RegistroDeCambios>();
        servicios.AddScoped<AccesoATurnos>();
        servicios.AddScoped<AdministrarCajas>();
        servicios.AddScoped<AdministrarTurnos>();
        servicios.AddScoped<AdministrarMovimientos>();
        servicios.AddScoped<AdministrarCortes>();
        servicios.AddScoped<AdministrarVentasEnEspera>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeCajas.Mapear(grupo);
        RutasDeTurnos.Mapear(grupo);
        RutasDeVentasEnEspera.Mapear(grupo);
    }
}
