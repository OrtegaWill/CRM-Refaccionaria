# Referencia: Conteos, ajustes y traspasos

Las tres pantallas se abren desde **Existencias**. Las listas tienen en común: el interruptor **Ver 50 filas**, los botones **Primero**, **Anterior**, **Siguiente** y **Último**, **Reintentar** si la consulta falla, **Actualizar** cuando no hay datos y **Volver al inicio** sin permiso. Con la lista seleccionada, **Enter** o doble clic abren la fila y **Esc** cierra los paneles.

## Conteos

### Ruta y cómo se llega

**Existencias**, pestaña **Conteos**: `/existencias/conteos`. Ficha de un conteo: `/existencias/conteos/:id`.

### Qué muestra

La lista con **Folio**, **Almacén**, **Tipo** (Completo o Cíclico), **Estado** (Abierto, Cerrado, Autorizado, Cancelado), **Abierto por** y **Abierto el**. La ficha muestra quién abrió, cerró y autorizó, y los productos (50 por página).

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Abrir conteo** | Abre el formulario | Para iniciar | Conteos <!-- permiso: inv.conteo.ejecutar --> | «Un producto ya está en otro conteo abierto de este almacén.» <!-- error: inv.conteo.producto_en_otro_conteo --> |
| Folio o **Enter** en la fila | Abre la ficha | Para contar o revisar | Conteos o autorizar ajustes <!-- permiso: inv.ajuste.autorizar --> | Aviso con **Reintentar** |
| **Agregar producto**, **Quitar** (al abrir) | Arman el conteo cíclico | Al abrir | Conteos y consultar catálogo <!-- permiso: cat.producto.consultar --> | «Un conteo cíclico necesita productos o una ubicación.» |
| **Agregar a la captura** | Suma la lectura | Al contar | Conteos | «Escanee o escriba un código.» |
| **Reintentar**, **Descartar** (lectura no agregada) | Vuelven a buscar o quitan la lectura | Si un código no entró | Conteos | — |
| **Reemplazar por** | Confirma su cantidad sobre la de otra persona | Si hay conflicto | Conteos | — |
| **Guardar captura** | Guarda los totales | Al terminar un producto | Conteos | **Reintentar** si no hubo respuesta |
| **Cerrar conteo** | Calcula las diferencias | Al terminar de contar | Conteos | «No se puede cerrar un conteo sin ninguna captura.» <!-- error: inv.conteo.sin_capturas --> |
| **Autorizar diferencias** | Genera el ajuste con las marcadas | Conteo cerrado | Autorizar ajustes <!-- permiso: inv.ajuste.autorizar --> | «Quien contó no puede autorizar las diferencias de su propio conteo.» <!-- error: inv.conteo.autorizacion_del_contador --> |
| **Cancelar conteo** | Anula, con motivo | Abierto o cerrado | Conteos | «Esta acción no es válida en el estado actual del conteo.» <!-- error: inv.conteo.transicion_invalida --> |
| **Volver a conteos** | Regresa a la lista | Siempre | Ninguno | — |

### Campos y filtros

Lista: **Almacén** y **Estado**. Al abrir: **Almacén**, **Tipo de conteo**, **Ubicación** y **Agregar producto al conteo**. Ficha: **Código de barras o código del producto**, **Cantidad contada (opcional)** y **Buscar en el conteo** (código, código de barras o nombre). El **Total a guardar** se puede corregir en la tabla. No se puede cerrar con capturas sin guardar o lecturas pendientes. Al salir con capturas sin guardar se le pregunta.

### Atajos de teclado

**Enter** en el código agrega la lectura; **Esc** cierra los cuadros.

## Ajustes y mermas

### Ruta y cómo se llega

**Existencias**, pestaña **Ajustes y mermas**: `/existencias/ajustes`.

### Qué muestra

