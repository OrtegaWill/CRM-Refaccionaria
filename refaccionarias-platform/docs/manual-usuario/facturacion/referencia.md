# Facturación: referencia por pantalla

## Cuadro Facturar y estado fiscal de la venta

### Ruta y cómo se llega

Se abre con **Facturar** desde la venta recién cobrada, desde el detalle de la venta o desde **Cola y pendientes**.

### Qué muestra

Junto a la venta aparece **Sin comprobante**, **En cola**, **Facturada** o **En la global**. El cuadro muestra la venta, los datos del receptor y la vista previa (**Clave**, **Descripción**, **Cantidad**, **Valor unitario**, **Importe**, **Subtotal**, **Descuento**, **Impuestos**, **Total de la factura** y, si hay, **Ajuste de centavos**). Si la configuración no está completa verá **Todavía no se puede facturar**, con lo que falta y quién lo resuelve.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Facturar** (**Alt+U**) | Abre el cuadro; dentro, pide la factura | Venta confirmada y cobrada | Facturar una venta y capturar los datos fiscales del receptor <!-- permiso: fis.factura.emitir --> | Aparece el motivo en el cuadro |
| **Ver factura** | Abre el comprobante de la venta | Venta ya amparada | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> | Aparece el motivo y **Reintentar** |
| **Buscar a quien pide la factura**, **Buscar**, **Elegir** | Elige al receptor | Venta a público en general | El de facturar | «El receptor no es el cliente de la venta: solo una venta a público en general se factura a otro.» <!-- error: fis.receptor.no_es_el_cliente --> |
| **Cambiar receptor** | Vuelve a buscar | Si eligió a otra persona | El de facturar | No falla |
| **Capturar datos fiscales** / **Editar datos fiscales** | Abre el formulario del receptor | Faltan o hay que corregir | El de facturar | Ver abajo |
| **Irá a la global** | Cierra sin facturar | Nadie pide factura o faltan datos | El de facturar | No falla |
| **Uso del CFDI** | Uso que declara el receptor | Siempre | El de facturar | «Elige el uso del CFDI.» |
| **Forma de pago (elige una)** | Aclara la forma de pago | Cuando hay varias | El de facturar | «Elige la forma de pago.» <!-- error: fis.forma_pago.requerida --> |
| **Cancelar** | Cierra sin facturar | Para desistir | Ninguno | No falla |
| **Corregir datos** | Vuelve a capturar | Comprobante **Rechazada** | El de facturar | Aparece el motivo |
| **Consultar si quedó registrada** | Pregunta por el envío | Sin respuesta | El de consultar | «Todavía no aparece registrada. Puedes repetir el mismo envío.» |
| **Repetir el mismo envío** | Reenvía lo mismo | Sin respuesta | El de facturar | Se muestra el motivo |

### Datos fiscales del cliente

Campos: **RFC**, **Nombre o razón social**, **Régimen fiscal**, **Código postal fiscal**, **Uso del CFDI habitual (opcional)** y **Correo (opcional)**. Los campos con catálogo tienen **Buscar** (con **Texto a buscar**, **Consultar** y **Elegir**). Botones: **Guardar datos fiscales** y **Cancelar**. Mensajes: «Escribe el RFC.», «Escribe el nombre o la razón social.», «Elige el régimen fiscal.», «Escribe el código postal.».

## Facturas

### Ruta y cómo se llega

**Ventas**, **Facturas**: `/ventas/facturas`.

### Qué muestra

