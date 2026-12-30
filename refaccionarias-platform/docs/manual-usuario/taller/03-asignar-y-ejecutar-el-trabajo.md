<!-- capitulo: despues -->

# Asignar y ejecutar el trabajo

## Para qué sirve

Para decidir quién hace el trabajo y en qué bahía, para que cada técnico lleve su tiempo en **Mis trabajos** y para pasar la orden a control de calidad cuando todo quedó hecho.

## Quién lo hace y qué permiso necesita

- El jefe de taller asigna técnicos y bahías y crea actividades, con **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios**. <!-- permiso: tal.asignacion.administrar -->
- El técnico comienza, pausa y termina sus trabajos, con **Iniciar, pausar y terminar actividades de trabajo**. <!-- permiso: tal.actividad.registrar -->
- **Terminar el trabajo** de la orden lo hace el técnico responsable o el jefe de taller, con ese mismo permiso.
- Para **Pedir refacciones** desde **Mis trabajos** hace falta **Solicitar el surtido de refacciones de una orden**. <!-- permiso: tal.refaccion.solicitar -->

## Antes de empezar

- Deben existir técnicos y bahías activos: vea [Preparar el taller](08-preparar-el-taller.md).
- La orden debe tener líneas autorizadas por el cliente: vea [Diagnosticar y presupuestar](02-diagnosticar-y-presupuestar.md).

## Pasos

### Asignar técnico y bahía

1. Abra la orden y, en sus acciones, seleccione **Asignar**. Se abre **Asignación** con los técnicos que ya tiene.
2. Elija el **Papel** (**Diagnóstico**, **Responsable** o **Apoyo**), el **Técnico**, la **Bahía** (o **Sin bahía**) y, si aplica, la **Fecha prometida**.

   ![Asignación de la orden con técnico, bahía y actividades](imagenes/07-asignacion.png)

3. Si cambia al responsable o al de diagnóstico, escriba **Por qué se cambia**. Si la bahía ya está ocupada o no admite ese tipo de unidad, aparece el aviso «La bahía está ocupada por la orden» con su folio, o «La bahía no admite el tipo de unidad de la orden.»
4. Seleccione **Guardar asignación**. Aparece «Asignación guardada.»
5. Para quitar un apoyo, seleccione **Retirar** junto a él, escriba **Por qué se retira** y seleccione **Retirar apoyo**.
6. En **Actividades**, cada mano de obra autorizada sin actividad aparece como «Mano de obra sin actividad»: elija el **Técnico**, el **Tiempo estimado (minutos)** y seleccione **Crear actividad**. Para una actividad que no viene del presupuesto, elija la **Clase de actividad** (**Diagnóstico**, **Trabajo** o **Retrabajo**), escriba **Qué hay que hacer**, elija el **Técnico** y seleccione **Agregar actividad**.
7. Seleccione **Cerrar** para volver a la orden.

### Trabajar en Mis trabajos

1. El técnico selecciona **Taller > Mis trabajos** (`/taller/mis-trabajos`). Cada trabajo muestra la orden, la unidad, lo que hay que hacer, el estado de la orden, la fecha prometida, el tiempo estimado, el **Tiempo trabajado** y las **Refacciones por surtir**.

   ![Mis trabajos con un trabajo en curso y su tiempo trabajado](imagenes/08-mis-trabajos.png)

2. Seleccione **Comenzar**. El tiempo empieza a contar. Si tiene otro trabajo corriendo, el sistema pregunta si quiere pausarlo: seleccione **Pausar esa y comenzar esta** o **No**.
3. Para detenerse, seleccione **Pausar**, escriba **Por qué se pausa** y seleccione **Pausar**. Para seguir, **Comenzar** otra vez.
4. Al acabar, seleccione **Terminar**, conteste **¿Quedó hecho el trabajo?** (**Sí** o **No**), escriba las **Observaciones (opcional)** y seleccione **Terminar trabajo**. Aparece «Trabajo terminado.»
5. Otras opciones de cada trabajo:
   - **Pedir refacciones**: avisa al almacén que surta lo pendiente de la orden. Aparece «Se avisó al almacén.»
   - **Reportar incidencia**: escriba **Qué pasó**, agregue la **Fotografía de la incidencia** si hace falta y seleccione **Reportar**.
   - **Reportar trabajo adicional**: abre la orden en la pestaña **Diagnóstico** para anotar el hallazgo. Requiere **Registrar hallazgos del diagnóstico**. <!-- permiso: tal.diagnostico.registrar -->