**Folio**, **Clase**, **Almacén**, **Estado** (Solicitado, Autorizado, Rechazado), **Líneas**, **Solicitó** y **Solicitado el**. El detalle muestra motivo, observaciones, quién solicitó y autorizó, si nació de un conteo o de un traspaso, y las líneas con **Sentido** y si el **Movimiento** quedó **Registrado**. Un ajuste autorizado por quien lo pidió lleva la etiqueta **Autoautorizado**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Solicitar ajuste** | Abre el formulario y envía | Para corregir existencia | Solicitar ajustes <!-- permiso: inv.ajuste.solicitar --> | «Agregue al menos una línea.» <!-- error: inv.ajuste.sin_lineas --> |
| **Agregar línea**, **Quitar el producto elegido**, **Quitar** | Arman las líneas | Al capturar | Solicitar ajustes | «La cantidad debe ser mayor que cero.» |
| Folio o **Enter** en la fila | Abre el detalle | Para revisar | Solicitar o autorizar | Aviso en el panel |
| **Autorizar** | Aplica el ajuste | Ajuste solicitado | Autorizar ajustes <!-- permiso: inv.ajuste.autorizar --> | «Quien solicitó el ajuste no puede autorizarlo.» <!-- error: inv.ajuste.autoautorizacion_no_permitida --> |
| **Rechazar** | Lo deja sin efecto, con motivo | Ajuste solicitado | Autorizar ajustes | «Para rechazar un ajuste escriba el motivo.» <!-- error: inv.ajuste.motivo_requerido --> |
| **Reintentar con los mismos datos**, **Consultar si ya se registró** | Resuelven un envío sin respuesta | Si no hubo respuesta | Solicitar ajustes | No se duplica |
| **Repetirla**, **Corregir la captura**, **Entendido, capturar**, **Comprobar de nuevo** | Siguen tras comprobar el envío | Según el aviso | Solicitar ajustes | — |
| **Cancelar**, **Cerrar** | Cierran el panel | Al terminar | Ninguno | Si hay captura, se le pregunta |

### Campos y filtros

Lista: **Estado**, **Clase** y **Almacén**. Formulario: **Clase**, **Almacén**, **Motivo**, **Observaciones**, **Producto**, **Sentido**, **Cantidad** y **Costo unitario (opcional)**.

### Atajos de teclado

**Enter** en la cantidad o el costo agrega la línea; **Esc** cierra.

## Traspasos

### Ruta y cómo se llega

**Existencias**, pestaña **Traspasos**: `/existencias/traspasos`.

### Qué muestra

**Folio**, **Origen → destino**, **Estado**, **Productos**, **Solicitó** y **Enviado el**. El detalle muestra, por producto, **Solicitada**, **Enviada**, **Recibida**, **Dañada** y **Diferencia**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Solicitar traspaso** | Abre el formulario y envía | Para mover mercancía | Solicitar traspasos <!-- permiso: inv.traspaso.solicitar --> | «El origen y el destino deben ser distintos.» |
| **Agregar producto**, **Quitar el producto elegido**, **Quitar** | Arman la lista | Al capturar | Solicitar traspasos | «Un producto aparece dos veces en el traspaso.» |
| **Autorizar**, **Rechazar** | Aprueban o rechazan | Solicitado | Autorizar traspasos <!-- permiso: inv.traspaso.autorizar --> | «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> |
| **Enviar**, **Confirmar envío** | Sacan la mercancía | Autorizado | Solicitar traspasos | «La cantidad a enviar es mayor que el disponible en el almacén de origen.» <!-- error: inv.traspaso.cantidad_mayor_disponible --> |
| **Recibir**, **Confirmar recepción** | Registran lo que llega | Enviado o recibido parcial | Recibir traspasos <!-- permiso: inv.traspaso.recibir --> | «Capture al menos una pieza recibida o dañada.» |
| **Reintentar**, **Descartar** (código leído) | Vuelven a buscar o quitan | Si no se sumó | Recibir traspasos | — |
| **Cerrar traspaso** | Termina; con diferencia crea un ajuste | Recibido o recibido parcial | Recibir traspasos | «Con diferencia, escriba el motivo del cierre.» <!-- error: inv.traspaso.motivo_requerido --> |
| **Cancelar**, **Cerrar** | Salen del paso o del panel | Al terminar | Ninguno | Si hay captura, se le pregunta |

### Campos y filtros

Lista: **Estado**, **Origen** y **Destino**. Formulario: **Almacén de origen**, **Almacén de destino**, **Motivo (opcional)**, **Producto** y **Cantidad**. Al recibir: **Código de barras o código**, **Recibida ahora** y **Dañada ahora**.

### Atajos de teclado

**Enter** en el código suma una pieza; **Enter** en una cantidad de recepción regresa al código; **Enter** en la cantidad del formulario agrega el producto.
