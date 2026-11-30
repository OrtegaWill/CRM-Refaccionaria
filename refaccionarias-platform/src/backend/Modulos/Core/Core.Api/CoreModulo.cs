using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Infraestructura;
using Plataforma.Core.Infraestructura.Datos;

namespace Plataforma.Core.Api;

/// <summary>Entrada del módulo CORE para el anfitrión.</summary>
public sealed class CoreModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCore.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        // El contexto se monta sobre la conexión y la transacción de la operación (ADR-014 D2), que el anfitrión registra
        // con la cadena ya normalizada. El módulo no lee la cadena ni conoce la versión de MySQL.
        servicios.AddDbContext<CoreContexto>((proveedor, opciones) =>
            opciones.UsarLaOperacion(proveedor.GetRequiredService<IConexionOperacion>()));
        servicios.AddScoped<IConsultaSalud, ConsultaSaludMySql>();
        servicios.AgregarRepositoriosDeCore();

        // Casos de uso y consultas (SPEC-CORE-001, paso 2). Sin rutas HTTP hasta que existan sesión y permisos (IT-004, P2).
        servicios.AddScoped<RegistrarOrganizacion>();
        servicios.AddScoped<CrearEmpresa>();
        servicios.AddScoped<EditarEmpresa>();
        servicios.AddScoped<CrearSucursal>();
        servicios.AddScoped<EditarSucursal>();
        servicios.AddScoped<SuspenderSucursal>();
        servicios.AddScoped<ReactivarSucursal>();
        servicios.AddScoped<ConsultasDeOrganizacion>();
        servicios.AddScoped<ISucursales, ConsultaDeSucursales>();

        // Usuarios y sesión (SPEC-CORE-001, paso 3). Los valores de la sesión llegan por configuración y se validan al arrancar.
        servicios.AddSingleton<IValidateOptions<OpcionesDeSesion>, ValidadorDeOpcionesDeSesion>();
        servicios.AddOptions<OpcionesDeSesion>().Bind(configuracion.GetSection(OpcionesDeSesion.Seccion)).ValidateOnStart();
        servicios.AddScoped<CrearUsuario>();
        servicios.AddScoped<BloquearUsuario>();
        servicios.AddScoped<DesbloquearUsuario>();
        servicios.AddScoped<DesactivarUsuario>();
        servicios.AddScoped<CrearRol>();
        servicios.AddScoped<AsignarRol>();
        servicios.AddScoped<CambiarContrasena>();
        servicios.AddScoped<IniciarSesion>();
        servicios.AddScoped<RenovarSesion>();
        servicios.AddScoped<CerrarSesion>();
        servicios.AddScoped<ValidarSesion>();
        servicios.AddScoped<ConsultarHistorialDeAccesos>();
        servicios.AddScoped<ContextoDeOperacion>();
        servicios.AddScoped<IContextoOperacion>(proveedor => proveedor.GetRequiredService<ContextoDeOperacion>());
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet(
            "/salud",
            async (IConsultaSalud consulta, CancellationToken cancelacion) =>
                Results.Ok(await consulta.ConsultarAsync(cancelacion)))
            .SinSesion();

        RutasDeSesion.Mapear(grupo);
    }

    /// <summary>
    /// Registra el verificador de terminal de desarrollo (IT-005 P1). El anfitrión lo llama solo en los entornos de desarrollo
    /// y pruebas; en cualquier otro, el arranque se detiene si lo encuentra.
    /// </summary>
    public static IServiceCollection AgregarDispositivoDeDesarrolloDeCore(IServiceCollection servicios) =>
        Registro.AgregarDispositivoDeDesarrollo(servicios);
}
