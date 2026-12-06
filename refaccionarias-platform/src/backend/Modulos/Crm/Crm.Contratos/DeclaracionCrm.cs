using Plataforma.Compartido.Modulos;

namespace Plataforma.Crm.Contratos;

/// <summary>Permisos que declara CRM (SPEC-CRM-001 §6.1 punto 6; permisos.md §3.4).</summary>
public static class PermisosDeCrm
{
    /// <summary>Registrar interacciones y crear, corregir, reasignar y cerrar tareas; ver las propias.</summary>
    public const string ActividadRegistrar = "crm.actividad.registrar";

    /// <summary>Ver y trabajar las tareas de toda la sucursal y los indicadores.</summary>
    public const string ActividadConsultarTodas = "crm.actividad.consultar_todas";
}

/// <summary>Tipos de evento que publica CRM en la misma transacción del cambio (regla dura 11; SPEC-CRM-001 §6.1 punto 7).</summary>
public static class EventosDeCrm
{
    public const string InteraccionRegistrada = "crm.interaccion.registrada";
    public const string TareaCreada = "crm.tarea.creada";
    public const string TareaActualizada = "crm.tarea.actualizada";
    public const string TareaCerrada = "crm.tarea.cerrada";
    public const string TareaVencida = "crm.tarea.vencida";
}

/// <summary>Parámetros de CRM (se siembran en <c>database/migrations/crm</c>).</summary>
public static class ParametrosDeCrm
{
    public const string RecordatorioDias = "crm.recordatorio_dias";
    public const string SeguimientoVencidasDias = "crm.seguimiento_vencidas_dias";
    public const string TareaAutomaticaPorVencer = "crm.tarea_automatica_por_vencer";
}

/// <summary>Declaración del módulo CRM: depende de CORE y solo de TER (regla dura 3). Los roles de taller llegan en E2.</summary>
public static class DeclaracionCrm
{
    public const string Codigo = "crm";

    private const string Administrador = "Administrador de empresa";
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Vendedor = "Vendedor";
    private const string Administrativo = "Administrativo";
    private const string Direccion = "Dirección (consulta)";
    private const string Asesor = "Asesor de servicio";
    private const string Jefe = "Jefe de taller";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["ter"],
        Permisos:
        [
            new(PermisosDeCrm.ActividadRegistrar, "Registrar interacciones y trabajar las tareas propias de seguimiento", RolesSemilla: [Administrador, Gerente, Supervisor, Vendedor, Administrativo, Asesor, Jefe]),
            new(PermisosDeCrm.ActividadConsultarTodas, "Ver las tareas de toda la sucursal y los indicadores de seguimiento", RolesSemilla: [Administrador, Gerente, Supervisor, Direccion, Jefe]),
        ]);
}
