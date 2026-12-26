using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Aplicacion.Sincronizacion;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>Entrada del módulo INV para el anfitrión (SPEC-INV-001 y SPEC-INV-002; IT-031). El acceso a datos es SQL directo sobre la operación, como CAT y TER.</summary>
public sealed class InventariosModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionInventarios.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        RegistrarParaElCentral(servicios);
        servicios.AddHostedService<TareasPeriodicasDeInventarios>();

        // Flujo de cambios del central (SPEC-SYN-002 §8.8; IT-617): la sucursal guarda la existencia en red de las demás.
        servicios.AddScoped<IAplicadorDeCambio, AplicadorDeCambiosDeInventarios>();
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §7.2 y §8.6; IT-524): casos de uso, contratos, aplicador de eventos y línea base, sin las tareas periódicas,
    /// que son de la sucursal (vencer reservas o recalcular en el central cambiaría datos cuyo dueño es la sucursal). <see cref="RegistrarServicios"/> las agrega.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddScoped<IReferenciaDeParametro, ReferenciaDeAlmacen>();
        servicios.AddScoped<IReferenciaDeParametro, ReferenciaDeAlmacenNoVendible>();
        servicios.AddSingleton<IDeclaraTiposDeMotivo, TiposDeMotivoDeInventarios>();
        servicios.AddScoped<IConsultasInventario, ConsultasInventarioParaReportes>();
        // IT-840 (SPEC-SYN-002 §7.3): los eventos de INV llevan sus filas, leídas en la transacción del hecho.
        servicios.AddScoped(p => new RegistroDeCambios(p.GetRequiredService<IBitacora>(), new EventosConFilasDeInventarios(p.GetRequiredService<IEventos>(), p.GetRequiredService<ComandosSql>(), bitacora: p.GetRequiredService<IBitacora>(), registro: p.GetRequiredService<ILoggerFactory>().CreateLogger<EventosConFilasDeInventarios>()), p.GetRequiredService<IReloj>()));
        servicios.AddScoped<LibroDeMovimientos>();
        servicios.AddScoped<FoliosDeInventarios>();
        servicios.AddScoped<AdministrarAlmacenes>();
        servicios.AddScoped<ConsultarExistencias>();
        servicios.AddScoped<RegistrarMovimientoManual>();
        servicios.AddScoped<LiberarReservaManual>();
        servicios.AddScoped<CargarApertura>();
        servicios.AddScoped<AdministrarConteos>();
        servicios.AddScoped<AdministrarAjustes>();
        servicios.AddScoped<AdministrarTraspasos>();
        servicios.AddScoped<AdministrarReposicion>();
        servicios.AddScoped<AdministrarSolicitudesRed>();
        servicios.AddScoped<AplicarSolicitudRed>();
        servicios.AddScoped<AplicarTraspasoEntrante>();
        servicios.AddScoped<ConsultarTraspasosEntrantes>();
        servicios.AddScoped<AdministrarRecepcionesRed>();
        servicios.AddScoped<ConsultarSucursalesRed>();
        servicios.AddScoped<ReflejarRecepcion>();
        servicios.AddScoped<AplicarTraspasoCerrado>();
        servicios.AddScoped<TareasDeInventarios>();
        servicios.AddScoped<ConsultarVerificacion>();
        servicios.AddScoped<VerificarAhora>();
        servicios.AddScoped<RecalcularSaldos>();
        servicios.AddScoped<PublicarExistenciaRed>();
        servicios.AddScoped<AplicarExistenciaRed>();
        servicios.AddScoped<ConsultarExistenciaRed>();
        servicios.AddScoped<IExistenciaEnRed>(p => p.GetRequiredService<ConsultarExistenciaRed>());
        servicios.AddScoped<IVerificacionDeDatos, VerificacionDeDatosDeInventarios>();
        servicios.AddScoped<IProcesosAbiertos, ProcesosDeInventariosAbiertos>();

        // Sincronización con el central (SPEC-SYN-002 §7.2; IT-507): INV escribe lo suyo, SYN no conoce sus tablas.
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeEventosDeInventarios>();
        // Línea base «adoptar» (SPEC-SYN-002 §8.6; IT-524): SYN la toma en el orden de registro, después de CAT (sus productos).
        servicios.AddScoped<ExportadorDeLineaBaseDeInventarios>();
        servicios.AddScoped<IExportadorDeLineaBase>(p => p.GetRequiredService<ExportadorDeLineaBaseDeInventarios>());
        servicios.AddScoped<IResurtido>(p => p.GetRequiredService<AdministrarReposicion>());

        // Contratos en proceso para VEN, COM y TAL (SPEC-INV-001 §5.1) y la pregunta de CAT (DEC-116 punto 7).
        servicios.AddScoped<Reservas>();
        servicios.AddScoped<IReservas>(p => p.GetRequiredService<Reservas>());
        servicios.AddScoped<IReservasDesatendidas, ReservasDesatendidas>();
        servicios.AddScoped<IMovimientosPorDocumento, MovimientosPorDocumento>();
        servicios.AddScoped<IExistencias, ConsultaDeExistencias>();
        servicios.AddScoped<IAlmacenes, ContratoDeAlmacenes>();
        servicios.AddScoped<IOperacionesDeConcepto, OperacionesDeInventarios>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        RutasDeAlmacenes.Mapear(grupo);
        RutasDeExistencias.Mapear(grupo);
        RutasDeApertura.Mapear(grupo);
        RutasDeConteosYAjustes.Mapear(grupo);
        RutasDeTraspasosYReposicion.Mapear(grupo);
        RutasDeVerificacion.Mapear(grupo);
        RutasDeExistenciaRed.Mapear(grupo);
        RutasDeSolicitudesRed.Mapear(grupo);
        RutasDeTraspasosEntrantes.Mapear(grupo);
        RutasDeSucursalesRed.Mapear(grupo);
    }
}
