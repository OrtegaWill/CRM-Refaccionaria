using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Caja.Contratos;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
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
        servicios.AddScoped<ConsultarTaller>(); // IT-581: IConsultasTaller es opcional (sin TAL queda nulo).
        servicios.AddScoped<GeneradorDeArchivoDeReporte>();
        servicios.AddScoped<RepositorioDeExportaciones>();
        servicios.AddScoped<RegistroDeExportaciones>();
        servicios.AddScoped<ExportarReportes>();
        servicios.AddScoped<ConsultarExportaciones>();
        servicios.AddScoped<ProcesarExportaciones>();
        servicios.AddHostedService<ProcesadorDeExportaciones>();
        servicios.AddScoped<ConsultarOpcionesDeReporte>();
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeVentas(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeCaja(p.GetRequiredService<Plataforma.Caja.Contratos.IConsultasCaja>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeSucursalDestino(p.GetRequiredService<Plataforma.Core.Contratos.ISucursales>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeAlmacen(p.GetRequiredService<Plataforma.Inventarios.Contratos.IConsultasInventario>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeExcepciones(p.GetRequiredService<Plataforma.Core.Contratos.IConsultasAutorizaciones>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeProductoVendido(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<IConsultasCatalogo>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeProductoEnInventario(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IFuenteDeOpciones>(p => new OpcionesDeClienteDeCartera(p.GetRequiredService<IConsultasCartera>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeMargenes(p.GetRequiredService<IConsultasVentas>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeVentasBajoMargen(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeExcepciones(p.GetRequiredService<Plataforma.Core.Contratos.IConsultasAutorizaciones>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetRequiredService<Plataforma.Core.Contratos.IPermisos>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeVentas(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetService<IConsultasCaja>(), p.GetService<Plataforma.Core.Contratos.IFormasDePago>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDescuentos(p.GetRequiredService<IConsultasVentas>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDescuentosAutorizados(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDevoluciones(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeMasVendidos(p.GetRequiredService<IConsultasVentas>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeVendedores(p.GetRequiredService<IConsultasVentas>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        // Inventario (IT-056 parte 2).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeExistencias(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Core.Contratos.IPeriodosDeReporte>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDePorAgotarse(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeSinMovimiento(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Core.Contratos.IPeriodosDeReporte>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeKardexResumido(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeNegativos(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Core.Contratos.IResolucionesParaReportes>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeReservas(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        // Compras (IT-466, SPEC-REP-002 §5.1).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeComprasPorProveedor(p.GetRequiredService<IConsultasCompras>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>(), p.GetRequiredService<IConsultasInventario>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDePendientesDeRecibir(p.GetRequiredService<IConsultasCompras>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>(), p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeOrdenesAbiertas(p.GetRequiredService<IConsultasCompras>(), p.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        // Por pagar y antigüedad (IT-469, SPEC-REP-002 §5.1).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDePorPagar(p.GetRequiredService<IConsultasPorPagar>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeAntiguedad(p.GetRequiredService<IConsultasPorPagar>(), p.GetRequiredService<Plataforma.Core.Contratos.IParametros>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        // Traspasos entre sucursales (IT-475, SPEC-REP-002 §5.2).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeTraspasos(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<Plataforma.Core.Contratos.ISucursales>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeEnTransito(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Core.Contratos.ISucursales>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeDiferenciasDeTraspaso(p.GetRequiredService<IConsultasInventario>(), p.GetRequiredService<IConsultasCatalogo>(), p.GetRequiredService<Plataforma.Core.Contratos.ISucursales>()));
        // Indicadores de CRM (IT-509, SPEC-REP-002 §5.4).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeOportunidadesPorEtapa(p.GetRequiredService<Plataforma.Terceros.Contratos.IConsultasSeguimiento>(), p.GetRequiredService<Plataforma.Core.Contratos.IConfiguracionDeEmpresa>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeClientesSinCompra(p.GetRequiredService<Plataforma.Terceros.Contratos.IConsultasSeguimiento>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeActividadesPorVencer(p.GetRequiredService<Plataforma.Terceros.Contratos.IConsultasSeguimiento>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
        // Indicadores de taller V1 (IT-638, SPEC-REP-002 §5.3); IConsultasTaller es opcional.
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeReingresosPorGarantia(p.GetService<Plataforma.Taller.Contratos.IConsultasTaller>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeIngresosDelTaller(p.GetService<Plataforma.Taller.Contratos.IConsultasTaller>(), true)); // taller-7 (IT-803).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeIngresosDelTaller(p.GetService<Plataforma.Taller.Contratos.IConsultasTaller>(), false)); // taller-8 (IT-803).
        // Caja y cartera (IT-056 parte 2).
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeCortes(p.GetRequiredService<IConsultasCaja>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetRequiredService<Plataforma.Core.Contratos.IResolucionesParaReportes>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeCobros(p.GetRequiredService<IConsultasCaja>(), p.GetRequiredService<Plataforma.Core.Contratos.IUsuarios>(), p.GetRequiredService<Plataforma.Core.Contratos.IFormasDePago>()));
        servicios.AddScoped<IEjecutorDeReporte>(p => new ReporteDeCartera(p.GetRequiredService<IConsultasCartera>(), p.GetRequiredService<Plataforma.Core.Contratos.IZonaDeLaSucursal>(), p.GetRequiredService<Plataforma.Compartido.IReloj>()));
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeReportes.Mapear(grupo);
    }
}
