using Plataforma.Compartido.Modulos;

namespace Plataforma.Taller.Contratos;

/// <summary>
/// Permisos que declara TAL (<c>permisos.md</c> §3.4; SPEC-TAL-001 §6.1 punto 2, SC-024 y SC-025). IT-388 los declara todos, también los que usan las iteraciones
/// siguientes (pendientes T-a): así ninguna vuelve a tocar las pruebas que leen la matriz. Solo dos admiten límite.
/// </summary>
public static class PermisosDeTaller
{
    public const string CitaAdministrar = "tal.cita.administrar";
    public const string OrdenAbrir = "tal.orden.abrir";
    public const string OrdenConsultar = "tal.orden.consultar";
    public const string OrdenConsultarTodas = "tal.orden.consultar_todas";
    public const string ImporteConsultar = "tal.importe.consultar";
    public const string DiagnosticoRegistrar = "tal.diagnostico.registrar";
    public const string PresupuestoElaborar = "tal.presupuesto.elaborar";
    public const string PresupuestoRegistrarAutorizacion = "tal.presupuesto.registrar_autorizacion";
    public const string AsignacionAdministrar = "tal.asignacion.administrar";
    public const string RefaccionSolicitar = "tal.refaccion.solicitar";
    public const string RefaccionEntregar = "tal.refaccion.entregar";
    public const string RefaccionDevolver = "tal.refaccion.devolver";
    public const string ActividadRegistrar = "tal.actividad.registrar";
    public const string ManoObraPrecioBajoMinimoAutorizar = "tal.mano_obra.precio_bajo_minimo.autorizar";
    public const string CalidadLiberar = "tal.calidad.liberar";
    public const string OrdenCerrar = "tal.orden.cerrar";
    public const string OrdenEntregar = "tal.orden.entregar";
    public const string EntregaSinPagoAutorizar = "tal.entrega.sin_pago.autorizar";
    public const string OrdenCancelar = "tal.orden.cancelar";
    public const string GarantiaRegistrar = "tal.garantia.registrar";
    public const string OrdenCancelacionAutorizar = "tal.orden.cancelacion.autorizar";
    public const string ConsumoNoCobradoAutorizar = "tal.consumo_no_cobrado.autorizar";
}

/// <summary>
/// Tipos de evento que publica TAL en la misma transacción del cambio (regla dura 11; <c>catalogo-api.md</c> §7, SPEC-TAL-001 a 004). Los declara IT-388 completos;
/// cada iteración publica los suyos. Los borradores de recepción y de presupuesto no publican evento.
/// </summary>
public static class EventosDeTaller
{
    public const string OrdenAbierta = "tal.orden.abierta";
    public const string OrdenPresupuestada = "tal.orden.presupuestada";
    public const string OrdenAutorizada = "tal.orden.autorizada";
    public const string OrdenRechazada = "tal.orden.rechazada";
    public const string OrdenTerminada = "tal.orden.terminada";
    public const string OrdenEntregada = "tal.orden.entregada";
    public const string OrdenCancelada = "tal.orden.cancelada";
    public const string RecomendacionRegistrada = "tal.recomendacion.registrada";
    public const string OrdenActualizada = "tal.orden.actualizada";
    public const string CitaGuardada = "tal.cita.guardada";
    public const string HallazgoGuardado = "tal.hallazgo.guardado";
    public const string PresupuestoDescartado = "tal.presupuesto.descartado";
    public const string TecnicoRegistrado = "tal.tecnico.registrado";
    public const string TecnicoActualizado = "tal.tecnico.actualizado";
    public const string BahiaRegistrada = "tal.bahia.registrada";
    public const string BahiaActualizada = "tal.bahia.actualizada";
    public const string AsignacionRegistrada = "tal.asignacion.registrada";
    public const string AsignacionCerrada = "tal.asignacion.cerrada";
    public const string RefaccionEntregada = "tal.refaccion.entregada";
    public const string RefaccionDevuelta = "tal.refaccion.devuelta";
    public const string SurtidoActualizado = "tal.surtido.actualizado";
    public const string LineaSustituida = "tal.linea.sustituida";
    public const string ActividadRegistrada = "tal.actividad.registrada";
    public const string ActividadActualizada = "tal.actividad.actualizada";
    public const string CalidadRegistrada = "tal.calidad.registrada";
    public const string CobroComplementarioGenerado = "tal.cobro_complementario.generado";
    public const string ConsumoClasificado = "tal.consumo.clasificado";
    public const string GarantiaOtorgada = "tal.garantia.otorgada";
}

