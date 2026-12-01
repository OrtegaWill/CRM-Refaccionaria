using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Infraestructura;
using Plataforma.Sincronizacion.Infraestructura.Datos;

namespace Plataforma.Sincronizacion.Api;

/// <summary>Entrada del módulo SYN para el anfitrión (SPEC-SYN-001, SYN-001a). La bandeja de salida llega con SYN-001b.</summary>
public sealed class SincronizacionModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionSincronizacion.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        // El contexto se monta sobre la conexión y la transacción de la operación (ADR-014 D2).
        servicios.AddDbContext<SincronizacionContexto>((proveedor, opciones) =>
            opciones.UsarLaOperacion(proveedor.GetRequiredService<IConexionOperacion>()));
        servicios.AgregarInfraestructuraDeSincronizacion();

        servicios.AddScoped<RegistrarDispositivo>();
        servicios.AddScoped<ConsultasDeDispositivos>();
        servicios.AddScoped<GenerarCodigo>();
        servicios.AddScoped<SuspenderDispositivo>();
        servicios.AddScoped<ReactivarDispositivo>();
        servicios.AddScoped<RevocarDispositivo>();
        servicios.AddScoped<ActivarDispositivo>();
        servicios.AddScoped<EmitirDesafio>();
        servicios.AddScoped<GenerarCodigoDeLaPrimeraPc>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        RutasDeDispositivos.Mapear(grupo);
        RutasDeActivacion.Mapear(grupo);
    }
}
