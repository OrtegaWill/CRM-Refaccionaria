using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Automotriz.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;

namespace Plataforma.Taller.Api;

/// <summary>
/// Entrada del módulo TAL para el anfitrión (SPEC-TAL-001; IT-388 lo deja registrado y sin rutas). Las iteraciones de TAL agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/tal</c>.
/// </summary>
public sealed class TallerModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionTaller.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Integraciones opcionales (arquitectura-modular §4): INV y AUT pueden faltar o estar deshabilitados; ver IntegracionesOpcionalesDeTaller.
        servicios.AgregarIntegracionOpcional<IExistencias>("inv");
        servicios.AgregarIntegracionOpcional<ICompatibilidad>("aut");
        servicios.AgregarIntegracionOpcional<IAlmacenes>("inv");
        servicios.AgregarIntegracionOpcional<IReservas>("inv");
        servicios.AgregarIntegracionOpcional<IMovimientosPorDocumento>("inv");
        servicios.AgregarIntegracionOpcional<IReservasDesatendidas>("inv");

        // Orden, recepción, listas y borradores (SPEC-TAL-001 §6.1; IT-398, OC-07).
        servicios.AddScoped<RegistroDeTaller>();
        servicios.AddScoped<ReglasDeRecepcion>();
        servicios.AddScoped<ConsultarOrdenes>();
        servicios.AddScoped<AbrirOrden>();
        servicios.AddScoped<EditarOrden>();
        servicios.AddScoped<AdministrarListas>();
        servicios.AddScoped<Borradores>();
        servicios.AddScoped<ComprobanteDeRecepcion>();

        // Técnicos, bahías y asignaciones (SPEC-TAL-003 §6.1; IT-399, OC-08).
        servicios.AddScoped<TecnicosYBahias>();
        servicios.AddScoped<AsignarOrden>();
        servicios.AddScoped<AlcanceDelTecnico>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeIngreso>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeFirmaDeIngreso>();
        servicios.AddScoped<ProcesosDeTallerAbiertos>();
        servicios.AddScoped<IProcesosAbiertos>(p => p.GetRequiredService<ProcesosDeTallerAbiertos>());
        servicios.AddScoped<IImpedimentoSuspension>(p => p.GetRequiredService<ProcesosDeTallerAbiertos>());

        // Hallazgos, borrador del presupuesto y líneas con cálculo de VEN (SPEC-TAL-002 §6.1; IT-498, OC-09).
        servicios.AddScoped<RegistrarHallazgos>();
        servicios.AddScoped<ElaborarPresupuesto>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeHallazgo>();

        // Enviar, descartar, consultar e imprimir versiones del presupuesto (SPEC-TAL-002 §6.1; IT-508, OC-10).
        servicios.AddScoped<ConsultarPresupuestos>();
        servicios.AddScoped<EnviarPresupuesto>();

        // Autorización del cliente, reserva y espera de refacciones (SPEC-TAL-002 §6.1 punto 4; IT-519, OC-11).
        servicios.AddScoped<EsperaDeRefacciones>();
        servicios.AddScoped<AutorizarPresupuesto>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeAutorizacion>();

        // Solicitar, entregar, devolver y ajustar lo requerido (SPEC-TAL-003 §6.1 punto 4; IT-523, OC-12).
        servicios.AddScoped<SurtirRefacciones>();

        // Sustitución y reservas: la ruta y la tarea tal.completar_reservas (SPEC-TAL-003 §6.1 puntos 4 y 6; IT-528, OC-14).
        servicios.AddScoped<SustituirLinea>();
        servicios.AddScoped<CompletarReservas>();
        servicios.AddHostedService<TareaDeCompletarReservas>();

        // Actividades, tramos, incidencias y terminar el trabajo (SPEC-TAL-003 §6.1 puntos 4 y 8; IT-530, OC-15).
        servicios.AddScoped<RegistrarActividades>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeProceso>();

        // Cancelar la orden y clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar»; SPEC-TAL-004 §6.1 punto 9; IT-531, OC-16).
        servicios.AddScoped<CancelarOrden>();

        // Control de calidad y regreso a trabajo (SPEC-TAL-004 §6.1 punto 4; IT-536, OC-17).
        servicios.AddScoped<ControlDeCalidad>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeTerminado>();

        // Condiciones de cierre y cierre técnico principal (SPEC-TAL-004 §6.1 puntos 5 y 6; IT-538, OC-18).
        servicios.AddScoped<CierreTecnico>();

        // Nuevo cierre, cobro complementario y restricción de cancelar el documento (SPEC-TAL-004 §6.1 punto 6; DEC-266; IT-539, OC-18b).
        servicios.AddScoped<Plataforma.Ventas.Contratos.IRestriccionesDeDocumento, RestriccionDeTaller>();

        // Pasar a crédito, entregar la unidad y garantías (SPEC-TAL-004 §6.1 puntos 7, 8 y 10; IT-553, OC-19a).
        servicios.AddScoped<EntregaDeUnidad>();
        servicios.AddScoped<ConsultarGarantias>();
        servicios.AddScoped<ComprobanteDeEntrega>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeFirmaDeEntrega>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeEntrega>();

        // Tablero, expediente de la unidad y vista única del cliente (SPEC-TAL-001 §6.1 punto 4; IT-575, OC-20).
        servicios.AddScoped<ConsultarTablero>();
        servicios.AddScoped<ConsultarExpediente>();
        servicios.AddScoped<IConsultasTaller, ConsultasTaller>();
        servicios.AddScoped<Plataforma.Terceros.Contratos.ISeccionHistorialTercero, HistorialDeOrdenes>();

        // Presupuestos y recomendaciones por seguir para CRM (SPEC-TAL-005 §5.1; IT-577, OC-29). CRM solo los ofrece con «tal» habilitado.
        servicios.AddScoped<Plataforma.Terceros.Contratos.IDocumentosPorSeguir, PresupuestosPorSeguir>();
        servicios.AddScoped<Plataforma.Terceros.Contratos.IDocumentosPorSeguir, RecomendacionesPorSeguir>();

        // El aplicador de tal.* también en la sucursal (como COM y FIN): la misma base puede hacer de central en las pruebas.
        RegistrarParaElCentral(servicios);
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §8.3, §8.6 y §8.10): el aplicador de los eventos <c>tal.*</c> (IT-661) y el exportador de la línea base (IT-663). En el central lo
    /// llama <c>AnfitrionCentral</c>.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IAplicadorDeEvento, Plataforma.Taller.Aplicacion.Sincronizacion.AplicadorDeTaller>();
        servicios.AddScoped<IExportadorDeLineaBase, Plataforma.Taller.Aplicacion.Sincronizacion.ExportadorDeLineaBaseDeTaller>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeOrdenes.Mapear(grupo);
        RutasDeConfiguracionYBorradores.Mapear(grupo);
        RutasDeAsignaciones.Mapear(grupo);
        RutasDePresupuesto.Mapear(grupo);
        RutasDeAutorizacion.Mapear(grupo);
        RutasDeSurtido.Mapear(grupo);
        RutasDeActividades.Mapear(grupo);
        RutasDeCancelacion.Mapear(grupo);
        RutasDeCalidad.Mapear(grupo);
        RutasDeCierre.Mapear(grupo);
        RutasDeEntrega.Mapear(grupo);
        RutasDeTablero.Mapear(grupo);
    }
}
