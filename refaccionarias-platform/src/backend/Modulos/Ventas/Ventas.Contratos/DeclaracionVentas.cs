using Plataforma.Compartido.Modulos;

namespace Plataforma.Ventas.Contratos;

/// <summary>
/// Permisos que declara VEN (SPEC-VEN-001 §6.1, SPEC-VEN-002 §5.1 y SPEC-VEN-003 §5.1; <c>permisos.md</c> §3). Los de límite (<c>L</c>) llevan el valor en el rol.
/// <c>cat.precio.administrar</c>, <c>cat.costo.consultar</c> y <c>rep.ventas.consultar</c> son de otros módulos y no se declaran aquí.
/// </summary>
public static class PermisosDeVentas
{
    public const string CotizacionCrear = "ven.cotizacion.crear";

    /// <summary>Propuesto por SPEC-VEN-002 duda T4: ver las cotizaciones de todos, no solo las propias.</summary>
    public const string CotizacionConsultarTodas = "ven.cotizacion.consultar_todas";

    public const string VentaCrear = "ven.venta.crear";
    public const string DescuentoManual = "ven.descuento.manual";
    public const string DescuentoAutorizar = "ven.descuento.autorizar";
    public const string PrecioModificar = "ven.precio.modificar";
    public const string PrecioAutorizar = "ven.precio.autorizar";

    /// <summary>DEC-148: el margen no comparte permiso con el precio (unidades distintas). No admite límite numérico: quien lo tiene autoriza cualquier margen.</summary>
    public const string MargenAutorizar = "ven.margen.autorizar";

    /// <summary>Solicitar la cancelación de una venta; la autoriza <see cref="CancelacionAutorizar"/>.</summary>
    public const string VentaCancelar = "ven.venta.cancelar";

    public const string CancelacionAutorizar = "ven.cancelacion.autorizar";
    public const string DevolucionRegistrar = "ven.devolucion.registrar";
    public const string DevolucionAutorizar = "ven.devolucion.autorizar";

    /// <summary>Propuesto por SPEC-VEN-003 duda T4 (SC-016): autorizar una devolución fuera del plazo.</summary>
    public const string DevolucionAutorizarFueraDePlazo = "ven.devolucion.autorizar_fuera_de_plazo";

    public const string AnticipoRecibir = "ven.anticipo.recibir";

    /// <summary>Propuesto por SPEC-VEN-003 duda T4 (SC-016): autorizar la devolución de un anticipo. De origen, administrador, gerente de sucursal y supervisor (DEC-204, D-04).</summary>
    public const string AnticipoAutorizar = "ven.anticipo.autorizar";
}

/// <summary>Tipos de evento que publica VEN en la misma transacción del cambio (regla dura 11; <c>catalogo-api.md</c> §7).</summary>
public static class EventosDeVentas
{
    public const string CotizacionCreada = "ven.cotizacion.creada";
    public const string CotizacionActualizada = "ven.cotizacion.actualizada";
    public const string CotizacionConvertida = "ven.cotizacion.convertida";
    public const string CotizacionVencida = "ven.cotizacion.vencida";
    public const string CotizacionPerdida = "ven.cotizacion.perdida";
    public const string DocumentoConfirmado = "ven.documento.confirmado";
    public const string DocumentoSaldoActualizado = "ven.documento.saldo_actualizado";
    public const string DocumentoPagado = "ven.documento.pagado";
    public const string DocumentoCancelado = "ven.documento.cancelado";
    public const string DevolucionRegistrada = "ven.devolucion.registrada";
    public const string AnticipoRecibido = "ven.anticipo.recibido";
    public const string AnticipoAplicado = "ven.anticipo.aplicado";
    public const string AnticipoRegresado = "ven.anticipo.regresado";
    public const string AnticipoDevuelto = "ven.anticipo.devuelto";
}

/// <summary>
/// Declaración del módulo VEN: depende de TER y CAT (arquitectura-modular §3). INV y FIN son integraciones opcionales (§4) y no entran aquí: ver
/// <see cref="IntegracionesOpcionalesDeVentas"/>. Sin rutas ni tablas todavía: las agregan las iteraciones de VEN dentro de su carpeta.
/// </summary>
public static class DeclaracionVentas
{
    public const string Codigo = "ven";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Gerente0 = "Gerente de sucursal=0";
    private const string Supervisor = "Supervisor";
    private const string Supervisor0 = "Supervisor=0";
    private const string Vendedor = "Vendedor";
    private const string Vendedor0 = "Vendedor=0";
    private const string Cajero = "Cajero";
    private const string Cajero0 = "Cajero=0";
    private const string Asesor = "Asesor de servicio";
    private const string Asesor0 = "Asesor de servicio=0";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ter", "cat"],
        Permisos:
        [
            new(PermisosDeVentas.CotizacionCrear, "Crear, corregir y cerrar cotizaciones; calcular precios para cotizar", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Asesor]),
            new(PermisosDeVentas.CotizacionConsultarTodas, "Ver las cotizaciones de todos los vendedores de la sucursal", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
            new(PermisosDeVentas.VentaCrear, "Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero]),
            new(PermisosDeVentas.DescuentoManual, "Dar un descuento a mano, hasta el límite del rol", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente0, Supervisor0, Vendedor0, Cajero0, Asesor0]),
            new(PermisosDeVentas.DescuentoAutorizar, "Autorizar un descuento a mano sobre el límite de otra persona", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor0]),
            new(PermisosDeVentas.PrecioModificar, "Cambiar un precio a mano, hasta el límite del rol", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente0, Supervisor0]),
            new(PermisosDeVentas.PrecioAutorizar, "Autorizar un precio a mano sobre el límite de otra persona (en porcentaje)", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor0]),
            new(PermisosDeVentas.MargenAutorizar, "Autorizar una venta bajo el margen mínimo", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
            new(PermisosDeVentas.VentaCancelar, "Solicitar la cancelación de una venta", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero]),
            new(PermisosDeVentas.CancelacionAutorizar, "Autorizar la cancelación de una venta", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
            new(PermisosDeVentas.DevolucionRegistrar, "Registrar devoluciones de venta", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero]),
            new(PermisosDeVentas.DevolucionAutorizar, "Autorizar una devolución de venta", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
            new(PermisosDeVentas.DevolucionAutorizarFueraDePlazo, "Autorizar una devolución fuera del plazo", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeVentas.AnticipoRecibir, "Recibir, aplicar y solicitar la devolución de anticipos", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero]),
            new(PermisosDeVentas.AnticipoAutorizar, "Autorizar la devolución de un anticipo", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
        ]);
}

/// <summary>
/// Integraciones opcionales de VEN y qué pasa si el módulo que las implementa no está o está deshabilitado (arquitectura-modular §4, columna «Si falta»).
/// La clave es el código del módulo; el valor, lo que VEN hace. Debe coincidir con las integraciones opcionales de la tabla de módulos de las pruebas de arquitectura.
/// </summary>
public static class IntegracionesOpcionalesDeVentas
{
    public static IReadOnlyDictionary<string, string> SiFalta { get; } = new Dictionary<string, string>
    {
        ["inv"] = "Ventas no valida ni mueve existencias (empresa de servicios): sin faltantes, sin salidas y sin entradas por devolución; toda línea devuelta es noReingresa. Una venta que sí movió inventario no se cancela ni se devuelve mientras falte: responde ven.inventario.modulo_no_disponible.",
        ["fin"] = "Solo ventas de contado y devoluciones solo con reembolso: aCredito responde ven.credito.modulo_no_disponible y el saldo a favor, ven.saldo_favor.modulo_no_disponible.",
    };
}
