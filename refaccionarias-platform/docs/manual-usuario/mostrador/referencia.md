# Referencia de venta de mostrador y documentos

## Venta de mostrador

### Ruta y cómo se llega

Menú **Venta**: `/venta`.

### Qué muestra

A la izquierda la búsqueda y los resultados; a la derecha el **Ticket**, con el cliente, las líneas, los totales y los botones. En pantallas angostas el ticket se abre con **Ver ticket ▴** y se cierra con **✕**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Buscar producto** (**F2**) | Busca por código o nombre. | Para agregar. | Vender <!-- permiso: ven.venta.crear --> | «Revisa el código o busca por una parte del nombre.» |
| **Agregar** | Agrega el resultado. | Al elegir. | Vender <!-- permiso: ven.venta.crear --> | — |
| **Reintentar**, **Descartar** | Vuelve a buscar o quita una lectura. | Con un código sin resultado o con error. | Vender <!-- permiso: ven.venta.crear --> | «No hay resultados para este código. No se agregó nada.» |
| **Buscar otra cosa** | Limpia la búsqueda. | Sin resultados. | Vender <!-- permiso: ven.venta.crear --> | — |
| **Dar de alta** (**Alt+A**) | Abre el alta de la pieza. | Sin resultados. | Alta de mostrador <!-- permiso: cat.producto.alta_urgente --> | Vea [alta urgente](06-alta-urgente.md). |
| **En espera** (**F8**) | Deja la venta en espera. | Para atender a otro. | Vender <!-- permiso: ven.venta.crear --> | Vea [en espera](07-en-espera.md). |
| **Ventas en espera** (**Alt+E**) | Abre la lista para recuperar. | Con ticket vacío. | Vender <!-- permiso: ven.venta.crear --> | «Ya hay una venta en curso. Cóbrala, déjala en espera o cancélala antes de recuperar otra.» |
| Cliente (**F3**) | Elige el cliente. | Antes de cerrar. | Vender <!-- permiso: ven.venta.crear --> | «No hay clientes con ese dato» |
| **−** y **+** | Cambian la cantidad de una línea. | Al ajustar. | Vender <!-- permiso: ven.venta.crear --> | «La cantidad debe ser mayor que cero.» |
| **Descuento** (**Alt+D**) | Ajusta descuento o precio. | Con autorización. | **Dar un descuento a mano, hasta el límite del rol** <!-- permiso: ven.descuento.manual --> o **Cambiar un precio a mano, hasta el límite del rol** <!-- permiso: ven.precio.modificar --> | Vea [descuentos](04-descuentos.md). |
| **Quitar**, **Deshacer** | Elimina una línea o la regresa. | Al corregir. | Vender <!-- permiso: ven.venta.crear --> | — |
| **Cobrar** (**F9**) | Abre el cobro. | Con turno abierto. | Cobro <!-- permiso: pos.cobro.registrar --> | «No tienes un turno abierto. Ábrelo en Caja para poder cobrar.» |
| **con anticipo** | Usa un anticipo del cliente. | Con cliente con anticipo. | Vender y **Recibir, aplicar y solicitar la devolución de anticipos** <!-- permiso: ven.anticipo.recibir --> | — |
| **a crédito** (**Alt+C**) | Vende a la cuenta del cliente. | Con cliente con crédito. | Vender <!-- permiso: ven.venta.crear --> | «Este cliente no tiene crédito asignado.» |
| **pendiente** | Confirma y deja por cobrar. | Cuando cobra otra persona. | Vender <!-- permiso: ven.venta.crear --> | El aviso de error del ticket. |
| **cotización** (**Alt+G**) | Guarda como cotización. | Si el cliente solo quiere precios. | Cotizar <!-- permiso: ven.cotizacion.crear --> | Vea el capítulo de cotizaciones. |
| **Consultar precio** (**F4**) | Consulta sin agregar. | A cualquier momento. | Vender o cotizar <!-- permiso: ven.venta.crear --> | «No hay resultados para ese dato.» |
| **Cancelar** | Borra el ticket, con confirmación. | Si no se venderá. | Vender <!-- permiso: ven.venta.crear --> | — |
| **Imprimir comprobante** o **Reimprimir comprobante** | Imprime la última venta. | Al terminar. | Cobro <!-- permiso: pos.cobro.registrar --> | «No se pudo imprimir. La venta ya está registrada: reintenta o reimprime desde Ventas.» |
| **Ir a Caja**, **Revisar de nuevo** | Abre caja o vuelve a comprobar el turno. | Con aviso de turno. | Cobro <!-- permiso: pos.cobro.registrar --> | — |
| **Comprobar de nuevo** | Revisa si ya se puede guardar el diario de cobros. | Si el navegador no tiene espacio. | Cobro <!-- permiso: pos.cobro.registrar --> | «Este navegador no puede guardar el diario de cobros: no se puede cobrar hasta que haya espacio. Libera espacio de almacenamiento.» |
| **Reintentar con los mismos datos**, **Consultar si ya se registró** | Resuelven un envío sin respuesta. | Si se perdió la conexión al cobrar. | Cobro <!-- permiso: pos.cobro.registrar --> | Repita la consulta; no vuelva a capturar. |
| **Descargar PDF** | Baja la cotización guardada. | Después de guardarla. | Cotizar <!-- permiso: ven.cotizacion.crear --> | El aviso de error del ticket. |

