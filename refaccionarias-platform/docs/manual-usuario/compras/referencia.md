# Referencia de pantallas de compras

Las listas de este capítulo comparten estos controles: el interruptor **Ver 50 filas**; los botones **Primero**, **Anterior**, **Siguiente** y **Último**; **Reintentar** cuando falla la lectura y **Actualizar** cuando no hay datos; flechas, Inicio, Fin, Re Pág y Av Pág para moverse por las filas; Enter o doble clic para abrir la fila, y Esc para cerrar el panel. Cuando falta el permiso se muestra **Volver al inicio**.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver 50 filas** | Muestra más filas por página | Listas largas | El de la pantalla | — |
| **Reintentar** | Vuelve a leer | Falló la lectura | El de la pantalla | Avise a soporte |
| **Volver al inicio** | Sale de la pantalla | Sin permiso | — | — |

## Compras

### Ruta y cómo se llega

Menú **Compras**, opción **Compras** (`/compras/directas`).

### Qué muestra

Arriba, los indicadores **Por recibir**, **Sugerencia de compra**, **Órdenes enviadas** y **Cotizaciones vigentes**, según sus permisos. Abajo, la lista: Folio, Proveedor, Documento, Estado, Piezas pendientes, Total sin IVA y Registrada. Sin resultados dice «No hay compras con ese filtro». Los estados son Registrada, Recibida en parte, Recibida, Cerrada y Cancelada.

