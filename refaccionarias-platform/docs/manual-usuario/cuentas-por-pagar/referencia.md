# Referencia de cuentas por pagar

## Lo común a las listas

Las listas de **Por pagar**, **Pagos a proveedores** y **Saldos a favor de proveedores** comparten esto:

- **Ver 50 filas**: interruptor que muestra la lista en páginas de 50; apagado, las filas se ajustan a la pantalla.
- **Primero**, **Anterior**, **Siguiente**, **Último**: cambian de página. El pie indica la página y el total.
- **Reintentar**: aparece si la lista no se pudo leer. **Actualizar**: aparece cuando la lista está vacía.
- **Volver al inicio**: aparece si no tiene permiso.
- Al cambiar un filtro, la lista vuelve a la primera página.
- Las fechas se escriben como AAAA-MM-DD o se eligen en el calendario del campo.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver 50 filas** | Muestra la lista en páginas de 50 | Listas largas | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | — |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página | Listas de más de una página | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | — |
| **Reintentar** | Vuelve a leer la lista | La lista no se pudo leer | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Repita o avise. |
| **Actualizar** | Vuelve a leer la lista | La lista está vacía | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | — |
| **Volver al inicio** | Sale de la pantalla | No tiene permiso | — | — |

## Por pagar

### Ruta y cómo se llega

Menú **Crédito**, pestaña **Por pagar**: `/credito/por-pagar`.

### Qué muestra

Las columnas **Proveedor**, **Folio del proveedor**, **Fecha**, **Vence**, **Programado**, **Importe**, **Saldo**, **Vencido hace** y **Estado** (**Abierto**, **Vencido**, **Saldado** o **Cancelado**). **Vencido hace** solo aparece en documentos abiertos ya vencidos.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Doble clic o **Enter** en una fila | Abre el documento. | Para ver aplicaciones o programar. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «El documento ya no existe en esta empresa.» |
| **Reintentar** (en el documento) | Vuelve a leer el documento. | Si no se pudo abrir. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Repita o avise. |
| **Guardar programación** | Guarda o quita la fecha de pago. | Documentos abiertos. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «Solo un documento abierto se programa.» |
| **Cancelar** / **Cerrar** | Cierra el documento. Si escribió una fecha sin guardar, pregunta si la descarta. | Al terminar. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | — |

### Campos y filtros

| Campo | Obligatorio | Qué acepta |
|---|---|---|
| **Proveedor** | No | Escriba para buscar; **Todos los proveedores** quita el filtro. |
| **Estado** | No | **Todos**, **Abierto**, **Saldado**, **Cancelado**. |
| **Vencimiento** | No | **Todos** o **Vencidos**. |
| **Vence hasta (AAAA-MM-DD)** | No | Fecha real. |
| **Programado hasta (AAAA-MM-DD)** | No | Fecha real. |
| **Fecha de pago programada (AAAA-MM-DD; vacía la quita)** | No | Fecha real o vacío. |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Tab** | Lleva a la tabla como una sola parada. |
| Flechas, **Inicio**, **Fin**, **RePág**, **AvPág** | Mueven la fila activa. |
| **Enter** | Abre la fila activa; en un campo del documento, guarda. |
| **Esc** | Cierra el panel. |

## Pagos a proveedores

### Ruta y cómo se llega

Menú **Crédito**, pestaña **Pagos a proveedores**: `/credito/pagos-proveedor`.

### Qué muestra

Las columnas **Folio**, **Proveedor**, **Fecha**, **Forma de pago**, **Referencia**, **Importe**, **Estado** (**Vigente** o **Revertido**) y **Acciones**, de lo más reciente a lo más antiguo.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Registrar pago** (arriba) | Abre el formulario. | Para un pago nuevo. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Ver «Registrar un pago a proveedor». |
| **Registrar pago** (formulario) | Guarda el pago. Se desactiva si no hay formas de pago. | Con los datos completos. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «El proveedor no existe o no está activo en esta empresa.» |
| **Reintentar** | Repite el mismo envío o vuelve a leer los documentos. | Sin respuesta o falla de lectura. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | No se duplica el pago. |
| **Cancelar** | Cierra; si capturó datos, pregunta si los descarta. | Para salir. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | — |
| **Revertir** | Abre la reversa de un pago vigente. | Pago equivocado. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «Ese pago ya estaba revertido» |
| **Revertir pago** | Pide autorización y revierte todo el pago. | Con motivo elegido. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> y la autorización de otra persona | «La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelva a pedirla.» <!-- error: core.autorizacion.no_valida --> |
| **Cerrar sin confirmar** | Cierra aunque no se sepa si se guardó. | Ventana «Pago sin confirmar» o «Reversa sin confirmar». | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Revise la lista antes de repetir. |

### Campos y filtros

| Campo | Obligatorio | Qué acepta |
|---|---|---|
| **Proveedor** (filtro) | No | Escriba para buscar; **Todos los proveedores** quita el filtro. |
| **Folio** (filtro) | No | El folio completo, tal cual. |
| **Desde** y **Hasta (AAAA-MM-DD)** | No | Fechas del pago. |
| **Buscar proveedor** y **Proveedor** | Sí | Nombre, teléfono o identificador; los marcados «bloqueado» no se pueden elegir. |
| **Forma de pago** | Sí | Las del catálogo de motivos. |
| **Importe del pago (pesos, con punto decimal)** | Sí | Mayor que cero; sin coma. |
| **Fecha del pago (AAAA-MM-DD; vacía es hoy)** | No | No posterior a hoy. |
| **Referencia (opcional)** | No | Hasta 100 caracteres. |
| **Observaciones (opcional)** | No | Hasta 500 caracteres. |
| Importe por documento | No | No mayor que su saldo; la suma debe ser el importe del pago. |
| **Motivo de la reversa** | Sí, al revertir | Los del catálogo de motivos. |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| Flechas, **Inicio**, **Fin**, **RePág**, **AvPág** | Mueven la fila activa de la tabla. |
| **Enter** | En un campo de texto del formulario, registra el pago. |
| **Esc** | Cierra el panel; si hay datos, pregunta antes. |

