using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Aplicacion;
using Plataforma.Terceros.Aplicacion.Sincronizacion;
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

        // Importación de clientes y proveedores (SPEC-TER-001 §14).
        // La configuración se lee al usarse, la del anfitrión ya armado.
        servicios.AddSingleton(p =>
        {
            var vigente = p.GetRequiredService<IConfiguration>();
            return new OpcionesDeImportacionDeTerceros(
                Positivo(vigente, "Plataforma:Terceros:FilasInmediatas", 5000), Positivo(vigente, "Plataforma:Terceros:MinutosMaximosInmediata", 30));
        });
        servicios.AddScoped<PlanificadorDeImportacion>();
        servicios.AddScoped<AplicadorDeImportacion>();
        servicios.AddScoped<ImportarTerceros>();
        servicios.AddScoped<ConsultarImportacionesDeTerceros>();
        servicios.AddHostedService<ProcesadorDeImportacionesDeTerceros>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeTerceros>();

        // Contratos en proceso para VEN, COM, FIN, CRM, TAL y AUT (SPEC-TER-001 §11).
        servicios.AddScoped<ITerceros, TercerosEnProceso>();
        servicios.AddScoped<IUnidades, UnidadesEnProceso>();
        servicios.AddScoped<ITiposDeUnidad, TiposDeUnidadEnProceso>();
        servicios.AddScoped<IContactos, ContactosEnProceso>();
        servicios.AddScoped<IRolesDeTercero, RolesDeTerceroEnProceso>();
        servicios.AddScoped<ICriteriosDeSegmento, CriteriosDeSegmentoEnProceso>();
        RegistrarParaElCentral(servicios);

        // Flujo de cambios del central (SPEC-SYN-002 §8.8; IT-668): la sucursal escribe los terceros creados o editados en otra sucursal.
        servicios.AddScoped<IAplicadorDeCambio, AplicadorDeCambiosDeTerceros>();
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §8.3 y §8.6; IT-657): el aplicador de los eventos <c>ter.*</c> y el exportador de la línea base. En el central lo llama
    /// <c>AnfitrionCentral</c>, como a <c>CajaModulo.RegistrarParaElCentral</c>. El aplicador va envuelto en <see cref="CambiosDeTercerosEnElCentral"/>, que registra el cambio
    /// para las demás sucursales de la empresa (§8.8; IT-668).
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<AplicadorDeTerceros>();
        servicios.AddScoped<IAplicadorDeEvento, CambiosDeTercerosEnElCentral>();
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDeTerceros>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        RutasDeTerceros.Mapear(grupo);
        RutasDeUnidades.Mapear(grupo);
        RutasDeImportaciones.Mapear(grupo);
    }

    private static int Positivo(IConfiguration configuracion, string clave, int porOmision) =>
        int.TryParse(configuracion[clave], out var valor) && valor > 0 ? valor : porOmision;
}