![Lista de compras con una compra recibida en parte](imagenes/01-compras-directas.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Registrar compra** | Abre la captura | Compra nueva | Compras y costos | Ver [capítulo](README.md) |
| **Recibir** | Pasa al modo de recepción | Llega mercancía | Recibir | Ver [recepción](03-recepcion-correccion-y-devolucion.md) |
| **Confirmar recepción** | Registra lo capturado | Al terminar de contar | Recibir | Ver [recepción](03-recepcion-correccion-y-devolucion.md) |
| **Corregir** | Corrige hacia menos | Se capturó de más | Recibir; pide autorización | Ver [recepción](03-recepcion-correccion-y-devolucion.md) |
| **Devolver al proveedor** | Saca mercancía de vuelta | Devolución | Devoluciones | Ver [recepción](03-recepcion-correccion-y-devolucion.md) |
| **Cancelar compra** | Cancela con motivo | Registrada, sin recepciones | Compras | «La compra ya tiene recepciones: no se cancela ni se edita.» <!-- error: com.compra.con_recepciones --> |
| **Cerrar compra** | Cierra lo que falta | Recibida en parte | Compras | Revise el estado |
| **Cerrar** | Cierra el detalle | Terminó de revisar | El de la pantalla | — |

### Campos y filtros

Filtros: **Vista** (**Todas** o **Pendientes de recibir**), **Folio**, **Documento del proveedor** y **Estado** (solo en **Todas**). Al registrar: **Proveedor**, **Documento del proveedor (factura o remisión)**, **Fecha del documento (AAAA-MM-DD, opcional)**, **Almacén de destino (opcional)**, **Observaciones (opcional)**, **Producto**, **Cantidad**, **Costo unitario sin IVA** y **Qué hacer al registrar**. Botones de la captura: **Agregar producto**, **Quitar el producto elegido**, **Quitar** y **Cancelar**. El detalle muestra además Registró, Total (sin IVA) y, por producto, Comprada, Recibida, Dañada, Pendiente, Costo e Importe; los costos solo se ven con permiso de costos.

### Atajos de teclado

Enter en los campos de la línea agrega el producto; Enter en **Código de barras o código** suma una pieza.

## Sugerencia de compra

### Ruta y cómo se llega

Menú **Compras**, opción **Sugerencia de compra** (`/compras/sugerencia`).

### Qué muestra

Producto, Almacén, Disponible, En tránsito, Sugerida, Pendiente de recibir, Pendiente sin almacén y A comprar. Puede decir «Sin máximo definido». Si no falta nada: «Ningún producto necesita resurtido».

![Sugerencia de compra con productos por resurtir](imagenes/02-sugerencia.png)

### Botones y opciones

Solo los de las listas. No crea órdenes.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver 50 filas** | Muestra la lista en páginas de 50 | Listas largas | Registrar y consultar compras y productos por proveedor <!-- permiso: com.compra.registrar --> | — |
| **Reintentar** | Vuelve a leer la lista | Falló la lectura | Registrar y consultar compras y productos por proveedor <!-- permiso: com.compra.registrar --> | Avise a soporte |
| **Actualizar** | Vuelve a leer la lista | La lista está vacía | Registrar y consultar compras y productos por proveedor <!-- permiso: com.compra.registrar --> | — |

### Campos y filtros

**Almacén**.

### Atajos de teclado

Los de las listas.

## Requisiciones

### Ruta y cómo se llega

Menú **Compras**, opción **Requisiciones** (`/compras/requisiciones`).

### Qué muestra

Folio, Área, Estado, Solicitante y Registrada. Estados: Registrada, En atención, Atendida, Cancelada y Rechazada. El detalle muestra por producto Pedida, Atendida, Pendiente, Fecha requerida y Nota.

![Lista de requisiciones](imagenes/03-requisiciones.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Registrar requisición** | Abre y guarda la captura | Pedir mercancía | Requisiciones | «Agregue al menos un producto a la requisición.» |
| **Cancelar requisición** | Cancela con motivo | Registrada | Requisiciones | Revise el estado |
| **Rechazar requisición** | Rechaza con motivo | Registrada | Compras | Revise el estado |
| **Volver** | Deja el panel de motivo | Antes de confirmar | — | — |

### Campos y filtros

**Estado** en la lista. En la captura: **Área (opcional)**, **Observaciones (opcional)**, **Producto**, **Cantidad**, **Fecha requerida (AAAA-MM-DD, opcional)**, **Nota de la línea (opcional)**; botones **Agregar producto**, **Quitar el producto elegido**, **Quitar** y **Cancelar**.

### Atajos de teclado

Los de las listas.

## Órdenes de compra

### Ruta y cómo se llega

Menú **Compras**, opción **Órdenes de compra** (`/compras/ordenes`).

### Qué muestra

Folio, Proveedor, Estado, Recepción, Importe sin impuestos y Creada. Estados: Borrador, Autorizada, Enviada, Cancelada y Cerrada; recepción: Sin recibir, Recibida en parte y Recibida. El detalle muestra además Entrega esperada, Autorizada por, Compra, Observaciones, Motivo y, por producto, Pedida, Recibida, Pendiente, Costo unitario e Importe. Los costos requieren su permiso.

![Lista de órdenes de compra con una orden enviada](imagenes/04-ordenes.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Crear orden** | Guarda en borrador | Pedido nuevo | Compras y costos | «Agregue al menos un producto a la orden.» |
| **Cambiar de origen (quita los productos)** | Elige otro origen | Se equivocó de origen | Compras | — |
| **Confirmar la orden** | Autoriza | Borrador | Compras y costos | Pide autorización si pasa del límite |
| **Enviar la orden** | La envía y nace la compra | Autorizada | Compras | Revise el estado |
| **Cancelar la orden** | Cancela con motivo | Sin recibir | Compras | «La orden ya tiene mercancía recibida: no se puede cancelar.» |
| **Cerrar la orden** | Cierra lo que falta | Recibida en parte | Compras | Revise el estado |
| **Imprimir** | Abre la impresión | Entregar al proveedor | Compras | «No se pudo abrir la impresión. La orden no cambió.» |

### Campos y filtros

**Estado** en la lista. En la captura: **Origen**, **Proveedor**, **Almacén de destino (opcional)**, **Fecha de entrega esperada (AAAA-MM-DD, opcional)**, **Observaciones (opcional)**, **Producto**, **Cantidad** y **Costo unitario sin impuestos**; botones **Agregar producto**, **Quitar** y **Cancelar**.

### Atajos de teclado

Los de las listas.

## Cotizaciones de proveedor

### Ruta y cómo se llega

Menú **Compras**, opción **Cotizaciones de proveedor** (`/compras/cotizaciones`).

### Qué muestra

Proveedor, Referencia, Fecha, Vigente hasta, Plazo y Estado (Vigente, Vencida o Descartada). Sin fecha de vigencia dice «Sin vigencia».

![Lista de cotizaciones de proveedor](imagenes/05-cotizaciones.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Registrar cotización** | Captura una cotización | Llega un precio | Compras y costos | Revise los campos |
| **Descartar cotización** | La deja descartada | Ya no sirve | Compras | «La cotización ya está descartada.» |

### Campos y filtros

**Vista** (**Todas** o **Solo vigentes**). En la captura: **Proveedor**, **Requisición (opcional)**, **Referencia del proveedor (opcional)**, **Fecha de la cotización (AAAA-MM-DD)**, **Vigente hasta (AAAA-MM-DD, opcional)**, **Plazo de entrega en días (opcional)**, **Línea de la requisición** o **Producto**, **Cantidad** y **Costo unitario sin IVA**; botones **Agregar producto**, **Quitar el producto elegido**, **Quitar** y **Cancelar**.

### Atajos de teclado

Los de las listas.

## Comparar cotizaciones

### Ruta y cómo se llega

Menú **Compras**, opción **Comparar cotizaciones** (`/compras/comparacion`).

### Qué muestra

Producto, Proveedor, Costo unitario sin IVA, Plazo, Vigente hasta y Marcas; las vencidas van aparte.

![Comparación de dos cotizaciones con el menor costo y el menor plazo marcados](imagenes/06-comparacion.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Comparar** | Muestra las cotizaciones de lo elegido | Antes de pedir | Compras y costos | «No hay cotizaciones para comparar.» |

### Campos y filtros

**Comparar** (**Por requisición** o **Por producto**) y el selector correspondiente.

### Atajos de teclado

No hay atajos propios.

## Documentos del proveedor

### Ruta y cómo se llega

Menú **Compras**, opción **Documentos del proveedor** (`/compras/documentos-proveedor`).

### Qué muestra

Folio del proveedor, Tipo, Proveedor, Fecha, Total, Estado y Registrado. Estados: Vigente y Cancelado. El detalle muestra el adeudo generado y si la diferencia se autorizó.

![Lista de documentos del proveedor](imagenes/08-documentos-proveedor.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Registrar documento** | Guarda la factura o nota de crédito | Llega el documento | Documento del proveedor | Ver [capítulo](04-documento-del-proveedor.md) |
| **Abrir el documento existente** | Muestra el que ya cubre el origen | Origen ya documentado | Documento del proveedor | — |
| **Cancelar el documento** | Lo cancela con motivo | Vigente | Documento del proveedor | «El documento ya tiene pagos o aplicaciones en cuentas por pagar: no se puede cancelar.» |

### Campos y filtros

**Tipo** y **Estado** en la lista. En la captura: **Tipo de documento**, **Proveedor**, **Folio del proveedor**, **Fecha del documento (AAAA-MM-DD)**, **Vence (AAAA-MM-DD)**, **Subtotal**, **Impuestos (escriba 0 si no hay)**, **Observaciones (opcional)** y las casillas de recepciones o devoluciones.

### Atajos de teclado

Los de las listas.

## Productos por proveedor

### Ruta y cómo se llega

Menú **Compras**, opción **Productos por proveedor** (`/compras/productos-proveedor`).

### Qué muestra

Proveedor, Producto, Código del proveedor, Principal, Último costo, Estado y Acciones.

![Productos que surte un proveedor](imagenes/09-productos-proveedor.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Agregar producto** | Liga un producto a un proveedor | Alta | Compras | «Ese proveedor ya tiene ese producto.» <!-- error: com.producto_proveedor.repetido --> |
| **Editar** | Cambia el renglón | Corregir datos | Compras | «Otra persona cambió este registro mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.» <!-- error: core.version_obsoleta --> |
| **Volver a leer** | Recarga el renglón | Cambió mientras editaba | Compras | — |

### Campos y filtros

**Proveedor**, **Producto**, **Buscar por código o nombre** y **Estado** (**Todos**, **Activos**, **Inactivos**). En la captura: **Código del proveedor (opcional)**, **Proveedor principal de este producto (los demás quedan como alternos)** y **Activo**; botones **Agregar**, **Guardar cambios** y **Cancelar**.

### Atajos de teclado

Los de las listas.

## Historial de costos

### Ruta y cómo se llega

Menú **Compras**, opción **Historial de costos** (`/compras/costos`).

### Qué muestra

Fecha, Proveedor, Producto, Costo unitario, Recepción y Corregido.

![Historial de costos de un producto](imagenes/10-historial-costos.png)

### Botones y opciones

Solo los de las listas.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver 50 filas** | Muestra la lista en páginas de 50 | Listas largas | Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar --> | — |
| **Reintentar** | Vuelve a leer la lista | Falló la lectura | Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar --> | Avise a soporte |
| **Actualizar** | Vuelve a leer la lista | La lista está vacía | Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar --> | — |

### Campos y filtros

**Proveedor**, **Producto**, **Desde** y **Hasta**.

### Atajos de teclado

Los de las listas.
