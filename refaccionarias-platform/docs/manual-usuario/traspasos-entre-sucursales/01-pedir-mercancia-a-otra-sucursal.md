<!-- capitulo: despues -->

# Pedir mercancía a otra sucursal

## Para qué sirve

Para pedir a otra sucursal de la empresa productos que hacen falta en la suya, y para atender, desde la sucursal que tiene la mercancía, lo que otra sucursal le pidió. Una solicitud no mueve existencias: la mercancía sale solo cuando la otra sucursal envía el traspaso.

## Quién lo hace y qué permiso necesita

El encargado o el almacenista de la sucursal que necesita la mercancía la pide; en la sucursal que la tiene, alguien la atiende o la rechaza.

- Pedir, cancelar una solicitud propia y atender una solicitud recibida: **Solicitar y enviar traspasos entre almacenes**. <!-- permiso: inv.traspaso.solicitar -->
- Rechazar una solicitud recibida: **Autorizar o rechazar traspasos entre almacenes**. <!-- permiso: inv.traspaso.autorizar -->
- Ver la pestaña basta con cualquiera de esos dos o con **Recibir y cerrar traspasos entre almacenes**. <!-- permiso: inv.traspaso.recibir -->
- Buscar productos: **Consultar el catálogo de conceptos y sus clasificaciones**. <!-- permiso: cat.producto.consultar -->

## Antes de empezar

- Sepa a qué sucursal le va a pedir. Si quiere saber cuál tiene el producto, consulte primero [la existencia en otras sucursales](05-consultar-la-existencia-en-otras-sucursales.md).
- Sepa en qué almacén suyo se va a recibir.

## Pasos

### Pedir mercancía

1. Seleccione **Existencias > Solicitudes a sucursales** (`/existencias/solicitudes-red`). Se abre **Solicitudes a otras sucursales** con las que su sucursal ha pedido.

   ![Lista de solicitudes a otras sucursales](imagenes/01-solicitudes-lista.png)

2. Seleccione **Nueva solicitud**. Se abre el panel **Nueva solicitud a otra sucursal**.
3. En **Pedir a la sucursal** elija la sucursal. Mientras se cargan dice **Cargando sucursales…**.
4. En **Almacén que recibirá** elija el almacén de su sucursal donde entrará la mercancía.
5. Si quiere, escriba el **Motivo (opcional)**.
6. En **Buscar producto** escriba el código, el código de barras o el nombre; elija el producto en **Producto**. Escriba la **Cantidad** (con punto decimal y sin comas) y seleccione **Agregar producto** u oprima **Enter**. El producto pasa a la tabla de abajo. Repita con cada producto.

   ![Panel Nueva solicitud a otra sucursal con dos productos](imagenes/02-solicitud-nueva.png)

7. Para no agregar el producto que eligió, seleccione **Quitar el producto elegido**. Para quitar uno de la tabla, seleccione **Quitar** en su renglón.
8. Seleccione **Enviar solicitud**. Aparece «Solicitud {folio} enviada», el panel se cierra y la solicitud queda **Solicitada** en la lista.

La solicitud llega a la otra sucursal por el central. Ahí aparece en el **Tipo** **Recibidas (nos las pidieron)**. Cuando la otra sucursal crea el traspaso, su solicitud pasa a **Atendida**; si la rechaza, a **Rechazada**, con el **Motivo del rechazo**.

### Cancelar una solicitud que hizo

1. En la lista, con **Tipo** en **Enviadas (las que pedimos)**, seleccione el folio de la solicitud u oprima **Enter** en su renglón. Se abre **Solicitud {folio}**.
2. Mientras esté **Solicitada**, seleccione **Cancelar solicitud**.
3. Aparece **Cancelar solicitud** con el texto «La otra sucursal ya no verá esta solicitud como pendiente.» Escriba el **Motivo**, que es obligatorio (el botón se habilita al escribirlo), y seleccione **Confirmar cancelación**. Aparece «Solicitud cancelada».