## Saldos a favor de proveedores

### Ruta y cómo se llega

Menú **Crédito**, pestaña **Saldos a favor de proveedores**: `/credito/saldos-favor-proveedor`.

### Qué muestra

Las columnas **Proveedor**, **Origen** (**Nota de crédito del proveedor**), **Desde**, **Importe**, **Aplicado**, **Saldo** y **Acciones**. El detalle añade **Aplicaciones**: **Fecha**, **Movimiento** (**Aplicación** o **Reversa**), **Documento**, **Importe**, **Saldo del documento**, **Estado** y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver detalle**, doble clic o **Enter** | Abre el saldo. | Para consultar o aplicar. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Seleccione **Reintentar**. |
| **Aplicar a un documento** | Abre la ventana de aplicación. Solo aparece si queda saldo. | Para descontar de un documento. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Ver «Usar los saldos a favor del proveedor». |
| **Aplicar** | Guarda la aplicación. | Con documento e importe. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «Esa aplicación del saldo a favor ya estaba registrada.» <!-- error: fin.saldo_favor_proveedor.ya_registrado --> |
| **Revertir** | Abre la reversa de una aplicación vigente. | Aplicación equivocada. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «Esa aplicación del saldo a favor ya estaba revertida.» <!-- error: fin.saldo_favor_proveedor.ya_revertido --> |
| **Revertir aplicación** | Pide autorización y la revierte completa. | Con motivo elegido. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> y la autorización de otra persona | «La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelva a pedirla.» <!-- error: core.autorizacion.no_valida --> |
| **Reintentar** | Repite el mismo envío o vuelve a leer. | Sin respuesta o falla de lectura. | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | No se duplica. |
| **Cancelar** / **Cerrar** | Cierra; si capturó datos, pregunta si los descarta. | Para salir. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | — |
| **Cerrar sin confirmar** | Cierra aunque no se sepa si quedó registrado. | Ventana «Aplicación sin confirmar» o «Reversa sin confirmar». | Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Revise las aplicaciones antes de repetir. |

### Campos y filtros

| Campo | Obligatorio | Qué acepta |
|---|---|---|
| **Proveedor** | No | Escriba para buscar; **Todos los proveedores** quita el filtro. |
| **Qué ver** | — | **Con saldo** (de inicio) o **Todos**. |
| **Documento por pagar** | Sí, al aplicar | Documentos abiertos del mismo proveedor, con su vencimiento y saldo. |
| **Importe a aplicar (pesos, con punto decimal)** | Sí, al aplicar | Mayor que cero. |
| **Motivo de la reversa** | Sí, al revertir | Los motivos de reversa de pago a proveedor. |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| Flechas, **Inicio**, **Fin**, **RePág**, **AvPág** | Mueven la fila activa. |
| **Enter** | Abre el saldo de la fila activa; en un campo de texto, guarda. |
| **Esc** | Cierra la ventana o el panel. |

## Estado de cuenta de proveedores

### Ruta y cómo se llega

Menú **Crédito**, pestaña **Estado de cuenta de proveedores**: `/credito/estado-cuenta-proveedor`.

### Qué muestra

**Saldo inicial**, **Saldo final** y **Saldo a favor**. Los movimientos tienen **Fecha**, **Movimiento** (**Documento por pagar**, **Pago**, **Saldo a favor aplicado**, **Cancelación** o **Reversa**), **Folio**, **Referencia**, **Cargo**, **Abono** y **Saldo**. Los **Documentos abiertos** tienen **Folio del proveedor**, **Fecha**, **Vence**, **Importe**, **Saldo**, **Vencido hace** y **Programado** (o **Sin programar**). Sin datos se lee «No hay movimientos en ese periodo.» o «No hay documentos abiertos.».

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Consultar** | Trae el estado de cuenta. Se activa al elegir proveedor. | Después de elegir proveedor y periodo. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Aparece un aviso con **Reintentar**. |
| **Reintentar** | Consulta otra vez. | Si falló. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | Avise al administrador. |
| **Imprimir** | Imprime lo consultado con su periodo. Aparece después de consultar. | Para entregar en papel. | Consultar documentos por pagar y estados de cuenta de proveedores o Administrar documentos por pagar, programar y registrar pagos a proveedores <!-- permiso: fin.cxp.administrar --> | «No se pudo imprimir. El estado de cuenta sigue aquí: vuelve a intentarlo.» |
| **Volver al inicio** | Sale de la pantalla. | Sin permiso. | — | — |

### Campos y filtros

| Campo | Obligatorio | Qué acepta |
|---|---|---|
| **Proveedor** | Sí | Escriba el nombre, teléfono o identificador. |
| **Desde (AAAA-MM-DD, opcional)** | No | Fecha real. |
| **Hasta (AAAA-MM-DD, opcional)** | No | Fecha real, no anterior a **Desde**. |

### Atajos de teclado

Esta pantalla no tiene atajos propios. Use **Tab** para pasar entre campos y botones, y **Enter** o la barra espaciadora para accionar el botón activo.
