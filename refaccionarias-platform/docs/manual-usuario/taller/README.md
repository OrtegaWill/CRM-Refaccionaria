<!-- capitulo: despues -->

# Taller: órdenes de servicio, de la recepción a la entrega

## Para qué sirve

Aquí se recibe la unidad del cliente, se diagnostica, se presupuesta y se registra la autorización del cliente; después se asigna el trabajo a un técnico y a una bahía, se surten las refacciones, se revisa la calidad, se cierra la orden y se entrega la unidad. Todo se hace desde el menú **Taller**.

El detalle de cada botón, campo y mensaje está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Lo hacen el asesor de servicio, el jefe de taller, los técnicos y el almacenista. Cada permiso aparece con este nombre en **Administración > Roles**:

| Para | Permiso |
|---|---|
| Ver las órdenes (sin el permiso siguiente, solo las que tiene asignadas) | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> |
| Ver todas las órdenes, el **Tablero** y el expediente de la unidad | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> |
| Ver precios, descuentos, impuestos y totales, y la pestaña **Presupuesto** | **Ver precios, descuentos, impuestos y totales de las órdenes** <!-- permiso: tal.importe.consultar --> |
| Recibir unidades y registrar la aceptación del cliente | **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso** <!-- permiso: tal.orden.abrir --> |
| Anotar hallazgos del diagnóstico | **Registrar hallazgos del diagnóstico** <!-- permiso: tal.diagnostico.registrar --> |
| Armar y presentar el presupuesto | **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> |
| Registrar lo que el cliente autorizó o rechazó | **Registrar la autorización o el rechazo del cliente** <!-- permiso: tal.presupuesto.registrar_autorizacion --> |
| Asignar técnicos y bahías; dar de alta técnicos, bahías y listas de verificación | **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios** <!-- permiso: tal.asignacion.administrar --> |
| Pedir refacciones al almacén | **Solicitar el surtido de refacciones de una orden** <!-- permiso: tal.refaccion.solicitar --> |
| Entregar refacciones desde **Surtido** | **Entregar refacciones al técnico** <!-- permiso: tal.refaccion.entregar --> |
| Devolver refacciones al almacén y reingresar piezas | **Registrar la devolución de refacciones al almacén** <!-- permiso: tal.refaccion.devolver --> |
| Comenzar, pausar y terminar trabajos en **Mis trabajos** | **Iniciar, pausar y terminar actividades de trabajo** <!-- permiso: tal.actividad.registrar --> |
| Registrar el control de calidad | **Registrar el resultado del control de calidad** <!-- permiso: tal.calidad.liberar --> |
| Cerrar la orden y hacer el cobro complementario | **Cerrar técnicamente la orden** <!-- permiso: tal.orden.cerrar --> |
| Pasar el saldo a crédito y entregar la unidad | **Entregar la unidad al cliente** <!-- permiso: tal.orden.entregar --> |
| Cambiar la garantía que se propone al entregar | **Registrar garantías de trabajos entregados** <!-- permiso: tal.garantia.registrar --> |
| Cancelar una orden y clasificar lo que no regresa | **Cancelar una orden; con límite 0 pide autorización** <!-- permiso: tal.orden.cancelar --> |

Algunas operaciones piden además la autorización de otra persona, que la da con su propio permiso:

| Operación | Permiso de quien autoriza |
|---|---|
| Mano de obra por debajo del precio mínimo | **Autorizar mano de obra bajo el precio mínimo, hasta el límite del rol** <!-- permiso: tal.mano_obra.precio_bajo_minimo.autorizar --> |
| Dejar sin cobrar refacciones consumidas | **Autorizar un consumo de refacciones que no se cobra** <!-- permiso: tal.consumo_no_cobrado.autorizar --> |
| Entregar la unidad con saldo | **Autorizar la entrega de una unidad sin pago completo** <!-- permiso: tal.entrega.sin_pago.autorizar --> |
| Cancelar la orden cuando quien la pide tiene límite 0 | **Autorizar la cancelación que pidió otra persona** <!-- permiso: tal.orden.cancelacion.autorizar --> |

Cómo se aprueba una autorización está en [Aprobar o rechazar una autorización pendiente](../administracion/README.md#aprobar-o-rechazar-una-autorización-pendiente).

## Antes de empezar

- El menú **Taller** solo aparece si el taller está encendido en el sistema. Si el servidor de la sucursal no lo tiene habilitado, las pantallas del taller muestran «El taller no está habilitado.» <!-- error: MENSAJE_TAL_DESHABILITADO -->
- Para recibir una unidad, el cliente y su unidad deben existir, o se dan de alta desde el mismo asistente.
- Para asignar el trabajo deben existir técnicos y bahías: vea [Preparar el taller](08-preparar-el-taller.md).

## Pasos

El trabajo de una orden sigue este orden:

1. [Recibir una unidad](01-recibir-una-unidad.md)
2. [Diagnosticar y presupuestar](02-diagnosticar-y-presupuestar.md)
3. [Asignar y ejecutar el trabajo](03-asignar-y-ejecutar-el-trabajo.md)
4. [Surtir y devolver refacciones](04-surtir-y-devolver-refacciones.md)
5. [Revisar la calidad, cerrar y entregar](05-calidad-cierre-y-entrega.md)
6. [Reingresos, garantías y cancelación](06-reingresos-garantias-y-cancelacion.md)
7. [Seguir el trabajo del taller](07-seguir-el-trabajo.md)
8. [Preparar el taller](08-preparar-el-taller.md)

Una orden pasa por estos estados, que se ven en su encabezado y en el **Tablero**: **Recibida**, **En diagnóstico**, **Presupuestada**, **Autorizada** o **Rechazada**, **En proceso**, **En espera de refacción**, **En control de calidad**, **Lista para entrega**, **Entregada** y **Cancelada**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Sin conexión con el servidor. Lo capturado sigue en pantalla; los botones que guardan se habilitan cuando vuelva.» | No hay conexión con el servidor de la sucursal. | Revise la red. Lo capturado no se pierde. |
| «No sabemos si se guardó. Repita el mismo envío antes de cambiar nada.» | Se envió algo y no llegó la respuesta. | Seleccione **Repetir envío**. No cambie nada antes. |
| «Esta acción no es válida en el estado actual de la orden.» <!-- error: tal.orden.transicion_invalida --> | Otra persona cambió la orden. | Vuelva a abrir la orden y revise su estado. |

## Relacionado

- [Referencia por pantalla](referencia.md)
- [Cobrar](../caja/02-cobrar.md), para cobrar el documento de la orden.
- [Clientes, proveedores y unidades](../clientes/README.md), para dar de alta clientes y unidades.
