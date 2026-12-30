# Anticipos: referencia por pantalla

## Anticipos

### Ruta y cómo se llega

Menú **Ventas**, **Más opciones**, **Anticipos**: `/ventas/anticipos`.

### Qué muestra

![Lista de anticipos](imagenes/01-anticipos-lista.png)

Los anticipos de la sucursal: **Folio**, **Cliente**, **Importe**, **Saldo**, **Estado** (**Vigente**, **Aplicado** o **Devuelto**), **Recibido** y **Acciones**. Si no hay ninguno: «No hay anticipos», «Los anticipos que se reciban en caja aparecen aquí.». Sin permiso: «No tienes permiso para los anticipos».

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Recibir anticipo** | Abre la captura del anticipo | El cliente deja dinero por adelantado | Necesita los dos: Recibir, aplicar y solicitar la devolución de anticipos <!-- permiso: ven.anticipo.recibir --> y Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «Hay un anticipo sin confirmar. No recibas otro hasta saber si ese quedó registrado.» |
| **Ver** | Abre el detalle del anticipo | Para revisarlo o devolverlo | Recibir, aplicar y solicitar la devolución de anticipos <!-- permiso: ven.anticipo.recibir --> | Aparece el motivo en el cuadro |
| **Ver 50 filas** | Cambia entre 50 renglones y los que caben | A su gusto | El de la pantalla | No falla |
| **Primero**, **Anterior**, **Siguiente** | Cambian de página | Cuando hay muchos | El de la pantalla | Aparece el motivo y **Reintentar** |

### Campos y filtros

- **Folio**: folio del anticipo.
- **Solo con saldo**: deja fuera los que ya no tienen saldo.

### Recibir anticipo

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Elegir cliente** | Busque y elija al cliente | Siempre | El de recibir | «Un anticipo es de un cliente identificado, no del público en general.» <!-- error: ven.anticipo.cliente_no_identificado --> |
| **Importe del anticipo** | Cantidad que deja el cliente | Siempre | El de recibir | «Escribe un importe mayor que cero, con punto decimal.» |
| **Observaciones** | Nota libre | Opcional | El de recibir | No falla |
| **Continuar al cobro** | Pasa al cobro; se apaga mientras falte cliente o importe | Al terminar | El de recibir | No falla |
| **Cancelar** | Cierra sin recibir | Para desistir | Ninguno | No falla |

El cuadro **Cobrar el anticipo** muestra **Anticipo de** y el nombre del cliente, una casilla por forma de pago con **Poner lo que falta**, el folio de aprobación cuando se pide, y **Cancelar** o el botón de cobro. Ya registrado, ofrece **Imprimir comprobante** y **Listo**.

### Detalle de un anticipo

Se abre como **Anticipo** y su folio. Muestra **Cliente**, **Importe**, **Aplicado**, **Devuelto**, **Saldo** y la lista de movimientos (**Aplicación**, **Aplicación revertida** o **Devolución**) con fecha e importe.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cómo se devuelve**: **En dinero** / **A saldo a favor** | Elige la forma de devolver | Si el anticipo tiene saldo. **En dinero** solo aparece con el permiso de caja | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> para **En dinero** | «No se puede devolver en dinero más de lo que se pagó en caja por este anticipo.» |
| **Importe a devolver** | Cuánto regresa | Siempre | Recibir, aplicar y solicitar la devolución de anticipos <!-- permiso: ven.anticipo.recibir --> | «El anticipo no tiene tanto saldo.» <!-- error: ven.anticipo.saldo_insuficiente --> |
| **Motivo de la devolución** | Elige el motivo | Siempre | El de pedir la devolución | «Todavía no hay motivos configurados para esto. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.» |
| **Observaciones** | Nota libre | Opcional | El de pedir la devolución | No falla |
| **Referencia del reembolso** | Folio de la devolución con tarjeta o transferencia | Cuando la forma de pago lo pide | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «Escribe la referencia del reembolso.» |
| **Devolver** | Envía la devolución y pide autorización; apagado mientras falten datos | Al final | Autoriza: Autorizar la devolución de un anticipo <!-- permiso: ven.anticipo.autorizar --> | Ver el [capítulo](README.md#si-algo-sale-mal) |
| **Imprimir comprobante de reembolso** | Imprime el comprobante del dinero devuelto | Justo después de devolver en dinero | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | Aparece el motivo y **Reintentar** |
| **Reimprimir comprobante** | Reimprime el comprobante del anticipo, como copia | Cuando el cliente lo pide | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | «No hay comprobante disponible para este anticipo. El anticipo sigue registrado.» |
| **Reimprimir comprobante de reembolso** | Reimprime el de una devolución anterior en dinero | Cuando ya hubo reembolso | El de caja | Aparece el motivo y **Reintentar** |
| **Cerrar** | Cierra el cuadro | Al terminar | Ninguno | Si hay una captura sin registrar, se pregunta antes de descartarla |

## Aplicar anticipo

### Ruta y cómo se llega

Se abre desde **Venta** (`/venta`) con **con anticipo**, o desde **Pendientes de cobro** (`/caja/pendientes`) al cobrar. El título es **Anticipos para** y el folio.

### Qué muestra

**Documento**, **Por cobrar** y, si hay saldo, el anticipo y el importe. Si no: «El cliente no tiene anticipos con saldo.».

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **con anticipo** | Registra la venta como pendiente y abre este cuadro | Venta con cliente elegido | Necesita los dos: Recibir, aplicar y solicitar la devolución de anticipos <!-- permiso: ven.anticipo.recibir --> y Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | Se muestra el motivo en la venta |
| **Anticipo** | Lista los anticipos con saldo que se pueden aplicar | Siempre | Recibir, aplicar y solicitar la devolución de anticipos <!-- permiso: ven.anticipo.recibir --> | Aparece el motivo en el cuadro |
| **Importe a aplicar** | Cuánto se abona a la venta | Siempre | El de aplicar | «No puede ser mayor que lo que falta por cobrar.» o «El anticipo no tiene tanto saldo.» |
| **Aplicar anticipo** | Aplica el importe | Con anticipo e importe válidos | El de aplicar | «El importe es mayor que lo que falta por cobrar.» <!-- error: ven.documento.pago_excede_saldo --> |
| **Cobrar** con el importe | Pasa al cobro de lo que falta | Cuando queda saldo | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | No falla |
| **Dejar pendiente de cobro** / **Listo** | Cierra; lo que falte queda en pendientes | Al terminar | Ninguno adicional | No falla |

### Atajos de teclado

**Enter** aplica el anticipo cuando el importe es válido y **Esc** cierra sin aplicar. En la venta, **F9** abre el cobro normal.
