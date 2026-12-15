using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Entrada del módulo FIS para el anfitrión (SPEC-FIS-001 §6.1; DEC-167 y DEC-168). Esta parte es la configuración: emisor, sucursal fiscal, certificado de sello, catálogos del SAT, claves y
/// correspondencias y receptores. Nada se timbra. Depende de VEN y, por esa vía, de CORE, TER y CAT. Sin la llave maestra el resto del servidor funciona: se vende y no se factura.
/// </summary>
public sealed class FiscalModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionFiscal.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IVerificacionDeDatos, VerificacionDeDatosDeFiscal>();
        servicios.AddSingleton<ProtectorDeSecretos>();
        servicios.AddScoped<RegistroFiscal>();
        servicios.AddScoped<ConsultaDeCatalogos>();
        servicios.AddScoped<ApoyoFiscal>();
        servicios.AddScoped<CargadorDeCatalogos>();
        servicios.AddScoped<ConsultarCatalogos>();
        servicios.AddScoped<AdministrarEmisor>();
        servicios.AddScoped<AdministrarCertificados>();
        servicios.AddScoped<AdministrarCredenciales>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.Proveedores.AdministrarProveedor>();
        servicios.AddScoped<AdministrarClaves>();
        servicios.AddScoped<AdministrarReceptores>();
        servicios.AddSingleton<Plataforma.Terceros.Contratos.IIdentificadoresGenericos, IdentificadoresGenericosDeFiscal>();
        servicios.AddScoped<LecturaDeComprobantes>();
        servicios.AddScoped<Plataforma.Terceros.Contratos.ISeccionHistorialTercero, HistorialDeComprobantes>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.Impresion.ImprimirComprobante>();
        servicios.AddScoped<SolicitarComprobante>();
        servicios.AddScoped<ResolverComprobante>();
        servicios.AddScoped<DescartarComprobante>();
        servicios.AddScoped<VerificarComprobante>();
        servicios.AddScoped<CancelarComprobante>();
        servicios.AddScoped<SustituirComprobante>();
        servicios.AddScoped<Plataforma.Ventas.Contratos.IRestriccionesDeDocumento, RestriccionFiscalDeDocumento>();
        servicios.AddScoped<Plataforma.Core.Contratos.IProcesosAbiertos, ProcesosFiscalesAbiertos>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.Globales.FacturaGlobal>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.Globales.AvisosDeGlobal>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.Cola.AvisosDeCola>();
        servicios.AddHostedService<RevisorDelPlazoDeLaGlobal>();
        servicios.AddScoped<ProcesadorDeCola>();
        servicios.AddSingleton<ArranqueDeLaCola>();
        servicios.AddHostedService<CargaDeCatalogosAlArrancar>();
        servicios.AddHostedService<VerificadorDeProveedorAlArrancar>();
        servicios.AddSingleton<IVerificadorDeComprobantesSimulados, VerificadorDeComprobantesSimulados>();
        servicios.AddHostedService<VerificadorDeComprobantesSimuladosAlArrancar>();
        RegistrarParaElCentral(servicios);
        servicios.AddHostedService<ProcesadorDeLaColaFiscal>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.NotasDeCredito.EmisionDeNotasDeCredito>();
        servicios.AddScoped<Plataforma.Fiscal.Aplicacion.NotasDeCredito.ReintentarNotaDeCredito>();
        servicios.AddSingleton<Plataforma.Fiscal.Aplicacion.NotasDeCredito.SenalDeTimbrado>();
        servicios.AddHostedService<EmisorDeNotasDeCredito>();
        RegistrarCfdiExpress(servicios, configuracion);
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §8.3; IT-664): el aplicador de los eventos <c>fis.comprobante.*</c>, que copia sin encolar, timbrar ni cancelar. En el central lo
    /// llama <c>AnfitrionCentral</c>: sin la cola, el proveedor ni las tareas en segundo plano de FIS.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IAplicadorDeEvento, Plataforma.Fiscal.Aplicacion.Sincronizacion.AplicadorDeFiscal>();
        servicios.AddScoped<IExportadorDeLineaBase, Plataforma.Fiscal.Aplicacion.Sincronizacion.ExportadorDeLineaBaseDeFiscal>(); // Línea base y conciliación (§8.6 y §8.10; IT-666).
    }

    /// <summary>
    /// Adaptador de CFDI Express (SPEC-FIS-002, IT-416): solo con <c>Plataforma:Fiscal:CfdiExpress:Activo = true</c> y la configuración completa; apagado por omisión (la bandera <c>fis</c>
    /// sigue apagada). Con algo mal configurado no se registra y el servidor arranca igual: se vende y no se factura con este proveedor.
    /// </summary>
    public static void RegistrarCfdiExpress(IServiceCollection servicios, IConfiguration configuracion)
    {
        if (!OpcionesDeCfdiExpress.EstaActivo(configuracion) || OpcionesDeCfdiExpress.Leer(configuracion).Opciones is not { } opciones)
        {
            return;
        }

        servicios.AddSingleton<IComprobanteGuardado, ComprobanteGuardadoEnSql>();
        servicios.AddSingleton<IFuenteDeLlave, LlaveDeLaCredencial>();
        servicios.AddSingleton<IProveedorTimbrado>(s => new AdaptadorDeCfdiExpress(
            new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10), PooledConnectionLifetime = TimeSpan.FromMinutes(5) },
            opciones,
            s.GetRequiredService<Plataforma.Compartido.IReloj>(),
            s.GetRequiredService<IComprobanteGuardado>(),
            s.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AdaptadorDeCfdiExpress>>(),
            s.GetRequiredService<IFuenteDeLlave>()));
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeFiscal.Mapear(grupo);
    }
}
