using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Aplicacion.Sincronizacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Entrada del módulo FIN para el anfitrión (SPEC-FIN-001; IT-037 lo deja registrado y vacío). Las iteraciones de FIN agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/fin</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class FinanzasModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionFinanzas.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddSingleton<IDeclaraTiposDeMotivo, TiposDeMotivoDeFinanzas>();

        // Los eventos de FIN llevan las filas que su hecho escribió (SPEC-SYN-002 §7.3; IT-658): solo los de RegistroDeCambios, los demás módulos publican igual.
        servicios.AddScoped(p => new RegistroDeCambios(
            p.GetRequiredService<IBitacora>(), new EventosConFilasDeFinanzas(p.GetRequiredService<IEventos>(), p.GetRequiredService<ComandosSql>()), p.GetRequiredService<IReloj>()));
        servicios.AddScoped<LibroDeCobranza>();
        servicios.AddScoped<CalculoDeCredito>();
        servicios.AddScoped<ValidacionDeCliente>();
        servicios.AddScoped<AdministrarLineasDeCredito>();
        servicios.AddScoped<ConsultarFinanzas>();
        servicios.AddScoped<LibroDePorPagar>();
        servicios.AddScoped<ConsultarPorPagar>();
        servicios.AddScoped<PagosProveedor>();
        servicios.AddScoped<SaldosFavorProveedor>();
        servicios.AddScoped<ConsultarEstadoDeCuentaProveedor>();
        servicios.AddScoped<CargarSaldosIniciales>();
        servicios.AddScoped<ConsultarSaldosIniciales>();
        servicios.AddScoped<RevertirSaldosIniciales>();
        servicios.AddScoped<TareasDeFinanzas>();
        servicios.AddScoped<IVerificacionDeDatos, VerificacionDeDatosDeFinanzas>();
        servicios.AddScoped<IProcesosAbiertos, ProcesosDeFinanzasAbiertos>();
        servicios.AddHostedService<TareasPeriodicasDeFinanzas>();
        servicios.AddScoped<ISeccionHistorialTercero, HistorialDeTercero>();

        // Contratos en proceso para VEN y POS (SPEC-FIN-001 §5.1). Sin FIN habilitado, el consumidor sigue la columna «Si falta» de la matriz.
        servicios.AddScoped<ICredito, Credito>();
        servicios.AddScoped<ISaldosFavor, SaldosFavor>();
        servicios.AddScoped<Abonos>();
        servicios.AddScoped<IAbonos>(p => p.GetRequiredService<Abonos>());
        servicios.AddScoped<IPorPagar, PorPagar>();
        servicios.AddScoped<IConsultasCartera, ConsultasCarteraParaReportes>();
        servicios.AddScoped<IConsultasPorPagar, ConsultasPorPagarParaReportes>();
        RegistrarParaElCentral(servicios);
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §8.3, §8.6 y §8.10): el aplicador de los eventos <c>fin.*</c> (IT-658) y el exportador de la línea base (IT-660). En el central lo
    /// llama <c>AnfitrionCentral</c>.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeFinanzas>();
        servicios.AddScoped<IExportadorDeLineaBase, ExportadorDeLineaBaseDeFinanzas>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        RutasDeCreditos.Mapear(grupo);
        RutasDeConsultas.Mapear(grupo);
        RutasDeSaldosIniciales.Mapear(grupo);
        RutasDePorPagar.Mapear(grupo);
        RutasDePagosProveedor.Mapear(grupo);
        RutasDeSaldosFavorProveedor.Mapear(grupo);
    }
}
