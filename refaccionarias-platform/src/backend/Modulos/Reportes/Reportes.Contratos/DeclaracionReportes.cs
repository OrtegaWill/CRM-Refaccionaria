using Plataforma.Compartido.Modulos;

namespace Plataforma.Reportes.Contratos;

/// <summary>
/// Permisos que declara REP (SPEC-REP-001 §6.1 punto 6; <c>permisos.md</c> §3). <c>cat.costo.consultar</c>, <c>core.bitacora.consultar</c> y <c>pos.corte.autorizar_diferencia</c> son de otros
/// módulos y REP solo los consulta. <c>rep.consolidado.consultar</c> no se declara todavía.
/// </summary>
public static class PermisosDeReportes
{
    public const string VentasConsultar = "rep.ventas.consultar";
    public const string VentasConsultarPropias = "rep.ventas.consultar_propias";
    public const string InventarioConsultar = "rep.inventario.consultar";
    public const string MargenConsultar = "rep.margen.consultar";
    public const string CajaConsultar = "rep.caja.consultar";
    public const string CajaConsultarPropios = "rep.caja.consultar_propios";
    public const string ComprasConsultar = "rep.compras.consultar";
    public const string PagarConsultar = "rep.pagar.consultar";
    public const string CrmConsultar = "rep.crm.consultar";
    public const string TallerConsultar = "rep.taller.consultar";

    /// <summary>Ver la lista de exportaciones de toda la empresa en Administración > Exportaciones, solo en las sucursales donde se tiene; sin descarga (IT-892).</summary>
    public const string ExportacionesAdministrar = "rep.exportaciones.administrar";
}

/// <summary>Parámetros de REP (nivel empresa, valores técnicos; SPEC-REP-001 §6.1 punto 1). Se siembran en <c>database/migrations/rep</c>.</summary>
public static class ParametrosDeReportes
{
    public const string PeriodoMaximoDias = "rep.periodo_maximo_dias";
    public const string PeriodoMaximoExportacionDias = "rep.periodo_maximo_exportacion_dias";
    public const string FilasEnLinea = "rep.filas_en_linea";
    public const string FilasMaximasHoja = "rep.filas_maximas_hoja";
    public const string FilasMaximasPdf = "rep.filas_maximas_pdf";
    public const string ExportacionHoras = "rep.exportacion_horas";

    /// <summary>Rangos de días de vencido de <c>antiguedad</c> (SPEC-REP-002 DN-R-02, pendiente de dato): texto «1-30,31-60,61+». Sin valor, el reporte responde 422 <c>rep.antiguedad.sin_rangos</c>. La definición la siembra <c>database/migrations/rep/0003</c>; el valor se fija con <c>PUT /api/v1/core/parametros/{codigo}</c>.</summary>
    public const string RangosDeAntiguedad = "rep.antiguedad.rangos";
}

/// <summary>
/// Declaración del módulo REP: depende solo de CORE. VEN, INV, POS, FIN, CAT y TAL son integraciones opcionales de lectura (REP las consume por sus contratos) y ninguno conoce a REP.
/// Roles de origen según <c>permisos.md</c> §3.
/// </summary>
public static class DeclaracionReportes
{
    public const string Codigo = "rep";

    private const string Administrador = "Administrador de empresa";
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Vendedor = "Vendedor";
    private const string Cajero = "Cajero";
    private const string Almacenista = "Almacenista";
    private const string Comprador = "Comprador";
    private const string Administrativo = "Administrativo";
    private const string Direccion = "Dirección (consulta)";
    private const string Jefe = "Jefe de taller";
    private const string Asesor = "Asesor de servicio";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["core"],
        Permisos:
        [
            new(PermisosDeReportes.VentasConsultar, "Consultar los reportes de ventas de la sucursal", RolesSemilla: [Administrador, Gerente, Supervisor, Administrativo, Direccion]),
            new(PermisosDeReportes.VentasConsultarPropias, "Consultar los reportes de ventas propias (solo las del usuario)", RolesSemilla: [Administrador, Vendedor]),
            new(PermisosDeReportes.InventarioConsultar, "Consultar los reportes de inventario", RolesSemilla: [Administrador, Gerente, Supervisor, Almacenista, Comprador, Direccion]),
            new(PermisosDeReportes.MargenConsultar, "Consultar los reportes de márgenes", RolesSemilla: [Administrador, Gerente, Direccion]),
            new(PermisosDeReportes.CajaConsultar, "Consultar los reportes de caja y cartera de la sucursal", RolesSemilla: [Administrador, Gerente, Supervisor, Administrativo, Direccion]),
            new(PermisosDeReportes.CajaConsultarPropios, "Consultar los reportes de caja propios (solo los turnos del usuario)", RolesSemilla: [Administrador, Cajero]),
            new(PermisosDeReportes.ComprasConsultar, "Consultar los reportes de compras", RolesSemilla: [Administrador, Gerente, Supervisor, Almacenista, Comprador, Direccion]),
            new(PermisosDeReportes.PagarConsultar, "Consultar por pagar y la antigüedad de saldos", RolesSemilla: [Administrador, Gerente, Supervisor, Administrativo, Direccion]),
            new(PermisosDeReportes.CrmConsultar, "Consultar los indicadores de CRM", RolesSemilla: [Administrador, Gerente, Supervisor, Direccion, Jefe]),
            new(PermisosDeReportes.TallerConsultar, "Consultar los indicadores del taller", RolesSemilla: [Administrador, Gerente, Direccion, Jefe, Asesor]),
            new(PermisosDeReportes.ExportacionesAdministrar, "Ver las exportaciones de reportes de toda la empresa (solo la lista, sin descargar)", RolesSemilla: [Administrador]),
        ]);
}
