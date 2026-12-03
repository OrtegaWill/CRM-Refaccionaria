using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Aplicacion;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Api;

/// <summary>Entrada del módulo TER para el anfitrión (SPEC-TER-001; IT-023). El acceso a datos es SQL directo sobre la operación, como los servicios transversales de CORE.</summary>
public sealed class TercerosModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionTerceros.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<RegistroDeCambios>();
        servicios.AddScoped<BuscadorDeDuplicados>();
        servicios.AddScoped<PublicoEnGeneral>();
        servicios.AddScoped<AdministrarTerceros>();
        servicios.AddScoped<ConsultarTerceros>();
        servicios.AddScoped<AdministrarContactosYDirecciones>();
        servicios.AddScoped<AdministrarCondiciones>();
        servicios.AddScoped<AdministrarClasificaciones>();
        servicios.AddScoped<AdministrarUnidades>();
        servicios.AddScoped<ConsultarHistorialDeTercero>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeTerceros>();

        // Contratos en proceso para VEN, COM, FIN, CRM, TAL y AUT (SPEC-TER-001 §11).
        servicios.AddScoped<ITerceros, TercerosEnProceso>();
        servicios.AddScoped<IUnidades, UnidadesEnProceso>();
        servicios.AddScoped<IContactos, ContactosEnProceso>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        RutasDeTerceros.Mapear(grupo);
        RutasDeUnidades.Mapear(grupo);
    }
}
