using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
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
        servicios.AddScoped<AnularCodigoDeDispositivo>();
        servicios.AddScoped<EditarDispositivo>();
        servicios.AddScoped<SuspenderDispositivo>();
        servicios.AddScoped<ReactivarDispositivo>();
        servicios.AddScoped<RevocarDispositivo>();
        servicios.AddScoped<ActivarDispositivo>();
        servicios.AddScoped<ActivarEquipo>();
        servicios.AddScoped<ActivarMovil>();
        servicios.AddSingleton<IEntregaUnica, EntregaUnicaEnMemoria>(); // Una por proceso: el archivo del móvil vive solo en su memoria (IT-854).
        servicios.AddScoped<ConsultarEquipo>();
        servicios.AddScoped<EmitirDesafio>();
        servicios.AddScoped<GenerarCodigoDeLaPrimeraPc>();

        // Enlace con el central (SPEC-SYN-002 §7.1; SYN-01): los del central los usa Anfitrion.Central; EnlazarSucursal, la sucursal.
        servicios.AddScoped<GenerarCodigoDeEnlace>();
        servicios.AddScoped<CambiarEstadoDelEnlace>();
        servicios.AddScoped<DarDeAltaElEnlace>();
        servicios.AddScoped<EmitirDesafioDeEnlace>();
        servicios.AddScoped<EmitirAccesoDeEnlace>();
        servicios.AddScoped<VerificarTokenDeEnlace>();
        servicios.AddScoped<EnlazarSucursal>();

        // Envío, recepción y latido (SYN-02, IT-411): la recepción y el latido del central los usa Anfitrion.Central; el envío corre en la sucursal.
        // BytesPorLote no puede pasar del tope fijo de la ruta de eventos: se valida al arrancar, en el central y en la sucursal (IT-1251).
        servicios.AddOptions<OpcionesDelEnlace>()
            .Bind(configuracion.GetSection(OpcionesDelEnlace.Seccion))
            .Validate(
                o => o.BytesPorLote <= RutasDelEnlace.LimiteDeLote,
                $"{OpcionesDelEnlace.Seccion}:{nameof(OpcionesDelEnlace.BytesPorLote)} no puede ser mayor que {RutasDelEnlace.LimiteDeLote} bytes, el tope del lote de eventos.")
            .ValidateOnStart();
        servicios.AddScoped<RecibirEventos>();
        servicios.AddScoped<RecibirLatido>();
        servicios.AddSingleton<TopeDeLlamadasDelEnlace>();
        servicios.AddSingleton<EstadoDelEnvio>();
        servicios.AddSingleton<SenalDeEnvio>();
        servicios.AddScoped<LlamadasDelEnlace>();
        servicios.AddScoped<EnviarAlCentral>();
        servicios.AddScoped<EnviarLatido>();
        servicios.AddScoped<ConsultarEstadoDelEnlace>();

        // Escritura cerrada (IT-511, SPEC-SYN-002 §5): CORE y CAT preguntan si el central administra los datos de empresa.
        servicios.AddScoped<IPropiedadDeLosDatos, PropiedadDeLosDatos>();
        servicios.AddScoped<ILineaBaseDeAdopcion, LineaBaseDeAdopcion>(); // IT-727c.
        servicios.AddScoped<IConteoDePcs, ConteoDePcs>();
        servicios.TryAddScoped<ConsultarEstadoDeSucursales>(); // El central lo registra también; aquí solo para que el contrato de frescura se resuelva.
        servicios.AddScoped<IFrescuraDeSucursales, FrescuraDeSucursales>(); // IT-761: frescura para el portal (INV y REP no leen tablas de SYN).
        servicios.AddHostedService<TareaDeEnvio>();

        // Línea base «adoptar» y conciliación diaria (SYN-04, IT-430): el central usa LineaBaseEnElCentral y RecibirConciliacion; la sucursal, el resto.
        servicios.AddOptions<OpcionesDeLineaBase>().Bind(configuracion.GetSection(OpcionesDeLineaBase.Seccion));
        servicios.AddScoped<TomarLineaBase>();
        servicios.AddScoped<SubirLineaBase>();
        servicios.AddScoped<AbandonarLineaBase>();
        servicios.AddSingleton<IntentosDeConciliacion>(); // Último intento de cada día, en memoria (IT-1351).
        servicios.AddScoped<ConciliarDelDia>();
        servicios.AddScoped<LineaBaseEnElCentral>();
        servicios.AddScoped<RecibirConciliacion>();
        servicios.AddHostedService<TareaDeLineaBaseYConciliacion>();

        // Versiones completas (SYN-05, IT-503): el central publica y sirve; la sucursal baja, valida y activa (la tarea del envío la llama tras el latido).
        servicios.AddOptions<OpcionesDeVersiones>().Bind(configuracion.GetSection(OpcionesDeVersiones.Seccion));
        servicios.TryAddSingleton<IFirmanteDeVersiones, FirmanteDeArchivo>();
        servicios.TryAddSingleton<IVerificadorDeVersiones, VerificadorDeConfiguracion>();
        servicios.AddScoped<PublicarVersion>();
        servicios.AddScoped<ServirVersion>();
        servicios.AddScoped<BajarVersiones>();
        servicios.AddScoped<ConsultarBorradorDeVersion>(); // Huella y diferencias del borrador para el portal (política de precios E3 y E4; IT-688): solo lee.

        // Cambios hacia la sucursal y órdenes del central (SYN-06, IT-584): el central registra, sirve y emite; la sucursal baja, aplica y ejecuta.
        servicios.AddOptions<OpcionesDeCambiosYOrdenes>().Bind(configuracion.GetSection(OpcionesDeCambiosYOrdenes.Seccion));
        servicios.AddScoped<IRegistroDeCambios, RegistroDeCambios>();
        servicios.AddScoped<ServirCambios>();
        servicios.AddScoped<EmitirOrden>();
        servicios.AddScoped<RecibirResultadoDeOrden>();
        servicios.AddScoped<BajarCambios>();
        servicios.AddScoped<ContextoDeOrdenDelCentral>();
        servicios.AddScoped<EjecutarOrdenesDelCentral>();
        servicios.AddScoped<IOrdenDelCentral, SuspenderPcPorOrden>();
        servicios.AddScoped<IOrdenDelCentral, RevocarPcPorOrden>();
        servicios.AddScoped<IOrdenDelCentral, ReactivarPcPorOrden>(); // IT-691 (DEC-280).
        servicios.AddScoped<IOrdenDelCentral, AltaDePcPorOrden>(); // IT-693: alta y «otro código» desde el portal.
        servicios.AddScoped<IOrdenDelCentral, RenombrarPcPorOrden>(); // IT-692.
        servicios.AddScoped<IOrdenDelCentral, MoverPcPorOrden>(); // IT-858: reasignar de sucursal, origen.
        servicios.AddScoped<IOrdenDelCentral, RecibirPcPorOrden>(); // IT-858: reasignar de sucursal, destino.
        servicios.AddScoped<NombresDePc>(); // IT-691: comprobación previa de nombre en el central (renombrar y alta).

        // Modo emergencia A (IT-597, SPEC-SYN-005): el central abre y consulta; la sucursal ejecuta suspenderVenta y la guardia de VEN y POS la consulta.
        servicios.AddScoped<AbrirEmergencia>();
        servicios.AddScoped<ConsultarEmergencias>();
        servicios.AddScoped<IOrdenDelCentral, SuspenderVentaPorOrden>();
        servicios.AddScoped<IEmergenciaDeLaSucursal, EmergenciaDeLaSucursalEnSyn>();

        // Conciliación mínima y reapertura (IT-683, ADR-015 punto 9): el central concilia (la tarea la agrega AgregarAplicacionDelCentral); la sucursal
        // ejecuta reanudarVenta. Los participantes (IParticipanteDeConciliacionDeEmergencia) los registra cada módulo con su ficha.
        servicios.AddScoped<ConciliarEmergencia>();
        servicios.AddScoped<IOrdenDelCentral, ReanudarVentaPorOrden>();

        // Modo emergencia B (IT-609): las PCs llegan al central (evento y línea base); el central emite el desafío de emergencia e implementa la identidad
        // de la PC y la emergencia abierta que pide CORE para la sesión de emergencia.
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDePcs>();
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeSaltosDeFolios>(); // IT-1324: el central conoce los eventos del salto de folios.
        servicios.AddScoped<ReenviarPcs>(); // IT-647: reenvío único de las PCs de una sucursal ya enlazada.
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDePcs>();
        servicios.AddScoped<IIdentidadDeEmergencia, IdentidadDeEmergenciaEnSyn>();
        servicios.AddScoped<EmitirDesafioDeEmergencia>();

        // Historial de PC E2 (IT-695): la sucursal suma los rechazos por hora y publica las horas cerradas; el central los guarda.
        servicios.AddScoped<PublicarRechazosDePc>();
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeRechazosDePc>();
        servicios.AddHostedService<TareaDeRechazosDePc>();

        // Aplicación en el central y cola de revisión (SYN-03, IT-419): la tarea la agrega solo Anfitrion.Central (AgregarAplicacionDelCentral).
        servicios.AddOptions<OpcionesDeAplicacion>().Bind(configuracion.GetSection(OpcionesDeAplicacion.Seccion));
        servicios.AddScoped<AplicacionEnCurso>();
        servicios.AddSingleton<SenalDeAplicacion>();
        servicios.AddScoped<AplicarPendientes>();
        servicios.AddScoped<ConsultarRevisiones>();
        servicios.AddScoped<ResolverRevision>();

        // Bandeja de salida (SYN-001b): implementa IEventos de CORE y se purga solo lo ya enviado (DEC-139).
        servicios.AddOptions<OpcionesDeBandeja>().Bind(configuracion.GetSection(OpcionesDeBandeja.Seccion));
        servicios.AddScoped<IEventos, BandejaDeSalida>();
        servicios.AddScoped<PurgarBandejaDeSalida>();
        servicios.AddHostedService<PurgaPeriodicaDeBandeja>();

        // Versión en espera de confirmación en la sucursal (política de precios E7, IT-704): consultar, confirmar y rechazar.
        servicios.AddScoped<VersionesEnEspera>();
    }

    /// <summary>
    /// Las tareas que aplican lo recibido de las sucursales (SPEC-SYN-002 §8.3) y concilian sus emergencias (IT-683). Solo las agrega el central: en la
    /// sucursal no hay nada que aplicar.
    /// </summary>
    public static void AgregarAplicacionDelCentral(IServiceCollection servicios)
    {
        servicios.AddHostedService<TareaDeAplicacion>();
        servicios.AddHostedService<TareaDeConciliacionDeEmergencia>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        RutasDeDispositivos.Mapear(grupo);
        RutasDeActivacion.Mapear(grupo);
        RutasDeVersionesDeLaSucursal.Mapear(grupo);
        RutasDeSaltosDeFolios.Mapear(grupo);
    }
}
