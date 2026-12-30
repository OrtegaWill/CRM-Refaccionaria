# Referencia por pantalla: Crédito

Las listas tienen la opción **Ver 50 filas** y, abajo, **Primero**, **Anterior**, **Siguiente** y **Último**. Si no se puede leer la lista, aparece el aviso con **Reintentar**. Sin permiso se muestra el aviso correspondiente y **Volver al inicio**. La sección se abre desde **Crédito** en el menú o con **Ctrl K** (**Comandos**).

## Por cobrar

### Ruta y cómo se llega

Crédito, pestaña **Por cobrar**: `/credito/por-cobrar`.

### Qué muestra

Los documentos por cobrar, con **Folio**, **Origen** (dice «Saldo inicial» si vino del sistema anterior), **Fecha**, **Vence**, **Importe**, **Saldo**, **Vencido hace** y **Estado** (**Abierto**, **Vencido**, **Saldado** o **Cancelado**). Según sus permisos, arriba se ven indicadores: **Por cobrar**, **Vencido**, **Por pagar en 7 días** y **Abonos del mes**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cliente** | Muestra solo los documentos de ese cliente, o **Todos los clientes** | Buscar lo de alguien | Administrar líneas de crédito <!-- permiso: fin.credito.administrar --> o Registrar abonos <!-- permiso: fin.abono.registrar --> | «Elija primero al cliente: con su permiso solo se consulta lo de un cliente a la vez.» |
| **Estado** | Filtra por estado | Ver solo abiertos, saldados o cancelados | El mismo | Aviso con **Reintentar** |
| **Vencimiento** | **Todos** o **Vencidos** | Cobranza de atrasados | El mismo | Aviso con **Reintentar** |

### Campos y filtros

Cliente (obligatorio si solo tiene el permiso de abonos), Estado y Vencimiento.

### Atajos de teclado

**Ctrl K** abre **Comandos**.

## Crédito de clientes

### Ruta y cómo se llega

Crédito, pestaña **Crédito de clientes**: `/credito/clientes`.

### Qué muestra