**Folio**, **Tipo** (**Factura**, **Factura global** o **Nota de crédito**), **Receptor**, **Venta**, **Total**, **Estado**, **Solicitada** y **Acciones**. Estados: **En cola**, **Por confirmar**, **Timbrada**, **Rechazada**, **Descartada**, **Cancelación en proceso**, **Cancelada**. La lista se actualiza sola. Vacía: «Todavía no hay facturas».

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Folio, venta, RFC, nombre o folio fiscal** | Busca | Para localizar | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> | «Sin resultados con esos filtros» |
| **Tipo** y **Estado** | Filtran | Para acotar | El de consultar | No falla |
| **Desde** y **Hasta** | Filtran por fecha (AAAA-MM-DD) | Para acotar | El de consultar | El error sale junto al campo |
| **Solo las que requieren atención** / **Verlos** | Muestra solo los pendientes de atender | Cuando hay aviso **Requiere atención** | El de consultar | No falla |
| **Notas por rehacer** | Muestra notas de crédito por volver a emitir | Tras un rechazo | Facturar una venta y capturar los datos fiscales del receptor <!-- permiso: fis.factura.emitir --> | No falla |
| **Ver** | Abre el comprobante | Para revisarlo | El de consultar | Aparece el motivo y **Reintentar** |

### Comprobante fiscal

Muestra estado, **Comprobante**, **Folio fiscal**, **Receptor**, **Régimen y código postal**, **Emisor**, **Uso, forma y método**, fechas, importes, **Ventas** y **Relacionados**. Si se rechazó, muestra **Qué pasó**, **Qué hacer** y **Detalle**.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Descargar XML** / **Descargar PDF** | Baja el archivo | Con folio fiscal | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> | «El comprobante aún no está timbrado: todavía no hay XML.» <!-- error: fis.comprobante.sin_timbrar --> |
| **Ver el sustituto**, **Ver el intento anterior**, **Ver el nuevo intento** | Abren el comprobante relacionado | Cuando existe | El de consultar | Aparece el motivo |
| **Corregir y sustituir** | Emite un sustituto y pide cancelar el original | Factura timbrada de una sola venta | Cancelar o sustituir una factura, hasta el límite por importe del rol <!-- permiso: fis.factura.cancelar --> | «El comprobante tiene una sustitución en curso. Espera a que se resuelva: el original no se cancela por separado mientras tanto.» <!-- error: fis.comprobante.sustitucion_en_curso --> |
| **Cancelar comprobante** | Pide la cancelación | Comprobante timbrado | El de cancelar | «El comprobante tiene notas de crédito vivas relacionadas. Cancélalas antes, en orden.» <!-- error: fis.comprobante.con_relacionados --> |
| Motivo **02 · Con errores, sin relación** | Para datos equivocados | Al cancelar | El de cancelar | «Elige el motivo.» |
| Motivo **03 · La operación no se llevó a cabo** | La operación no ocurrió; solo facturas de una venta | Al cancelar | El de cancelar | «El motivo de cancelación no es válido. Revisa el motivo y, si pide un comprobante que lo sustituya, que esté indicado.» <!-- error: fis.cancelacion.motivo_no_valido --> |
| **Pedir la cancelación** / **Sustituir** | Envían la solicitud | Con motivo y observaciones | El de cancelar | «Es obligatorio, hasta 500 caracteres.» |
| **Conservar el receptor del original** / **Cambiar receptor** | Elige a quién va el sustituto | Venta a público en general | El de cancelar; capturar datos pide el de facturar | «Faltan los datos fiscales del receptor elegido.» |
| **Volver** | Sale sin enviar | Para desistir | Ninguno | No falla |
| **Volver a emitir la nota de crédito** | Arma una nota nueva; pide **Qué se corrigió** y **Volver a emitir** | Nota rechazada, descartada o cancelada | El de facturar | «Esta nota de crédito ya se volvió a emitir. Se reintenta el último intento.» |
| **Descartar de la cola** | Retira lo no enviado; pide **Por qué se descarta** y **Descartar** | Comprobante pendiente | Aparece según el estado del comprobante | «Solo se descarta un comprobante pendiente que no se está enviando ni confirmando: este ya se envió o ya terminó.» <!-- error: fis.comprobante.ya_enviado --> |
| **Verificar con el proveedor** (**Consultar al proveedor**) | Pregunta si se timbró | Comprobante sin confirmar | Aparece según el estado | «Esa acción no es válida con el estado actual del comprobante.» <!-- error: fis.comprobante.transicion_no_valida --> |
| **Resolver a mano** (**Guardar la resolución**) | Registra lo comprobado en **Qué se comprobó** («Sí se timbró: tengo el folio fiscal» o «No se timbró: comprobé en el portal que no existe»), con **Folio fiscal** y **Qué se comprobó y dónde** | **Por confirmar** que requiere atención | Aparece según el estado | «Captura el folio fiscal completo, de 36 caracteres.» |

