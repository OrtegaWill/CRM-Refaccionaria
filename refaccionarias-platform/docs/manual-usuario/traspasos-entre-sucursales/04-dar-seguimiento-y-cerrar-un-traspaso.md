<!-- capitulo: despues -->

# Dar seguimiento y cerrar un traspaso

## Para qué sirve

Para que la sucursal que envía vea en qué va cada traspaso a otra sucursal, envíe lo autorizado en la cantidad que de verdad sale y, cuando la otra sucursal ya recibió, cierre el traspaso con la diferencia que haya.

## Quién lo hace y qué permiso necesita

En la sucursal que envió:

- Enviar desde esta pantalla: **Solicitar y enviar traspasos entre almacenes**. <!-- permiso: inv.traspaso.solicitar -->
- Cerrar el traspaso: **Autorizar o rechazar traspasos entre almacenes**. <!-- permiso: inv.traspaso.autorizar -->

La pestaña aparece con cualquiera de los dos.

## Antes de empezar

- Para enviar, el traspaso debe estar **Autorizado** (vea [Enviar un traspaso a otra sucursal](02-enviar-un-traspaso-a-otra-sucursal.md#autorizar-y-enviar)).
- Para cerrar, el traspaso debe estar **Enviado**, **Recibido parcial** o **Recibido**. El estado de lo recibido lo registra la otra sucursal y llega por el central.

## Pasos

1. Seleccione **Existencias > Seguimiento de traspasos a sucursal** (`/existencias/cierre-red`). La lista abre con **Estado** en **Enviado**; elija otro estado o **Todos**.

   ![Lista de seguimiento de traspasos a sucursal](imagenes/10-seguimiento-lista.png)

2. Seleccione el folio u oprima **Enter** en su renglón. Se abre **Traspaso {folio}** con los productos y las columnas **Solicitado**, **Enviado**, **Recibido**, **Dañado** y **Diferencia** (lo enviado menos lo recibido; nunca es negativa).

### Enviar menos de lo solicitado

1. Con el traspaso **Autorizado**, la columna **Enviar** trae en **Cantidad a enviar de {código}** lo solicitado. Bájela a lo que sí sale; un cero no envía ese producto.

   ![Seguimiento de un traspaso autorizado con la columna Enviar](imagenes/11-seguimiento-enviar.png)

2. Seleccione **Enviar**. Aparece «Traspaso enviado» y el traspaso queda **Enviado**.

### Cerrar el traspaso

1. Con el traspaso **Enviado**, **Recibido parcial** o **Recibido**, revise la columna **Diferencia**.
2. Si no hay diferencia, aparece «Lo enviado y lo recibido coinciden: se cierra sin ajuste.» Seleccione **Cerrar traspaso**.
3. Si hay diferencia, aparece «Hay diferencia entre lo enviado y lo recibido. Al cerrar se crea un ajuste de merma pendiente de autorización; el motivo es obligatorio.» Escriba el **Motivo del cierre** (hasta 500 caracteres) y seleccione **Cerrar traspaso**.

   ![Cierre de un traspaso con diferencia y su motivo](imagenes/12-seguimiento-cerrar.png)

4. Aparece «Traspaso cerrado» y el traspaso queda **Cerrado**. Si quedó diferencia, el detalle avisa: «El cierre dejó diferencia: se creó un ajuste de merma pendiente de autorizar en «Ajustes y mermas». Si después del cierre llega una recepción, ese ajuste no se podrá autorizar: se rechaza y se concilia la diferencia.»

La sucursal que recibe registra la diferencia y la sucursal que envió autoriza el ajuste, en [Ajustes y mermas](../conteos-y-ajustes/01-ajustes-y-mermas.md). Nada de lo registrado se edita: una diferencia se compensa con un movimiento nuevo.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escribe una cantidad válida (cero o más).» | La cantidad a enviar es negativa o no es un número. | Corríjala. Si escribió una coma, el mensaje pide el punto decimal. |
| «No se puede enviar más de lo solicitado.» <!-- error: inv.traspaso.cantidad_mayor_solicitada --> | Escribió más de lo solicitado. | Baje la cantidad. |
| «No hay nada que enviar: escribe una cantidad mayor que cero en alguna línea.» | Todas las cantidades están en cero. | Capture al menos una. |
| «La cantidad a enviar es mayor que el disponible en el almacén de origen.» <!-- error: inv.traspaso.cantidad_mayor_disponible --> | No alcanza el disponible del almacén de origen. | Baje la cantidad. |
| «Con diferencia, escribe el motivo del cierre.» <!-- error: inv.traspaso.motivo_requerido --> | Hay diferencia y falta el motivo. | Escríbalo en **Motivo del cierre**. |
| «El motivo admite hasta 500 caracteres.» | El motivo es muy largo. | Acórtelo. |
| «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> | El traspaso ya cambió de estado. | Cierre la ventana y revise la lista. |
| «Otra persona cambió este traspaso mientras trabajabas. Ya se volvió a leer: revisa lo que ves y confirma de nuevo.» | Alguien más lo envió o lo cerró, o llegó una recepción. | Revise el detalle, que ya se actualizó. |
| «No sabemos si se guardó. Reintenta: se vuelve a enviar exactamente lo mismo y no se duplica. Mientras no se confirme no se puede hacer otra cosa.» | No llegó la respuesta. | Seleccione **Reintentar**. |
| «Después del cierre llegó una recepción que no está conciliada con el ajuste. No se puede autorizar: la salida es rechazar el ajuste y conciliar la diferencia.» <!-- error: inv.ajuste.recepcion_posterior_sin_conciliar --> | Aparece en **Ajustes y mermas** al autorizar el ajuste de un traspaso que recibió mercancía después de cerrarse. | Rechace el ajuste y concilie la diferencia. |

Si cierra la ventana mientras se envía o sin respuesta, aparece **Operación sin confirmar**: «Lo que enviaste pudo quedar guardado. Si cierras, revisa el estado del traspaso en la lista antes de repetirlo.» Con **Cerrar sin confirmar** se cierra; si después llega la respuesta, aparece «Lo que cerraste pudo quedar guardado: revisa el traspaso en la lista.»

## Relacionado

- [Recibir un traspaso](03-recibir-un-traspaso.md)
- [Ajustes y mermas](../conteos-y-ajustes/01-ajustes-y-mermas.md)
- [Referencia de la pantalla](referencia.md#seguimiento-de-traspasos-a-sucursal)
