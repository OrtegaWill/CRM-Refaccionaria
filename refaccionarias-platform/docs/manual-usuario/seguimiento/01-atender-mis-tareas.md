# Atender mis tareas del día

## Para qué sirve

Ver lo que tiene comprometido con sus clientes, lo vencido primero, y cerrarlo, corregirlo o pasarlo a otra persona.

## Quién lo hace y qué permiso necesita

Vendedor o personal de atención. Para ver las tareas necesita **Registrar interacciones y trabajar las tareas propias de seguimiento** <!-- permiso: crm.actividad.registrar --> o **Ver las tareas de toda la sucursal y los indicadores de seguimiento** <!-- permiso: crm.actividad.consultar_todas -->. Para crear, cerrar, corregir o reasignar necesita el primero. Para buscar al cliente de una tarea nueva necesita además **Consultar terceros, contactos, direcciones y unidades** <!-- permiso: ter.tercero.consultar -->.

## Antes de empezar

- El cliente debe estar dado de alta.
- La fecha de compromiso no puede ser anterior a hoy.

## Pasos

1. Abra **Seguimiento** y seleccione **Mis tareas**. También puede usar **Ctrl K** y elegir **Seguimiento** en la lista **Ir a**. La pantalla de inicio muestra además **Mis pendientes** con sus primeras cinco tareas.

   ![Lista de mis tareas con los filtros de estado y situación](imagenes/01-mis-tareas.png)

2. Elija **Abiertas** y, en la situación, **Vencidas**, **Hoy**, **Por vencer** o **Todas las abiertas**. Cada botón de situación indica cuántas hay.
3. Abra la tarea con doble clic, o muévase con las flechas y pulse **Enter**. Verá el cliente, el responsable, la fecha y el documento relacionado.
4. Cuando la haya atendido, seleccione **Cerrar**, escriba el **Resultado** (es obligatorio) y seleccione **Guardar**.
5. Si cambió el asunto o la fecha, seleccione **Corregir**. Si la atenderá otra persona, seleccione **Reasignar**, busque a la persona en **Nuevo responsable** y guarde.
6. Para anotar una tarea nueva, seleccione **Nueva tarea**, busque al **Cliente**, escriba el **Asunto de la tarea** y la **Fecha de compromiso (AAAA-MM-DD)**. Si deja **Responsable** vacío, la tarea queda a su nombre. Seleccione **Guardar**.

Si su sucursal tiene activada la creación automática de tareas, el sistema puede crear una tarea por cada cotización por vencer y la cierra cuando la cotización se convierte o se pierde. Esta opción viene apagada.

Cuando una tarea está por vencer o ya venció, recibe un aviso en la bandeja de avisos; con **Ir al origen** se abre la tarea.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «La fecha de compromiso no puede ser anterior a hoy.» <!-- error: crm.tarea.fecha_pasada --> | Puso una fecha ya pasada. | Elija hoy o una fecha posterior. |
| «Esa persona no puede atender la tarea: está inactiva, no tiene permiso en esta sucursal o ya es la responsable.» <!-- error: crm.tarea.responsable_no_valido --> | La persona elegida no puede tomarla. | Elija a otra persona. |
| «La tarea ya está cerrada.» <!-- error: crm.tarea.transicion_invalida --> | Alguien la cerró antes. | No hace falta repetir. |
| «Escriba el resultado para cerrar la tarea.» <!-- error: crm.tarea.resultado_requerido --> | Falta el resultado. | Escriba qué pasó. |
| «No se da seguimiento al público en general: elija un cliente concreto.» <!-- error: crm.tercero.publico_general --> | Eligió al público en general. | Elija un cliente con nombre. |

Si otra persona cambió la tarea mientras usted la tenía abierta, aparece **Otra persona cambió esta tarea**: el sistema muestra lo vigente y conserva lo que usted escribió para que lo revise y vuelva a guardar.

## Relacionado

- [Dar seguimiento a cotizaciones](02-seguimiento-a-cotizaciones.md)
- [Referencia: Mis tareas](referencia.md#mis-tareas)
