<!-- capitulo: despues -->

# Surtir y devolver refacciones

## Para qué sirve

Para que el almacén entregue al técnico las refacciones que el cliente autorizó, para pedirlas desde la orden y para regresar al almacén las que sobraron o no sirvieron. Este capítulo no muestra importes: el almacén ve cantidades.

## Quién lo hace y qué permiso necesita

- El asesor, el jefe de taller o el técnico pide el surtido, con **Solicitar el surtido de refacciones de una orden**. <!-- permiso: tal.refaccion.solicitar -->
- El almacenista entrega, con **Entregar refacciones al técnico**. <!-- permiso: tal.refaccion.entregar -->
- El almacenista o el jefe de taller registra la devolución, con **Registrar la devolución de refacciones al almacén**. <!-- permiso: tal.refaccion.devolver -->
- Ajustar lo requerido y sustituir una pieza pide **Elaborar y enviar presupuestos y sus líneas**. <!-- permiso: tal.presupuesto.elaborar -->

## Antes de empezar

- El cliente debe haber autorizado las refacciones: vea [Diagnosticar y presupuestar](02-diagnosticar-y-presupuestar.md).
- La orden debe estar **Autorizada**, **En proceso** o **En espera de refacción**.

## Pasos

### Pedir el surtido desde la orden

1. Abra la orden y seleccione la pestaña **Trabajo**. Cada refacción muestra lo presupuestado, autorizado, entregado, devuelto y pendiente.

   ![Pestaña Trabajo con las refacciones de la orden](imagenes/09-orden-trabajo-refacciones.png)

2. Seleccione **Solicitar todo lo pendiente**, o **Solicitar** en una sola refacción. Aparece «Surtido solicitado al almacén.»
3. Si una pieza no tenía existencia al autorizar, **Completar reservas** aparta lo que ya haya llegado. Aparece «Se apartó lo que había disponible.»
4. **Ver entregas** muestra cada entrega y devolución de esa refacción con su fecha.

### Entregar en Surtido del taller

1. Seleccione **Taller > Surtido** (`/taller/surtido`). Aparecen las refacciones pendientes de surtir con su orden, unidad, responsable y cantidades, y una insignia: **Reservada**, **Parcial** o **Sin existencia**.

   ![Surtido del taller con refacciones pendientes](imagenes/10-surtido.png)

2. Para encontrar una, escriba en **Buscar por folio, código o descripción** y oprima **Enter**, o marque **Solo solicitadas**. Desmarque la casilla y borre la búsqueda para volver a ver todo.
3. Seleccione **Entregar** en la refacción. También puede leer la pieza con el lector en **Leer código de la pieza**: si una sola línea coincide, se abre su entrega.
4. Escriba la **Cantidad**, elija el **Técnico que recibe**, escriba la **Nota (opcional)** y seleccione **Entregar**. Aparece «Entregado:» con la cantidad.
5. La lista se vuelve a leer sola cada 30 segundos.

### Devolver una refacción al almacén

1. En **Surtido**, o en la pestaña **Trabajo** de la orden, seleccione **Devolver** en la refacción.
2. Elija la **Entrega** de la que regresa, escriba la **Cantidad** y elija **Por qué regresa**: **Sobró**, **Pieza equivocada**, **Dañada** o **No corresponde**.
3. En **Cómo viene la pieza** elija **Vendible** o **No vendible** (una pieza dañada no puede ser vendible). Si el sistema no sabe a qué almacén regresa una pieza no vendible, aparece «Elija a qué almacén de piezas no vendibles regresa.» <!-- error: tal.almacen.no_definido --> y el campo **Almacén de piezas no vendibles**: elíjalo.
4. Conteste **¿Hace falta otra igual?** con **Sí** o **No** (con la orden en control de calidad, solo **No**), elija **Quién la devuelve** y escriba la **Nota**, obligatoria si la pieza viene dañada.
5. Seleccione **Devolver**. Aparece «Devolución registrada.»