## Factura consolidada

### Ruta y cómo se llega

**Ventas**, **Más opciones**, **Factura consolidada**: `/ventas/factura-consolidada`.

### Qué muestra

El cliente, sus ventas confirmadas del periodo (**Marcar**, **Folio**, **Fecha**, **Total**, **Estado fiscal**) y el resumen **Marcados** y **Suma**. Para usarla se necesitan a la vez: facturar, consultar comprobantes y consultar los reportes de ventas de la sucursal. Se factura cada venta completa; las devoluciones salen como notas de crédito.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cambiar de cliente** | Borra lo marcado y busca otro | Cliente equivocado | Facturar una venta y capturar los datos fiscales del receptor <!-- permiso: fis.factura.emitir --> | No falla |
| **Desde**, **Hasta**, **Consultar** | Lista las ventas | Siempre | Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> | «Escribe el periodo como AAAA-MM-DD.» |
| Casilla de cada venta | La suma a la factura | Venta sin facturar, hasta 100 | El de facturar | «Ese documento es de otro cliente: la factura consolidada solo junta documentos del mismo cliente.» <!-- error: fis.documento.otro_cliente --> |
| **Ver** | Abre la factura de una venta ya facturada | Para consultarla | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> | Aparece el motivo |
| **Anterior** / **Siguiente** | Cambian de página; lo marcado se conserva | Varias páginas | El de la pantalla | Aparece el motivo |
| **Capturar datos fiscales** | Abre el formulario | Cliente sin datos | El de facturar | La venta no se bloquea |
| **Emitir factura consolidada** (**Emitir**) | Pide la factura | Con ventas marcadas | El de facturar | «Los documentos marcados no tienen la misma forma de pago: factúralos por separado.» <!-- error: fis.forma_pago.distinta --> |
| **Repetir el mismo envío** | Reenvía lo mismo | Sin respuesta | El de facturar | Se muestra el motivo |

## Factura global

### Ruta y cómo se llega

**Administración**, **Factura global**: `/administracion/factura-global`.

### Qué muestra

Lo que falta para facturar, la propuesta del periodo y **Globales emitidas** (**Folio**, **Expedida**, **Ventas**, **Total**, **Estado**).

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Desde**, **Hasta**, **Ver propuesta** | Calcula la propuesta | Siempre | Emitir la factura global del periodo <!-- permiso: fis.global.emitir --> | «El periodo no corresponde a la periodicidad: con diaria es un solo día; con mensual, un mes completo.» <!-- error: fis.global.periodo_no_valido --> |
| **Revisar del** y las fechas | Usa el periodo pendiente del aviso | Cuando hay aviso | El de la global | No falla |
| **Emitir factura global** | Emite con lo propuesto | Periodo terminado y con ventas | El de la global | «Las ventas del periodo cambiaron. Revisa la propuesta nueva y vuelve a confirmar.» <!-- error: fis.global.propuesta_desactualizada --> |
| **Repetir el mismo envío** | Reenvía lo mismo | Sin respuesta | El de la global | Se muestra el motivo |
| **Ver** | Abre el comprobante | Para revisarlo | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> | Aparece el motivo |
| **Cola y pendientes** | Va a la cola | Seguimiento | El de consultar | No falla |

Las ventas excluidas muestran su motivo, como venta a crédito, total en cero o que ya tiene comprobante.

## Cola y pendientes

### Ruta y cómo se llega

