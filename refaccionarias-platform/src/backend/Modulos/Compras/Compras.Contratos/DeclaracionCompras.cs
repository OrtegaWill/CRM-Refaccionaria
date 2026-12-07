using Plataforma.Compartido.Modulos;

namespace Plataforma.Compras.Contratos;

/// <summary>
/// Permisos que declara COM (SPEC-COM-001 §5.1; <c>permisos.md</c> §3). <c>cat.costo.consultar</c> y <c>cat.producto.administrar</c> son de CAT. <c>com.compra.autorizar</c>
/// es de órdenes por monto (V1, BR-COM-004; IT-404).
/// </summary>
public static class PermisosDeCompras
{
    /// <summary>Capturar compras y productos por proveedor. Escribir un costo exige además <c>cat.costo.consultar</c>.</summary>
    public const string CompraRegistrar = "com.compra.registrar";

    public const string RecepcionRegistrar = "com.recepcion.registrar";

    /// <summary>Propuesto por SPEC-COM-001 duda T8 (SC-016): autorizar recibir de más y corregir una recepción.</summary>
    public const string RecepcionAutorizar = "com.recepcion.autorizar";

    public const string DevolucionRegistrar = "com.devolucion.registrar";

    /// <summary>Pedir mercancía (requisición, SPEC-COM-002 §5.1, T6). Los roles que la llevan los fija el negocio (DN-25); la semilla de roles es de otra iteración.</summary>
    public const string RequisicionRegistrar = "com.requisicion.registrar";

    /// <summary>
    /// Confirmar una orden de compra hasta el límite del rol y autorizar la de otra persona sobre el suyo (BR-COM-004, SPEC-COM-002 §5.3). El límite es un importe sin impuestos (DN-03).
    /// Los límites de cada rol son datos del negocio (DN-02): la semilla no inventa ninguno (Administrador sin tope, Gerente con 0).
    /// </summary>
    public const string CompraAutorizar = "com.compra.autorizar";

    /// <summary>Capturar, consultar y cancelar el documento del proveedor (factura o nota de crédito; SPEC-COM-002 §5.4, T6). Los roles los fija el negocio (DN-25); la semilla de roles es de otra iteración.</summary>
    public const string DocumentoProveedorRegistrar = "com.documento_proveedor.registrar";

    /// <summary>Autorizar la diferencia entre el subtotal del documento del proveedor y lo recibido o devuelto cuando pasa de la tolerancia (RP-COM-05, DN-11). Quién la lleva es dato del negocio.</summary>
    public const string DocumentoProveedorAutorizarDiferencia = "com.documento_proveedor.autorizar_diferencia";
}

/// <summary>Tipos de evento que publica COM en la misma transacción del cambio (regla dura 11; SPEC-COM-001 §5.1). Nombres finales de DEC-139 (<c>catalogo-api.md</c> §7); no tienen evento los productos por proveedor.</summary>
public static class EventosDeCompras
{
    public const string CompraRegistrada = "com.compra.registrada";
    public const string CompraActualizada = "com.compra.actualizada";
    public const string CompraCancelada = "com.compra.cancelada";
    public const string CompraCerrada = "com.compra.cerrada";
    public const string RecepcionRegistrada = "com.recepcion.registrada";
    public const string RecepcionCorregida = "com.recepcion.corregida";
    public const string DevolucionRegistrada = "com.devolucion.registrada";
    public const string RequisicionRegistrada = "com.requisicion.registrada";
    public const string RequisicionActualizada = "com.requisicion.actualizada";
    public const string RequisicionCancelada = "com.requisicion.cancelada";
    public const string RequisicionRechazada = "com.requisicion.rechazada";
    public const string CotizacionProveedorRegistrada = "com.cotizacion_proveedor.registrada";
    public const string CotizacionProveedorDescartada = "com.cotizacion_proveedor.descartada";
    public const string OrdenRegistrada = "com.orden.registrada";
    public const string OrdenActualizada = "com.orden.actualizada";
    public const string OrdenAutorizada = "com.orden.autorizada";
    public const string OrdenEnviada = "com.orden.enviada";
    public const string OrdenCancelada = "com.orden.cancelada";
    public const string OrdenCerrada = "com.orden.cerrada";
    public const string DocumentoProveedorRegistrado = "com.documento_proveedor.registrado";
    public const string DocumentoProveedorCancelado = "com.documento_proveedor.cancelado";
}

