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

    /// <summary>Elegir la forma de pago de una global cuando hay empate (DEC-354 punto 3).</summary>
    public const string GlobalElegirFormaPago = "fis.global.elegir_forma_pago";

    /// <summary>Emisor, sucursal fiscal, certificado y credenciales del proveedor. Alcance de empresa.</summary>
    public const string EmisorAdministrar = "fis.emisor.administrar";

    /// <summary>Claves por concepto y por categoría, y correspondencias de unidades, impuestos y formas de pago.</summary>
    public const string ClaveAdministrar = "fis.clave.administrar";

    /// <summary>Consultar y descargar comprobantes.</summary>
    public const string ComprobanteConsultar = "fis.comprobante.consultar";

    public static IReadOnlyList<string> Todos { get; } = [FacturaEmitir, FacturaCancelar, GlobalEmitir, GlobalElegirFormaPago, EmisorAdministrar, ClaveAdministrar, ComprobanteConsultar];
}

/// <summary>Parámetros de FIS que ya tienen definición (<c>database/migrations/fis</c>). El resto del punto 5 llega con la iteración que los usa.</summary>
public static class ParametrosDeFiscal
{
    public const string CertificadoAlertaDias = "fis.certificado_alerta_dias";

    /// <summary>Horas sin timbrar del comprobante más antiguo antes de avisar (sucursal; técnico).</summary>
    public const string AlertaColaHoras = "fis.alerta_cola_horas";

    /// <summary>Tope del ajuste de centavos en pesos (punto 10). Vacío: no ajusta y no se timbra lo que no cuadre [CONT].</summary>
    public const string AjusteCentavosMaximo = "fis.ajuste_centavos_maximo";

    /// <summary>Tolerancia en centavos del total del proveedor frente al armado, por comprobante (DEC-245, B5); 1 por omisión.</summary>
    public const string ToleranciaCentavos = "fis.tolerancia_centavos";

    /// <summary>Si una venta a crédito se puede facturar (punto 11). Por omisión no [CONT].</summary>
    public const string FacturarCredito = "fis.facturar_credito";

    /// <summary>Periodicidad de la factura global: <c>diaria</c> o <c>mensual</c>; vacío, no se emite global (punto 5, F5) [CONT].</summary>
    public const string GlobalPeriodicidad = "fis.global_periodicidad";

    /// <summary>Si la global se emite sola al cerrar el periodo (F5). Por omisión no; esta iteración no la emite sola.</summary>
    public const string GlobalAutomatica = "fis.global_automatica";

    /// <summary>Ventas como máximo por global; las demás van en otra parte del periodo (T8).</summary>
    public const string GlobalMaximoDocumentos = "fis.global_maximo_documentos";

    /// <summary>Tipo de relación del egreso por devolución con su factura: <c>01</c> o <c>03</c>; vacío, no se emite egreso (punto 13, F13) [CONT].</summary>
    public const string EgresoTipoRelacion = "fis.egreso_tipo_relacion";

    /// <summary>Uso del CFDI del egreso de una factura nominativa; vacío, no se emite egreso (F13) [CONT].</summary>
    public const string EgresoUsoCfdi = "fis.egreso_uso_cfdi";

    /// <summary>De dónde sale la forma de pago del egreso: <c>factura</c>; vacío, no se emite egreso (F13) [CONT].</summary>
    public const string EgresoFormaPago = "fis.egreso_forma_pago";
}

/// <summary>Eventos de FIS, versión 1 (SPEC-FIS-001 §6.1 punto 7). Ninguno lleva certificado, llave, credencial ni XML (T9).</summary>
public static class EventosFiscales
{
    public const int Version = 1;
    /// <summary>En un egreso reintentado lleva además <c>reintentoDeId</c> (campo aditivo, enmienda de DEC-195).</summary>
    public const string Registrado = "fis.comprobante.registrado";
    public const string Timbrado = "fis.comprobante.timbrado";
    public const string Rechazado = "fis.comprobante.rechazado";
    public const string Descartado = "fis.comprobante.descartado";
    public const string CancelacionSolicitada = "fis.comprobante.cancelacion_solicitada";
    public const string CancelacionRechazada = "fis.comprobante.cancelacion_rechazada";
    public const string Cancelado = "fis.comprobante.cancelado";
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
    private const string Asesor = "Asesor de servicio";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ven"],
        Permisos:
        [
            new(PermisosDeFiscal.FacturaEmitir, "Facturar una venta y capturar los datos fiscales del receptor", RolesSemilla: [Administrador, Gerente, Supervisor, Vendedor, Cajero, Administrativo, Asesor]),
            new(PermisosDeFiscal.FacturaCancelar, "Cancelar o sustituir una factura, hasta el límite por importe del rol", AdmiteLimite: true, RolesSemilla: [Administrador, GerenteConLimite, Administrativo]),
            new(PermisosDeFiscal.GlobalEmitir, "Emitir la factura global del periodo", RolesSemilla: [Administrador, Administrativo]),
            new(PermisosDeFiscal.GlobalElegirFormaPago, "Elegir la forma de pago de la factura global cuando hay empate", RolesSemilla: [Administrador, Administrativo]),
            new(PermisosDeFiscal.EmisorAdministrar, "Administrar el emisor, el certificado de sello y las credenciales del proveedor", ExigeAlcanceDeEmpresa: true, RolesSemilla: [Administrador]),
            new(PermisosDeFiscal.ClaveAdministrar, "Administrar las claves del SAT por concepto y categoría y las correspondencias de unidades, impuestos y formas de pago", RolesSemilla: [Administrador, Administrativo]),
            new(PermisosDeFiscal.ComprobanteConsultar, "Consultar y descargar comprobantes fiscales", RolesSemilla: [Administrador, Gerente, Supervisor, Vendedor, Cajero, Administrativo, Asesor]),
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
        // IT-072: la solicitud inserta el comprobante con su detalle, sus XML, la cola y la bitácora; la cola y los cambios de estado actualizan comprobante, documento y cola.
        new("fis_comprobante", LeerInsertarActualizar),
        new("fis_comprobante_concepto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fis_comprobante_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fis_comprobante_documento", LeerInsertarActualizar),
        // IT-117: la nota de crédito inserta su relación con la factura.
        new("fis_comprobante_relacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fis_comprobante_xml", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fis_cola", LeerInsertarActualizar),
        new("fis_bitacora", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
    ]);
}
