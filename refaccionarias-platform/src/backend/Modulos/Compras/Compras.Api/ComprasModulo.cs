using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Aplicacion;
using Plataforma.Compras.Aplicacion.Sincronizacion;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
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

        // Los costos que COM anota en la bitácora solo se entregan con el permiso de costos (BR-CORE-003; mecanismo de IT-158).
        servicios.AddSingleton(new CamposReservadosDeBitacora(
            PermisosDeCatalogo.CostoConsultar, [CamposDeCostoEnBitacora.ImporteTotal, CamposDeCostoEnBitacora.CostoUnitario, CamposDeCostoEnBitacora.Importe, CamposDeCostoEnBitacora.ImporteReferenciaDeDocumento, CamposDeCostoEnBitacora.DiferenciaDeDocumento]));

        // INV es obligatorio para productos, pero un módulo deshabilitado para la empresa responde com.inventarios.modulo_no_disponible y no un 500.
        servicios.AgregarIntegracionOpcional<IMovimientosPorDocumento>("inv");
        servicios.AgregarIntegracionOpcional<IExistencias>("inv");
        servicios.AgregarIntegracionOpcional<IAlmacenes>("inv");
        servicios.AgregarIntegracionOpcional<IResurtido>("inv");

        // FIN es opcional: sin él (no cargado o deshabilitado) el documento del proveedor se registra sin adeudo (SPEC-COM-002 §5.4).
        servicios.AgregarIntegracionOpcional<IPorPagar>("fin");

        // Los eventos de COM llevan las filas que su hecho escribió (SPEC-SYN-002 §7.3; IT-659): solo los de este RegistroDeCambios, los demás módulos publican igual.
        servicios.AddScoped(p => new RegistroDeCambios(
            p.GetRequiredService<IBitacora>(), new EventosConFilasDeCompras(p.GetRequiredService<IEventos>(), p.GetRequiredService<ComandosSql>()), p.GetRequiredService<IReloj>()));
        servicios.AddScoped<FoliosDeCompras>();
        servicios.AddScoped<AdministrarProductosProveedor>();
        servicios.AddScoped<AdministrarCompras>();
        servicios.AddScoped<RecibirCompras>();
        servicios.AddScoped<CorregirRecepciones>();
        servicios.AddScoped<DevolverAProveedores>();
        servicios.AddScoped<ConsultarCostosHistorial>();
        servicios.AddScoped<AdministrarRequisiciones>();
        servicios.AddScoped<AdministrarCotizaciones>();
        servicios.AddScoped<AdministrarOrdenes>();
        servicios.AddScoped<AdministrarDocumentosProveedor>();
        servicios.AddScoped<ConsultarSugerenciaDeCompra>();
        servicios.AddScoped<IConsultasCompras, ConsultasComprasParaReportes>();
        RegistrarParaElCentral(servicios);
    }

    /// <summary>Lo que también carga el central (SPEC-SYN-002 §8.3 y §8.6; IT-659 e IT-662): el aplicador de los eventos <c>com.*</c> y la línea base. En el central lo llama <c>AnfitrionCentral</c>.</summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeCompras>();
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDeCompras>(); // Línea base y conciliación (§8.6 y §8.10; IT-662).
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeCompras.Mapear(grupo);
        RutasDeRequisiciones.Mapear(grupo);
        RutasDeCotizaciones.Mapear(grupo);
        RutasDeOrdenes.Mapear(grupo);
        RutasDeDocumentosProveedor.Mapear(grupo);
    }
}