Al elegir cliente: **Crédito activo** o **Crédito cancelado**, las marcas **Bloqueado por documentos vencidos** y **Saldo mayor que el límite**, y los datos **Cliente**, **Límite**, **Plazo**, **Saldo**, **Disponible**, **Vencido** (importe, cuántos documentos y el más antiguo) y **Actualizado**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cliente** | Busque y elija al cliente | Siempre | Administrar líneas de crédito <!-- permiso: fin.credito.administrar --> | Aviso con **Reintentar** |
| **Asignar crédito** | Abre el formulario | Cliente sin crédito | El mismo | Vea [Dar crédito](01-dar-credito.md#si-algo-sale-mal) |
| **Cambiar el crédito** / **Reactivar o cambiar el crédito** | Abre el formulario con lo vigente | Cliente con crédito | El mismo | Igual |
| **Guardar cambios** | Guarda | Al terminar | El mismo | Igual |
| **Cancelar** | Cierra sin guardar (pregunta si hay cambios) | Para desistir | El mismo | — |

### Campos y filtros

**Límite de crédito** y **Plazo en días naturales** (obligatorios). **Estado del crédito** (**Activa** o **Cancelada**), solo al cambiar. **Motivo del cambio de estado**, obligatorio para cancelar.

### Atajos de teclado

**Esc** cierra el panel.

## Estado de cuenta

### Ruta y cómo se llega

Crédito, pestaña **Estado de cuenta**: `/credito/estado-cuenta`.

### Qué muestra

Resumen del cliente, tabla de movimientos (**Fecha**, **Movimiento**, **Documento**, **Referencia**, **Cargo**, **Abono**, **Saldo**) y de **Documentos abiertos** (**Folio**, **Fecha**, **Vence**, **Importe**, **Saldo**, **Vencido hace**). Los movimientos pueden ser **Venta a crédito**, **Abono**, **Devolución**, **Cancelación**, **Reversa de abono**, **Saldo a favor** o **Saldo inicial**. Si no debe nada dice «No debe nada.»; sin movimientos, «No hay movimientos en ese periodo.»

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Consultar** | Trae el estado de cuenta | Con cliente elegido | Administrar líneas de crédito <!-- permiso: fin.credito.administrar --> o Registrar abonos <!-- permiso: fin.abono.registrar --> | Aviso con **Reintentar** |
| **Imprimir** | Imprime lo consultado | Para entregarlo | El mismo | «No se pudo imprimir. El estado de cuenta sigue aquí: vuelva a intentarlo.» |

### Campos y filtros

**Cliente** (obligatorio), **Desde** y **Hasta** (opcionales, AAAA-MM-DD).

### Atajos de teclado

**Ctrl K** abre **Comandos**.

## Abonos

### Ruta y cómo se llega

Crédito, pestaña **Abonos**: `/credito/abonos`.

### Qué muestra

Los abonos con **Folio**, **Cliente**, **Fecha**, **Importe**, **Registró**, **Estado** (**Vigente** o **Revertido**) y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Registrar abono** | Abre el formulario | Cuando el cliente paga | Registrar abonos <!-- permiso: fin.abono.registrar --> y Cobrar <!-- permiso: pos.cobro.registrar --> | Vea [Abonos](03-registrar-y-revertir-abonos.md#si-algo-sale-mal) |
| **Cobrar abono** | Abre el cobro en caja | Con el formulario lleno | Los mismos | Igual |
| **Poner lo que falta** | Completa el importe de una forma de pago | Al cobrar | Los mismos | — |
| **Imprimir comprobante** / **Imprimir** | Imprime el comprobante | Al terminar | Los mismos | «No se pudo imprimir el comprobante. El abono ya está registrado: vuelva a intentarlo.» |
| **Reimprimir** | Imprime una copia (si la caja está activada) | Se perdió el comprobante | Los mismos | Aviso en la pantalla |
| **Revertir** / **Revertir abono** | Revierte el abono completo | Capturado por error | Los mismos, más Autorizar la reversa <!-- permiso: fin.abono.autorizar_reversa --> para autorizar | Vea [Abonos](03-registrar-y-revertir-abonos.md#si-algo-sale-mal) |
| **Consultar si la reversa quedó registrada** | Pregunta por una reversa sin respuesta | Tras un corte | Los mismos | «Sigue sin saberse si la reversa quedó registrada. No la repitas: consúltala de nuevo en un momento.» |
| **Consultar si quedó registrado** / **Consultar si ya se registró** | Pregunta por un abono sin respuesta | Tras un corte | Los mismos | Sigue el aviso |
| **Reintentar con los mismos datos** | Vuelve a enviar lo mismo | Tras un corte | Los mismos | Sigue el aviso |

### Campos y filtros

Filtro **Cliente** en la lista. En el formulario: **Cliente**, **Importe del abono**, **A qué documentos se aplica**, **Aplicar** (al elegir documentos), sobrante y **Observaciones (opcional)**.

### Atajos de teclado

En el cobro, **Enter** cobra en efectivo exacto si no escribió importes. **Esc** cierra el panel.

## Saldos a favor

### Ruta y cómo se llega

Crédito, pestaña **Saldos a favor**: `/credito/saldos-favor`.

### Qué muestra

Del cliente elegido: **Origen** (devolución de una venta, sobrante de un abono, cancelación de una venta a crédito o saldo inicial), **Desde**, **Importe**, **Aplicado**, **Saldo**, **Estado** (**Vigente** o **Agotado**) y el total.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cliente** | Elige de quién ver | Siempre | Registrar abonos <!-- permiso: fin.abono.registrar --> | «Elija al cliente para ver sus saldos a favor.» |
| **Con saldo** / **Todos** | Oculta o muestra los agotados | Revisar historial | El mismo | Aviso con **Reintentar** |

### Campos y filtros

**Cliente** (obligatorio) y **Qué ver**. Se aplican desde **Caja**, **Pendientes de cobro**.

### Atajos de teclado

**Ctrl K** abre **Comandos**.

## Saldos iniciales

### Ruta y cómo se llega

Crédito, pestaña **Saldos iniciales**: `/credito/saldos-iniciales`.

### Qué muestra

La plantilla, el formulario de carga y la lista **Cargas de saldos iniciales** (**Cargada**, **Archivo**, **Corte**, **Estado**: **Simulada**, **Aplicada**, **Fallida** o **Revertida**; **Por cobrar**, **A favor**, **Cargó**). En el detalle, las advertencias pueden ser **Sin línea de crédito**, **Excede su límite**, **Con saldo vencido**, **Cliente inactivo o bloqueado** o **Ya tiene movimientos en este sistema**; no impiden aplicar.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Descargar plantilla** | Baja el archivo en blanco | Al empezar | Cargar saldos iniciales | Aviso con el mensaje |
| **Simular** | Revisa el archivo sin escribir | Antes de aplicar | El mismo | Vea [Saldos iniciales](06-cargar-saldos-iniciales.md#si-algo-sale-mal) |
| **Aplicar** | Carga los saldos | Tras simular sin errores | El mismo | Igual |
| **Reintentar** | Repite el envío sin respuesta | Tras un corte | El mismo | Sigue el aviso |
| Doble clic o **Enter** en una carga | Abre su detalle | Revisar | El mismo | Aviso con **Reintentar** |
| **Anterior** / **Siguiente** | Cambia de página en el detalle | Cargas largas | El mismo | Igual |
| **Revertir la carga** / **Revertir** | Revierte todo o una partida | Se cargó mal | El mismo, más la autorización de reversa | «Ya se aplicó algo sobre estos saldos. Primero revierte esos abonos o aplicaciones.» |
| **Cerrar** / **Cancelar** | Cierra o desiste | Al terminar | El mismo | — |

### Campos y filtros

**Fecha de corte** (obligatoria), **Archivo de la plantilla (.csv)** (obligatorio), totales de control (los dos primeros obligatorios), **Motivo de la reversa**. Filtros: **Estado de la carga**, **Desde**, **Hasta**.

### Atajos de teclado

**Esc** cierra el panel.