**Administración**, **Cola y pendientes**: `/administracion/cola-fiscal`.

### Qué muestra

**Cola de timbrado**: **Folio**, **Receptor**, **Total**, **Espera** (**Timbrar** o **Cancelar**), **Estado**, **Desde**, **Por qué** y **Acciones**. Vacía: «Al día», «No hay comprobantes en espera.». Debajo, **Ventas sin comprobante**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Actualizar** | Vuelve a leer la cola y los avisos | Cuando quiera | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> | Aparece el motivo |
| **Reanudar** | Reinicia la cola detenida | Después de corregir la causa | Administrar el emisor, el certificado de sello y las credenciales del proveedor <!-- permiso: fis.emisor.administrar --> | Se muestra el motivo |
| **Factura global** | Va a la global | Cierre del periodo | Emitir la factura global del periodo <!-- permiso: fis.global.emitir --> | No falla |
| **Buscar ventas** | Lista las ventas sin comprobante del periodo | Seguimiento | El de la global | «Escribe las fechas como AAAA-MM-DD.» |
| **Facturar** | Abre el cuadro Facturar | En una venta de la lista | Facturar una venta y capturar los datos fiscales del receptor <!-- permiso: fis.factura.emitir --> | Aparece el motivo |
| **Ver** | Abre el comprobante | Para atenderlo | El de consultar | Aparece el motivo |

## Configuración fiscal

### Ruta y cómo se llega

**Administración**, **Configuración fiscal**: `/administracion/fiscal`.

### Qué muestra

El aviso «La configuración está completa.» o **Todavía no se puede facturar** con lo que falta; el aviso de vencimiento del certificado; la fecha de los catálogos del SAT; y las pestañas que permite su rol.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Emisor**: **Guardar emisor** | Guarda RFC, nombre, régimen y ambiente | Al configurar | Administrar el emisor, el certificado de sello y las credenciales del proveedor <!-- permiso: fis.emisor.administrar --> | «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |
| **Guardar lugar de expedición** | Guarda **Código postal** y **Zona horaria** | Al configurar | El del emisor | El error sale en el campo |
| **Cargar certificado** (**Certificados**) | Carga `.cer`, `.key` y contraseña, con la confirmación de que es de sello (archivos de hasta 64 KB) | Alta o renovación | El del emisor | «La llave no abre con esa contraseña, o el archivo de la llave no es válido.» <!-- error: fis.certificado.contrasena_incorrecta --> |
| **Retirar** (**Retirar certificado**) | Retira el certificado y borra su llave | Certificado que ya no se usa | El del emisor | «El certificado ya está retirado.» <!-- error: fis.certificado.transicion_invalida --> |
| **Guardar llave** y **Probar** (**Proveedor de timbrado**) | Guarda la llave (no se vuelve a mostrar) y el **Id del emisor en CFDI Express**; **Probar** comprueba la conexión | Al configurar o cambiar la llave | El del emisor | «Falta configurar el proveedor de timbrado.» <!-- error: fis.proveedor.no_configurado --> |
| **Asignar clave** / **Editar** (**Claves**) | Asigna **Clave de producto o servicio**, **Clave de unidad (opcional)** y **Objeto de impuesto (opcional)** a una **Categoría** o un **Concepto**; **Guardar clave** | Productos nuevos | Administrar las claves del SAT por concepto y categoría y las correspondencias de unidades, impuestos y formas de pago <!-- permiso: fis.clave.administrar --> | «Elige la clave de producto o servicio.» |
| **Capturar** / **Editar** (**Unidades**, **Impuestos**, **Formas de pago**) | Relaciona lo del negocio con el SAT; en impuestos, **Tipo de factor** y **Tasa o cuota** con punto y hasta seis decimales; **Guardar** | Cuando diga **Sin correspondencia** | El de claves | «Elige la clave del SAT.» |

El aviso «El certificado vence en…» avisa con anticipación; cargue el nuevo antes de la fecha.
