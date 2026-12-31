<!-- capitulo: despues -->

# Reingresos, garantías y cancelación de una orden

## Para qué sirve

Para regresar al almacén una pieza que vuelve después del cierre, consultar las garantías que tiene una unidad y cancelar una orden que no se va a trabajar.

## Quién lo hace y qué permiso necesita

- El almacenista o el jefe de taller reingresa piezas, con **Registrar la devolución de refacciones al almacén**. <!-- permiso: tal.refaccion.devolver -->
- Las garantías se ven con **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad**. <!-- permiso: tal.orden.consultar_todas -->
- El jefe de taller o el asesor cancela la orden y clasifica lo que no regresa, con **Cancelar una orden; con límite 0 pide autorización**. <!-- permiso: tal.orden.cancelar --> Con límite 0 la cancelación la autoriza una persona con **Autorizar la cancelación que pidió otra persona**. <!-- permiso: tal.orden.cancelacion.autorizar --> Clasificar lo que no regresa pide la autorización de una persona con **Autorizar un consumo de refacciones que no se cobra**. <!-- permiso: tal.consumo_no_cobrado.autorizar -->

## Antes de empezar

- Para reingresar, la orden debe estar **Lista para entrega**, **Entregada** o **Cancelada**, y la pieza debe haberse consumido en ella. Si la pieza ya se cobró, primero se registra su devolución en ventas: vea [Cancelaciones y devoluciones](../devoluciones/README.md).
- Antes de cancelar, las refacciones entregadas al técnico se devuelven o se clasifican. Una orden con anticipos con saldo no se cancela hasta devolverlos en caja: vea [Devolver un anticipo](../anticipos/README.md#devolver-un-anticipo).
- Una orden con trabajo empezado no se cancela: se cancelan las líneas que no se harán (vea [Revisar y corregir la mano de obra en la orden](03-asignar-y-ejecutar-el-trabajo.md#revisar-y-corregir-la-mano-de-obra-en-la-orden)), se devuelven las piezas, se termina el trabajo y se cobra lo hecho.
- Reingresar y cancelar no se hacen desde el teléfono: ahí la orden solo deja revisar la calidad, pasar a crédito y entregar.

## Pasos

### Reingresar una pieza

1. Abra la orden y, en sus acciones, seleccione **Reingresar**. Se abre **Reingresar una pieza**.

   ![Reingreso de una pieza con su entrega, cantidad y condición](imagenes/15-reingreso.png)

2. En **Refacción** elija la pieza; cada una muestra lo consumido.
3. En **Entrega de la que regresa** elija la entrega; cada una dice cuántas piezas se entregaron sin devolver.
4. Escriba la **Cantidad** y elija **Por qué regresa** (**Sobró**, **Pieza equivocada**, **Dañada** o **No corresponde**).
5. En **Cómo viene la pieza** elija **Vendible** o **No vendible**. Escriba la **Nota**, obligatoria si la pieza viene dañada.
6. Seleccione **Reingresar**. Aparece «Reingreso registrado:» con la cantidad. **Cerrar** o la tecla **Esc** salen sin reingresar.

### Consultar las garantías de una unidad

Las garantías nacen al entregar la unidad, una por línea, con los días o el uso que se capturaron (vea [Entregar la unidad](05-calidad-cierre-y-entrega.md#entregar-la-unidad)). Se ven:

- En la orden y en el asistente de recepción, en **Garantías activas**: descripción, si es **Mano de obra** o **Refacción**, la orden, la fecha o el uso hasta el que vale y sus condiciones. Las que vencen antes van primero.
- En el **Expediente de la unidad**, en **Garantías**: vea [Seguir el trabajo del taller](07-seguir-el-trabajo.md#consultar-el-expediente-de-una-unidad).

Una unidad que regresa por una garantía se recibe con una orden nueva: vea [Recibir una unidad](01-recibir-una-unidad.md).

### Cancelar una orden

1. Abra la orden y, en sus acciones, seleccione **Cancelar la orden**. Aparece «Se sueltan las reservas. Lo entregado se devuelve o se clasifica antes.»

   ![Cancelación de la orden con el motivo](imagenes/14-cancelar-orden.png)

2. Escriba el **Motivo de la cancelación**, de 5 a 300 caracteres.
3. Seleccione **Cancelar la orden**. **No cancelar** sale sin cambios.
4. Si quedan refacciones entregadas sin clasificar, el sistema las lista. Devuélvalas desde la pestaña **Trabajo** (vea [Devolver una refacción al almacén](04-surtir-y-devolver-refacciones.md#devolver-una-refacción-al-almacén)) o seleccione **Clasificar lo que no regresa**.
5. Ya cancelada, la orden muestra «Cancelada» con la fecha y el motivo.

### Clasificar lo que no regresa

1. Seleccione **Clasificar consumo** en las acciones de la orden, o **Clasificar lo que no regresa** al cancelar. Aparece «No mueve inventario: la pieza ya salió. Pide autorización.»
2. En cada refacción elija la **Clasificación** (**Garantía**, **Cortesía** o **Cargo interno**, o **Dejar sin clasificar**), la **Cantidad** y el **Motivo**.
3. Seleccione **Clasificar**. Aparece «Consumo clasificado. Pida de nuevo la cancelación.» Vuelva a seleccionar **Cancelar la orden**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Primero registre la devolución en ventas.» <!-- error: tal.reingreso.sin_devolucion --> | La pieza ya se cobró y no se ha devuelto en ventas. | Registre la devolución en ventas y vuelva a reingresar. |
| «Elija la refacción.» | Falta la pieza. | Elíjala. |
| «Elija la entrega de la que regresa.» | Falta la entrega. | Elíjala. |
| «Diga cómo viene la pieza.» | Falta la condición. | Elija **Vendible** o **No vendible**. |
| «Elija a qué almacén de piezas no vendibles regresa.» <!-- error: tal.almacen.no_definido --> | El sistema no sabe a qué almacén va. | Elija el **Almacén de piezas no vendibles**. |
| «Hay refacciones entregadas sin devolver ni clasificar: la orden no se cancela (BR-TAL-017).» <!-- error: BR-TAL-017 --> | Hay piezas entregadas pendientes. | Devuélvalas o clasifíquelas. |
| «La orden tiene anticipos con saldo: devuélvalos en caja antes de cancelar.» <!-- error: tal.orden.anticipo_pendiente --> | Hay anticipos ligados a la orden. | Devuélvalos en caja y vuelva a cancelar. |
| «No se clasifica más de lo que se consumió (BR-TAL-021).» <!-- error: BR-TAL-021 --> | La cantidad pasa de lo consumido. | Corríjala. |
| «Clasifique al menos una refacción.» | No eligió ninguna clasificación. | Elija al menos una. |
| «La orden no admite esta operación en su estado actual.» <!-- error: tal.orden.estado_no_admitido --> | La orden ya no está en un estado que lo permita. | Revise el estado de la orden. |

## Relacionado

- [Revisar la calidad, cerrar y entregar](05-calidad-cierre-y-entrega.md)
- [Referencia: Orden de servicio](referencia.md#orden-de-servicio)