### Ajustar lo requerido o sustituir una pieza

- **Ajustar lo requerido**: escriba en **No requerida** cuánto de lo autorizado ya no hace falta, el **Motivo** y seleccione **Ajustar**. Aparece «Lo requerido quedó ajustado.»
- **Sustituir**: en **Buscar la pieza nueva** escriba y seleccione **Buscar**, elija la pieza, escriba la **Cantidad** y el **Motivo** y seleccione **Sustituir**. Según el caso aparece «Pieza sustituida: la nueva quedó autorizada.» o «La pieza nueva quedó propuesta en el presupuesto complementario; falta que el cliente autorice.»

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba una cantidad mayor que cero, con punto decimal.» | Falta la cantidad o está mal escrita. | Corríjala. |
| «Elija al técnico que recibe.» | Falta el técnico. | Elíjalo. |
| «La pieza {código} es de otra línea. No se entrega.» | La pieza leída no es la de la entrega abierta. | Revise la pieza. |
| «La pieza {código} no está en los pendientes de esta página.» | El código leído no está en la lista. | Busque la refacción o cambie de página. |
| «No hay existencia suficiente para entregar (BR-INV-006).» <!-- error: BR-INV-006 --> | No hay piezas en el almacén. | Espere a que lleguen o avise al jefe de taller. |
| «La cantidad pasa de lo autorizado pendiente de entregar: una pieza más exige un presupuesto complementario (BR-TAL-008).» <!-- error: BR-TAL-008 --> | Se pide más de lo autorizado. | Pida un presupuesto complementario. |
| «Ese técnico no está asignado a la orden.» <!-- error: tal.tecnico.no_asignado --> | El técnico elegido no trabaja en esa orden. | Elija a un técnico asignado. |
| «La pieza está reservada en otro almacén.» <!-- error: tal.refaccion.almacen_distinto --> | La pieza se apartó en otro almacén. | Entréguela desde ese almacén. |
| «No hay nada pendiente por surtir.» <!-- error: tal.refaccion.nada_pendiente --> | Ya se entregó todo. | No hace falta solicitar. |
| «Esa entrega ya estaba registrada.» <!-- error: tal.entrega_refaccion.ya_registrada --> | La entrega ya se había guardado. | No la repita. |
| «No se devuelve más de lo que queda de esa entrega (BR-TAL-009).» <!-- error: BR-TAL-009 --> | La cantidad pasa de lo entregado. | Corríjala. |
| «Diga por qué regresa.» | Falta el motivo. | Elíjalo. |
| «Escriba qué pasó con la pieza dañada.» | Falta la nota de la pieza dañada. | Escríbala. |
| «Elija a qué almacén regresa.» | Falta el almacén de piezas no vendibles. | Elíjalo. |
| «Esa pieza ya se clasificó como no cobrada: entra después, como reingreso.» <!-- error: tal.devolucion.consumo_clasificado --> | La pieza ya se clasificó al cancelar. | Vea [Reingresar una pieza](06-reingresos-garantias-y-cancelacion.md#reingresar-una-pieza). |
| «Elija una pieza distinta de la original.» <!-- error: tal.sustitucion.mismo_concepto --> | Se eligió la misma pieza para sustituir. | Elija otra. |
| «Hay un complementario enviado sin respuesta: cree antes su versión siguiente.» <!-- error: tal.presupuesto.version_abierta --> | Hay un complementario esperando al cliente. | Cree la siguiente versión del presupuesto. |
| «Otra persona cambió la orden. Se volvió a leer: revise y repita si hace falta.» <!-- error: core.version_obsoleta --> | La orden cambió mientras trabajaba. | Revise y repita. |

## Relacionado

- [Asignar y ejecutar el trabajo](03-asignar-y-ejecutar-el-trabajo.md)
- [Referencia: Surtido del taller](referencia.md#surtido-del-taller)