/// <summary>
/// Declaración del módulo COM: depende de TER e INV (arquitectura-modular §3); FIN es una integración opcional (cuentas por pagar, V1). COM no ofrece contratos
/// en proceso en E1: nadie depende de COM (INV nunca la consulta). Sin rutas ni tablas todavía: las agregan las iteraciones de COM dentro de su carpeta.
/// </summary>
public static class DeclaracionCompras
{
    public const string Codigo = "com";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Almacenista = "Almacenista";
    private const string Comprador = "Comprador";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ter", "inv"],
        Permisos:
        [
            new(PermisosDeCompras.CompraRegistrar, "Registrar y consultar compras y productos por proveedor", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Comprador]),
            new(PermisosDeCompras.RecepcionRegistrar, "Recibir mercancía contra una compra", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Almacenista, Comprador]),
            new(PermisosDeCompras.RecepcionAutorizar, "Autorizar recibir de más y corregir una recepción", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
            new(PermisosDeCompras.DevolucionRegistrar, "Registrar devoluciones a proveedor", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Comprador]),
            new(PermisosDeCompras.RequisicionRegistrar, "Registrar y consultar requisiciones de compra", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCompras.DocumentoProveedorRegistrar, "Registrar, consultar y cancelar el documento del proveedor (factura y nota de crédito)", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCompras.DocumentoProveedorAutorizarDiferencia, "Autorizar la diferencia del documento del proveedor contra lo recibido o devuelto", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCompras.CompraAutorizar, "Confirmar órdenes de compra hasta el límite del rol y autorizar las que lo pasan", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente + "=0"]),
        ]);
}

/// <summary>
/// Integraciones opcionales de COM y qué pasa si el módulo que las implementa no está o está deshabilitado (arquitectura-modular §4, columna «Si falta»).
/// La clave es el código del módulo; el valor, lo que COM hace.
/// </summary>
public static class IntegracionesOpcionalesDeCompras
{
    public static IReadOnlyDictionary<string, string> SiFalta { get; } = new Dictionary<string, string>
    {
        ["fin"] = "El documento del proveedor se registra igual y no genera adeudo ni saldo a favor en el sistema (SPEC-COM-002 §5.4).",
    };
}

/// <summary>Códigos de los parámetros de COM (sin valor del negocio sembrado: duda N2 y N3 de SPEC-COM-001).</summary>
public static class ParametrosDeCompras
{
    /// <summary>Porcentaje de la cantidad comprada que se puede recibir de más sin autorización; sin valor, 0.</summary>
    public const string ToleranciaRecepcion = "com.tolerancia_recepcion";

    /// <summary><c>soloDiferencia</c> (por omisión) o <c>noVendible</c>.</summary>
    public const string DanadosDestino = "com.danados_destino";

    public const string AlmacenDanados = "com.almacen_danados";

    /// <summary>Importe, sin impuestos, que puede diferir el subtotal del documento del proveedor de lo recibido o devuelto sin autorización; sin valor, 0 (DN-11).</summary>
    public const string ToleranciaDocumentoProveedor = "com.tolerancia_documento_proveedor";
}

/// <summary>Los tipos de <c>origen.tipo</c> que COM pone en los movimientos de INV (SPEC-COM-001 §5.1; BR-INV-009: una línea produce a lo más un movimiento por tipo y origen).</summary>
public static class OrigenesDeCompras
{
    public const string LineaDeRecepcion = "com.recepcion_linea";
    public const string LineaDeRecepcionDanada = "com.recepcion_linea_danada";
    public const string Correccion = "com.recepcion_correccion";

    /// <summary>La compensación de lo dañado que se había entrado a un almacén no vendible: otro <c>origen.tipo</c> para no chocar con la de lo vendible (BR-INV-009).</summary>
    public const string CorreccionDanada = "com.recepcion_correccion_danada";
    public const string LineaDeDevolucion = "com.devolucion_linea";
}

/// <summary>Tipos de movimiento de INV que usa COM.</summary>
public static class TiposDeMovimientoCompra
{
    public const string EntradaCompra = "entrada_compra";
    public const string SalidaDevolucionProveedor = "salida_devolucion_proveedor";

    /// <summary>Tipo de la salida con que se compensa una entrada mal capturada (INV pone el costo promedio vigente; DEC-122 punto 5).</summary>
    public const string SalidaCorreccion = "salida_ajuste";
}
