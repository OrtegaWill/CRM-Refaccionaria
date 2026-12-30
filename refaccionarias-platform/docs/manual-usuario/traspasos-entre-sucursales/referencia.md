<!-- capitulo: despues -->

# Referencia de traspasos entre sucursales

Todas las pantallas están en el menú **Existencias**, cada una en su pestaña. Cada pestaña aparece solo si su rol tiene el permiso. Los nombres de permiso completos están en el [capítulo](README.md#quién-lo-hace-y-qué-permiso-necesita).

Lo que tienen en común:

- Las cuatro listas (**Solicitudes a otras sucursales**, **Traspasos a sucursal**, **Traspasos por recibir** y **Seguimiento de traspasos a sucursal**) funcionan como las de **Existencias**: interruptor **Ver 50 filas**, **Primero**, **Anterior**, **Siguiente** y **Último**, **Reintentar** si falla, **Actualizar** si está vacía y **Volver al inicio** sin permiso. Vea [Referencia: Existencias](../existencias/referencia.md).
- En las listas, las flechas, **Inicio** y **Fin** mueven la fila; **Enter**, doble clic o el folio abren el detalle. **Esc** cierra los paneles.
- Para elegir un producto: en **Buscar producto** se escribe el código, el código de barras o el nombre, y se elige en **Producto**.
- Las cantidades se escriben con punto decimal y sin separador de miles; con una coma, la pantalla pide el punto decimal.
- Un panel con captura sin guardar pregunta antes de cerrarse: **Captura sin guardar**, «Hay una captura sin guardar. Si sales ahora se pierde. ¿Salir y descartarla?», con **Salir y descartar**.
- Ninguna de estas pantallas tiene menú **Más opciones**.
- Ninguna muestra costos, salvo el **Costo de envío** al recibir, con el permiso de costos.

## Solicitudes a otras sucursales

### Ruta y cómo se llega

- Menú: **Existencias > Solicitudes a sucursales**.
- Dirección: `/existencias/solicitudes-red`.

### Qué muestra

La lista con **Folio**, **Se pide a la sucursal** (con **Tipo** en **Recibidas (nos las pidieron)**, **Pide la sucursal**), **Estado** (**Solicitada**, **Atendida**, **Cancelada** o **Rechazada**), **Productos** (cuántos) y **Solicitada el**. Sin resultados dice «No hay solicitudes con ese filtro» y «Una solicitud pide mercancía a otra sucursal de la empresa; no mueve existencias hasta que el traspaso se envía.» Sin permiso, «No tiene permiso para ver solicitudes entre sucursales».

![Lista de solicitudes a otras sucursales](imagenes/01-solicitudes-lista.png)

El panel **Nueva solicitud a otra sucursal** tiene **Pedir a la sucursal**, **Almacén que recibirá**, **Motivo (opcional)** y la sección **Productos** con su tabla **Producto**, **Cantidad** y **Acciones**.

![Panel Nueva solicitud a otra sucursal con dos productos](imagenes/02-solicitud-nueva.png)

El detalle **Solicitud {folio}** muestra el estado, **Folio**, la otra sucursal, **Almacén que recibirá**, **Motivo**, **Solicitada**, **Motivo del rechazo** o **Motivo de la cancelación** si los hay, y la tabla **Producto** y **Cantidad**.

![Detalle de una solicitud recibida con Crear traspaso](imagenes/03-solicitud-recibida.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva solicitud** | Abre el panel **Nueva solicitud a otra sucursal**. | Para pedir mercancía. | **Solicitar y enviar traspasos entre almacenes** <!-- permiso: inv.traspaso.solicitar --> | — |
| Folio | Abre el detalle de la solicitud. | Para revisarla, cancelarla, atenderla o rechazarla. | Cualquiera de los tres de traspaso | El mensaje del error. |
| **Agregar producto** | Pasa el producto y la cantidad a la tabla. | Con cada producto. | El mismo de **Nueva solicitud** | «Un producto aparece dos veces en la solicitud.» |
| **Quitar el producto elegido** | Descarta el producto elegido que no se agregó. | Si se equivocó de producto. | El mismo | — |
| **Quitar** | Borra el renglón de la tabla. | Para no pedir ese producto. | El mismo | — |
| **Reintentar** (sucursales) | Vuelve a leer las sucursales. | Si no se pudieron cargar. | El mismo | El mensaje del error. |
| **Cancelar** | Cierra el panel sin enviar. | Si no va a pedir. | Ninguno | — |
| **Enviar solicitud** | Registra la solicitud; queda **Solicitada**. | Con sucursal, almacén y productos. | El mismo | «La sucursal elegida no es válida: debe ser otra sucursal activa de su empresa.» <!-- error: inv.traspaso.sucursal_no_valida --> |
| **Reintentar** (sin respuesta) | Vuelve a enviar lo mismo; no se duplica. | Tras «No sabemos si la solicitud quedó registrada. Reintente: se vuelve a enviar exactamente lo mismo.» | El mismo | «Esa solicitud ya estaba registrada y no se duplicó. Revísela en la lista.» |
| **Cerrar** | Cierra el detalle. | Al terminar. | Ninguno | — |
| **Cancelar solicitud** | Pide el **Motivo** y cancela la solicitud con **Confirmar cancelación**. | En una solicitud propia **Solicitada**. | **Solicitar y enviar traspasos entre almacenes** | «Otra persona cambió esta solicitud mientras usted trabajaba. Cierre esta ventana: la lista se vuelve a leer y verá lo nuevo.» |
| **Rechazar solicitud** | Pide el **Motivo** y rechaza la solicitud con **Confirmar rechazo**. | En una solicitud recibida **Solicitada** que no se puede surtir. | **Autorizar o rechazar traspasos entre almacenes** <!-- permiso: inv.traspaso.autorizar --> | El mismo mensaje. |
| **Crear traspaso** | Abre **Traspaso para la solicitud {folio}** con sus productos. Al crearlo, la solicitud queda **Atendida**. | En una solicitud recibida **Solicitada**. | **Solicitar y enviar traspasos entre almacenes** | Los del [panel del traspaso](#traspasos-a-sucursal). |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Tipo** | **Enviadas (las que pedimos)** o **Recibidas (nos las pidieron)** | **Enviadas (las que pedimos)** | No tiene «Todos»: se ven unas u otras. |
| **Estado** | **Todos**, **Solicitada**, **Atendida**, **Cancelada**, **Rechazada** | **Todos** | Elija **Todos** |
| **Pedir a la sucursal** | Lista de las otras sucursales activas de la empresa | **Elija una sucursal** | — |
| **Almacén que recibirá** | Lista de los almacenes de su sucursal | **Elija un almacén** | — |
| **Motivo (opcional)** | Texto | Vacío | — |
| **Buscar producto** y **Producto** | Código, código de barras o nombre; lista de coincidencias | Vacío | — |
| **Cantidad** | Número mayor que cero | Vacío | — |
| **Motivo** (cancelar o rechazar) | Texto obligatorio | Vacío | — |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Enter** en **Cantidad** | Agrega el producto. En los demás campos no envía la solicitud. |
| **Enter** en la fila | Abre el detalle. |
| **Esc** | Cierra el panel (pregunta si hay captura sin guardar). |

## Traspasos a sucursal

### Ruta y cómo se llega

- Menú: **Existencias > Traspasos a sucursal**.
- Dirección: `/existencias/traspasos-red`.

### Qué muestra

La lista de los traspasos de su sucursal a otra sucursal, con **Folio**, **Origen → destino** (el almacén de origen y «Sucursal» con el nombre de la de destino), **Estado**, **Productos**, **Solicitó** y **Enviado el**. Sin resultados dice «No hay traspasos con ese filtro» y «Un traspaso a sucursal envía mercancía a otra sucursal de la empresa, con su autorización y su envío.» Sin permiso, «No tiene permiso para ver traspasos».

![Lista de traspasos a sucursal](imagenes/04-traspasos-lista.png)

El panel **Nuevo traspaso a sucursal** (o **Traspaso para la solicitud {folio}**) tiene **Almacén de origen**, **Sucursal de destino** (desde una solicitud, solo el texto «Sucursal de destino:» con su nombre), **Motivo (opcional)** y los productos.

![Panel Nuevo traspaso a sucursal con productos](imagenes/05-traspaso-nuevo.png)

El detalle **Traspaso {folio}** muestra el estado, **Folio**, **Almacén de origen**, **Sucursal de destino**, **Motivo**, **Solicitó**, **Enviado** (quién y cuándo) y la tabla **Producto**, **Solicitado** y **Enviado**. Con **Vista de impresión**, la tabla es la **Hoja de envío**.

![Detalle de un traspaso a sucursal autorizado con el botón Enviar](imagenes/06-traspaso-detalle.png)

![Vista de impresión de la hoja de envío](imagenes/07-hoja-de-envio.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo traspaso a sucursal** | Abre el panel para crear un traspaso sin solicitud. | Para enviar mercancía que nadie pidió. | **Solicitar y enviar traspasos entre almacenes** <!-- permiso: inv.traspaso.solicitar --> | — |
| Folio | Abre el detalle del traspaso. | Para autorizarlo, enviarlo o imprimirlo. | Cualquiera de los tres de traspaso | El mensaje del error. |
| **Agregar producto**, **Quitar el producto elegido**, **Quitar** | Arman la tabla de productos, como en la solicitud. | Al crear sin solicitud. | El mismo de **Nuevo traspaso a sucursal** | «Un producto aparece dos veces en el traspaso.» <!-- error: inv.traspaso.concepto_repetido --> |
| **Cancelar** | Cierra el panel sin crear. | Si no va a crear el traspaso. | Ninguno | — |
| **Solicitar traspaso** | Crea el traspaso; queda **Solicitado** y no mueve nada. | Con almacén, sucursal y productos. | El mismo | «Ese traspaso ya estaba registrado y no se duplicó. Revíselo en la lista: si lo que usted capturó es distinto, haga una solicitud nueva.» <!-- error: inv.traspaso.ya_registrado --> |
| **Reintentar con los mismos datos**, **Consultar si ya se registró** | Resuelven una creación sin respuesta, como en el [traspaso entre almacenes](../conteos-y-ajustes/referencia.md#traspasos). | Si no hubo respuesta. | El mismo | No se duplica. |
| **Autorizar** | Autoriza el traspaso. No aparta la mercancía. | Con el traspaso **Solicitado**. | **Autorizar o rechazar traspasos entre almacenes** <!-- permiso: inv.traspaso.autorizar --> | «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> |
| **Rechazar** | Pide el **Motivo** y rechaza con **Rechazar traspaso**. No mueve nada. | Con el traspaso **Solicitado**. | El mismo | El mismo mensaje. |
| **Enviar** | Saca del almacén de origen todo lo solicitado; el traspaso queda **Enviado**. | Con el traspaso **Autorizado**. | **Solicitar y enviar traspasos entre almacenes** | «La cantidad a enviar es mayor que el disponible en el almacén de origen.» <!-- error: inv.traspaso.cantidad_mayor_disponible --> |
| **Vista de impresión** / **Volver al detalle** | Cambia entre el detalle y la hoja de envío. | Antes de imprimir. | Cualquiera de los tres de traspaso | — |
| **Imprimir** | Imprime la hoja de envío en tamaño carta, sin costos. | Al mandar la mercancía. | El mismo | «No se pudo abrir la impresión. El traspaso no cambió.» |
| **Reintentar** | Vuelve a enviar lo mismo. | Tras «No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo. Mientras no se confirme no se puede autorizar ni enviar.» | El de la acción que se repite | El mensaje del error. |
| **Cerrar** | Cierra el detalle. | Al terminar. | Ninguno | — |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Estado** | **Todos**, **Solicitado**, **Autorizado**, **Rechazado**, **Enviado**, **Recibido parcial**, **Recibido**, **Cerrado** | **Todos** | Elija **Todos** |
| **Almacén de origen** | Lista de los almacenes de su sucursal | **Elija un almacén** | — |
| **Sucursal de destino** | Lista de las otras sucursales activas de la empresa | **Elija una sucursal** | — |
| **Motivo (opcional)** | Texto | Vacío | — |
| **Buscar producto**, **Producto** y **Cantidad** | Como en la solicitud | Vacío | — |
| **Motivo** (rechazar) | Texto obligatorio | Vacío | — |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Enter** en **Cantidad** | Agrega el producto. En los demás campos no crea el traspaso. |
| **Enter** en la fila | Abre el detalle. |
| **Esc** | Cierra el panel. |

## Traspasos por recibir

### Ruta y cómo se llega

- Menú: **Existencias > Traspasos por recibir**.
- Dirección: `/existencias/recepcion-red`.

### Qué muestra

Lo que otras sucursales enviaron a la suya, con **Folio**, **Sucursal de origen**, **Estado** (**Por recibir**, **Recibido parcial**, **Recibido** o **Cerrado**), **Productos** y **Enviado el**. Sin resultados dice «No hay traspasos por recibir con ese filtro» y «Aquí aparecen los envíos que otras sucursales le mandan, en cuanto llegan a esta sucursal.» Sin permiso, «No tiene permiso para recibir traspasos».

![Lista de traspasos por recibir](imagenes/08-por-recibir-lista.png)

El detalle **Recibir traspaso {folio}** muestra el estado, **Folio de la sucursal que envió**, **Sucursal de origen**, **Almacén que recibe**, **Motivo**, **Enviado el** y la tabla **Producto**, **Enviado**, **Recibido**, **Dañado**, **En tránsito**, **Costo de envío** (con el permiso de costos) y **Recibir ahora** (mientras esté **Por recibir** o **Recibido parcial**).

![Recepción de un traspaso con cantidades en buen estado y dañadas](imagenes/09-recibir-traspaso.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Folio | Abre **Recibir traspaso {folio}**. | Cuando llega la mercancía. | **Recibir y cerrar traspasos entre almacenes** <!-- permiso: inv.traspaso.recibir --> | El mensaje del error. |
| **Registrar recepción** | Registra esta entrega: lo bueno entra al almacén al costo de envío y lo dañado queda anotado. | Con lo contado capturado. | El mismo | «Lo recibido más lo dañado no puede exceder lo enviado.» <!-- error: inv.traspaso.recibido_mayor_enviado --> |
| **Registrar recepción** (envío desconocido) | No registra nada: avisa que la sucursal todavía no conoce el envío. | Si la mercancía llegó antes que la información. | El mismo | «El envío todavía no llega a esta sucursal. Espere a que se sincronice e inténtelo de nuevo.» <!-- error: inv.traspaso.aun_no_llega --> |
| **Reintentar** | Vuelve a enviar la misma recepción; no se duplica. | Tras «No sabemos si la recepción quedó registrada. Reintente: se vuelve a enviar exactamente lo mismo y no se duplica.» | El mismo | «Esa recepción ya estaba registrada y no se duplicó. Revise lo recibido en el traspaso.» <!-- error: inv.recepcion.ya_registrada --> |
| **Cerrar** | Cierra el detalle; si hay una recepción sin respuesta, pregunta con **Cerrar sin confirmar**. | Al terminar. | Ninguno | — |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Estado** | **Todos**, **Por recibir**, **Recibido parcial**, **Recibido**, **Cerrado** | **Todos** | Elija **Todos** |
| **Almacén que recibe** | Lista de los almacenes de su sucursal; solo si el traspaso no trae almacén | **Elija un almacén** | — |
| **En buen estado de {código}** | Número, cero o más; vacío es cero | Vacío | — |
| **Dañado de {código}** | Número, cero o más; vacío es cero | Vacío | — |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Enter** en la fila | Abre la recepción. |
| **Esc** | Cierra el detalle (pregunta si hay una recepción sin respuesta). |

## Seguimiento de traspasos a sucursal

### Ruta y cómo se llega

- Menú: **Existencias > Seguimiento de traspasos a sucursal**.
- Dirección: `/existencias/cierre-red`.

### Qué muestra

Los traspasos de su sucursal a otra sucursal, con **Folio**, **Origen → destino**, **Estado**, **Productos** y **Enviado el**. Sin resultados dice «No hay traspasos a sucursal con ese estado» y «Aquí se envía lo autorizado y se cierra lo enviado, con la diferencia que haya.» Sin permiso, «No tiene permiso para dar seguimiento a traspasos».

![Lista de seguimiento de traspasos a sucursal](imagenes/10-seguimiento-lista.png)

El detalle **Traspaso {folio}** muestra el estado, **Folio**, **Almacén de origen**, **Sucursal de destino**, **Enviado**, **Cerrado el** y la tabla **Producto**, **Solicitado**, **Enviado**, **Recibido**, **Dañado**, **Diferencia** y, con el traspaso **Autorizado**, **Enviar**.

![Seguimiento de un traspaso autorizado con la columna Enviar](imagenes/11-seguimiento-enviar.png)

![Cierre de un traspaso con diferencia y su motivo](imagenes/12-seguimiento-cerrar.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Folio | Abre el detalle del traspaso. | Para enviar o cerrar. | **Solicitar y enviar traspasos entre almacenes** o **Autorizar o rechazar traspasos entre almacenes** | El mensaje del error. |
| **Enviar** | Envía la cantidad escrita en cada **Cantidad a enviar de {código}**; el traspaso queda **Enviado**. | Con el traspaso **Autorizado**, para enviar menos de lo solicitado. | **Solicitar y enviar traspasos entre almacenes** <!-- permiso: inv.traspaso.solicitar --> | «No se puede enviar más de lo solicitado.» <!-- error: inv.traspaso.cantidad_mayor_solicitada --> |
| **Enviar** (sin disponible) | No envía: avisa que no alcanza el disponible. | Si no alcanza el disponible. | El mismo | «La cantidad a enviar es mayor que el disponible en el almacén de origen.» <!-- error: inv.traspaso.cantidad_mayor_disponible --> |
| **Cerrar traspaso** | Cierra el traspaso. Con diferencia, crea un ajuste de merma pendiente de autorizar en **Ajustes y mermas**. | Con el traspaso **Enviado**, **Recibido parcial** o **Recibido**. | **Autorizar o rechazar traspasos entre almacenes** <!-- permiso: inv.traspaso.autorizar --> | «Con diferencia, escriba el motivo del cierre.» <!-- error: inv.traspaso.motivo_requerido --> |
| **Reintentar** | Vuelve a enviar lo mismo; no se duplica. | Tras «No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo y no se duplica. Mientras no se confirme no se puede hacer otra cosa.» | El de la acción que se repite | «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> |
| **Cerrar ventana** | Cierra el detalle; si hay una operación sin respuesta, pregunta con **Cerrar sin confirmar**. | Al terminar. | Ninguno | — |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Estado** | **Todos**, **Autorizado**, **Enviado**, **Recibido parcial**, **Recibido**, **Cerrado** | **Enviado** | Elija **Todos** |
| **Cantidad a enviar de {código}** | Número, de cero a lo solicitado | Lo solicitado | — |
| **Motivo del cierre** | Texto, hasta 500 caracteres; obligatorio si hay diferencia | Vacío | — |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Enter** en la fila | Abre el detalle. |
| **Esc** | Cierra el detalle (pregunta si hay una operación sin respuesta). |

## Existencia en otras sucursales

### Ruta y cómo se llega

- Menú: **Existencias > Existencia en otras sucursales**.
- Dirección: `/existencias/existencia-red`.

### Qué muestra

Arriba, **Buscar producto**, **Producto** y **Consultar**. Al consultar, el código y el nombre del producto, el aviso de si hay existencia reportada en otra sucursal y la tabla **Existencia por sucursal** con **Sucursal**, **Existencia** (**Hay** o **No reporta existencia**), **Cantidad** (solo con el permiso de la cantidad exacta), **Dato al** (fecha y antigüedad) y **Estado del dato** (**Vigente** o **Atrasado**). No muestra costos ni la existencia de su propia sucursal. Es informativa: no aparta piezas.

![Existencia de un producto en otras sucursales, con la fecha de cada dato](imagenes/13-existencia-otras-sucursales.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Consultar** | Busca el producto en las demás sucursales. | Después de elegir el producto. | **Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento** <!-- permiso: inv.existencia.consultar --> y, para elegir el producto, **Consultar el catálogo de conceptos y sus clasificaciones** <!-- permiso: cat.producto.consultar --> | «Elija el producto.» |
| **Reintentar** | Repite la consulta. | Si falló. | El mismo | El mensaje del error. |
| **Volver al inicio** | Regresa al inicio. | Si no tiene permiso. | Ninguno | — |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Buscar producto** y **Producto** | Código, código de barras o nombre; lista de coincidencias | Vacío | No aplica: se consulta un producto a la vez. |

La columna **Cantidad** aparece solo con **Ver la cantidad exacta que otras sucursales dicen tener (sin él, solo «hay» o «no hay»)**. <!-- permiso: inv.existencia.consultar_red_cantidad -->

### Atajos de teclado

Ninguno propio.