En las filas, «Vender» es **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**; «Cotizar», **Crear, corregir y cerrar cotizaciones; calcular precios para cotizar**; «Cobro», **Cobrar documentos, registrar reembolsos y reimprimir comprobantes**.

### Campos y filtros

**Buscar producto** (no obligatorio), la cantidad de cada línea (mayor que cero, con punto decimal) y **Unidad del cliente** (obligatoria si el cliente la exige).

### Atajos de teclado

**F2** buscar, **F3** cliente, **F4** consultar precio, **F8** en espera, **F9** cobrar, **Alt+A** dar de alta, **Alt+C** a crédito, **Alt+D** descuento de la última línea, **Alt+E** ventas en espera, **Alt+G** guardar cotización, **↑** y **↓** marcar un resultado, **Enter** agregar.

## Documentos de venta

### Ruta y cómo se llega

Menú **Ventas**, pestaña **Documentos**: `/ventas/documentos`.

### Qué muestra

Las ventas con **Folio**, **Cliente**, **Vendedor**, **Total** y estado (con **Pendiente de cobro** si tiene saldo), y los indicadores de ventas si tiene permiso de reportes.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver** | Abre el documento. | Para revisarlo. | Vender <!-- permiso: ven.venta.crear --> o reportes <!-- permiso: rep.ventas.consultar --> | **Reintentar** |
| **Reimprimir comprobante** | Muestra el comprobante para imprimir. | A petición del cliente. | Cobro <!-- permiso: pos.cobro.registrar --> | «No se pudo imprimir. La venta ya está registrada: reintenta o reimprime desde Ventas.» |
| **Devolver**, **Cancelar la venta** | Inician la corrección. | En documentos confirmados. | **Registrar devoluciones de venta** <!-- permiso: ven.devolucion.registrar --> o **Solicitar la cancelación de una venta** <!-- permiso: ven.venta.cancelar --> | Vea su capítulo. |
| **Reintentar**, **Actualizar**, **Volver al inicio** | Releen o salen. | Ante un error o lista vacía. | Vender <!-- permiso: ven.venta.crear --> | — |

### Campos y filtros

**Folio**, **Estado**, **Desde**, **Hasta**, periodos y **Solo pendientes de cobro**. Ninguno es obligatorio.

### Atajos de teclado

En la tabla: flechas, **Inicio**, **Fin**, **RePág**, **AvPág** y **Enter**.

## Ventas en espera

### Ruta y cómo se llega

Menú **Ventas**, pestaña **En espera**: `/ventas/en-espera`.

### Qué muestra

**Etiqueta**, **Cliente**, **Líneas**, **Dejada por**, **Desde** y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Recuperar** | Abre la venta en **Venta**. | Para continuarla. | Vender <!-- permiso: ven.venta.crear --> | «Otra terminal ya recuperó esa venta en espera.» |

### Campos y filtros

No tiene.

### Atajos de teclado

En la tabla: flechas y **Enter**.

## Reglas de descuento

### Ruta y cómo se llega

Menú **Ventas**, pestaña **Reglas de descuento**: `/ventas/reglas`.

### Qué muestra

**Nombre**, **Tipo**, **Porcentaje**, **Cantidad mínima**, **Vigencia**, **Estado** y **Acciones**, con el filtro **Tipo de regla**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva regla** | Abre una regla vacía. | Para crear. | **Administrar listas de precios y precios** <!-- permiso: cat.precio.administrar --> | «No tienes permiso para administrar las reglas de descuento» |
| **Editar** | Cambia una regla. | Para ajustar. | Igual <!-- permiso: cat.precio.administrar --> | El aviso del formulario. |
| **Guardar**, **Cancelar** | Guarda o cierra. | En el formulario. | Igual <!-- permiso: cat.precio.administrar --> | «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |

### Campos y filtros

Los del formulario de la [tarea 9](09-reglas.md); todos obligatorios salvo **Vigente hasta**.

### Atajos de teclado

**Esc** cierra el formulario.
