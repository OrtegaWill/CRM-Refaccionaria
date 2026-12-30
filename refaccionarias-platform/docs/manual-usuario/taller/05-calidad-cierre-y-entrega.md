<!-- capitulo: despues -->

# Revisar la calidad, cerrar la orden y entregar la unidad

## Para qué sirve

Para revisar que el trabajo quedó bien, cerrar la orden con lo que de verdad se consumió, dejar el documento listo para que la caja lo cobre y entregar la unidad al cliente con su firma y sus garantías.

## Quién lo hace y qué permiso necesita

- El jefe de taller o el gerente revisa la calidad, con **Registrar el resultado del control de calidad**. <!-- permiso: tal.calidad.liberar --> Si la sucursal tiene activa la revisión independiente, quien trabajó en la orden no puede revisarla.
- El asesor o el jefe de taller cierra la orden y hace el cobro complementario, con **Cerrar técnicamente la orden**. <!-- permiso: tal.orden.cerrar --> Para cerrar con cobro hace falta además **Ver precios, descuentos, impuestos y totales de las órdenes**. <!-- permiso: tal.importe.consultar -->
- Dejar sin cobrar algo consumido pide la autorización de una persona con **Autorizar un consumo de refacciones que no se cobra**. <!-- permiso: tal.consumo_no_cobrado.autorizar -->
- El asesor o el jefe de taller entrega la unidad y pasa el saldo a crédito, con **Entregar la unidad al cliente**. <!-- permiso: tal.orden.entregar -->
- Entregar con saldo pide la autorización de una persona con **Autorizar la entrega de una unidad sin pago completo**. <!-- permiso: tal.entrega.sin_pago.autorizar -->
- Cambiar la garantía propuesta pide **Registrar garantías de trabajos entregados**. <!-- permiso: tal.garantia.registrar -->
- El cobro lo hace el cajero, en **Caja**.

## Antes de empezar

