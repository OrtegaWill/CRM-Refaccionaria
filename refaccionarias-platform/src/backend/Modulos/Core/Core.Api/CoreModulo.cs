using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Aplicacion.Licencias;
using Plataforma.Core.Aplicacion.Sincronizacion;
using Plataforma.Core.Aplicacion.Transversales;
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
        servicios.AddScoped<IConsultaDeContextoDeSesion, ConsultaDeContextoDeSesion>();
        servicios.AddScoped<ConsultarContextoDeSesion>();
        servicios.AgregarRepositoriosDeCore();

        // Casos de uso y consultas (SPEC-CORE-001, pasos 2 a 6).
        servicios.AddScoped<RegistrarOrganizacion>();
        // Adopción de la sucursal que ya opera (IT-727c): la marca es de CORE; SYN dice si su línea base se aceptó.
        servicios.AddScoped<Adopciones>();
        servicios.AddScoped<IAdopciones>(proveedor => proveedor.GetRequiredService<Adopciones>());
        servicios.AddScoped<AdoptarSucursal>();
        servicios.AddScoped<CrearEmpresa>();
        servicios.AddScoped<EditarEmpresa>();
        servicios.AddScoped<CrearSucursal>();
        servicios.AddScoped<EditarSucursal>();
        servicios.AddScoped<SuspenderSucursal>();
        servicios.AddScoped<ReactivarSucursal>();
        servicios.AddScoped<DarDeBajaSucursal>();
        servicios.AddScoped<ConsultasDeOrganizacion>();
        servicios.AddScoped<ConsultasDeUsuarios>();
        servicios.AddScoped<ConsultasDeRoles>();
        servicios.AddScoped<ISucursales, ConsultaDeSucursales>();
        servicios.AddScoped<IDatosDelComprobante, ServicioDeDatosDelComprobante>();

        // Usuarios y sesión (SPEC-CORE-001, paso 3). Los valores de la sesión llegan por configuración y se validan al arrancar.
        servicios.AddSingleton<IValidateOptions<OpcionesDeSesion>, ValidadorDeOpcionesDeSesion>();
        servicios.AddOptions<OpcionesDeSesion>().Bind(configuracion.GetSection(OpcionesDeSesion.Seccion)).ValidateOnStart();
        servicios.AddScoped<CrearUsuario>();
        servicios.AddScoped<BloquearUsuario>();
        servicios.AddScoped<DesbloquearUsuario>();
        servicios.AddScoped<LiberarBloqueoDeUsuario>();
        servicios.AddScoped<DesbloquearDesdeElServidor>();
        servicios.AddScoped<PrimeraConfiguracion>();
        servicios.AddScoped<DesactivarUsuario>();
        servicios.AddScoped<ReactivarUsuario>();
        servicios.AddScoped<EditarUsuario>();
        servicios.AddScoped<CrearRol>();
        servicios.AddScoped<EditarRol>();
        servicios.AddScoped<CopiarRol>();
        servicios.AddScoped<AsignarRol>();
        servicios.AddScoped<QuitarAsignacion>();
        servicios.AddScoped<GuardiaDeAdministradores>();
        servicios.AddScoped<CambiarContrasena>();
        servicios.AddScoped<RestablecerContrasena>();
        servicios.AddScoped<VerificarContrasena>();
        servicios.AddSingleton<IGeneradorDeContrasenaTemporal, GeneradorDeContrasenaTemporal>();
        servicios.AddScoped<IniciarSesion>();
        servicios.AddScoped<RenovarSesion>();
        servicios.AddScoped<CerrarSesion>();
        servicios.AddScoped<ICierreDeSesionesDePc, CierreDeSesionesDePc>();
        servicios.AddScoped<ValidarSesion>();
        servicios.AddScoped<ConsultarHistorialDeAccesos>();
        servicios.AddScoped<ContextoDeOperacion>();
        servicios.AddScoped<IContextoOperacion>(proveedor => proveedor.GetRequiredService<ContextoDeOperacion>());

        // Canal de peticiones (SPEC-CORE-001, paso 4): lo que el anfitrión usa en cada petición, por contrato. El paso «módulo
        // habilitado» deja pasar todo hasta SPEC-CORE-002, que registra la suya antes que esta (TryAdd no la pisa).
        servicios.AddScoped<IValidadorDeSesion>(proveedor => proveedor.GetRequiredService<ValidarSesion>());
        servicios.AddScoped<IPermisos, PermisosDeLaSesion>();
        servicios.AddSingleton<IPermisosDeAdministracion>(proveedor => new PermisosDeAdministracionDeclarados(
            proveedor.GetServices<IModulo>().SelectMany(m => m.Declaracion.Permisos).Where(p => p.ExigeAlcanceDeEmpresa).Select(p => p.Codigo)));
        servicios.AddScoped<IModulosHabilitados, ModulosHabilitadosPorEmpresa>();

        // SPEC-CORE-002 (IT-021): bitácora, folios, parámetros, catálogos, autorizaciones, módulos, archivos y tareas.
        servicios.AddScoped<IBitacora, ServicioDeBitacora>();
        servicios.AddScoped<IUsuarios, ConsultaDeUsuarios>();
        servicios.AddScoped<IConfiguracionDeEmpresa, ConsultaDeConfiguracionDeEmpresa>();
        servicios.AddScoped<IMotivos, ConsultaDeMotivos>();
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDeCore>();
        servicios.AddScoped<ISeccionDeVersion, SeccionDeVersionDeCore>();
        // Historial de accesos de PC en el central (IT-690): aplica core.sesion.registrada en core_acceso_de_sucursal y lo consulta.
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeAccesosDeSucursal>();
        servicios.AddScoped<IAccesosDeSucursal, ConsultaDeAccesosDeSucursal>();
        servicios.AddScoped<IFormasDePago, ConsultaDeFormasDePago>();
        servicios.AddScoped<IConsultaDeHistorial, ConsultaDeHistorial>();
        servicios.AddScoped<ConsultarBitacora>();
        servicios.AddScoped<IFolios, ServicioDeFolios>();
        servicios.AddScoped<ISeriesParaVerificacion, ConsultaDeSeriesParaVerificacion>();
        servicios.AddScoped<IVerificacionDeDatos, VerificacionDeDatosDeCore>();
        servicios.AddScoped<AdministrarSeries>();
        servicios.AddScoped<SeriesDeSucursal>();
        servicios.AddScoped<ExtensionesDeModulos>();
        servicios.AddScoped<ServicioDeParametros>();
        servicios.AddScoped<IParametros>(proveedor => proveedor.GetRequiredService<ServicioDeParametros>());
        servicios.AddScoped<AdministrarCatalogos>();
        servicios.AddScoped<IAutorizaciones, ServicioDeAutorizaciones>();
        servicios.AddScoped<IZonaDeLaSucursal, ZonaDeLaSucursal>();
        servicios.AddScoped<IMonedasPorClave, MonedasPorClave>();
        servicios.AddScoped<IPeriodosDeReporte, PeriodosDeReporte>();
        servicios.AddScoped<IArchivosGenerados, ArchivosGenerados>();
        servicios.AddScoped<IAlcanceDeConsulta, AlcanceDeConsulta>();
        servicios.AddScoped<IResolucionesParaReportes, ResolucionesParaReportes>();
        servicios.AddScoped<IUsuariosConPermiso, UsuariosConPermiso>();
        servicios.AddScoped<IModulosDeEmpresa, ModulosDeEmpresa>();
        servicios.AddScoped<IConsultasAutorizaciones, ConsultasDeAutorizacionesParaReportes>();
        servicios.AddScoped<ConsultarAutorizaciones>();
        servicios.AddScoped<ResolverAutorizacion>();
        servicios.AddScoped<AdministrarModulos>();
        servicios.AddOptions<OpcionesDeArchivos>().Bind(configuracion.GetSection(OpcionesDeArchivos.Seccion));
        servicios.TryAddSingleton<IMedidorDeDisco, MedidorDeDisco>();
        servicios.AddScoped<AdministrarArchivos>();
        servicios.AddScoped<IArchivosVinculados, ArchivosVinculados>();
        servicios.AddScoped<IAvisos, ServicioDeAvisos>();
        servicios.AddScoped<IMarcaDeInstalacion, ServicioDeMarcaDeInstalacion>();
        servicios.AddScoped<IIdentidadDelServidor, LectorDeIdentidadDelServidor>();
        servicios.AddScoped<ConsultarAvisos>();
        servicios.AddScoped<MarcarAvisosLeidos>();
        servicios.AddScoped<ITareasProgramadas, TareasProgramadas>();
        servicios.AddOptions<OpcionesDePurgaDeIdempotencia>().Bind(configuracion.GetSection(OpcionesDePurgaDeIdempotencia.Seccion));
        servicios.AddScoped<PurgarIdempotencia>();
        servicios.AddHostedService<PurgaPeriodicaDeIdempotencia>();
        servicios.AddScoped<PurgarAvisos>();
        servicios.AddHostedService<TareaDePurgaDeAvisos>();
        servicios.AddScoped<ConsultarEstadoDeRespaldo>();

        // Licencias (SPEC-SYN-004 §8 y §9.3, IT-599): instalar, comprobar y consultar; el reloj se lee también en una tarea periódica.
        servicios.AddOptions<OpcionesDeLicencia>().Bind(configuracion.GetSection(OpcionesDeLicencia.Seccion));
        servicios.TryAddSingleton<IRelojMonotonico, RelojMonotonicoDelProceso>();
        servicios.AddScoped<InstalarLicencia>();
        servicios.AddScoped<ConsultarLicencia>();

        // Topes en las altas y módulos contratados (SPEC-SYN-004 §8, IT-685): solo las altas y la habilitación de módulos lo llaman.
        servicios.AddScoped<TopesDeLicencia>();
        servicios.AddScoped<ILicencias>(proveedor => proveedor.GetRequiredService<TopesDeLicencia>());
        servicios.AddHostedService<TareaDeRelojDeLicencia>();

        // Modo emergencia B (IT-609, SPEC-SYN-005 §9): credencial de emergencia y sesión de emergencia en el central. La PC y la emergencia abierta las da SYN
        // (IIdentidadDeEmergencia). Sin rutas aún (D2).
        servicios.AddScoped<AdministrarCredencialDeEmergencia>();
        servicios.AddScoped<AbrirSesionDeEmergencia>();
        servicios.AddScoped<LeerSesionDeEmergencia>();

        // Un solo limitador para todo el servidor: el tope de rechazos es por terminal, no por petición (IT-005, m1).
        servicios.AddSingleton<LimitadorDeRechazos>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet(
            "/salud",
            async (IConsultaSalud consulta, CancellationToken cancelacion) =>
                Results.Ok(await consulta.ConsultarAsync(cancelacion)))
            .SinSesion();

        RutasDeSesion.Mapear(grupo);
        RutasDeEmpresasYSucursales.Mapear(grupo);
        RutasDeUsuarios.Mapear(grupo);
        RutasDeRoles.Mapear(grupo);
        RutasTransversales.Mapear(grupo);
        RutasDeAvisos.Mapear(grupo);
        RutasDeInstalacion.Mapear(grupo);
        RutasDeLicencia.Mapear(grupo);
    }

    /// <summary>
    /// Registra el verificador de terminal de desarrollo (IT-005 P1). El anfitrión lo llama solo en los entornos de desarrollo
    /// y pruebas; en cualquier otro, el arranque se detiene si lo encuentra.
    /// </summary>
    public static IServiceCollection AgregarDispositivoDeDesarrolloDeCore(IServiceCollection servicios) =>
        Registro.AgregarDispositivoDeDesarrollo(servicios);
}
