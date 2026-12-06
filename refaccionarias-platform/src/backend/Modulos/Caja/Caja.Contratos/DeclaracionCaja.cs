using Plataforma.Compartido.Modulos;

namespace Plataforma.Caja.Contratos;

/// <summary>
/// Permisos que declara POS (SPEC-POS-001 §5.1; <c>permisos.md</c> §3). <c>core.sucursal.administrar</c>, <c>ven.venta.crear</c> y <c>rep.caja.consultar</c> son de otros
/// módulos y no se declaran aquí. Los permisos de dinero de otros módulos que POS exige en <c>/pos/cobros</c> y <c>/pos/reembolsos</c> (<c>fin.abono.registrar</c>,
/// <c>ven.anticipo.recibir</c>, <c>ven.venta.cancelar</c>, <c>ven.devolucion.registrar</c>) los declaran VEN y FIN.
/// </summary>
public static class PermisosDeCaja
{
    public const string TurnoAbrir = "pos.turno.abrir";
    public const string CobroRegistrar = "pos.cobro.registrar";
    public const string MovimientoRegistrar = "pos.movimiento.registrar";
    public const string CorteRealizar = "pos.corte.realizar";

    /// <summary>Autorizar la diferencia de un corte. Quien lo tiene también ve el efectivo esperado de un turno abierto (corte ciego).</summary>
    public const string CorteAutorizarDiferencia = "pos.corte.autorizar_diferencia";

    /// <summary>Autorizar un retiro o una salida de caja con el propio acto de registrarlo (SPEC-POS-001 N7, DEC-234; provisional). No deja ver el efectivo esperado.</summary>
    public const string MovimientoAutorizarRetiro = "pos.movimiento.autorizar_retiro";

    public const string TurnoReabrir = "pos.turno.reabrir";
}

/// <summary>Tipos de evento que publica POS en la misma transacción del cambio (regla dura 11; SPEC-POS-001 §5.1). Nombres finales de DEC-139 (<c>catalogo-api.md</c> §7); no tienen evento la venta en espera ni las reglas de descuento.</summary>
public static class EventosDeCaja
{
    public const string CajaRegistrada = "pos.caja.registrada";
    public const string CajaActualizada = "pos.caja.actualizada";
    public const string TurnoAbierto = "pos.turno.abierto";
    public const string TurnoCerrado = "pos.turno.cerrado";
    public const string TurnoReabierto = "pos.turno.reabierto";
    public const string MovimientoRegistrado = "pos.movimiento.registrado";
    public const string ArqueoRegistrado = "pos.arqueo.registrado";
    public const string PagoRegistrado = "pos.pago.registrado";
    public const string PagoDevuelto = "pos.pago.devuelto";
}

/// <summary>
/// Declaración del módulo POS: depende de VEN (arquitectura-modular §3); FIN es una integración opcional (cobro de abonos). POS no ofrece contratos en proceso
/// en E1: nadie depende de POS (VEN nunca llama a POS). Sin rutas ni tablas todavía: las agregan las iteraciones de POS dentro de su carpeta.
/// </summary>
public static class DeclaracionCaja
{
    public const string Codigo = "pos";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Cajero = "Cajero";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ven"],
        Permisos:
        [
            new(PermisosDeCaja.TurnoAbrir, "Abrir un turno de caja y ver las cajas de la sucursal", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero]),
            new(PermisosDeCaja.CobroRegistrar, "Cobrar documentos, registrar reembolsos y reimprimir comprobantes", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero]),
            new(PermisosDeCaja.MovimientoRegistrar, "Registrar entradas, salidas y retiros de caja", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero]),
            new(PermisosDeCaja.MovimientoAutorizarRetiro, "Autorizar y registrar retiros y salidas de efectivo de la caja", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
            new(PermisosDeCaja.CorteRealizar, "Hacer arqueos y el corte del turno", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Cajero]),
            new(PermisosDeCaja.CorteAutorizarDiferencia, "Autorizar la diferencia de un corte y ver el efectivo esperado de un turno abierto", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor]),
            new(PermisosDeCaja.TurnoReabrir, "Reabrir el último turno cerrado de una caja", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
        ]);
}

/// <summary>
/// Integraciones opcionales de POS y qué pasa si el módulo que las implementa no está o está deshabilitado (arquitectura-modular §4, columna «Si falta»).
/// La clave es el código del módulo; el valor, lo que POS hace.
/// </summary>
public static class IntegracionesOpcionalesDeCaja
{
    public static IReadOnlyDictionary<string, string> SiFalta { get; } = new Dictionary<string, string>
    {
        ["fin"] = "La caja no cobra abonos: POST /pos/cobros con documentoTipo fin.abono responde pos.cobro.documento_tipo_no_valido y no hay reversa de abono; el resto de la caja sigue igual.",
    };
}
