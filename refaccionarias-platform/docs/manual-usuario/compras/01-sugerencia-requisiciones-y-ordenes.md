# Sugerencia, requisiciones y órdenes de compra

El recorrido es: revisar qué falta, pedirlo con una requisición, crear la orden, enviarla y recibir contra la compra que nace de ella. Cada paso se puede usar solo.

## Revisar la sugerencia de compra

Permiso: «Registrar y consultar compras y productos por proveedor». <!-- permiso: com.compra.registrar -->

1. Abra **Sugerencia de compra** (`/compras/sugerencia`).
2. Si quiere, filtre por **Almacén**.
3. Lea la columna **A comprar**: es lo sugerido menos lo pendiente de recibir y nunca es menor que cero.

La pantalla solo muestra la lista: no crea la orden. Lo pendiente de compras sin almacén, cuando no hay un solo almacén vendible, se muestra aparte y no se descuenta.

## Registrar una requisición

Permiso: «Registrar y consultar requisiciones de compra».

1. Abra **Requisiciones** (`/compras/requisiciones`) y pulse **Registrar requisición**.
2. Si quiere, escriba **Área (opcional)** y **Observaciones (opcional)**.
3. Por cada producto, elija el **Producto**, escriba la **Cantidad** y, si quiere, la **Fecha requerida (AAAA-MM-DD, opcional)** y la **Nota de la línea (opcional)**; pulse **Agregar producto**.
4. Pulse **Registrar requisición**. La pantalla avisa con el folio.

Mientras la requisición esté **Registrada**, quien tiene permiso de requisiciones puede usar **Cancelar requisición** y quien tiene permiso de compras puede usar **Rechazar requisición**. Las dos piden un **Motivo** de la lista.

## Crear y enviar una orden de compra

Para verlas: «Registrar y consultar compras y productos por proveedor». Para crearlas o confirmarlas necesita además el permiso de consultar costos. <!-- permiso: com.compra.registrar --> <!-- permiso: cat.costo.consultar -->

1. Abra **Órdenes de compra** (`/compras/ordenes`) y pulse **Crear orden**.
2. Elija el **Origen**: **En blanco**, **Desde una requisición** o **Desde una cotización**.
3. Elija el **Proveedor**. Si quiere, indique **Almacén de destino (opcional)**, **Fecha de entrega esperada (AAAA-MM-DD, opcional)** y **Observaciones (opcional)**.
4. Revise o agregue los productos con **Cantidad** y **Costo unitario sin impuestos**.
5. Pulse **Crear orden**. La orden queda en **Borrador**.
6. Abra la orden y pulse **Confirmar la orden**; confirme en el panel. Si el importe pasa de su límite de autorización, la pantalla pide la autorización de otra persona y la orden sigue en borrador hasta tenerla. <!-- permiso: com.compra.autorizar -->
7. Con la orden **Autorizada**, pulse **Enviar la orden**. Nace su compra registrada, contra la que el almacén recibe. No se mueve inventario.

Para imprimirla, pulse **Imprimir**. El formato impreso es provisional.

## Cancelar o cerrar una orden

- **Cancelar la orden**: en borrador, autorizada, o enviada sin nada recibido.
- **Cerrar la orden**: enviada y recibida en parte.

Las dos piden un **Motivo** de la lista.

## Si algo sale mal

- «La orden ya tiene mercancía recibida: no se puede cancelar.» Use **Cerrar la orden**.
- «La orden ya cambió de estado y no admite esa operación. Se volvió a leer.» Revise el estado y repita si todavía aplica.
- «La autorización ya no vale (venció, se usó o la orden cambió). Vuelve a confirmar para pedir otra.»
- «Todavía no hay motivos configurados para esto. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.»
- «La requisición ya está en atención, atendida, cancelada o rechazada: no admite esa operación.»
