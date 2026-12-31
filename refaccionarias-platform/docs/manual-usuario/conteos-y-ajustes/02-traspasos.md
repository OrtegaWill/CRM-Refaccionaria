# Traspasar mercancía entre almacenes

## Para qué sirve

Para mover piezas de un almacén a otro de la misma sucursal, con envío y recepción.

## Quién lo hace y qué permiso necesita

- Solicitar y enviar: **Solicitar y enviar traspasos entre almacenes**. <!-- permiso: inv.traspaso.solicitar -->
- Autorizar o rechazar: **Autorizar o rechazar traspasos entre almacenes**. <!-- permiso: inv.traspaso.autorizar -->
- Recibir y cerrar: **Recibir y cerrar traspasos entre almacenes**. <!-- permiso: inv.traspaso.recibir -->

## Antes de empezar

- La sucursal necesita al menos dos almacenes activos.
- Para elegir productos se necesita consultar el catálogo. <!-- permiso: cat.producto.consultar -->

## Pasos

1. Entre a **Existencias**, pestaña **Traspasos** (`/existencias/traspasos`), y seleccione **Solicitar traspaso**.

   ![Lista de traspasos](imagenes/08-traspasos-lista.png)

2. Elija **Almacén de origen** y **Almacén de destino**; el **Motivo (opcional)** es libre.
3. Elija cada **Producto**, escriba la **Cantidad** y seleccione **Agregar producto**. Un producto aparece una sola vez.

   ![Formulario para solicitar un traspaso](imagenes/09-traspaso-solicitar.png)

4. Seleccione **Solicitar traspaso**.
5. Quien autoriza abre el traspaso y selecciona **Autorizar**, o **Rechazar** con motivo.
6. Quien envía selecciona **Enviar**. La columna **Enviar ahora** ya trae lo solicitado; puede bajarla. Seleccione **Confirmar envío**.

   ![Cuadro para confirmar el envío](imagenes/10-traspaso-enviar.png)

7. Quien recibe selecciona **Recibir**. Escanee o escriba cada código y presione **Enter**: suma una pieza recibida. También puede escribir **Recibida ahora** y **Dañada ahora**. Seleccione **Confirmar recepción**. Puede recibir en partes; el estado queda **Recibido parcial**.

   ![Cuadro para recibir un traspaso](imagenes/11-traspaso-recibir.png)

8. Con lo recibido, seleccione **Cerrar traspaso**. Si todo llegó bien, se cierra sin más. Si hay faltante o daño, escriba el motivo: se cierra con diferencia y se crea un ajuste por autorizar (vea [ajustes](01-ajustes-y-mermas.md)).

   ![Cierre de un traspaso con diferencia](imagenes/12-traspaso-diferencia.png)

Los estados son **Solicitado**, **Autorizado**, **Rechazado**, **Enviado**, **Recibido parcial**, **Recibido** y **Cerrado**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Para traspasar se necesitan al menos dos almacenes activos en la sucursal.» | Faltan almacenes. | Pida darlos de alta. |
| «El origen y el destino deben ser distintos.» | Eligió el mismo. | Cambie uno. |
| «Agregue al menos un producto.» | No hay productos. | Agregue uno. |
| «Un producto aparece dos veces en el traspaso.» <!-- error: inv.traspaso.concepto_repetido --> | Producto repetido. | Quite uno. |
| «La cantidad a enviar es mayor que el disponible en el almacén de origen.» <!-- error: inv.traspaso.cantidad_mayor_disponible --> | No alcanza. | Baje la cantidad. |
| «Escriba al menos una cantidad a enviar.» | Todo está en cero. | Capture una cantidad. |
| «Ese código no está en este traspaso. No se sumó nada.» | El producto no va en el envío. | Revise la mercancía. |
| «Capture al menos una pieza recibida o dañada.» | No capturó nada. | Capture. |
| «Lo recibido más lo dañado no puede exceder lo enviado.» <!-- error: inv.traspaso.recibido_mayor_enviado --> | Se pasó de lo enviado. | Corrija. |
| «Con diferencia, escriba el motivo del cierre.» <!-- error: inv.traspaso.motivo_requerido --> | Falta el motivo. | Escríbalo. |
| «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> | El estado ya cambió. | Actualice. |

## Relacionado

- [Conteos](README.md)
- [Referencia: Traspasos](referencia.md#traspasos)
