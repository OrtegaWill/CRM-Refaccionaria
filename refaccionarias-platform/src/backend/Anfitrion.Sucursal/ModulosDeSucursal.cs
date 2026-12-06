using Plataforma.Automotriz.Api;
using Plataforma.Automotriz.Contratos;
using Plataforma.Caja.Api;
using Plataforma.Caja.Contratos;
using Plataforma.Catalogo.Api;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compras.Api;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Api;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Api;
using Plataforma.Crm.Contratos;
using Plataforma.Finanzas.Api;
using Plataforma.Finanzas.Contratos;
using Plataforma.Fiscal.Api;
using Plataforma.Fiscal.Contratos;
using Plataforma.Inventarios.Api;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Api;
using Plataforma.Reportes.Contratos;
using Plataforma.Sincronizacion.Api;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Taller.Api;
using Plataforma.Taller.Contratos;
using Plataforma.Terceros.Api;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Api;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Anfitrion.Sucursal;

/// <summary>
/// Un módulo que el producto contiene. Se migra siempre, lo use o no la empresa (estrategia-migraciones §2, regla 4; ADR-014 D4).
/// </summary>
public sealed record ModuloDelProducto(ModuloDeclaracion Declaracion);

/// <summary>
/// Las dos listas del anfitrión (ADR-014 D4): los módulos que el producto contiene, que se migran siempre, y los módulos
/// cargados para atender peticiones. Habilitar un módulo para una empresa es un permiso en tiempo de ejecución y no instala
/// nada (SPEC-CORE-002). Cada iteración que agrega un módulo lo agrega en las dos listas.
/// </summary>
public static class ModulosDeSucursal
{
    /// <summary>Módulos cargados: los que registran servicios y rutas.</summary>
    public static IReadOnlyList<IModulo> Todos { get; } = [new CoreModulo(), new SincronizacionModulo(), new CatalogoModulo(), new TercerosModulo(), new InventariosModulo(), new AutomotrizModulo(), new VentasModulo(), new CajaModulo(), new FinanzasModulo(), new ComprasModulo(), new ReportesModulo(), new CrmModulo(), new FiscalModulo(), new TallerModulo()];

    /// <summary>Módulos del producto: los que se migran siempre. Incluye al menos todo lo cargado.</summary>
    public static IReadOnlyList<ModuloDelProducto> DelProducto { get; } = [new(DeclaracionCore.Declaracion), new(DeclaracionSincronizacion.Declaracion), new(DeclaracionCatalogo.Declaracion), new(DeclaracionTerceros.Declaracion), new(DeclaracionInventarios.Declaracion), new(DeclaracionAutomotriz.Declaracion), new(DeclaracionVentas.Declaracion), new(DeclaracionCaja.Declaracion), new(DeclaracionFinanzas.Declaracion), new(DeclaracionCompras.Declaracion), new(DeclaracionReportes.Declaracion), new(DeclaracionCrm.Declaracion), new(DeclaracionFiscal.Declaracion), new(DeclaracionTaller.Declaracion)];
}
