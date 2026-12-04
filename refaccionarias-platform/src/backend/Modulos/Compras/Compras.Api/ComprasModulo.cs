using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Aplicacion;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Compras.Api;

/// <summary>
/// Entrada del módulo COM para el anfitrión (SPEC-COM-001; IT-037 lo deja registrado y vacío). Las iteraciones de COM agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/com</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class ComprasModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCompras.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IVerificacionDeDatos, VerificacionDeDatosDeCompras>();

        servicios.AddSingleton<IDeclaraTiposDeMotivo, TiposDeMotivoDeCompras>();

        // INV es obligatorio para productos, pero un módulo deshabilitado para la empresa responde com.inventarios.modulo_no_disponible y no un 500.
        servicios.AgregarIntegracionOpcional<IMovimientosPorDocumento>("inv");
        servicios.AgregarIntegracionOpcional<IExistencias>("inv");
        servicios.AgregarIntegracionOpcional<IAlmacenes>("inv");
        servicios.AgregarIntegracionOpcional<IResurtido>("inv");

        servicios.AddScoped<RegistroDeCambios>();
        servicios.AddScoped<FoliosDeCompras>();
        servicios.AddScoped<AdministrarProductosProveedor>();
        servicios.AddScoped<AdministrarCompras>();
        servicios.AddScoped<RecibirCompras>();
        servicios.AddScoped<CorregirRecepciones>();
        servicios.AddScoped<DevolverAProveedores>();
        servicios.AddScoped<ConsultarCostosHistorial>();
        servicios.AddScoped<ConsultarSugerenciaDeCompra>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeCompras.Mapear(grupo);
    }
}
