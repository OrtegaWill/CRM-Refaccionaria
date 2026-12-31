using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Caja.Aplicacion;
using Plataforma.Caja.Aplicacion.Sincronizacion;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>
/// Entrada del módulo POS para el anfitrión (SPEC-POS-001; IT-037 lo deja registrado y vacío). Las iteraciones de POS agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/pos</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class CajaModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCaja.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddSingleton<IDeclaraTiposDeMotivo, TiposDeMotivoDeCaja>();

        // Integración opcional (arquitectura-modular §4): FIN puede faltar o estar deshabilitado; ver IntegracionesOpcionalesDeCaja.
        servicios.AgregarIntegracionOpcional<IAbonos>("fin");

        servicios.AddHostedService<VerificacionDeArranqueDeCaja>();
        // Los eventos de POS llevan las filas que su hecho escribió (SPEC-SYN-002 §7.3; IT-833): solo los de este RegistroDeCambios, los demás módulos publican igual.
        servicios.AddScoped(p => new RegistroDeCambios(
            p.GetRequiredService<IBitacora>(), new EventosConFilasDeCaja(p.GetRequiredService<IEventos>(), p.GetRequiredService<ComandosSql>()), p.GetRequiredService<IReloj>()));
        servicios.AddScoped<ITurnosConEfectivoAbiertos, TurnosAbiertosDeLaEmpresa>();
        servicios.AddScoped<ITurnoAbiertoDelEquipo, TurnoAbiertoDelEquipo>();
        servicios.AddScoped<IProcesosAbiertos, ProcesosDeCajaAbiertos>();
        servicios.AddScoped<IConsultasCaja, ConsultasCajaParaReportes>();
        servicios.AddScoped<AccesoATurnos>();
        servicios.AddScoped<AdministrarCajas>();
        servicios.AddScoped<AdministrarTurnos>();
        servicios.AddScoped<AdministrarMovimientos>();
        servicios.AddScoped<AdministrarCortes>();
        servicios.AddScoped<AdministrarVentasEnEspera>();
        servicios.AddScoped<RegistroDePagos>();
        servicios.AddScoped<CobrarVentas>();
        servicios.AddScoped<CobrarDocumentos>();
        servicios.AddScoped<AbonosCobrados>();
        servicios.AddScoped<AnticiposCobrados>();
        servicios.AddScoped<CobrarAbonos>();
        servicios.AddScoped<CobrarAnticipos>();
        servicios.AddScoped<Reembolsar>();
        servicios.AddScoped<ConsultarPagosReembolsables>();
        servicios.AddScoped<IPagosRecibidosDeDocumento, ConsultarPagosRecibidos>();
        servicios.AddScoped<ConsultarComprobantes>();
        servicios.AddScoped<IOrdenDelCentral, ReasignarPcPorOrden>(); // Orden reasignarPc del portal (IT-694).
        RegistrarParaElCentral(servicios);
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §8.3 y §14 paso 4; IT-653): el aplicador de los eventos <c>pos.*</c>, el exportador de la línea base (IT-655) y las cajas del portal (IT-694). En el central lo debe llamar <c>AnfitrionCentral</c>,
    /// como a <c>VentasModulo.RegistrarParaElCentral</c>.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeCaja>();
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDeCaja>(); // Línea base y conciliación (§8.6 y §8.10; IT-655).
        servicios.AddScoped<ICajasDelPortal, CajasDelPortal>(); // Cajas de la copia para el portal (IT-694).
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeCajas.Mapear(grupo);
        RutasDeTurnos.Mapear(grupo);
        RutasDeVentasEnEspera.Mapear(grupo);
        RutasDeCobros.Mapear(grupo);
        RutasDeReembolsos.Mapear(grupo);
    }
}
