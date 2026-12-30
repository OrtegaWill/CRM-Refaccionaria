using Plataforma.Compartido.Modulos;

namespace Plataforma.Finanzas.Contratos;

/// <summary>Permisos que declara FIN (SPEC-FIN-001 §5.1; <c>permisos.md</c> §3). El alcance lo da la asignación del rol; el límite, el rol.</summary>
public static class PermisosDeFinanzas
{
    public const string CreditoAdministrar = "fin.credito.administrar";

    /// <summary>Autorizar una venta a crédito sin disponible o con saldo vencido. Admite un límite por rol (el excedente que puede autorizar).</summary>
    public const string CreditoAutorizarExcedente = "fin.credito.autorizar_excedente";

    public const string AbonoRegistrar = "fin.abono.registrar";

    /// <summary>Propuesto por SPEC-FIN-001 duda T4 (SC-016): autorizar la reversa de un abono.</summary>
    public const string AbonoAutorizarReversa = "fin.abono.autorizar_reversa";

    /// <summary>Autorizar el descuento por liquidación del adeudo total (SPEC-FIN-001 §15.10). Sin límite: siempre se pide, por cualquier importe.</summary>
    public const string AbonoAutorizarDescuento = "fin.abono.autorizar_descuento";

    /// <summary>Plantilla, simular, aplicar, consultar cargas de saldos iniciales y pedir sus reversas (SPEC-FIN-001 §14.5).</summary>
    public const string SaldoInicialCargar = "fin.saldo_inicial.cargar";

    /// <summary>Autorizar la reversa de una carga o partida de saldos iniciales (SPEC-FIN-001 §14.5).</summary>
    public const string SaldoInicialAutorizarReversa = "fin.saldo_inicial.autorizar_reversa";

    /// <summary>Documentos por pagar, programacion y pagos a proveedores (SPEC-FIN-002 §9).</summary>
    public const string CxpAdministrar = "fin.cxp.administrar";

    /// <summary>Autorizar la reversa de un pago a proveedor o de una aplicacion de saldo a favor (SPEC-FIN-002 §9; roles pendientes de dato, DN-25).</summary>
    public const string CxpAutorizarReversa = "fin.cxp.autorizar_reversa";

    /// <summary>Solo consultar por pagar (opcional, DN-25: los roles los da el negocio; sin roles de semilla).</summary>
    public const string CxpConsultar = "fin.cxp.consultar";
}

/// <summary>Tipos de evento que publica FIN en la misma transacción del cambio (regla dura 11; SPEC-FIN-001 §5.1).</summary>
public static class EventosDeFinanzas
{
    public const string LineaCreditoActualizada = "fin.linea_credito.actualizada";
    public const string DocumentoCobrarRegistrado = "fin.documento_cobrar.registrado";
    public const string AplicacionRegistrada = "fin.aplicacion.registrada";
    public const string SaldoFavorMovido = "fin.saldo_favor.movido";
    public const string AbonoRegistrado = "fin.abono.registrado";
    public const string AbonoRevertido = "fin.abono.revertido";
    public const string CreditoBloqueado = "fin.credito.bloqueado";
    public const string SaldoInicialAplicado = "fin.saldo_inicial.aplicado";
    public const string SaldoInicialRevertido = "fin.saldo_inicial.revertido";
    public const string DocumentoPagarRegistrado = "fin.documento_pagar.registrado";
    public const string DocumentoPagarCancelado = "fin.documento_pagar.cancelado";
    public const string DocumentoPagarProgramado = "fin.documento_pagar.programado";
    public const string SaldoFavorProveedorMovido = "fin.saldo_favor_proveedor.movido";
    public const string PagoProveedorRegistrado = "fin.pago_proveedor.registrado";
    public const string PagoProveedorRevertido = "fin.pago_proveedor.revertido";
}

/// <summary>Declaración del módulo FIN: depende solo de TER (arquitectura-modular §3). Sin rutas ni tablas todavía: las agrega la iteración de FIN en su carpeta.</summary>
public static class DeclaracionFinanzas
{
    public const string Codigo = "fin";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Cajero = "Cajero";
    private const string Administrativo = "Administrativo";
    private const string Administrativo0 = "Administrativo=0";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ter"],
        Permisos:
        [
            new(PermisosDeFinanzas.CreditoAdministrar, "Administrar líneas de crédito, ver documentos por cobrar y estados de cuenta", RolesSemilla: [RolAdministradorDeEmpresa, Administrativo]),
            new(PermisosDeFinanzas.CreditoAutorizarExcedente, "Autorizar una venta a crédito sin disponible o con saldo vencido, hasta el límite del rol", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Administrativo0]),
            new(PermisosDeFinanzas.AbonoRegistrar, "Registrar abonos, consultarlos y ver saldos a favor", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero, Administrativo]),
            new(PermisosDeFinanzas.AbonoAutorizarReversa, "Autorizar la reversa de un abono", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeFinanzas.AbonoAutorizarDescuento, "Autorizar el descuento por liquidación del adeudo total de un cliente", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
            new(PermisosDeFinanzas.SaldoInicialCargar, "Cargar saldos iniciales de cartera, consultarlos y pedir su reversa", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeFinanzas.SaldoInicialAutorizarReversa, "Autorizar la reversa de saldos iniciales", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeFinanzas.CxpAdministrar, "Administrar documentos por pagar, programar y registrar pagos a proveedores", RolesSemilla: [RolAdministradorDeEmpresa, Administrativo]),
            new(PermisosDeFinanzas.CxpAutorizarReversa, "Autorizar la reversa de un pago a proveedor", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeFinanzas.CxpConsultar, "Consultar documentos por pagar y estados de cuenta de proveedores", RolesSemilla: [RolAdministradorDeEmpresa]),
        ]);
}