6. La lista se vuelve a leer sola cada minuto; **Actualizar** la lee al momento.

### Revisar y corregir la mano de obra en la orden

En la pestaña **Trabajo** de la orden, abajo de las refacciones, **Mano de obra y actividades** muestra las líneas de mano de obra autorizadas y las actividades con su técnico, estado y minutos.

- **Cancelar línea**: para una mano de obra que ya no se hará; pide **Elaborar y enviar presupuestos y sus líneas**. <!-- permiso: tal.presupuesto.elaborar --> Escriba el **Motivo** y seleccione **Cancelar la línea**. Una línea con trabajo terminado no se cancela.
- **Cancelar actividad**: para una actividad abierta. Escriba el **Motivo** y seleccione **Cancelar la actividad**.
- **Corregir tramo**: con permiso para administrar asignaciones, corrige la hora de **Inicio** y **Fin** de un tramo de trabajo; escriba el **Motivo** y seleccione **Guardar la corrección**.

**No cancelar** y **No corregir**, o la tecla **Esc**, cierran el formulario sin cambiar nada.

### Terminar el trabajo de la orden

1. Cuando todas las actividades están terminadas y las refacciones entregadas, en las acciones de la orden seleccione **Terminar el trabajo**.
2. Aparece «El trabajo quedó terminado: la orden pasó a control de calidad.»
3. Si falta algo, aparece «El trabajo no se puede terminar todavía: revise las condiciones pendientes.» <!-- error: tal.orden.trabajo_incompleto --> con la lista de lo que falta: actividades sin terminar, mano de obra autorizada sin realizar, refacciones autorizadas pendientes de entregar o trabajo adicional por autorizar.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija el técnico.» | Falta el técnico. | Elíjalo. |
| «Escriba por qué se cambia.» <!-- error: tal.asignacion.motivo_requerido --> | Se cambia un responsable sin motivo. | Escriba el motivo. |
| «El técnico anterior tiene un trabajo en curso o en pausa: debe terminarlo antes del cambio.» <!-- error: tal.asignacion.actividad_abierta --> | El técnico que sale tiene trabajo abierto. | Pídale que termine su trabajo. |
| «El técnico está inactivo y no se puede asignar.» <!-- error: tal.tecnico.inactivo --> | El técnico fue desactivado. | Elija otro o actívelo en **Técnicos y bahías**. |
| «La bahía está inactiva.» <!-- error: tal.bahia.inactiva --> | La bahía fue desactivada. | Elija otra. |
| «La orden necesita un responsable con bahía antes de comenzar el trabajo.» <!-- error: tal.asignacion.requerida --> | Falta el responsable o su bahía. | Asígnelos. |
| «Ya tiene otro trabajo corriendo.» <!-- error: tal.tecnico.con_actividad_en_curso --> | El técnico tiene otro trabajo en curso. | Páuselo antes de comenzar este. |
| «El trabajo ya cambió de estado. Se volvió a leer.» <!-- error: tal.actividad.transicion_invalida --> | Otra persona cambió el trabajo. | Revise y repita si hace falta. |
| «Escriba por qué se pausa.» | Falta el motivo de la pausa. | Escríbalo. |
| «Responda si quedó hecho el trabajo.» | Falta la respuesta. | Elija **Sí** o **No**. |
| «Describa la incidencia.» | Falta la descripción. | Escríbala. |
| «Espere a que suban las fotografías.» | Hay fotos subiendo. | Espere y vuelva a intentar. |
| «La línea ya tiene trabajo terminado: no se cancela; lo hecho se cobra como se autorizó.» <!-- error: tal.linea.con_trabajo_hecho --> | La mano de obra ya se hizo. | Déjela como está. |
| «El tramo se encima con otro tramo del mismo técnico.» <!-- error: tal.actividad.tramo_traslapado --> | Las horas chocan con otro tramo. | Corrija las horas. |
| «El fin debe ser posterior al inicio.» | Las horas están al revés. | Corríjalas. |
| «Termina el trabajo el técnico responsable de la orden o el jefe de taller.» | Usted no es el responsable de la orden. | Pida al responsable o al jefe de taller que lo haga. |

## Relacionado

- [Surtir y devolver refacciones](04-surtir-y-devolver-refacciones.md)
- [Revisar la calidad, cerrar y entregar](05-calidad-cierre-y-entrega.md)
- [Referencia: Mis trabajos](referencia.md#mis-trabajos)