/// <summary>
/// Declaración del módulo TAL: depende de CORE, TER, CAT y VEN (arquitectura-modular §3); INV y AUT son integraciones opcionales. Ningún módulo del núcleo conoce
/// a TAL. La orden de servicio, el consumo de inventario y el documento comercial son tres objetos distintos (CLAUDE.md, regla 10). Sin rutas todavía: las agregan
/// OC-07 y OC-08 dentro de esta carpeta.
/// </summary>
public static class DeclaracionTaller
{
    public const string Codigo = "tal";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3.4). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Vendedor = "Vendedor";
    private const string Cajero = "Cajero";
    private const string Almacenista = "Almacenista";
    private const string Administrativo = "Administrativo";
    private const string Direccion = "Dirección (consulta)";
    private const string Asesor = "Asesor de servicio";
    private const string Asesor0 = "Asesor de servicio=0";
    private const string Jefe = "Jefe de taller";
    private const string Jefe0 = "Jefe de taller=0";
    private const string Mecanico = "Mecánico";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ter", "cat", "ven"],
        Permisos:
        [
            new(PermisosDeTaller.CitaAdministrar, "Agendar, mover y cancelar citas del taller", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.OrdenAbrir, "Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.OrdenConsultar, "Leer órdenes de servicio; sin consultar_todas, solo las asignadas", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Almacenista, Administrativo, Asesor, Jefe, Mecanico, Direccion]),
            new(PermisosDeTaller.OrdenConsultarTodas, "Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Almacenista, Administrativo, Asesor, Jefe, Direccion]),
            new(PermisosDeTaller.ImporteConsultar, "Ver precios, descuentos, impuestos y totales de las órdenes", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Administrativo, Asesor, Jefe, Direccion]),
            new(PermisosDeTaller.DiagnosticoRegistrar, "Registrar hallazgos del diagnóstico", RolesSemilla: [RolAdministradorDeEmpresa, Jefe, Mecanico]),
            new(PermisosDeTaller.PresupuestoElaborar, "Elaborar y enviar presupuestos y sus líneas", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.PresupuestoRegistrarAutorizacion, "Registrar la autorización o el rechazo del cliente", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.AsignacionAdministrar, "Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Jefe]),
            new(PermisosDeTaller.RefaccionSolicitar, "Solicitar el surtido de refacciones de una orden", RolesSemilla: [RolAdministradorDeEmpresa, Asesor, Jefe, Mecanico]),
            new(PermisosDeTaller.RefaccionEntregar, "Entregar refacciones al técnico", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Almacenista]),
            new(PermisosDeTaller.RefaccionDevolver, "Registrar la devolución de refacciones al almacén", RolesSemilla: [RolAdministradorDeEmpresa, Almacenista, Jefe]),
            new(PermisosDeTaller.ActividadRegistrar, "Iniciar, pausar y terminar actividades de trabajo", RolesSemilla: [RolAdministradorDeEmpresa, Jefe, Mecanico]),
            new(PermisosDeTaller.ManoObraPrecioBajoMinimoAutorizar, "Autorizar mano de obra bajo el precio mínimo, hasta el límite del rol", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Jefe0]),
            new(PermisosDeTaller.CalidadLiberar, "Registrar el resultado del control de calidad", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Jefe]),
            new(PermisosDeTaller.OrdenCerrar, "Cerrar técnicamente la orden", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.OrdenEntregar, "Entregar la unidad al cliente", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.EntregaSinPagoAutorizar, "Autorizar la entrega de una unidad sin pago completo", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
            new(PermisosDeTaller.OrdenCancelar, "Cancelar una orden; con límite 0 pide autorización", AdmiteLimite: true, RolesSemilla: [RolAdministradorDeEmpresa, Asesor0, Jefe]),
            new(PermisosDeTaller.GarantiaRegistrar, "Registrar garantías de trabajos entregados", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Asesor, Jefe]),
            new(PermisosDeTaller.OrdenCancelacionAutorizar, "Autorizar la cancelación que pidió otra persona", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Jefe]),
            new(PermisosDeTaller.ConsumoNoCobradoAutorizar, "Autorizar un consumo de refacciones que no se cobra", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
        ]);
}

/// <summary>
/// Integraciones opcionales de TAL y qué pasa si el módulo que las implementa no está o está deshabilitado (arquitectura-modular §4, columna «Si falta»).
/// La clave es el código del módulo; el valor, lo que TAL hace.
/// </summary>
public static class IntegracionesOpcionalesDeTaller
{
    public static IReadOnlyDictionary<string, string> SiFalta { get; } = new Dictionary<string, string>
    {
        ["inv"] = "El taller no controla refacciones del almacén: sin reservas, sin salidas ni devoluciones de inventario y sin faltante por surtir; la orden no pasa a espera de refacción.",
        ["aut"] = "La unidad se describe con datos generales (la copia de vehículo de la orden queda nula) y la línea no informa compatibilidad.",
    };
}
