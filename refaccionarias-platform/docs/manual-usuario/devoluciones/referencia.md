# Cancelaciones y devoluciones: referencia por pantalla

## Devoluciones

### Ruta y cómo se llega

Menú **Ventas**, pestaña **Devoluciones**: `/ventas/devoluciones`.

### Qué muestra

![Lista de devoluciones registradas](imagenes/01-devoluciones-lista.png)

Las devoluciones registradas en su sucursal, solo para consulta: **Folio**, **Documento**, **Importe**, **Resolución** (**Reembolso en caja** o **Saldo a favor**), **Estado** (siempre **Registrada**), **Fecha** y **Acciones**. Una devolución no se registra aquí: se registra desde la venta.

Si todavía no hay ninguna verá «No hay devoluciones con esos filtros» y «Las devoluciones que se registren desde un documento aparecen aquí.». Sin permiso verá «No tienes permiso para consultar las devoluciones» y el botón **Volver al inicio**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver** (también **Enter** o doble clic en el renglón) | Abre el detalle de la devolución | Para revisarla | Registrar devoluciones de venta <!-- permiso: ven.devolucion.registrar --> o Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> | Aparece el motivo y **Reintentar** |
| **Ver 50 filas** | Cambia entre 50 renglones con desplazamiento y los que caben en la pantalla | A su gusto | El mismo de la pantalla | No falla |
| **Primero**, **Anterior**, **Siguiente** | Cambian de página | Cuando hay muchas devoluciones | El mismo de la pantalla | Aparece el motivo y **Reintentar** |

### Campos y filtros

- **Folio**: folio de la devolución.
- **Desde (AAAA-MM-DD)** y **Hasta (AAAA-MM-DD)**: periodo. Deben ser fechas reales, en orden y sin pasar del día de hoy; el error aparece junto al campo y no se consulta hasta corregirlo.

### Detalle de una devolución

Se abre como **Devolución** y su folio. Muestra **Registrada**, y **Devuelta por completo** cuando ya regresó todo lo vendido; **Folio**, **Documento**, **Fecha**, **Registrada por**, **Importe devuelto**, **Resolución**, **Reembolsado en caja** y **Saldo a favor generado** cuando los hay; el desglose (**Absorbido por saldo pendiente**, **Absorbido por crédito**, **A pagos de caja**, **A saldo a favor aplicado**, **A anticipos**); las **Líneas devueltas** (**Línea**, **Cantidad**, **Importe**, **Destino**) y las autorizaciones, o «Sin autorizaciones.».

### Atajos de teclado

**Enter** abre el renglón elegido y **Esc** cierra el panel.

## Documento de venta: cancelar y devolver

### Ruta y cómo se llega

Menú **Ventas**, pestaña **Documentos**: `/ventas/documentos`. Oprima **Ver** en la venta. Aquí se explican solo los botones de corrección y de reembolso; la lista se explica en el capítulo de ventas.

### Qué muestra

