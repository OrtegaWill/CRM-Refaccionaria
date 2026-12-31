<!-- capitulo: despues -->

# Enviar un traspaso a otra sucursal e imprimirlo

## Para qué sirve

Para mandar mercancía de un almacén de su sucursal a otra sucursal de la empresa: se crea el traspaso (con o sin solicitud), se autoriza, se envía y se imprime la hoja que acompaña a la mercancía.

## Quién lo hace y qué permiso necesita

En la sucursal que tiene la mercancía:

- Crear el traspaso y enviarlo: **Solicitar y enviar traspasos entre almacenes**. <!-- permiso: inv.traspaso.solicitar -->
- Autorizarlo o rechazarlo: **Autorizar o rechazar traspasos entre almacenes**. <!-- permiso: inv.traspaso.autorizar -->
- Ver la pestaña basta con cualquiera de esos dos o con **Recibir y cerrar traspasos entre almacenes**. <!-- permiso: inv.traspaso.recibir -->
- Elegir productos al crear sin solicitud: **Consultar el catálogo de conceptos y sus clasificaciones**. <!-- permiso: cat.producto.consultar -->

## Antes de empezar

- Revise que el almacén de origen tenga disponible la cantidad que va a enviar: en un traspaso no se puede dejar la existencia en negativo.
- Si el traspaso es para surtir una solicitud, ábrala en **Solicitudes a sucursales** y use **Crear traspaso** (vea [Pedir mercancía a otra sucursal](01-pedir-mercancia-a-otra-sucursal.md#atender-o-rechazar-una-solicitud-que-le-hicieron)).

## Pasos

### Crear el traspaso sin solicitud

1. Seleccione **Existencias > Traspasos a sucursal** (`/existencias/traspasos-red`).

   ![Lista de traspasos a sucursal](imagenes/04-traspasos-lista.png)

2. Seleccione **Nuevo traspaso a sucursal**. Se abre el panel **Nuevo traspaso a sucursal**.
3. Elija el **Almacén de origen** y la **Sucursal de destino**. Si quiere, escriba el **Motivo (opcional)**.
4. En **Buscar producto** escriba el código, el código de barras o el nombre; elija el **Producto**, escriba la **Cantidad** y seleccione **Agregar producto** u oprima **Enter**. Repita con cada producto. **Quitar el producto elegido** descarta el que eligió; **Quitar** borra un renglón de la tabla.

   ![Panel Nuevo traspaso a sucursal con productos](imagenes/05-traspaso-nuevo.png)

5. Seleccione **Solicitar traspaso**. Aparece «Traspaso {folio} solicitado» y el traspaso queda **Solicitado**. Todavía no sale nada del almacén.

### Crear el traspaso desde una solicitud

1. En el detalle de la solicitud recibida, seleccione **Crear traspaso**. Se abre **Traspaso para la solicitud {folio}** con el aviso «Traspaso para la solicitud {folio}: los productos y cantidades son los que se pidieron.»
2. La **Sucursal de destino** ya viene de la solicitud y los productos no se cambian aquí. Elija el **Almacén de origen** y, si quiere, escriba el **Motivo (opcional)**.
3. Seleccione **Solicitar traspaso**. El traspaso queda **Solicitado** y la solicitud, **Atendida**.

### Autorizar y enviar

1. En la lista, seleccione el folio del traspaso u oprima **Enter** en su renglón. Se abre **Traspaso {folio}** con **Almacén de origen**, **Sucursal de destino**, **Motivo**, **Solicitó** y los productos con **Solicitado** y **Enviado**.

   ![Detalle de un traspaso a sucursal autorizado con el botón Enviar](imagenes/06-traspaso-detalle.png)

2. Quien autoriza selecciona **Autorizar** (aparece «Traspaso autorizado») o **Rechazar**. Para rechazar se pide el **Motivo** con el texto «Un traspaso rechazado no mueve nada.» y se confirma con **Rechazar traspaso**. Autorizar no aparta la mercancía.
3. Con el traspaso **Autorizado**, quien envía selecciona **Enviar**. Sale del almacén de origen todo lo solicitado y aparece «Traspaso enviado». Si va a enviar menos de lo solicitado, no use este botón: hágalo desde [Seguimiento de traspasos a sucursal](04-dar-seguimiento-y-cerrar-un-traspaso.md#enviar-menos-de-lo-solicitado).

Al enviar, la mercancía sale del almacén con el costo que tenía en su sucursal, y la otra sucursal la recibe con ese mismo costo. Si su sucursal no tiene internet en ese momento, el envío sí se registra; la otra sucursal lo verá cuando el central se lo entregue. Un traspaso enviado ya no se cancela.

### Imprimir la hoja de envío

1. En el detalle del traspaso, seleccione **Vista de impresión**. La tabla pasa a ser la **Hoja de envío** y aparece «Vista de impresión: use «Imprimir» y entregue la hoja con la mercancía.»

   ![Vista de impresión de la hoja de envío](imagenes/07-hoja-de-envio.png)

2. Seleccione **Imprimir**. La hoja sale en tamaño carta con el folio, el estado, el almacén de origen, la sucursal de destino, la fecha de envío, quién solicitó, quién envió, el motivo y una tabla con **Código**, **Producto** y **Cantidad enviada**. Al pie dice «Entregue esta hoja con la mercancía.» No lleva costos.
3. **Volver al detalle** regresa a la vista normal.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija el almacén de origen.» | Falta el almacén de origen. | Elíjalo. |
| «Elija la sucursal de destino.» | Falta la sucursal de destino. | Elíjala. |
| «Agregue al menos un producto.» | El traspaso no tiene productos. | Agregue al menos uno. |
| «Hay un producto elegido sin agregar: agréguelo o quítelo antes de solicitar.» | Eligió un producto y no lo agregó. | Seleccione **Agregar producto** o **Quitar el producto elegido**. |
| «Un producto aparece dos veces en el traspaso.» <!-- error: inv.traspaso.concepto_repetido --> | Ese producto ya está en la tabla. | Quite uno de los dos renglones. |
| «La cantidad a enviar es mayor que el disponible en el almacén de origen.» <!-- error: inv.traspaso.cantidad_mayor_disponible --> | Al enviar, no alcanza el disponible del almacén de origen. | Envíe menos desde **Seguimiento de traspasos a sucursal** o espere a tener la mercancía. |
| «La sucursal elegida no es válida: debe ser otra sucursal activa de su empresa.» <!-- error: inv.traspaso.sucursal_no_valida --> | La sucursal de destino no sirve. | Elija otra. |
| «Ese traspaso ya estaba registrado y no se duplicó. Revíselo en la lista: si lo que usted capturó es distinto, haga una solicitud nueva.» <!-- error: inv.traspaso.ya_registrado --> | El reintento encontró el traspaso ya registrado. | Búsquelo en la lista. |
| «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> | El traspaso ya cambió de estado. | Cierre el detalle y vuelva a abrirlo. |
| «Otra persona cambió este traspaso mientras usted trabajaba. Ya se volvió a leer: revise lo que ve y confirme de nuevo.» | Alguien más lo autorizó, lo rechazó o lo envió. | Revise el detalle, que ya se actualizó. |
| «No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo. Mientras no se confirme no se puede autorizar ni enviar.» | Se autorizó, rechazó o envió y no llegó la respuesta. | Seleccione **Reintentar**. |
| «No se pudo abrir la impresión. El traspaso no cambió.» | El navegador no abrió la impresión. | Vuelva a seleccionar **Imprimir**. El traspaso queda igual. |

Si al crear el traspaso no llega la respuesta, el panel ofrece **Reintentar con los mismos datos** y **Consultar si ya se registró**, igual que en el traspaso entre almacenes: vea la [referencia de Traspasos](../conteos-y-ajustes/referencia.md#traspasos).

## Relacionado

- [Recibir un traspaso](03-recibir-un-traspaso.md)
- [Dar seguimiento y cerrar un traspaso](04-dar-seguimiento-y-cerrar-un-traspaso.md)
- [Referencia de la pantalla](referencia.md#traspasos-a-sucursal)
