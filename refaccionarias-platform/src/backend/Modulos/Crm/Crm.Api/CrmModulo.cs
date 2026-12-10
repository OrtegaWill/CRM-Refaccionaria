using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Aplicacion;
using Plataforma.Crm.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Api;

/// <summary>
/// Entrada del módulo CRM para el anfitrión (SPEC-CRM-001 §6.1). Solo depende de TER: lo ajeno se pide por contrato (<see cref="IContactos"/>, <see cref="ITerceros"/>) y nadie depende de CRM.
/// Aporta la sección «Seguimiento» a la vista única del tercero y la tarea programada de recordatorios.
/// </summary>
public sealed class CrmModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCrm.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.TryAddSingleton(new LimitesDeRecorrido());
        servicios.AddScoped<RegistroDeCrm>();
        servicios.AddScoped<ApoyoDeSeguimiento>();
        servicios.AddScoped<AdministrarTareas>();
        servicios.AddScoped<AdministrarInteracciones>();
        servicios.AddScoped<AdministrarEtapas>();
        servicios.AddScoped<AdministrarOportunidades>();
        servicios.AddScoped<AdministrarProspectos>();
        servicios.AddScoped<AdministrarSegmentos>();
        servicios.AddScoped<ConsultarTercerosDeSegmento>();
        servicios.AddSingleton<IDeclaraTiposDeMotivo, TiposDeMotivoDeCrm>();
        servicios.AddScoped<ConsultarPendientes>();
        servicios.AddScoped<ConsultarSeguimiento>();
        servicios.AddScoped<ConsultarIndicadores>();
        servicios.AddScoped<ConsultarEmbudo>();
        servicios.AddScoped<IConsultasSeguimiento, ConsultasDeSeguimientoParaReportes>();
        servicios.AddScoped<RevisarTareasDeCrm>();
        servicios.AddScoped<ISeccionHistorialTercero, HistorialDeSeguimiento>();
        servicios.AddHostedService<TareaDeRecordatoriosDeCrm>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeCrm.Mapear(grupo);
    }
}
