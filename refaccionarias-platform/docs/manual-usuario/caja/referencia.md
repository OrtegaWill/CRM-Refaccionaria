# Referencia de caja

## Mi turno

### Ruta y cómo se llega

Menú **Caja**, pestaña **Mi turno**: `/caja/turno`.

### Qué muestra

Sin turno, el formulario para abrirlo. Con turno: **Turno abierto** (o **Turno de un día anterior**), la caja, **Abierto**, **Fondo inicial**, los indicadores **Cobros del turno**, **Pendientes de cobro que dejaste**, **Entradas** y **Salidas y retiros**, y la tabla **Movimientos de caja** con **Tipo**, **Motivo**, **Monto** y **Hora**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Abrir turno** | Abre el turno. | Al empezar. | Abrir turno <!-- permiso: pos.turno.abrir --> | «Esa caja ya tiene un turno abierto.» <!-- error: BR-POS-005 --> |
| **Registrar movimiento** | Entrada, salida o retiro. | Al mover efectivo. | Movimientos <!-- permiso: pos.movimiento.registrar --> | Vea [movimientos](03-movimientos.md). |
| **Arqueo** | Conteo sin cerrar. | En cualquier momento. | Corte <!-- permiso: pos.corte.realizar --> | «Ese arqueo ya se registró.» <!-- error: pos.arqueo.ya_registrado --> |
| **Cerrar turno (corte)** | Abre el corte. | Al terminar. | Corte <!-- permiso: pos.corte.realizar --> | Vea [corte](04-arqueo-y-corte.md). |
| **Pendientes de cobro** | Va a la lista. | Para cobrar. | Cobro <!-- permiso: pos.cobro.registrar --> | — |
| **Reintentar**, **Volver al inicio** | Releen o salen. | Ante un error o sin permiso. | Ninguno | «No tienes permiso para abrir ni cerrar un turno» |

«Abrir turno» es **Abrir un turno de caja y ver las cajas de la sucursal**; «Movimientos», **Registrar entradas, salidas y retiros de caja**; «Corte», **Hacer arqueos y el corte del turno**; «Cobro», **Cobrar documentos, registrar reembolsos y reimprimir comprobantes**.

### Campos y filtros

**Caja** y **Fondo inicial**, obligatorios.

### Atajos de teclado

**Enter** abre el turno desde el formulario.

## Pendientes de cobro

### Ruta y cómo se llega

Menú **Caja**, pestaña **Pendientes de cobro**: `/caja/pendientes`.

### Qué muestra

**Folio**, **Cliente**, **Dejó**, **Total**, **Por cobrar**, **Desde** y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cobrar** | Abre el cobro. | Para cobrar. | Cobro <!-- permiso: pos.cobro.registrar --> | «Ese documento ya lo cobró otra caja» |
| **Saldo a favor** | Aplica saldo del cliente. | Si tiene saldo. | **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera** <!-- permiso: ven.venta.crear --> | «No se pudo leer el saldo a favor del cliente: no se puede aplicar sin verlo.» |
| **Poner lo que falta** | Completa un importe. | En el cobro. | Cobro <!-- permiso: pos.cobro.registrar --> | — |
| **Cancelar** o **Cerrar** | Sale del cobro. | Para no cobrar. | Cobro <!-- permiso: pos.cobro.registrar --> | — |
| **Imprimir comprobante** | Imprime el comprobante. | Tras cobrar. | Cobro <!-- permiso: pos.cobro.registrar --> | «No se pudo imprimir. La venta ya está registrada: reintenta o reimprime desde Ventas.» |
| **Comprobar de nuevo** | Revisa el espacio del navegador. | Si no puede guardar el diario. | Cobro <!-- permiso: pos.cobro.registrar --> | Libere espacio. |

### Campos y filtros

**Folio o cliente** filtra. En el cobro, el importe de cada forma de pago y el folio de aprobación cuando la forma lo pide.

### Atajos de teclado

**Enter** cobra; **Esc** cierra. En la tabla: flechas y **Enter**.

## Turnos

### Ruta y cómo se llega

Menú **Caja**, pestaña **Turnos**: `/caja/turnos`.

### Qué muestra

**Caja**, **Cajero**, **Abierto**, **Cerrado**, **Fondo**, **Reaperturas**, **Estado** y **Acciones**. Sin permiso de diferencias o de reportes de caja se ven solo los suyos.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Todos**, **Abiertos**, **Cerrados** | Filtran. | Para buscar. | Abrir turno <!-- permiso: pos.turno.abrir --> | «No tienes permiso para consultar turnos» |
| **Reabrir** | Reabre el turno. | Corregir un corte. | **Reabrir el último turno cerrado de una caja** <!-- permiso: pos.turno.reabrir --> | «Solo se reabre el último turno cerrado de la caja.» <!-- error: pos.turno.no_es_el_ultimo --> |
| **Cerrar turno** | Corta el turno de otra persona. | Turno olvidado. | Corte y diferencias <!-- permiso: pos.corte.autorizar_diferencia --> | «No puedes cerrar ese turno: ya no existe o no está a tu alcance. Actualiza la lista.» |

### Campos y filtros

**Estado del turno**.

### Atajos de teclado

En la tabla: flechas y **Enter**.

## Cajas

### Ruta y cómo se llega

Menú **Caja**, pestaña **Cajas**: `/caja/cajas`.

### Qué muestra

**Clave**, **Nombre**, **PC asignada**, **Estado** (con **Con turno abierto**) y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva caja** | Alta. | Para una caja nueva. | **Administrar empresas y sucursales** <!-- permiso: core.sucursal.administrar --> | «No tienes permiso para administrar las cajas» |
| **Editar** | Cambia nombre, PC o estado. | Para corregir. | Igual <!-- permiso: core.sucursal.administrar --> | «La caja tiene un turno abierto: no se puede cambiar ni desactivar.» <!-- error: pos.caja.con_turno_abierto --> |
| **Guardar**, **Cancelar** | Guarda o cierra. | En el formulario. | Igual <!-- permiso: core.sucursal.administrar --> | «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |

### Campos y filtros

**Clave** y **Nombre**, obligatorios; **PC asignada**, opcional.

### Atajos de teclado

**Esc** cierra el formulario.
