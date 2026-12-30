<!-- capitulo: despues -->

# Recibir un traspaso y registrar diferencias

## Para qué sirve

Para registrar en su sucursal la mercancía que llegó de otra sucursal: lo que llegó en buen estado entra al almacén y lo que llegó dañado queda anotado. Se puede recibir todo de una vez o en varias entregas.

## Quién lo hace y qué permiso necesita

El almacenista o quien recibe la mercancía en la sucursal de destino, con **Recibir y cerrar traspasos entre almacenes**. <!-- permiso: inv.traspaso.recibir -->

Para ver el **Costo de envío** de cada producto se necesita además **Consultar y escribir el costo de referencia y consultar el margen mínimo**. <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- Tenga la mercancía y la hoja de envío a la mano, y cuente lo que llegó.
- El traspaso aparece en la lista cuando el central se lo entrega a su sucursal. Mientras no aparezca, no se puede recibir.
- Mientras no se recibe, lo que viene en camino se ve como **En tránsito** y no cuenta como disponible en su sucursal.

## Pasos

1. Seleccione **Existencias > Traspasos por recibir** (`/existencias/recepcion-red`). La lista muestra **Folio**, **Sucursal de origen**, **Estado**, **Productos** y **Enviado el**.

   ![Lista de traspasos por recibir](imagenes/08-por-recibir-lista.png)

2. Seleccione el folio del traspaso u oprima **Enter** en su renglón. Se abre **Recibir traspaso {folio}** con el **Folio de la sucursal que envió**, la **Sucursal de origen**, el **Almacén que recibe**, el **Motivo** y la fecha de envío.
3. Si el traspaso no trae almacén, elija el **Almacén que recibe**.
4. En la tabla se ven, por producto, **Enviado**, **Recibido**, **Dañado** y **En tránsito**. En **Recibir ahora**, escriba en **En buen estado de {código}** las piezas que llegaron bien en esta entrega y en **Dañado de {código}** las que llegaron dañadas. Deje vacío lo que no llegó: cuenta como cero.

   ![Recepción de un traspaso con cantidades en buen estado y dañadas](imagenes/09-recibir-traspaso.png)

5. Seleccione **Registrar recepción**. Aparece «Recepción registrada» y la tabla se actualiza.
   - Si llegó todo, el traspaso queda **Recibido**.
   - Si falta algo, queda **Recibido parcial**: cuando llegue el resto, vuelva a abrirlo y registre la siguiente entrega.

Lo que llegó en buen estado entra al almacén con el costo con que salió de la otra sucursal. Lo dañado no entra al inventario. Cada entrega suma; lo recibido más lo dañado nunca puede pasar de lo enviado. La diferencia la cierra la sucursal que envió: vea [Dar seguimiento y cerrar un traspaso](04-dar-seguimiento-y-cerrar-un-traspaso.md).

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba una cantidad válida (cero o más).» | La cantidad es negativa o no es un número. | Corríjala. Si escribió una coma, el mensaje pide el punto decimal. |
| «Más de lo que falta por llegar.» y «Lo recibido más lo dañado de {código} no puede pasar de lo que falta por llegar ({cantidad}).» | Capturó más de lo que falta por recibir de ese producto. | Revise lo contado y baje la cantidad. |
| «No hay nada que recibir: escriba lo recibido o lo dañado de alguna línea.» | Todo está vacío o en cero. | Capture al menos una cantidad. |
| «Elija el almacén que recibe.» | El traspaso no trae almacén y no eligió uno. | Elíjalo. |
| «Lo recibido más lo dañado no puede exceder lo enviado.» <!-- error: inv.traspaso.recibido_mayor_enviado --> | Con lo ya recibido, se pasa de lo enviado. | Revise la tabla y corrija. |
| «El envío todavía no llega a esta sucursal. Espere a que se sincronice e inténtelo de nuevo.» <!-- error: inv.traspaso.aun_no_llega --> | La información del envío no ha llegado a su sucursal. | Vuelva a intentar más tarde. |
| «Esa recepción ya estaba registrada y no se duplicó. Revise lo recibido en el traspaso.» <!-- error: inv.recepcion.ya_registrada --> | Esa misma recepción ya se había registrado. | Revise las columnas **Recibido** y **Dañado**, que ya se actualizaron. |
| «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> | El traspaso ya está cerrado o cambió. | Cierre la ventana y revise la lista. |
| «Otra persona cambió este traspaso mientras usted trabajaba. Ya se volvió a leer: revise lo que falta por llegar y confirme de nuevo.» | Alguien más registró una entrega. | Revise **En tránsito** y capture de nuevo. |
| «No sabemos si la recepción quedó registrada. Reintente: se vuelve a enviar exactamente lo mismo y no se duplica.» | No llegó la respuesta. | Seleccione **Reintentar**. |

Si cierra la ventana mientras la recepción se envía o sin respuesta, aparece **Recepción sin confirmar**: «La recepción pudo quedar registrada. Si cierra, revise lo recibido en la lista antes de repetirla.» Con **Cerrar sin confirmar** se cierra; si después llega la respuesta, aparece «La recepción que cerró pudo quedar registrada: revise la lista.»

## Relacionado

- [Enviar un traspaso a otra sucursal](02-enviar-un-traspaso-a-otra-sucursal.md)
- [Dar seguimiento y cerrar un traspaso](04-dar-seguimiento-y-cerrar-un-traspaso.md)
- [Referencia de la pantalla](referencia.md#traspasos-por-recibir)