### Atender o rechazar una solicitud que le hicieron

1. En la lista, en **Tipo**, elija **Recibidas (nos las pidieron)**. La columna dice **Pide la sucursal**.
2. Seleccione el folio. En el detalle se ven la sucursal que pide, el **Almacén que recibirá**, el **Motivo** y los productos con su cantidad.

   ![Detalle de una solicitud recibida con Crear traspaso](imagenes/03-solicitud-recibida.png)

3. Para surtirla, seleccione **Crear traspaso**. Se abre **Traspaso para la solicitud {folio}** con los productos y cantidades que se pidieron; siga en [Enviar un traspaso a otra sucursal](02-enviar-un-traspaso-a-otra-sucursal.md#crear-el-traspaso-desde-una-solicitud). Al crear el traspaso, la solicitud queda **Atendida**.
4. Si no se puede surtir, seleccione **Rechazar solicitud**. Aparece **Rechazar solicitud** con el texto «Explique por qué no se puede surtir; la sucursal que pidió lo verá.» Escriba el **Motivo** y seleccione **Confirmar rechazo**. Aparece «Solicitud rechazada».

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija la sucursal a la que se pide.» | No eligió la sucursal. | Elíjala en **Pedir a la sucursal**. |
| «Elija el almacén que recibirá.» | No eligió el almacén. | Elíjalo en **Almacén que recibirá**. |
| «Agregue al menos un producto.» | La solicitud no tiene productos. | Agregue al menos uno. |
| «Elija el producto.» | Escribió la cantidad sin elegir producto. | Elija el producto. |
| «La cantidad debe ser mayor que cero.» | La cantidad está vacía, es cero o no es un número. | Escriba una cantidad mayor que cero. Si escribió una coma, el mensaje pide el punto decimal. |
| «Un producto aparece dos veces en la solicitud.» | Ese producto ya está en la tabla. | Quite uno de los dos renglones. |
| «Hay un producto elegido sin agregar: agréguelo o quítelo antes de enviar.» | Eligió un producto y no lo agregó. | Seleccione **Agregar producto** o **Quitar el producto elegido**. |
| «No se pudo agregar el producto. Inténtelo de nuevo.» | No se pudo leer el producto. | Vuelva a seleccionar **Agregar producto**. |
| «Para elegir productos necesita el permiso de consultar el catálogo.» | Su rol no puede buscar productos. | Pida a quien administra la sucursal que revise su rol. |
| «No hay otras sucursales.» | La empresa no tiene otra sucursal activa. | No se puede pedir a otra sucursal. |
| «No sabemos si la solicitud quedó registrada. Reintente: se vuelve a enviar exactamente lo mismo.» | Se envió la solicitud y no llegó la respuesta. | Seleccione **Reintentar**. No la capture de nuevo: no se duplica. |
| «Esa solicitud ya estaba registrada y no se duplicó. Revísela en la lista.» | El reintento encontró la solicitud ya registrada. | Búsquela en la lista. |
| «La sucursal elegida no es válida: debe ser otra sucursal activa de su empresa.» <!-- error: inv.traspaso.sucursal_no_valida --> | La sucursal ya no está activa o es la suya. | Elija otra. |
| «Otra persona cambió esta solicitud mientras usted trabajaba. Cierre esta ventana: la lista se vuelve a leer y verá lo nuevo.» | Alguien más la canceló, la rechazó o la atendió. | Seleccione **Cerrar** y revise la solicitud en la lista. |

Si intenta cerrar el panel con productos capturados, aparece **Captura sin guardar**: «Hay una captura sin guardar. Si sale ahora se pierde. ¿Salir y descartarla?» **Salir y descartar** cierra sin guardar.

## Relacionado

- [Enviar un traspaso a otra sucursal](02-enviar-un-traspaso-a-otra-sucursal.md)
- [Consultar la existencia en otras sucursales](05-consultar-la-existencia-en-otras-sucursales.md)
- [Referencia de la pantalla](referencia.md#solicitudes-a-otras-sucursales)
