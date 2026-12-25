using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>Entrada del módulo CAT para el anfitrión (SPEC-CAT-001; IT-023). El acceso a datos es SQL directo sobre la operación, como los servicios transversales de CORE.</summary>
public sealed class CatalogoModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionCatalogo.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        RegistrarParaElCentral(servicios);
        servicios.AddHostedService<ProcesadorDeImportaciones>();
        // Solo de la sucursal: el central no vende en mostrador (SPEC-CAT-003).
        servicios.AddScoped<AltaUrgenteDeConceptos>();
    }

    /// <summary>
    /// Lo que también carga el central (SPEC-SYN-002 §8.5 y §8.6; IT-524): contratos, sección de versión y línea base, sin la tarea de importaciones, que es de
    /// la sucursal. <see cref="RegistrarServicios"/> agrega encima esa tarea.
    /// </summary>
    public static void RegistrarParaElCentral(IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Los costos y el margen mínimo que CAT anota en la bitácora solo se entregan con el permiso de costos (IT-158; DEC-195; DEC-212, N-09).
        // CORE los reconoce por el nombre del campo en toda la bitácora: por eso el margen no se anota como «porcentaje», que usan otros módulos.
        servicios.AddSingleton(new CamposReservadosDeBitacora(PermisosDeCatalogo.CostoConsultar, ["costoReferencia", "margenMinimo"]));
        // Los registros de margen anteriores lo guardan como «porcentaje»: se oculta solo en esa entidad.
        servicios.AddSingleton(new CamposReservadosDeBitacora(PermisosDeCatalogo.CostoConsultar, ["porcentaje"], "cat_margen_minimo"));
        servicios.AddScoped<IReferenciaDeParametro, ReferenciaDeListaDePrecio>();
        servicios.AddScoped<ActorDeProceso>();
        servicios.AddScoped<PermisosDelActor>();
        // Los eventos de CAT llevan las filas que su hecho escribió (SPEC-SYN-002 §7.3; IT-832): solo los de este RegistroDeCambios, los demás módulos publican igual.
        servicios.AddScoped(p => new RegistroDeCambios(
            p.GetRequiredService<IBitacora>(), new EventosConFilasDeCatalogo(p.GetRequiredService<IEventos>(), new ComandosSql(new ConexionAparte(p.GetRequiredService<IConexionOperacion>()))), p.GetRequiredService<IReloj>()));
        servicios.AddScoped<AdministrarClasificaciones>();
        servicios.AddScoped<AdministrarConceptos>();
        servicios.AddScoped<ConsultarConceptos>();
        servicios.AddScoped<AdministrarListas>();
        servicios.AddScoped<AdministrarPrecios>();
        servicios.AddScoped<AdministrarMargenes>();
        servicios.AddScoped<AdministrarEquivalencias>();
        servicios.AddScoped<AdministrarPoliticasDePrecioSucursal>();
        servicios.AddScoped<AdministrarPreciosDeSucursal>();
        servicios.AddScoped<IEntidadConArchivos, ArchivosDeConceptos>();
        servicios.AddScoped<ImportarConceptos>();
        servicios.AddScoped<ConsultarImportaciones>();

        // Contratos en proceso para VEN, TAL, INV y TER (SPEC-CAT-001 §11).
        servicios.AddScoped<IConceptos, ConceptosEnProceso>();
        servicios.AddScoped<IServicios, ServiciosEnProceso>();
        servicios.AddScoped<IEquivalencias, EquivalenciasEnProceso>();
        servicios.AddScoped<PreciosEnProceso>();
        servicios.AddScoped<IPrecios>(p => p.GetRequiredService<PreciosEnProceso>());
        servicios.AddScoped<IListasPrecio>(p => p.GetRequiredService<PreciosEnProceso>());
        servicios.AddScoped<IMargenesMinimos>(p => p.GetRequiredService<PreciosEnProceso>());
        servicios.AddScoped<ICategorias>(p => p.GetRequiredService<PreciosEnProceso>());
        servicios.AddScoped<IListasPrecioPorClave, ListasPorClave>();
        servicios.AddScoped<IConsultasCatalogo, ConsultasCatalogoParaReportes>();

        // Sección de CAT de la versión de ámbito «empresa» (SPEC-SYN-002 §8.5; IT-518). Se activa después de la de CORE: CatalogoModulo va después de CoreModulo.
        servicios.AddScoped<ISeccionDeVersion, SeccionDeVersionDeCatalogo>();
        servicios.AddScoped<IDiferenciasDeSeccion, DiferenciasDeCatalogo>(); // Diferencias del borrador para el portal (política de precios E4; IT-688).

        // Línea base «adoptar» (SPEC-SYN-002 §8.6; IT-524). SYN la toma en el orden de registro: después de CORE (empresa y usuarios) y antes de INV (productos).
        servicios.AddScoped<IExportadorDeLineaBase, LineaBaseDeCatalogo>();

        // Lo que sube de la sucursal en el central: el alta urgente y su precio (SPEC-CAT-003 §6; IT-546).
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDeEventosDeCatalogo>();

        // El precio de sucursal que sube por su evento (SPEC-CAT-002 §4, DV2-10; IT-607).
        servicios.AddScoped<IAplicadorDeEvento, AplicadorDePrecioDeSucursal>();

        // Cuántos precios cambian frente a la versión activa, medido en la sucursal (política de precios E7; IT-704).
        servicios.AddScoped<IEvaluadorDeCambioDeVersion, EvaluadorDeCambioDePrecios>();

        // Adoptar o unir un alta urgente: solo lo usa el portal del central (SPEC-CAT-003 §6 paso 2; IT-549); sin rutas hasta que exista.
        servicios.AddScoped<RevisarAltasUrgentes>();
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        RutasDeConceptos.Mapear(grupo);
        RutasDeClasificaciones.Mapear(grupo);
        RutasDePrecios.Mapear(grupo);
        RutasDePreciosDeSucursal.Mapear(grupo);
        RutasDeImportaciones.Mapear(grupo);
    }
}

internal sealed class ConexionAparte(IConexionOperacion o) : IConexionOperacion
{
    private System.Data.Common.DbConnection? _c;
    public System.Data.Common.DbConnection Conexion => _c ??= (System.Data.Common.DbConnection)((ICloneable)o.Conexion).Clone();
    public ContextoDeAuditoria Auditoria => o.Auditoria;
    public System.Data.Common.DbTransaction? Transaccion => null;
    public Guid? OperacionId => o.OperacionId;
    public void Inscribir(IParticipanteDeOperacion participante) => o.Inscribir(participante);
    public void PrepararReintento() => o.PrepararReintento();
    public Task<TResultado> EjecutarAsync<TResultado>(Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion) where TResultado : Resultado => o.EjecutarAsync(trabajo, cancelacion);
    public ValueTask DisposeAsync() => o.DisposeAsync();
}