El panel **Documento** con su folio: estado (**Confirmado** o **Cancelado**), **Falta cobrar** si hay saldo, cliente, vendedor, fecha, líneas e importes, y los botones de abajo.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cancelar la venta** | Abre la cancelación | Venta confirmada y sin devoluciones | Solicitar la cancelación de una venta <!-- permiso: ven.venta.cancelar --> | Ver los mensajes del [capítulo](README.md#si-algo-sale-mal) |
| **Devolver** | Abre la devolución | Venta confirmada con algo por devolver | Registrar devoluciones de venta <!-- permiso: ven.devolucion.registrar --> | Ver los mensajes del [capítulo](README.md#si-algo-sale-mal) |
| **Reimprimir comprobante** | Vuelve a imprimir el comprobante de la venta, como copia | Cuando el cliente lo pide | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | Aparece el motivo y **Reintentar** |
| **Ver el reembolso anterior** | Comprueba un reembolso que quedó sin respuesta; desde ahí puede usar **Consultar si ya se registró**, **Imprimir comprobante de reembolso** y **Volver** | Venta cancelada o devuelta por completo con un reembolso pendiente de comprobar | El de la operación | «No se pudo comprobar la operación anterior: solo se puede consultar.» |
| **Ver comprobante de reembolso** | Abre el comprobante de un reembolso ya confirmado | Si cerró sin imprimirlo, mientras no salga del sistema ni recargue la página | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | Aparece el motivo y **Reintentar** |

### Formulario de cancelación

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Motivo de la cancelación** | Elige el motivo | Siempre | Solicitar la cancelación de una venta <!-- permiso: ven.venta.cancelar --> | «Elige el motivo.» |
| **Referencia del reembolso** | Folio o referencia de la devolución a la tarjeta o transferencia | Cuando la forma de pago la pide | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «Escribe la referencia del reembolso.» |
| **Observaciones (opcional)** | Nota libre | A su criterio | El de cancelar | No falla |
| **Cancelar la venta** | Envía la cancelación y pide la autorización | Al final | Autoriza: Autorizar la cancelación de una venta <!-- permiso: ven.cancelacion.autorizar --> | Ver los mensajes del [capítulo](README.md#si-algo-sale-mal) |
| **Reintentar** | Vuelve a leer los pagos de la venta | Si no se pudieron leer | El de cancelar | «No se pudieron leer los pagos; sin ellos no se puede cancelar.» |
| **Imprimir comprobante de reembolso** | Imprime el comprobante del dinero devuelto | Después de un reembolso | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «No se pudo imprimir. El reembolso ya está registrado: reintenta o reimprime desde Ventas.» |
| **Listo** | Cierra el resultado | Al terminar | Ninguno adicional | No falla |

El botón **Cancelar la venta** queda apagado mientras se leen los pagos, mientras hay un envío sin resolver o si no hay motivos dados de alta. En ese último caso verá «Todavía no hay motivos configurados para esto. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.».

### Formulario de devolución

La tabla de líneas tiene las columnas **Producto y destino de la pieza**, **Vendida**, **Ya devuelta**, **Queda**, **Devolver** y **Se devuelve**.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Devolver** (cantidad por línea) | Cantidad que regresa, con punto decimal | En cada producto que regresa | Registrar devoluciones de venta <!-- permiso: ven.devolucion.registrar --> | «No queda nada por devolver de esta línea.», «Solo queda … por devolver.» o «Escribe la cantidad con punto decimal (hasta cuatro decimales).» |
| **Destino** | **Regresa a la venta**, **No vendible** o **No reingresa** | En cada línea que devuelve | El de devolver | «Elige el destino de la pieza.» |
| **Almacén de regreso** | Almacén al que entra la pieza | Solo si el sistema lo pide | El de devolver | «No hay un almacén activo para ese destino. Avisa al administrador.» |
| **Reembolso** / **Saldo a favor** | Qué se hace con el dinero | Siempre | El de devolver | «Para dejar saldo a favor hace falta un cliente identificado, no el público en general.» <!-- error: ven.devolucion.cliente_no_identificado --> |
| **Referencia del reembolso** | Folio o referencia de la devolución | Cuando la forma de pago la pide | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «Escribe la referencia del reembolso.» |
| **Motivo de la devolución** | Elige el motivo | Siempre | El de devolver | «Elige el motivo.» |
| **Observaciones (opcional)** | Nota libre | A su criterio | El de devolver | No falla |
| **Devolver solo lo que queda** | Cambia la cantidad por la que todavía se puede devolver | Si otra caja devolvió una parte | El de devolver | Ver el aviso **Otra caja ya devolvió parte de esta venta** |
| **Reintentar** | Vuelve a leer los almacenes o los pagos | Si no se pudieron leer | El de devolver | «No se pudieron leer los pagos; sin ellos no se puede reembolsar.» |
| **Registrar la devolución** | Envía la devolución y pide la autorización | Al final | Autoriza: Autorizar una devolución de venta <!-- permiso: ven.devolucion.autorizar --> | Ver los mensajes del [capítulo](README.md#si-algo-sale-mal) |
| **Imprimir comprobante de reembolso** | Imprime el comprobante del dinero devuelto | Después de un reembolso | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «No se pudo imprimir. El reembolso ya está registrado: reintenta o reimprime desde Ventas.» |
| **Listo** | Cierra el resultado | Al terminar | Ninguno adicional | No falla |

Si el reembolso no alcanza con lo que se puede reembolsar de los pagos, verá «Lo reembolsable de los pagos no alcanza» y el importe que falta: elija **Saldo a favor** o avise a un supervisor. El botón **Registrar la devolución** queda apagado mientras se calcula o mientras falten datos.

### Autorización

El cuadro **Se necesita autorización** muestra la **Acción**, el **Valor solicitado** y **Tu límite**.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Autorizar** | Aprueba en esta computadora con el acceso y la contraseña de otra persona | La persona que autoriza está presente | Autorizar la cancelación de una venta <!-- permiso: ven.cancelacion.autorizar --> o Autorizar una devolución de venta <!-- permiso: ven.devolucion.autorizar --> | «Escribe el acceso del autorizador.», «Escribe la contraseña del autorizador.» o «Escribe el motivo de la autorización.» |
| **Esperar a otra persona** | Deja la solicitud en su bandeja (**Administración**, **Autorizaciones**, `/administracion/autorizaciones`); cuando la apruebe, vuelva a guardar con los mismos datos | No hay quien autorice en el mostrador | El de la operación | No falla |
| **Cancelar** | Cierra sin enviar | Para corregir | Ninguno | No falla |

### Atajos de teclado

**Esc** cierra el panel. Si hay una captura a medias, se pregunta «Hay una captura sin guardar. Si sales ahora se pierde. ¿Salir y descartarla?».