- El trabajo debe estar terminado: vea [Terminar el trabajo de la orden](03-asignar-y-ejecutar-el-trabajo.md#terminar-el-trabajo-de-la-orden). La orden queda **En control de calidad**.
- El cierre, el cobro complementario y la entrega se capturan en la PC. En el teléfono se pueden registrar el control de calidad, **Pasar a crédito** y **Entregar la unidad**.

## Pasos

### Control de calidad

1. Abra la orden y, en sus acciones, seleccione **Control de calidad**.
2. Conteste los puntos de la lista de calidad. Si un punto se contesta **No** o **Mal**, escriba su nota. Si no hay lista vigente, aparece «No hay lista de calidad vigente: registre al menos una prueba o una observación.»

   ![Control de calidad con la lista, las pruebas y el resultado](imagenes/11-control-de-calidad.png)

3. Para cada prueba, seleccione **Agregar prueba**, escriba qué se probó, elija el resultado (**Correcta**, **Incorrecta** o **No aplica**) y, si hace falta, la **Medición (opcional)** y la nota.
4. Agregue **Observaciones (opcional)** y las **Fotografías del control de calidad** si hacen falta.
5. Si todo está bien, seleccione **Pasa**. Aparece «Ronda 1: la orden pasó el control de calidad.» (con el número de ronda que corresponda). La orden sigue **En control de calidad**, lista para cerrar.
6. Si algo debe corregirse, seleccione **Regresar a trabajo**, escriba el **Motivo**, use **Agregar retrabajo** para cada corrección (qué hay que corregir y su técnico) y seleccione **Confirmar regreso a trabajo**. La orden vuelve a **En proceso**.
7. **Cerrar revisión** cierra el formulario; si hay algo capturado, pregunta antes de descartarlo.

### Cerrar la orden

1. En las acciones de la orden seleccione **Cerrar la orden**. Se abre la pestaña **Entrega** con las **Condiciones de cierre**: cada una dice **Cumple** o **Falta**. Si algo falta, el botón de al lado lleva a resolverlo: **Ir a la actividad**, **Ir a calidad**, **Ir al presupuesto** o **Ir a las refacciones**.

   ![Pestaña Entrega con las condiciones de cierre y lo que se cobra](imagenes/12-cierre.png)

2. En **Qué se cobra** revise, por línea, la cantidad **Autorizada**, **Consumida**, **A cobrar** y **No cobrada**. Se cobra lo consumido.
3. Si una refacción consumida no se va a cobrar, seleccione **No cobrar…**, escriba la **Cantidad**, elija la **Clasificación** (**Garantía**, **Cortesía** o **Cargo interno**) y el **Motivo**. **Sí cobrar** lo deshace.
4. Revise el total, los **Anticipos** que se aplican y lo que queda **Por pagar**. Si un anticipo tiene más saldo del necesario, aparece **Queda saldo: se devuelve por caja**.
5. Seleccione el botón de cierre. Dice **Cerrar y generar documento por** y el total, **Cerrar sin cobro**, o **Cerrar con lo no cobrado** si dejó algo sin cobrar.
   - Con lo no cobrado, el sistema pide la autorización y enseña el total nuevo con «Revise el nuevo total.»: revíselo y cierre otra vez.
6. Aparece «Orden cerrada. Documento» con el folio del documento y su saldo, o «Orden cerrada sin cobro.» La orden queda **Lista para entrega**.

### Cobrar la orden

El documento de la orden aparece en los pendientes de cobro de la caja. El cajero lo cobra como cualquier documento: vea [Cobrar](../caja/02-cobrar.md). Se puede pagar en partes.

Un anticipo para la orden se recibe en **Ventas > Anticipos** antes de cerrarla: en **Recibir anticipo**, escriba el **Folio de la orden de taller (opcional)**, seleccione **Buscar orden** y elija la orden (vea [Recibir un anticipo de un cliente](../anticipos/README.md#recibir-un-anticipo-de-un-cliente)). Al cerrar, los anticipos de la orden se aplican solos.

### Cobro complementario

Si después de cerrar hay que cobrar algo que se consumió y se dejó sin cobrar:

1. En las acciones de la orden seleccione **Cobro complementario**. En la pestaña **Entrega** aparece cada línea con su cantidad a cobrar y el máximo.
2. Escriba la cantidad a cobrar de cada línea y seleccione **Calcular total**. Este cobro siempre pide autorización.
3. Seleccione **Cobrar** con el total. Aparece «Documento» con su folio y «generado».

Si el documento principal se canceló en ventas, aparece **Volver a cerrar**: haga el **Nuevo cierre** antes de cobrar o entregar.

### Entregar la unidad

1. Con la orden **Lista para entrega**, la pestaña **Entrega** muestra el estado del pago: **Pagada**, **A crédito**, **Sin cobro**, **Faltan** con el saldo (o **Falta pago**), o **Documento cancelado**.

   ![Entrega de la unidad con el estado del pago, la lectura y la firma](imagenes/13-entrega.png)

2. Si el cliente ya pagó en caja, seleccione **Ya se cobró, revisar**. Si el cliente tiene crédito, **Pasar a crédito** pasa a crédito todo lo que falta por pagar; aparece «Pasado a crédito. Vence el» con la fecha.
3. Escriba la **Lectura de salida** (obligatoria si al recibir se anotó una, y no menor que la de ingreso) y **Quién recibe**.
4. En **Garantías por línea** aparecen las garantías propuestas. Con permiso, cambie **Días** (de 1 a 3650), **Uso** y **Condiciones**. Sin él se otorgan las propuestas.
5. En **Firma del cliente**, elija la **Forma de aceptación**: **Firma en pantalla**, **Documento escaneado** o **No firma: motivo**.
6. Si quiere, agregue **Fotografías de entrega**; son opcionales.
7. Seleccione **Entregar la unidad** (o **Entregar con saldo**, que pide autorización). Aparece «Unidad entregada:» con el estado del pago, quién entregó, quién recibió, la fecha, la lectura y las garantías otorgadas.
8. Seleccione **Descargar comprobante de entrega** para el comprobante en PDF.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Quien revisa no puede haber trabajado en la orden (BR-TAL-018). La revisión la registra otra persona.» <!-- error: BR-TAL-018 --> | Usted trabajó en la orden. | Pida a otra persona que la revise. |
| «Escriba una nota: la respuesta es «no» o «mal».» | Falta la nota de un punto. | Escríbala. |
| «No puede pasar con una prueba incorrecta.» <!-- error: tal.calidad.prueba_incorrecta --> | Una prueba salió incorrecta. | Regrese la orden a trabajo. |
| «Para regresar a trabajo faltan el motivo y un retrabajo.» <!-- error: tal.calidad.retrabajo_requerido --> | Faltan datos del regreso. | Complételos. |
| «La orden ya pasó el control de calidad: otra ronda solo puede regresarla a trabajo.» <!-- error: tal.calidad.ya_aprobada --> | La última ronda pasó. | Solo puede regresarla a trabajo. |
| «La orden no se puede cerrar todavía: revise las condiciones pendientes (BR-TAL-011).» <!-- error: BR-TAL-011 --> | Falta alguna condición de cierre. | Use el botón de la condición que falta. |
| «Lo que se deja de cobrar pasa de lo consumido (BR-TAL-021).» <!-- error: BR-TAL-021 --> | La cantidad no cobrada es mayor que la consumida. | Corríjala. |
| «Revise el nuevo total y vuelva a cerrar.» <!-- error: ven.calculo.desactualizado --> | El total cambió. | Revíselo y cierre otra vez. |
| «Esperando autorización. Cuando esté resuelta, vuelva a cerrar.» | Falta la autorización. | Espere a que la aprueben y cierre otra vez. |
| «Hay cobro: para cerrar se necesita ver los importes.» | Le falta el permiso de importes. | Pida a otra persona que cierre. |
| «Se pide cobrar más de lo consumido y no cobrado. Revise las cantidades.» <!-- error: tal.cobro_complementario.excede --> | El cobro complementario pasa del máximo. | Corrija las cantidades. |
| «La orden ya tiene un cobro complementario vigente: si está mal, cancélelo en ventas y emita otro.» <!-- error: tal.cobro_complementario.ya_vigente --> | Ya hay un cobro complementario. | Revise el que existe. |
| «El documento de la orden está cancelado: primero vuelva a cerrar la orden.» <!-- error: tal.entrega.documento_cancelado --> | El documento se canceló en ventas. | Seleccione **Volver a cerrar**. |
| «La lectura de salida no puede ser menor que la de ingreso.» <!-- error: tal.entrega.lectura_menor --> | La lectura es menor. | Corríjala. |
| «Escriba quién recibe.» | Falta el nombre. | Escríbalo. |
| «La entrega lleva la firma del cliente o el motivo por el que no firma.» <!-- error: tal.entrega.aceptacion_requerida --> | Falta la aceptación. | Capture la firma, el documento o el motivo. |
| «El cliente no tiene línea de crédito.» <!-- error: fin.credito.sin_linea --> | El cliente no tiene crédito. | Cobre en caja. |
| «El crédito del cliente está cancelado.» <!-- error: fin.credito.cancelada --> | El crédito no está vigente. | Cobre en caja. |
| «La unidad ya se había entregado.» <!-- error: tal.entrega.ya_registrada --> | Otra persona ya la entregó. | Revise la entrega guardada. |

## Relacionado

- [Reingresos, garantías y cancelación](06-reingresos-garantias-y-cancelacion.md)
- [Cobrar](../caja/02-cobrar.md)
- [Referencia: Orden de servicio](referencia.md#orden-de-servicio)
