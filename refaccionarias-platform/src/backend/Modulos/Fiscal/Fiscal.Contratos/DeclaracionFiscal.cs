using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Fiscal.Contratos;

/// <summary>
/// Permisos de FIS (SPEC-FIS-001 §6.1 punto 6; permisos.md §3.3). Los tres primeros ya estaban en la matriz; los tres últimos son nuevos (T5) y sustituyen a
/// <c>core.parametro.editar</c> y <c>cat.producto.administrar</c> de la especificación general, que son de otros módulos.
/// </summary>
public static class PermisosDeFiscal
{
    public const string FacturaEmitir = "fis.factura.emitir";
    public const string FacturaCancelar = "fis.factura.cancelar";
    public const string GlobalEmitir = "fis.global.emitir";

    /// <summary>Emisor, sucursal fiscal, certificado y credenciales del proveedor. Alcance de empresa.</summary>
    public const string EmisorAdministrar = "fis.emisor.administrar";

    /// <summary>Claves por concepto y por categoría, y correspondencias de unidades, impuestos y formas de pago.</summary>
    public const string ClaveAdministrar = "fis.clave.administrar";

    /// <summary>Consultar y descargar comprobantes.</summary>
    public const string ComprobanteConsultar = "fis.comprobante.consultar";

    public static IReadOnlyList<string> Todos { get; } = [FacturaEmitir, FacturaCancelar, GlobalEmitir, EmisorAdministrar, ClaveAdministrar, ComprobanteConsultar];
}

/// <summary>Parámetros de FIS que ya tienen definición (<c>database/migrations/fis</c>). El resto del punto 5 llega con la iteración que los usa.</summary>
public static class ParametrosDeFiscal
{
    public const string CertificadoAlertaDias = "fis.certificado_alerta_dias";
}

/// <summary>
/// Declaración del módulo FIS: depende de VEN y, por esa vía, de CORE, TER y CAT (SPEC-FIS-001 §6.1 punto 3). El núcleo no conoce lo fiscal: nada de esto vive fuera de este módulo.
/// </summary>
public static class DeclaracionFiscal
{
    public const string Codigo = "fis";

    private const string Administrador = "Administrador de empresa";
    private const string Gerente = "Gerente de sucursal";
    private const string GerenteConLimite = "Gerente de sucursal=0";
    private const string Supervisor = "Supervisor";
    private const string Vendedor = "Vendedor";
    private const string Cajero = "Cajero";
    private const string Administrativo = "Administrativo";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ven"],
        Permisos:
        [
            new(PermisosDeFiscal.FacturaEmitir, "Facturar una venta y capturar los datos fiscales del receptor", RolesSemilla: [Administrador, Gerente, Supervisor, Vendedor, Cajero, Administrativo]),
            new(PermisosDeFiscal.FacturaCancelar, "Cancelar o sustituir una factura, hasta el límite por importe del rol", AdmiteLimite: true, RolesSemilla: [Administrador, GerenteConLimite, Administrativo]),
            new(PermisosDeFiscal.GlobalEmitir, "Emitir la factura global del periodo", RolesSemilla: [Administrador, Administrativo]),
            new(PermisosDeFiscal.EmisorAdministrar, "Administrar el emisor, el certificado de sello y las credenciales del proveedor", ExigeAlcanceDeEmpresa: true, RolesSemilla: [Administrador]),
            new(PermisosDeFiscal.ClaveAdministrar, "Administrar las claves del SAT por concepto y categoría y las correspondencias de unidades, impuestos y formas de pago", RolesSemilla: [Administrador, Administrativo]),
            new(PermisosDeFiscal.ComprobanteConsultar, "Consultar y descargar comprobantes fiscales", RolesSemilla: [Administrador, Gerente, Supervisor, Vendedor, Cajero, Administrativo]),
        ]);
}

/// <summary>
/// Tablas de FIS y lo que la cuenta de operar puede hacer en cada una (IT-055; SPEC-FIS-001 §6.1 punto 5): configuración (IT-064) y comprobantes, cola y bitácora (IT-072). Ninguna admite
/// <c>Borrar</c>; los valores de los catálogos, el detalle de los comprobantes, sus XML y la bitácora solo se insertan.
/// </summary>
public static class TablasFiscales
{
    private const OperacionesDeTabla LeerInsertarActualizar = OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar;

    public static DeclaracionDeTablas Declaracion { get; } = new("fis",
    [
        new("fis_emisor", LeerInsertarActualizar),
        new("fis_sucursal", LeerInsertarActualizar),
        new("fis_certificado", LeerInsertarActualizar),
        new("fis_credencial", LeerInsertarActualizar),
        new("fis_receptor", LeerInsertarActualizar),
        new("fis_clave_concepto", LeerInsertarActualizar),
        new("fis_unidad", LeerInsertarActualizar),
        new("fis_impuesto", LeerInsertarActualizar),
        new("fis_forma_pago", LeerInsertarActualizar),
        new("fis_catalogo_version", LeerInsertarActualizar),
        new("fis_catalogo_valor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        // IT-072, primera parte: solo lectura (candado 3). La solicitud y la cola agregan Insertar y Actualizar según §6.1 punto 5 al traer el SQL que los usa.
        new("fis_comprobante", OperacionesDeTabla.Leer),
        new("fis_comprobante_concepto", OperacionesDeTabla.Leer),
        new("fis_comprobante_impuesto", OperacionesDeTabla.Leer),
        new("fis_comprobante_documento", OperacionesDeTabla.Leer),
        new("fis_comprobante_relacion", OperacionesDeTabla.Leer),
        new("fis_comprobante_xml", OperacionesDeTabla.Leer),
        new("fis_cola", OperacionesDeTabla.Leer),
        new("fis_bitacora", OperacionesDeTabla.Leer),
    ]);
}
