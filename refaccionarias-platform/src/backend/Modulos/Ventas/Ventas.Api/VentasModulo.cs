using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Aplicacion.Sincronizacion;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Api;

/// <summary>
/// Entrada del módulo VEN para el anfitrión (SPEC-VEN-001 a 003; IT-037 lo registró e IT-040 le da la venta de mostrador). Las iteraciones de VEN agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/ven</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class VentasModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionVentas.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IVerificacionDeDatos, VerificacionDeDatosDeVentas>();

        servicios.AddSingleton<IDeclaraTiposDeMotivo, TiposDeMotivoDeVentas>();

        // Integraciones opcionales (arquitectura-modular §4): INV y FIN pueden faltar o estar deshabilitados; ver IntegracionesOpcionalesDeVentas.
        servicios.AgregarIntegracionOpcional<IMovimientosPorDocumento>("inv");
        servicios.AgregarIntegracionOpcional<IReservas>("inv");
        servicios.AgregarIntegracionOpcional<IAlmacenes>("inv");
        servicios.AgregarIntegracionOpcional<IExistencias>("inv");
        servicios.AgregarIntegracionOpcional<IExistenciaEnRed>("inv");
        servicios.AgregarIntegracionOpcional<ICredito>("fin");
        servicios.AgregarIntegracionOpcional<ISaldosFavor>("fin");

        // Venta de mostrador (SPEC-VEN-001, IT-040). Los contratos en proceso que usa POS: cálculo, confirmación, pagos aplicados y consulta.
        servicios.AddScoped<IConsultasVentas, ConsultasVentasParaReportes>();
        servicios.AddScoped<IIngresosPorOrigen, ConsultasVentasParaReportes>(); // Ingresos por origen para REP (IT-803).
        servicios.AddScoped<ConsultarConsumosPorUnidad>(); // Consumos por unidad del cliente (SPEC-VEN-004 §5; IT-608).
        servicios.AddScoped<IOperacionFechadaDeLaEmpresa, OperacionFechadaDeVentas>();
        // Los eventos ven.documento.* llevan las filas que su hecho escribió (SPEC-SYN-002 §7.3; IT-835): solo los de este RegistroDeVentas, los demás módulos publican igual.
        servicios.AddScoped(p => new RegistroDeVentas(
            p.GetRequiredService<IBitacora>(), new EventosConFilasDeVentas(p.GetRequiredService<IEventos>(), p.GetRequiredService<ComandosSql>()), p.GetRequiredService<IReloj>()));
        servicios.AddScoped<CalcularPrecios>();
        servicios.AddScoped<ICalculoPrecios>(p => p.GetRequiredService<CalcularPrecios>());
        servicios.AddScoped<ICalculoPorOrigen>(p => p.GetRequiredService<CalcularPrecios>());
        servicios.AddScoped<ConsultarDocumentos>();
        servicios.AddScoped<IConsultaDeDocumentos>(p => p.GetRequiredService<ConsultarDocumentos>());
        servicios.AddScoped<ExistenciaEnRedDeFaltantes>();
        servicios.AddScoped<ConfirmarVenta>();
        servicios.AddScoped<IConfirmacionVentas>(p => p.GetRequiredService<ConfirmarVenta>());
        servicios.AddScoped<IPagosDeDocumento, PagosDeDocumento>();
        servicios.AddScoped<IDocumentosParaIntegracion, ConsultarParaIntegracion>();
        servicios.AddScoped<AdministrarReglasDeDescuento>();
        RegistrarParaElCentral(servicios);

        // Cancelaciones y devoluciones (SPEC-VEN-003, IT-050): sin dinero de caja; POS las llamará dentro de su transacción en la parte 2.
        servicios.AddScoped<LectorDeDocumento>();
        servicios.AddScoped<CancelarVenta>();
        servicios.AddScoped<ICancelacionDeVentas>(p => p.GetRequiredService<CancelarVenta>());
        servicios.AddScoped<AplicarSaldoFavor>();
        servicios.AddScoped<ConsultarDevoluciones>();
        servicios.AddScoped<DevolverVenta>();
        servicios.AddScoped<IDevolucionDeVentas>(p => p.GetRequiredService<DevolverVenta>());

        // Anticipos (SPEC-VEN-003 «Anticipos», IT-084): recibir y devolver con dinero los llama POS dentro de su transacción; aplicar y devolver a saldo a favor, las rutas de VEN.
        servicios.AddScoped<LectorDeAnticipos>();
        servicios.AddScoped<RegresoDeAnticipos>();
        servicios.AddScoped<Anticipos>();
        servicios.AddScoped<IAnticipos>(p => p.GetRequiredService<Anticipos>());

        // Documentos por cuenta de otro módulo y sus saldos (SPEC-VEN-003 §5.1; SPEC-TAL-004 T1, T2 y T4; IT-086, K10 y K11): los llama el módulo de origen dentro de su transacción.
        servicios.AddScoped<IDocumentosPorOrigen, CrearDocumentoPorOrigen>();
        servicios.AddScoped<ISaldoDeDocumentos, SaldoDeDocumentos>();

        // Cotizaciones (SPEC-VEN-002, IT-047): el mismo cálculo y las mismas autorizaciones de la venta; la tarea diaria de vencimiento corre sin sesión.
        servicios.AddScoped<CotizacionDeOrigen>();
        servicios.AddScoped<ConsultarCotizaciones>();
        servicios.AddScoped<AdministrarCotizaciones>();
        servicios.AddScoped<VencerCotizaciones>();
        servicios.AddScoped<ImprimirCotizacion>();
        servicios.AddScoped<ISeccionHistorialTercero, HistorialDeDocumentos>();
        servicios.AddScoped<ISeccionHistorialTercero, HistorialDeCotizaciones>();
        servicios.AddScoped<ISeccionHistorialTercero, HistorialDeAnticipos>();
        servicios.AddScoped<IDocumentosPorSeguir, DocumentosPorSeguirDeCotizaciones>();
        servicios.AddScoped<IComprasDeTerceros, ComprasDeTercerosDeVentas>();
        servicios.TryAddScoped<IEncabezadoDelNegocio, EncabezadoSinConfigurar>();
        servicios.AddHostedService<TareaDeVencimientoDeCotizaciones>();
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §7.2 y §8.5; IT-527 e IT-541): la sección de versión de las reglas de descuento y el aplicador de <c>ven.documento.*</c>.
    /// En la sucursal se activa después de CORE y CAT porque <c>VentasModulo</c> se registra después; en el central, <c>AnfitrionCentral</c> lo registra después de CAT.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<ISeccionDeVersion, SeccionDeVersionDeDescuentos>();
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeVentas>();
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeCotizaciones>();
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeAnticipos>();
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDeVentas>(); // Línea base y conciliación (§8.6 y §8.10; IT-542).
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeVentas.Mapear(grupo);
        RutasDeReglasDeDescuento.Mapear(grupo);
        RutasDeCotizaciones.Mapear(grupo);
        RutasDeCorrecciones.Mapear(grupo);
        RutasDeAnticipos.Mapear(grupo);
        RutasDeConsumos.Mapear(grupo);
    }
}
