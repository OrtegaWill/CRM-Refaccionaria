using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Reportes.Aplicacion;
using Plataforma.Reportes.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Reportes.Api;

/// <summary>
/// Entrada del módulo REP para el anfitrión (SPEC-REP-001). Solo lectura (BR-REP-001): no tiene tablas de negocio y nadie depende de él. Cada reporte pertenece a un módulo dueño; si ese módulo
/// está apagado, su reporte no se lista ni se abre y los demás sí.
/// </summary>
public sealed class ReportesModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionReportes.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<EjecucionDeReportes>();
        servicios.AddScoped<ConsultarReportes>();
        servicios.AddScoped<GeneradorDeArchivoDeReporte>();
        servicios.AddScoped<RepositorioDeExportaciones>();
        servicios.AddScoped<RegistroDeExportaciones>();
        servicios.AddScoped<ExportarReportes>();
        servicios.AddScoped<ConsultarExportaciones>();
        servicios.AddScoped<ProcesarExportaciones>();
        servicios.AddHostedService<ProcesadorDeExportaciones>();
        servicios.AddScoped<ConsultarOpcionesDeReporte>();
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeVentas(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeExcepciones(p.GetRequiredService<Plataforma.Core.Contratos.IConsultasAutorizaciones>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeMargenes(p.GetRequiredService<IConsultasVentas>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeVentasBajoMargen(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeExcepciones(p.GetRequiredService<Plataforma.Core.Contratos.IConsultasAutorizaciones>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetRequiredService<Plataforma.Core.Contratos.IPermisos>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeVentas(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDescuentos(p.GetRequiredService<IConsultasVentas>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDescuentosAutorizados(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDevoluciones(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeMasVendidos(p.GetRequiredService<IConsultasVentas>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeVendedores(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeReportes.Mapear(grupo);
    }
}
