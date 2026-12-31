<!-- capitulo: despues -->

# Referencia de Taller

Todas las pantallas están en el menú **Taller**. Lo que tienen en común:

- Sin conexión con el servidor de la sucursal aparece «Sin conexión con el servidor. Lo capturado sigue en pantalla; los botones que guardan se habilitan cuando vuelva.» Lo capturado no se borra.
- Si un envío se queda sin respuesta aparece «No sabemos si se guardó. Repita el mismo envío antes de cambiar nada.» con **Repetir envío** (en el control de calidad, **Repetir el mismo envío**). Si intenta salir de la pantalla con un envío así o con fotografías sin subir, el sistema pregunta antes con **Salir**.
- **Reintentar** o **Volver a leer** leen otra vez lo que no se pudo cargar.
- Los nombres de permiso completos están en el [capítulo de Taller](README.md#quién-lo-hace-y-qué-permiso-necesita).
- En el teléfono, la orden es de consulta: solo se pueden registrar el control de calidad, **Pasar a crédito** y **Entregar la unidad**.

## Tablero del taller

### Ruta y cómo se llega

- Menú: **Taller > Tablero**. Es la primera opción del menú del taller.
- Dirección: `/taller/tablero`.

### Qué muestra

Los indicadores **Órdenes abiertas** (en el taller), **Retrasadas** (fecha prometida vencida), **Esperando al cliente** (presupuesto por autorizar) y **Listas para entregar** (avisar al cliente). Debajo, una columna por estado con su total y una tarjeta por orden: folio, unidad, placa, vehículo, cliente, **Técnico** (o **Sin asignar**), bahía, **Prometida**, **Días en este estado** y alertas. Si una columna tiene más órdenes de las que caben, dice cuántas faltan. Se vuelve a leer cada 30 segundos.

![Tablero del taller con sus indicadores y columnas](imagenes/16-tablero.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Folio de la tarjeta | Abre la orden. | Para trabajar en ella. | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> | «No tiene permiso para ver el tablero.» |
| **Quitar filtros** | Quita técnico, bahía y **Solo retrasadas**. | Cuando nada coincide con los filtros. | El mismo | — |
| **Reintentar** | Vuelve a leer el tablero. | Tras un error; se sigue viendo la última lectura. | El mismo | El mensaje del error. |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Técnico** | Lista de técnicos de las tarjetas | **Todos** | Elija **Todos** |
| **Bahía** | Lista de bahías de las tarjetas | **Todas** | Elija **Todas** |
| **Solo retrasadas** | Casilla | Sin marcar | Desmárquela |
| **Columna** | Lista de estados, solo en pantalla angosta | — | Elija otra columna |

### Atajos de teclado

Ninguno propio.

## Órdenes

### Ruta y cómo se llega

- Menú: **Taller > Órdenes**.
- Dirección: `/taller/ordenes`.

### Qué muestra

**Órdenes de servicio** con las columnas **Folio**, **Estado**, **Cliente**, **Unidad**, **Motivo**, **Recibida** y **Aceptación** (**Aceptada** o **Sin aceptación**). Sin órdenes dice «Todavía no hay órdenes.» y «Use «Recibir unidad» para abrir la primera.»; sin coincidencias, «Nada coincide con la búsqueda.»

![Lista de órdenes de servicio](imagenes/17-ordenes.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Recibir unidad** | Abre el asistente de recepción. | Cuando llega una unidad. | **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso** <!-- permiso: tal.orden.abrir --> | «No tiene permiso para recibir unidades.» |
| Renglón de la tabla | Abre la orden. | Para consultarla o trabajarla. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | «No tiene permiso para ver las órdenes.» |
| **Ver 50 filas** | Muestra 50 renglones por página; apagado, los que caben. | Listas largas. | El mismo | — |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página. | Cuando hay varias páginas. | El mismo | — |
| **Reintentar** | Vuelve a leer la lista. | Tras un error. | El mismo | El mensaje del error. |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Buscar orden** | Folio, cliente, placa o número de serie | Vacío | Borre el texto |
| **Estado de la orden** | **Todos**, **Abiertas**, **Recibida**, **Presupuestada**, **Autorizada**, **En espera de refacción**, **En control de calidad**, **En diagnóstico**, **En proceso**, **Rechazada**, **Terminada**, **Lista para entrega**, **Cancelada** | **Todos** | Elija **Todos** |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Enter** en **Buscar orden** | Busca al momento. |
| Flechas, **Inicio**, **Fin**, **Re Pág**, **Av Pág** | Mueven la selección en la tabla. |
| **Enter** o doble clic | Abren la orden marcada. |

## Orden de servicio

### Ruta y cómo se llega

- Desde **Taller > Órdenes**, el **Tablero**, **Mis trabajos** o el expediente de la unidad.
- Dirección: `/taller/ordenes/:id`.

### Qué muestra

El encabezado **Orden** con el folio, su estado, **Sin aceptación** si falta la firma y sus alertas; el cliente y la unidad; **Ver el expediente de la unidad**; **Garantías activas**; **Recomendaciones de órdenes anteriores**; los botones de acción que la orden admite en su estado; y las pestañas **Recepción**, **Diagnóstico**, **Presupuesto** (solo con permiso de importes), **Trabajo**, **Entrega** (solo cuando hay cierre, cobro complementario o entrega) y **Bitácora**. Una orden cancelada muestra la fecha y el motivo.

![Orden de servicio en la pestaña Recepción](imagenes/21-orden-recepcion.png)

### Botones y opciones

Los botones de acción de la orden aparecen solo cuando el estado y su permiso lo admiten:

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Editar la recepción** | Lleva a la pestaña **Recepción**. | Antes de la aceptación. | **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso** <!-- permiso: tal.orden.abrir --> | «La recepción ya fue aceptada y no puede cambiarse.» <!-- error: tal.recepcion.ya_aceptada --> |
| **Registrar la aceptación** | Abre **Aceptación del cliente** en **Recepción**. | Orden sin aceptación. | El mismo | «La recepción cambió mientras el cliente firmaba. Revísela y pida que firme de nuevo.» <!-- error: tal.recepcion.cambio --> |
| **Asignar** | Abre **Asignación**. | Para poner técnicos, bahía y actividades. | **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios** <!-- permiso: tal.asignacion.administrar --> | Vea [Asignar técnico y bahía](03-asignar-y-ejecutar-el-trabajo.md#asignar-técnico-y-bahía). |
| **Crear presupuesto** | Crea la primera versión. | Tras el diagnóstico. | **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> | «Ya hay un borrador abierto en esta orden.» <!-- error: tal.presupuesto.borrador_abierto --> |
| **Terminar el trabajo** | Pasa la orden a control de calidad. | Con todo terminado. | **Iniciar, pausar y terminar actividades de trabajo** <!-- permiso: tal.actividad.registrar --> | «El trabajo no se puede terminar todavía: revise las condiciones pendientes.» <!-- error: tal.orden.trabajo_incompleto --> |
| **Control de calidad** | Abre la revisión. | Orden en control de calidad. | **Registrar el resultado del control de calidad** <!-- permiso: tal.calidad.liberar --> | «No puede pasar con una prueba incorrecta.» <!-- error: tal.calidad.prueba_incorrecta --> |
| **Cerrar la orden** | Lleva al cierre en **Entrega**. | Tras la calidad. | **Cerrar técnicamente la orden** <!-- permiso: tal.orden.cerrar --> | «La orden no se puede cerrar todavía: revise las condiciones pendientes (BR-TAL-011).» <!-- error: BR-TAL-011 --> |
| **Cobro complementario** | Lleva al cobro complementario en **Entrega**. | Con consumo sin cobrar. | El mismo | «Se pide cobrar más de lo consumido y no cobrado. Revise las cantidades.» <!-- error: tal.cobro_complementario.excede --> |
| **Pasar a crédito** | Lleva a **Entrega**. | Orden lista para entrega con saldo. | **Entregar la unidad al cliente** <!-- permiso: tal.orden.entregar --> | «El cliente no tiene línea de crédito.» <!-- error: fin.credito.sin_linea --> |
| **Entregar la unidad** | Lleva a **Entrega**. | Orden lista para entrega. | El mismo | «La unidad ya se había entregado.» <!-- error: tal.entrega.ya_registrada --> |
| **Reingresar** | Abre **Reingresar una pieza**. | Orden lista para entrega, entregada o cancelada. | **Registrar la devolución de refacciones al almacén** <!-- permiso: tal.refaccion.devolver --> | «Primero registre la devolución en ventas.» <!-- error: tal.reingreso.sin_devolucion --> |
| **Cancelar la orden** | Abre la cancelación. | Orden que no se trabajará. | **Cancelar una orden; con límite 0 pide autorización** <!-- permiso: tal.orden.cancelar --> | «Hay refacciones entregadas sin devolver ni clasificar: la orden no se cancela (BR-TAL-017).» <!-- error: BR-TAL-017 --> |
| **Clasificar consumo** | Abre **Refacciones que no regresan**. | Antes de cancelar, con piezas entregadas. | El mismo | «No se clasifica más de lo que se consumió (BR-TAL-021).» <!-- error: BR-TAL-021 --> |
| **Ver el expediente de la unidad** | Abre el expediente. | Para ver la historia de la unidad. | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> | «No tiene permiso para ver el expediente.» |
| **Atender en esta orden** | Liga una recomendación anterior a esta orden, tras confirmar con **Atender**. | Recomendación pendiente de otra orden. | El anterior y **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> | El mensaje del error. |
| **Volver a las órdenes** | Regresa a la lista. | Orden de otra sucursal o que no existe. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | — |

Un botón de acción que todavía no tiene pantalla aparece deshabilitado con la nota «Esta acción llega en una próxima entrega.»

### Pestaña Recepción

Motivo de ingreso, síntomas, fecha de recepción, lectura de uso, combustible, condiciones, quién aceptó o el motivo sin aceptación, la **Lista de verificación** con sus respuestas y las **Pertenencias y daños**.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Descargar comprobante de recepción** | Descarga el comprobante en PDF. | Para entregarlo al cliente. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | El mensaje del error, debajo del botón. |
| **Firmar en pantalla**, **Usar esta firma**, **Borrar**, **Cancelar** | Capturan la firma del cliente con el dedo. | Al registrar la aceptación. | **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso** <!-- permiso: tal.orden.abrir --> | «Falta la firma del cliente o el motivo de por qué no firma.» <!-- error: tal.recepcion.sin_aceptacion --> |
| **Registrar aceptación**, **Continuar sin firma** | Guardan la aceptación o el motivo. | Al registrar la aceptación. | El mismo | «El archivo no es una imagen o PDF válido para esta orden.» <!-- error: tal.archivo.no_valido --> |

Campos: **Forma de aceptación** (**Firma en pantalla**, **Hoja firmada (archivo)**, **No firma: motivo**), **Nombre de quien firma**, **Archivo de la hoja firmada (imagen o PDF)** y **Motivo por el que no firma** (hasta 300 caracteres).

### Pestaña Diagnóstico

Los hallazgos, cada uno con su número, gravedad, clase y estado (**Atendido** o **Descartado** cuando ya no está abierto).

![Pestaña Diagnóstico con sus hallazgos](imagenes/04-orden-diagnostico.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Agregar hallazgo** | Abre **Hallazgo nuevo**. | Al encontrar algo. | **Registrar hallazgos del diagnóstico** <!-- permiso: tal.diagnostico.registrar --> | «Describa lo que se encontró.» |
| **Guardar hallazgo**, **Cancelar** | Guardan o cierran el hallazgo. | Al capturar. | El mismo | «Elija la gravedad.» |
| **Editar** | Cambia un hallazgo abierto. | Para corregirlo. | El mismo | «Ese hallazgo ya está en un presupuesto presentado y no se cambia.» <!-- error: tal.hallazgo.ya_presupuestado --> |
| **Descartar**, **Descartar hallazgo** | Descarta el hallazgo con su motivo. | Si no procede. | El mismo | «Ese hallazgo ya no está abierto.» <!-- error: tal.hallazgo.no_abierto --> |
| **Fotografías**, **Ver** | Muestran y descargan las fotografías del hallazgo. | Para consultarlas. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | El mensaje del error. |

Campos: **Qué se encontró**, **Gravedad** (**Baja**, **Media**, **Alta**), **Clase** (**Necesario**, **Recomendación**), **Motivo del descarte** y **Agregar fotografías**.

### Pestaña Presupuesto

Cada versión con su estado, **Vencido** si pasó su vigencia, «Vigente hasta» y la fecha, sus líneas (tipo, código, cantidad, precio, descuento, disponible y faltante) y los totales **Subtotal**, **Descuento**, **Impuestos** y **Total**.

![Presupuesto con sus líneas y totales](imagenes/05-orden-presupuesto.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Crear presupuesto**, **Nueva versión**, **Presupuesto complementario** | Crea una versión. | Sin borrador abierto. | **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> | «Ya hay un borrador abierto en esta orden.» <!-- error: tal.presupuesto.borrador_abierto --> |
| **Agregar línea**, **Agregar al presupuesto**, **Guardar línea** | Agregan o guardan una línea. | Versión en borrador. | El mismo | «Elija un concepto del catálogo.» |
| **Buscar**, **Buscar por vehículo**, **Buscar partes**, **Cambiar** | Buscan en el catálogo o en las partes del vehículo de la unidad. | Al elegir el artículo. | El mismo; **Buscar por vehículo** solo si la unidad tiene vehículo y la persona puede consultar el catálogo y las unidades | «No hay coincidencias. Pruebe con otro texto o código.» |
| **Editar**, **Retirar** | Cambian o quitan una línea. | Versión en borrador. | El mismo | «Esa línea ya no se puede cambiar.» <!-- error: tal.linea.no_editable --> |
| **Presentar al cliente por** | Presenta la versión con el total que se ve. | Con las líneas listas. | El mismo | «Los precios cambiaron. Revise el total nuevo y vuelva a presentarlo.» <!-- error: tal.presupuesto.desactualizado --> |
| **Imprimir** | Descarga el presupuesto en PDF. | Para el cliente. | **Ver precios, descuentos, impuestos y totales de las órdenes** <!-- permiso: tal.importe.consultar --> | El mensaje del error. |
| **Autorización del cliente** | Abre la decisión del cliente. | Versión presentada y vigente. | **Registrar la autorización o el rechazo del cliente** <!-- permiso: tal.presupuesto.registrar_autorizacion --> | «El presupuesto venció. Cree una versión nueva.» <!-- error: tal.presupuesto.vencido --> |
| **Registrar la decisión del cliente** | Guarda lo autorizado y lo rechazado. | Con todas las líneas decididas. | El mismo | «Esa versión ya no es la vigente. Revise la actual y pida la autorización de nuevo.» <!-- error: tal.presupuesto.version_no_vigente --> |
| **Corregir la autorización** | Corrige la última decisión. | Orden autorizada, en proceso o en espera de refacción. | El mismo | «Esa línea ya tiene trabajo o entrega: su decisión no puede cambiar.» <!-- error: tal.autorizacion.linea_con_trabajo --> |
| **Descartar versión**, **Descartar** | Descarta un borrador o un complementario sin respuesta. | Si ya no sirve. | **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> | «El presupuesto no admite esa acción en el estado actual.» <!-- error: tal.presupuesto.estado_no_valido --> |
| **Volver al presupuesto**, **Cancelar**, **Cerrar** | Salen de la autorización. | Al terminar o desistir. | Ninguno | — |

Campos de la línea: **Tipo de línea**, **Mano de obra libre (sin concepto del catálogo)**, **Buscar en el catálogo**, **Filtrar las partes del vehículo (opcional)**, **Descripción**, **Cantidad**, **Precio por unidad** o **Precio convenido (vacío: el de lista)**, **Tiempo estimado en minutos (opcional)**, **Descuento a mano en % (opcional)** (de más de 0 a 100), **Técnico (opcional)**, **Almacén** y **Hallazgo que atiende (opcional)**. De la versión: **Versión** (si hay más de una) y **Observaciones (opcional)**. De la autorización: **Autoriza** o **No autoriza** por línea, **Nombre de quien autoriza**, **Medio** (**Presencial**, **Teléfono**, **Mensaje**), **Evidencia** (**Firma en pantalla**, **Archivo**), **Hoja firmada** o **Captura del mensaje** (imagen o PDF), **Nota de lo conversado** u **Observaciones (opcional)** y **Motivo de la corrección**.

### Pestaña Trabajo

Las refacciones autorizadas con lo presupuestado, autorizado, entregado, devuelto, pendiente, no requerido, por apartar y cobrado; debajo, **Mano de obra y actividades**.

![Pestaña Trabajo con las refacciones](imagenes/09-orden-trabajo-refacciones.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Solicitar todo lo pendiente**, **Solicitar** | Avisan al almacén que surta. | Orden autorizada, en proceso o en espera de refacción. | **Solicitar el surtido de refacciones de una orden** <!-- permiso: tal.refaccion.solicitar --> | «No hay nada pendiente por surtir.» <!-- error: tal.refaccion.nada_pendiente --> |
| **Completar reservas** | Aparta lo que ya hay en existencia. | Si faltaba existencia. | El mismo | El mensaje del error. |
| **Ver entregas** | Muestra entregas y devoluciones de la refacción. | Para revisarlas. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | — |
| **Ajustar lo requerido**, **Ajustar** | Registra lo autorizado que ya no hace falta. | Si sobra. | **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> | «Lo no requerido pasa de lo que se puede dejar de requerir.» <!-- error: tal.refaccion.no_requerida_excede --> |
| **Sustituir** | Cambia la pieza por otra. | Pieza equivocada o sin existencia. | El mismo | «Elija una pieza distinta de la original.» <!-- error: tal.sustitucion.mismo_concepto --> |
| **Devolver** | Abre la devolución. | Pieza entregada que regresa. | **Registrar la devolución de refacciones al almacén** <!-- permiso: tal.refaccion.devolver --> | «No se devuelve más de lo que queda de esa entrega (BR-TAL-009).» <!-- error: BR-TAL-009 --> |
| **Cancelar línea**, **Cancelar la línea** | Cancela una mano de obra autorizada. | Si ya no se hará. | **Elaborar y enviar presupuestos y sus líneas** <!-- permiso: tal.presupuesto.elaborar --> | «La línea ya tiene trabajo terminado: no se cancela; lo hecho se cobra como se autorizó.» <!-- error: tal.linea.con_trabajo_hecho --> |
| **Cancelar actividad**, **Cancelar la actividad** | Cancela una actividad abierta. | Si ya no se hará. | **Iniciar, pausar y terminar actividades de trabajo** <!-- permiso: tal.actividad.registrar --> | «Escriba el motivo.» |
| **Corregir tramo**, **Guardar la corrección** | Corrige inicio y fin de un tramo. | Hora mal registrada. | **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios** <!-- permiso: tal.asignacion.administrar --> | «El tramo se encima con otro tramo del mismo técnico.» <!-- error: tal.actividad.tramo_traslapado --> |
| **No cancelar**, **No corregir** | Cierran sin cambios. | Al desistir. | Ninguno | — |

Campos: **No requerida**, **Buscar la pieza nueva**, **Cantidad**, **Motivo**, **Inicio**, **Fin**. Los de **Devolver** están en [Surtido del taller](#surtido-del-taller).

### Pestaña Entrega

El cierre (**Condiciones de cierre**, **Qué se cobra**, totales y **Anticipos**), el **Cobro complementario** y la **Entrega**, según lo que la orden admite.

![Pestaña Entrega con el cierre](imagenes/12-cierre.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ir a la actividad**, **Ir a calidad**, **Ir al presupuesto**, **Ir a las refacciones** | Llevan a lo que falta para cerrar. | Condición que dice **Falta**. | **Cerrar técnicamente la orden** <!-- permiso: tal.orden.cerrar --> | — |
| **No cobrar…**, **Sí cobrar** | Marcan o desmarcan lo que no se cobra. | Antes de cerrar. | El mismo | «Lo que se deja de cobrar pasa de lo consumido (BR-TAL-021).» <!-- error: BR-TAL-021 --> |
| **Cerrar y generar documento por**, **Cerrar sin cobro**, **Cerrar con lo no cobrado** | Cierran la orden. | Con las condiciones cumplidas. | El mismo, y para cobrar **Ver precios, descuentos, impuestos y totales de las órdenes** <!-- permiso: tal.importe.consultar --> | «Revise el nuevo total y vuelva a cerrar.» <!-- error: ven.calculo.desactualizado --> |
| **Calcular total**, **Cobrar** | Calculan y generan el cobro complementario. | Consumo sin cobrar. | **Cerrar técnicamente la orden** <!-- permiso: tal.orden.cerrar --> | «La orden ya tiene un cobro complementario vigente: si está mal, cancélelo en ventas y emita otro.» <!-- error: tal.cobro_complementario.ya_vigente --> |
| **Volver a cerrar** | Abre el **Nuevo cierre**. | Documento principal cancelado. | El mismo | «El documento principal está cancelado: primero vuelva a cerrar la orden.» <!-- error: tal.cobro_complementario.principal_cancelado --> |
| **Ya se cobró, revisar** | Vuelve a leer el estado del pago. | Tras cobrar en caja. | **Entregar la unidad al cliente** <!-- permiso: tal.orden.entregar --> | — |
| **Pasar a crédito** | Pasa a crédito lo que falta por pagar. | Cliente con crédito. | El mismo | «El crédito pide un cliente identificado.» <!-- error: ven.credito.cliente_no_identificado --> |
| **Entregar la unidad**, **Entregar con saldo** | Registran la entrega. | Orden lista para entrega. | El mismo | «La entrega lleva la firma del cliente o el motivo por el que no firma.» <!-- error: tal.entrega.aceptacion_requerida --> |
| **Descargar firma del cliente** | Descarga la firma de la entrega. | Unidad entregada. | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> | El mensaje del error. |
| **Descargar comprobante de entrega** | Descarga el comprobante en PDF. | Unidad entregada. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | El mensaje del error, debajo del botón. |
| **Actualizar**, **Actualizar lo consumido** | Vuelven a leer la pestaña. | Si algo cambió. | El mismo | El mensaje del error. |

Campos: **Cantidad**, **Clasificación** (**Garantía**, **Cortesía**, **Cargo interno**) y **Motivo** de lo no cobrado; la cantidad a cobrar del complementario; **Lectura de salida**, **Quién recibe**, **Días**, **Uso** y **Condiciones** de cada garantía, **Forma de aceptación** (**Firma en pantalla**, **Documento escaneado**, **No firma: motivo**), **Documento firmado (imagen o PDF)**, **Motivo por el que no firma** y **Fotografías de entrega**.

### Pestaña Bitácora

Cada movimiento de la orden con su número, fecha, usuario, acción, cambio de estado y nota, de 25 en 25. Sin movimientos dice «Todavía no hay movimientos en la bitácora.»

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página. | Bitácoras largas. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | **Reintentar** |

### Asignación, Control de calidad, Reingresar una pieza y Cancelar la orden

Se abren desde los botones de acción. Sus campos y pasos están en [Asignar técnico y bahía](03-asignar-y-ejecutar-el-trabajo.md#asignar-técnico-y-bahía), [Control de calidad](05-calidad-cierre-y-entrega.md#control-de-calidad), [Reingresar una pieza](06-reingresos-garantias-y-cancelacion.md#reingresar-una-pieza) y [Cancelar una orden](06-reingresos-garantias-y-cancelacion.md#cancelar-una-orden).

![Asignación de la orden](imagenes/07-asignacion.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Guardar asignación** | Guarda papel, técnico, bahía y fecha prometida. | Al asignar. | **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios** <!-- permiso: tal.asignacion.administrar --> | «El técnico anterior tiene un trabajo en curso o en pausa: debe terminarlo antes del cambio.» <!-- error: tal.asignacion.actividad_abierta --> |
| **Retirar**, **Retirar apoyo** | Quita a un técnico de apoyo. | Si ya no apoya. | El mismo | «Solo se retira a un apoyo.» <!-- error: tal.asignacion.no_retirable --> |
| **Crear actividad**, **Agregar actividad** | Crean actividades para los técnicos. | Tras asignar. | El mismo e **Iniciar, pausar y terminar actividades de trabajo** <!-- permiso: tal.actividad.registrar --> | «El tiempo estimado son minutos enteros mayores que cero.» |
| **Agregar prueba**, **Quitar prueba** | Agregan o quitan pruebas de calidad. | En la revisión. | **Registrar el resultado del control de calidad** <!-- permiso: tal.calidad.liberar --> | «Escriba qué se probó y elija el resultado.» |
| **Pasa** | Registra que la orden pasó. | Todo correcto. | El mismo | «Quien revisa no puede haber trabajado en la orden (BR-TAL-018). La revisión la registra otra persona.» <!-- error: BR-TAL-018 --> |
| **Regresar a trabajo**, **Agregar retrabajo**, **Quitar retrabajo**, **Confirmar regreso a trabajo** | Regresan la orden a trabajo con sus retrabajos. | Algo por corregir. | El mismo | «Agregue al menos un retrabajo.» |
| **Cerrar revisión** | Cierra la revisión; con datos capturados pregunta con **Cerrar y descartar**. | Al terminar o desistir. | Ninguno | — |
| **Reingresar** | Regresa al almacén una pieza después del cierre. | Pieza que vuelve. | **Registrar la devolución de refacciones al almacén** <!-- permiso: tal.refaccion.devolver --> | «Primero registre la devolución en ventas.» <!-- error: tal.reingreso.sin_devolucion --> |
| **Cancelar la orden**, **No cancelar** | Cancelan la orden o salen. | Orden que no se trabajará. | **Cancelar una orden; con límite 0 pide autorización** <!-- permiso: tal.orden.cancelar --> | «La orden tiene anticipos con saldo: devuélvalos en caja antes de cancelar.» <!-- error: tal.orden.anticipo_pendiente --> |
| **Clasificar lo que no regresa**, **Clasificar** | Clasifican piezas entregadas que no regresan. | Antes de cancelar. | El mismo | «Clasifique al menos una refacción.» |

### Campos y filtros

Las pestañas no tienen filtros. **Versión**, en **Presupuesto**, cambia la versión que se ve.

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Esc** | Cierra la firma en pantalla sin guardar, y los formularios de cancelar línea o actividad, corregir tramo y reingresar. |
| **Enter** en **Buscar en el catálogo** o **Buscar la pieza nueva** | Busca. |

## Recibir unidad

### Ruta y cómo se llega

- Menú: **Taller > Recibir unidad**, o **Recibir unidad** en **Taller > Órdenes**.
- Dirección: `/taller/recepcion`.

### Qué muestra

El asistente con los pasos **Cliente y unidad**, **Motivo y síntomas**, **Ficha de la unidad**, **Lista de verificación** (si hay una vigente), **Pertenencias y daños**, **Revisar y abrir**, **Fotografías** y **Firma o motivo**. Al terminar, el **Comprobante de recepción** con folio, cliente, unidad, motivo y aceptación.

![Asistente de recepción](imagenes/01-recibir-unidad-cliente.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Retomar**, **Descartar** | Siguen o borran una recepción sin terminar. | Al entrar, si hay una. | **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso** <!-- permiso: tal.orden.abrir --> | — |
| **Elegir**, **Cambiar** | Eligen o cambian el cliente. | Paso 1. | El mismo | Si la búsqueda falla, su mensaje y **Reintentar**. |
| **Registrar cliente nuevo** | Abre el panel **Nuevo cliente**. | Cliente que no existe. | El mismo y los de [Clientes](../clientes/README.md#quién-lo-hace-y-qué-permiso-necesita) | El mensaje del panel. |
| **Registrar unidad nueva** | Abre el panel **Nueva unidad**. | Unidad que no existe. | El mismo y **Administrar las unidades de los clientes** <!-- permiso: ter.unidad.administrar --> | El mensaje del panel. |
| **Ver el expediente de la unidad**, **Ocultar el expediente de la unidad** | Abren o cierran el expediente sin salir. | Paso 1. | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> | «No tiene permiso para ver el expediente.» |
| **Ir a Clientes** | Guarda el borrador y abre las unidades en Clientes. | Unidad de otro cliente. | **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso** <!-- permiso: tal.orden.abrir --> | «La unidad pertenece a otro cliente. Registre primero el cambio de propietario en Clientes.» <!-- error: BR-TER-004 --> |
| **Siguiente**, **Anterior** | Avanzan o regresan de paso. | Antes de abrir. | El mismo | «Escriba el motivo del ingreso.» |
| **Agregar**, **Quitar** | Agregan o quitan pertenencias y daños. | Paso de pertenencias. | El mismo | — |
| **Abrir orden**, **Abrir con la nota**, **Abrir otra orden** | Abren la orden. | Paso **Revisar y abrir**. | El mismo | «Faltan datos obligatorios de la recepción. Revise los campos marcados.» <!-- error: BR-TAL-020 --> Vea también [Si algo sale mal](01-recibir-una-unidad.md#si-algo-sale-mal). |
| **Agregar fotografías**, **Reintentar**, **Subir pendientes** | Suben las fotografías de ingreso. | Paso **Fotografías**. | El mismo | «No se pudo preparar la imagen. Elija otra.» |
| **Continuar a la firma** | Pasa a la aceptación; con fotos sin subir pregunta con **Continuar**. | Tras las fotografías. | El mismo | — |
| **Registrar aceptación**, **Continuar sin firma** | Guardan la aceptación. | Paso **Firma o motivo**. | El mismo | «Falta la firma del cliente o el motivo de por qué no firma.» <!-- error: tal.recepcion.sin_aceptacion --> |
| **Terminar y ver la orden** | Abre la orden. | Al terminar. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | — |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Buscar cliente** | Nombre o teléfono | Vacío | Borre el texto |
| **Unidad** | Lista de unidades del cliente | **Elija la unidad** | — |
| **Motivo de ingreso** | Texto, obligatorio | Vacío | — |
| **Síntomas**, **Condiciones de la unidad**, **Observaciones** | Texto | Vacío | — |
| **Lectura de uso** | Número con punto decimal, sin comas | Vacío | — |
| **Nivel de combustible** | **Sin indicar**, **Vacío**, **1/4**, **1/2**, **3/4**, **Lleno** | **Sin indicar** | — |
| **Fecha prometida** | AAAA-MM-DD, escrita o con el calendario | Vacía | Borre la fecha |
| Puntos de la lista | **Sí**/**No**, **Bien**/**Regular**/**Mal** o texto | **Sin responder** | — |
| **Tipo** y **Descripción** | **Pertenencia** o **Daño**, y texto | **Pertenencia** | — |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Esc** | Cierra el expediente de la unidad abierto en el paso 1, o la firma en pantalla. |

## Mis trabajos

### Ruta y cómo se llega

- Menú: **Taller > Mis trabajos**.
- Dirección: `/taller/mis-trabajos`.

### Qué muestra

Los trabajos asignados a la persona: **Orden** con folio y unidad, estado del trabajo (**Pendiente**, **En curso**, **En pausa**), qué hay que hacer, estado de la orden, fecha prometida, tiempo estimado, **Tiempo trabajado** y **Refacciones por surtir**. Sin trabajos dice «No tiene trabajos pendientes». Se vuelve a leer cada minuto.

![Mis trabajos](imagenes/08-mis-trabajos.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Comenzar** | Empieza o reanuda el trabajo. | Trabajo pendiente o en pausa. | **Iniciar, pausar y terminar actividades de trabajo** <!-- permiso: tal.actividad.registrar --> | «Ya tiene otro trabajo corriendo.» <!-- error: tal.tecnico.con_actividad_en_curso --> |
| **Pausar esa y comenzar esta**, **No** | Cambian de trabajo o lo dejan como está. | Con otro trabajo corriendo. | El mismo | «El trabajo ya cambió de estado. Se volvió a leer.» <!-- error: tal.actividad.transicion_invalida --> |
| **Pausar** | Detiene el tiempo, con su motivo. | Trabajo en curso. | El mismo | «Escriba por qué se pausa.» |
| **Terminar**, **Terminar trabajo** | Termina el trabajo. | Trabajo en curso. | El mismo | «Responda si quedó hecho el trabajo.» |
| **Reportar incidencia**, **Reportar** | Registra una incidencia con fotografía. | Algo que impide trabajar. | El mismo | «Describa la incidencia.» |
| **Pedir refacciones** | Avisa al almacén. | Faltan piezas. | **Solicitar el surtido de refacciones de una orden** <!-- permiso: tal.refaccion.solicitar --> | «No hay nada pendiente por surtir.» <!-- error: tal.refaccion.nada_pendiente --> |
| **Reportar trabajo adicional** | Abre la orden en **Diagnóstico**. | Hallazgo nuevo. | **Registrar hallazgos del diagnóstico** <!-- permiso: tal.diagnostico.registrar --> | — |
| **Actualizar**, **Volver a leer** | Vuelven a leer la lista. | En cualquier momento. | **Iniciar, pausar y terminar actividades de trabajo** <!-- permiso: tal.actividad.registrar --> | **Reintentar** |
| **Cancelar** | Cierra el formulario abierto. | Al desistir. | Ninguno | — |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Por qué se pausa**, **Qué pasó** | Texto, hasta 300 caracteres | Vacío | — |
| **¿Quedó hecho el trabajo?** | **Sí** o **No** | Sin elegir | — |
| **Observaciones (opcional)** | Texto | Vacío | — |

### Atajos de teclado

Ninguno propio.

## Surtido del taller

### Ruta y cómo se llega

- Menú: **Taller > Surtido**.
- Dirección: `/taller/surtido`.

### Qué muestra

Las refacciones pendientes de surtir: código y descripción, insignia **Reservada**, **Parcial** o **Sin existencia**, orden, unidad, responsable, lo autorizado, entregado, pendiente y reservado, y cuándo se solicitó. De 25 en 25; se vuelve a leer cada 30 segundos. Sin pendientes dice «No hay refacciones pendientes de surtir».

![Surtido del taller](imagenes/10-surtido.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Entregar** | Abre la entrega y, dentro, la registra. | Pieza que se entrega al técnico. | **Entregar refacciones al técnico** <!-- permiso: tal.refaccion.entregar --> | «No hay existencia suficiente para entregar (BR-INV-006).» <!-- error: BR-INV-006 --> |
| **Devolver** | Abre la devolución y, dentro, la registra. | Pieza entregada que regresa. | **Registrar la devolución de refacciones al almacén** <!-- permiso: tal.refaccion.devolver --> | «No se devuelve más de lo que queda de esa entrega (BR-TAL-009).» <!-- error: BR-TAL-009 --> |
| **Cancelar**, **Cerrar** | Cierran la entrega o la devolución. | Al desistir. | Ninguno | — |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página. | Muchos pendientes. | **Entregar refacciones al técnico** <!-- permiso: tal.refaccion.entregar --> | — |
| **Reintentar**, **Volver a leer** | Vuelven a leer la lista. | Tras un error o sin pendientes. | El mismo | El mensaje del error. |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Buscar por folio, código o descripción** | Texto; busca con **Enter** | Vacío | Borre el texto y oprima **Enter** |
| **Solo solicitadas** | Casilla | Sin marcar | Desmárquela |
| **Leer código de la pieza** | Código leído con el lector | Vacío | — |
| **Cantidad**, **Técnico que recibe**, **Nota (opcional)** | Entrega: número con punto decimal, lista y texto | Vacíos | — |
| **Entrega**, **Cantidad**, **Por qué regresa**, **Cómo viene la pieza**, **¿Hace falta otra igual?**, **Quién la devuelve**, **Almacén de piezas no vendibles**, **Nota** | Devolución | Vacíos | — |

### Atajos de teclado

| Tecla | Qué hace |
|---|---|
| **Enter** en **Buscar por folio, código o descripción** | Busca. |
| **Enter** en **Leer código de la pieza** | Busca la pieza leída y abre su entrega si una sola línea coincide. |

## Expediente de la unidad

### Ruta y cómo se llega

- Desde la orden, **Ver el expediente de la unidad**. En la recepción se abre dentro del asistente.
- Dirección: `/taller/unidades/:id`.

### Qué muestra

La unidad con su propietario actual y su última lectura; **Garantías** activas; **Recomendaciones pendientes** con su gravedad, fecha y orden; e **Historial de órdenes**, de 20 en 20, con fecha, estado, cliente, motivo, lectura, trabajos, refacciones usadas y, con permiso de importes, **Total autorizado**. Una orden cancelada muestra su motivo.

![Expediente de la unidad](imagenes/18-expediente.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Folio de una orden o recomendación | Abre la orden. | Para consultarla. | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> | «Esta orden no está en su sucursal o no existe. Las órdenes de otra sucursal solo se ven en el expediente de la unidad.» |
| **Ver las órdenes** | Regresa a **Órdenes**. | Al terminar. | **Leer órdenes de servicio; sin consultar_todas, solo las asignadas** <!-- permiso: tal.orden.consultar --> | — |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página del historial. | Unidades con muchas órdenes. | **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad** <!-- permiso: tal.orden.consultar_todas --> | — |
| **Reintentar** | Vuelve a leer el expediente. | Tras un error. | El mismo | «La unidad no existe en su empresa.» |

### Campos y filtros

No tiene.

### Atajos de teclado

Ninguno propio.

## Técnicos y bahías

### Ruta y cómo se llega

- Menú: **Taller > Técnicos y bahías**.
- Dirección: `/taller/tecnicos-bahias`.

### Qué muestra

**Técnicos**, con su nombre, **Activo** o **Inactivo** y especialidades; y **Bahías**, con código, nombre, **Activa** o **Inactiva** y las órdenes que la ocupan.

![Técnicos y bahías](imagenes/19-tecnicos-bahias.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo técnico** | Abre el alta de técnico. | Persona nueva en el taller. | **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios** <!-- permiso: tal.asignacion.administrar --> | «Ese usuario ya está registrado como técnico en la sucursal.» <!-- error: tal.tecnico.ya_registrado --> |
| **Nueva bahía** | Abre el alta de bahía. | Lugar de trabajo nuevo. | El mismo | «Ya hay una bahía con ese código en la sucursal.» <!-- error: tal.bahia.codigo_repetido --> |
| **Guardar**, **Cancelar** | Guardan o cierran el formulario. | Al capturar. | El mismo | «El código y el nombre son obligatorios.» |
| **Editar** | Cambia un técnico o una bahía. | Para corregir. | El mismo | El mensaje del error. |
| **Desactivar**, **Activar** | Dejan de ofrecer o vuelven a ofrecer al técnico o la bahía. | Cuando ya no se usa o regresa. | El mismo | «El técnico tiene trabajo abierto: ciérrelo antes de desactivarlo.» <!-- error: tal.tecnico.con_trabajo_abierto --> |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Usuario** | Usuarios activos que aún no son técnicos | **Elija** | — |
| **Especialidades (opcional)** | Texto, hasta 300 caracteres | Vacío | — |
| **Código** y **Nombre** | Texto, hasta 50 y 200 caracteres | Vacíos | — |
| **Tipos de unidad que admite (sin marcar: todos)** | Casillas | Sin marcar | Desmárquelas |

### Atajos de teclado

Ninguno propio.

## Configuración del taller

### Ruta y cómo se llega

- Menú: **Taller > Configuración**.
- Dirección: `/taller/configuracion`.

### Qué muestra

**Listas de verificación**, cada una con nombre, momento (**Ingreso** o **Calidad**), tipo de unidad, **Activa** o **Inactiva** y cuántos puntos tiene; y **Campos obligatorios de la recepción** por tipo de unidad.

![Configuración del taller](imagenes/20-configuracion.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva lista**, **Crear la primera lista** | Abren una lista vacía. | Para una lista nueva. | **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios** <!-- permiso: tal.asignacion.administrar --> | «No tiene permiso para configurar el taller.» |
| **Editar** | Abre una lista guardada. | Para cambiarla. | El mismo | — |
| **Agregar punto**, **Quitar punto** | Agregan o quitan puntos. | Al armar la lista. | El mismo | «Escriba el texto de cada punto o quítelo.» |
| **Guardar lista**, **Cancelar** | Guardan o cierran la lista. | Al terminar. | El mismo | «Ya hay otra lista activa para ese tipo de unidad y momento.» <!-- error: tal.lista.repetida --> |
| **Guardar campos** | Guarda los campos obligatorios del tipo elegido. | Tras marcar los campos. | El mismo | El mensaje del error. |
| **Reintentar** | Vuelve a leer las listas. | Tras un error. | El mismo | El mensaje del error. |

### Campos y filtros

| Campo o filtro | Qué acepta | Valor inicial | Cómo se vuelve a «Todos» |
|---|---|---|---|
| **Nombre de la lista** | Texto, obligatorio | Vacío | — |
| **Momento** | **Ingreso** o **Calidad** | **Ingreso** | — |
| **Tipo de unidad** (de la lista) | **Todos los tipos** o un tipo | **Todos los tipos** | Elija **Todos los tipos** |
| **Activa**, **Obligatorio** | Casillas | — | — |
| **Texto del punto** y **Respuesta** | Texto; **Sí o no**, **Bien, regular o mal**, **Texto libre** | — | — |
| **Tipo de unidad** (de los campos) | Un tipo | **Elija un tipo** | — |
| **Obligatorios al recibir** | **Lectura de uso**, **Nivel de combustible**, **Condiciones de la unidad**, **Síntomas**, **Fecha prometida**, **Pertenencias y daños** | Los guardados | Desmárquelos |

### Atajos de teclado

Ninguno propio.
