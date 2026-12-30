# Referencia por pantalla: configuración de la sucursal

Todas se abren desde **Administración** en el menú principal y están en **Más opciones**; la pantalla abierta se muestra además como pestaña.

En las tablas con renglones: un clic marca el renglón, doble clic o Enter lo abre, las flechas, Inicio, Fin, Re Pág y Av Pág mueven la selección. El interruptor **Ver 50 filas** muestra 50 renglones por página; apagado, muestra los que caben en la ventana. Abajo, **Primero**, **Anterior**, **Siguiente** y **Último** cambian de página. Un panel o un cuadro de confirmación se cierra con Esc o con la X.

## Parámetros

### Ruta y cómo se llega

Administración > Más opciones > **Parámetros**: `/administracion/parametros`.

### Qué muestra

Columnas **Parámetro**, **Descripción**, **Valor efectivo**, **Nivel** (Organización, Empresa, Sucursal o Valor por omisión) y **Acciones**. Un valor vacío se ve como «—» y una elección pendiente como «Sin elegir».

### Botones y opciones

| Botón u opción                                   | Qué hace                                                                                                                                                                      | Cuándo se usa               | Permiso                                                                         | Si falla                                                          |
| ------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------- | ------------------------------------------------------------------------------- | ----------------------------------------------------------------- |
| **Buscar por nombre o código**                   | Filtra por código o descripción, sin distinguir acentos, y muestra cuántos coinciden en lugar de los botones de página; Enter abre la coincidencia si es una sola y Esc borra | Para encontrar un parámetro | Editar parámetros y catálogos generales <!-- permiso: core.parametro.editar --> | «Ningún parámetro coincide», con el botón **Borrar búsqueda**     |
| **Módulo**                                       | Muestra los de un módulo o **Todos los módulos**                                                                                                                              | Para acotar la lista        | El mismo                                                                        | «No hay parámetros en este módulo», con **Ver todos los módulos** |
| **Editar**                                       | Abre el panel del parámetro                                                                                                                                                   | Para cambiar su valor       | El mismo                                                                        | Ver mensajes abajo                                                |
| **Guardar en empresa** / **Guardar en sucursal** | Guarda el valor propio de ese nivel                                                                                                                                           | Al cambiar el valor         | El mismo                                                                        | «El valor no es del tipo que pide este parámetro.»                |
| **Quitar excepción**                             | Borra el valor propio del nivel, previa confirmación; rige el superior o el de omisión                                                                                        | Para volver atrás           | El mismo                                                                        | «Este parámetro no admite una excepción en ese nivel.»            |
| **Recargar**                                     | Vuelve a leer el parámetro y descarta lo escrito                                                                                                                              | Si otra persona lo cambió   | El mismo                                                                        | «No existe o no tiene acceso.»                                    |
| **Reintentar**                                   | Vuelve a pedir la lista                                                                                                                                                       | Si la lista no cargó        | El mismo                                                                        | El mensaje del error                                              |
| **Cerrar**                                       | Cierra el panel                                                                                                                                                               | Al terminar                 | El mismo                                                                        | No aplica                                                         |

Sin permiso, la pantalla dice «No tienes permiso para editar parámetros» y ofrece **Volver al inicio**.

### Campos y filtros

El panel muestra la descripción, el **Código**, el **Valor efectivo**, el **Nivel del valor efectivo** y el **Valor por omisión**. Por cada nivel permitido dice «Excepción: …» o «Sin excepción en este nivel.» y ofrece **Valor para empresa** o **Valor para sucursal** (obligatorio para guardar). Según el parámetro es una lista **Sí** o **No**, una lista de opciones, una lista por nombre (almacén o lista de precios) o un campo de texto o número. Donde hay mínimo y máximo se indica, como «Entre 1 y 100.».

El nivel Organización solo se consulta: «Este valor rige para toda la organización: cambiarlo o quitarlo exige permiso con alcance de organización y no se hace desde la aplicación. Configure el valor de su empresa o sucursal.»

Mensajes al guardar:

- «Escriba un valor.» si quedó vacío.
- «Escriba un número válido.», «Escriba un número entero, sin decimales.», «El valor no puede ser menor que …», «El valor no puede ser mayor que …» (con el límite).
- «Elija una de las opciones de la lista.»
- «El valor está fuera del rango permitido para este parámetro.»
- «Eso ya no está disponible: no existe, está inactivo o es de otra empresa o sucursal. Elija otro de la lista.»
- Si no hay nada que elegir: «Todavía no hay almacén que elegir. Créalo primero en Existencias → Almacenes.» (o el texto equivalente para almacén no vendible o lista de precios).
- En una lista por nombre puede verse «Consultando el nombre…», «No se pudo leer el nombre», «Ya no está disponible» o «Valor guardado: …».
- Al guardar o quitar: «Parámetro guardado» o «Excepción quitada».

### Atajos de teclado

Alt+B lleva al buscador.

### Parámetros disponibles

Niveles: E = empresa, S = sucursal, O = organización (solo consulta).

| Parámetro                                      | Nivel   | De origen                   | Qué hace                                                                                                                                                                                                                               |
| ---------------------------------------------- | ------- | --------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `cat.importacion.impuestos_por_omision`        | E       | vacío                       | Claves de impuestos, separadas por barra vertical, que reciben los productos nuevos de una importación cuya celda de impuesto venga vacía. Solo afecta importaciones.                                                                  |
| `com.tolerancia_recepcion`                     | S       | 0                           | Porcentaje de más (0 a 100) que se puede recibir de una compra sin autorización.                                                                                                                                                       |
| `com.danados_destino`                          | S       | soloDiferencia              | Lo que llega dañado: con soloDiferencia solo se anota; con noVendible entra a un almacén no vendible al mismo costo.                                                                                                                   |
| `com.almacen_danados`                          | S       | vacío                       | Almacén no vendible que recibe lo dañado. Vacío: se indica en cada línea de la recepción.                                                                                                                                              |
| `com.tolerancia_documento_proveedor`           | S       | 0                           | Importe, sin impuestos, que puede diferir el documento del proveedor de lo recibido o devuelto sin autorización.                                                                                                                       |
| `core.autorizacion.autoautorizacion_permitida` | E       | No                          | Con Sí, quien pide una autorización puede aprobarla él mismo si tiene el permiso.                                                                                                                                                      |
| `core.autorizacion.vigencia_minutos`           | O, E, S | 30                          | Minutos (1 a 1440) que dura una solicitud de autorización antes de vencer.                                                                                                                                                             |
| `core.archivo.tamano_maximo_mb`                | O, E, S | 10                          | Tamaño máximo, en megabytes (1 a 100), de un archivo que se adjunta.                                                                                                                                                                   |
| `core.avisos.dias_leidos`                      | E       | vacío                       | Días que se conservan los avisos ya leídos por todos. Vacío: solo se borran los caducados.                                                                                                                                             |
| `crm.recordatorio_dias`                        | E, S    | 1                           | Días antes (0 a 30) en que una tarea o cotización se considera por vencer.                                                                                                                                                             |
| `crm.seguimiento_vencidas_dias`                | E, S    | 30                          | Días (0 a 365) que una cotización vencida sigue en la lista de seguimiento.                                                                                                                                                            |
| `crm.tarea_automatica_por_vencer`              | E, S    | No                          | Con Sí, se crea una tarea de seguimiento por cada cotización por vencer.                                                                                                                                                               |
| `fin.dias_gracia`                              | E       | 0                           | Días (0 a 365) después del vencimiento de un documento antes de bloquear el crédito del cliente.                                                                                                                                       |
| `fis.certificado_alerta_dias`                  | E       | 60                          | Días antes del vencimiento del certificado de sello en que se avisa. Un valor menor que 30 se toma como 30.                                                                                                                            |
| `fis.alerta_cola_horas`                        | S       | 12                          | Horas sin timbrar del comprobante más antiguo de la cola antes de avisar.                                                                                                                                                              |
| `fis.ajuste_centavos_maximo`                   | E       | vacío                       | Diferencia máxima, en pesos, que se ajusta para cuadrar el comprobante con la venta. Vacío: no ajusta.                                                                                                                                 |
| `fis.facturar_credito`                         | E       | No                          | Con Sí, se puede facturar una venta a crédito.                                                                                                                                                                                         |
| `fis.global_periodicidad`                      | E       | vacío                       | Periodicidad de la factura global: diaria o mensual. Vacío: no se emite factura global.                                                                                                                                                |
| `fis.global_automatica`                        | E       | No                          | Hoy no produce ningún efecto: el sistema no lo consulta.                                                                                                                                                                               |
| `fis.global_maximo_documentos`                 | E       | 1000                        | Ventas como máximo en una factura global; las demás van en otra parte del mismo periodo.                                                                                                                                               |
| `fis.egreso_tipo_relacion`                     | E       | vacío                       | Tipo de relación (01 o 03) de la nota de crédito por devolución con su factura. Vacío: no se emite.                                                                                                                                    |
| `fis.egreso_uso_cfdi`                          | E       | vacío                       | Uso del CFDI de la nota de crédito por devolución de una factura con nombre. Vacío: no se emite.                                                                                                                                       |
| `fis.egreso_forma_pago`                        | E       | vacío                       | Con factura, la nota de crédito usa la forma de pago de la factura. Vacío: no se emite. Los tres parámetros de nota de crédito deben tener valor.                                                                                      |
| `fis.tolerancia_centavos`                      | E       | 1                           | Centavos de diferencia que se admiten por comprobante entre el total del proveedor de timbrado y el armado.                                                                                                                            |
| `inv.negativo_permitido`                       | S       | No                          | Con Sí, se puede dar salida sin existencia, con autorización de quien tenga el permiso de autorizarlo.                                                                                                                                 |
| `inv.red.minutos_atraso`                       | E       | vacío                       | Se usa al consultar existencias de otras sucursales, que este manual no cubre.                                                                                                                                                         |
| `pos.tolerancia_diferencia`                    | S       | 0                           | Importe de diferencia por forma de pago que el corte de caja acepta sin autorización.                                                                                                                                                  |
| `rep.periodo_maximo_dias`                      | E       | 93                          | Días máximos (1 a 3650) del periodo de un reporte en pantalla.                                                                                                                                                                         |
| `rep.periodo_maximo_exportacion_dias`          | E       | 1100                        | Días máximos del periodo de una exportación.                                                                                                                                                                                           |
| `rep.filas_en_linea`                           | E       | 5000                        | Filas máximas (100 a 100000) de una exportación que se entrega al momento; con más se prepara en segundo plano.                                                                                                                        |
| `rep.filas_maximas_hoja`                       | E       | 200000                      | Filas máximas de una exportación a hoja de cálculo (1000 a 1000000).                                                                                                                                                                   |
| `rep.filas_maximas_pdf`                        | E       | 5000                        | Filas máximas de una exportación a PDF (100 a 100000).                                                                                                                                                                                 |
| `rep.exportacion_horas`                        | E       | 72                          | Horas (1 a 720) que se conserva el archivo de una exportación terminada.                                                                                                                                                               |
| `rep.antiguedad.rangos`                        | E       | vacío                       | Rangos de días vencidos de la antigüedad de saldos, separados por coma, como 1-30,31-60,61+. Vacío: ese reporte no se emite.                                                                                                           |
| `syn.emergencia.minutos_sin_latido`            | E, S    | vacío                       | Se usa en el servidor central, no en la sucursal; este manual no lo cubre.                                                                                                                                                             |
| `syn.version.confirmar_si_cambian_pct`         | S       | vacío                       | Porcentaje (0 a 100) de precios que cambian por encima del cual una versión del central espera confirmación. Vacío: se aplica sin pedirla.                                                                                             |
| `tal.presupuesto_vigencia_dias`                | E, S    | vacío                       | Días (1 a 365) que vale un presupuesto, contando hoy. Vacío: no se envía ningún presupuesto.                                                                                                                                           |
| `tal.autorizacion_exigir_firma`                | E, S    | Sí                          | Con Sí, la autorización presencial del cliente exige el archivo de su firma.                                                                                                                                                           |
| `tal.autorizacion_medios`                      | E       | presencial,telefono,mensaje | Medios por los que el cliente puede autorizar, separados por coma.                                                                                                                                                                     |
| `tal.almacen_surtido`                          | S       | vacío                       | Almacén del que se surte el taller. Vacío: el de venta y, si tampoco, el único almacén vendible.                                                                                                                                       |
| `tal.concepto_mano_obra_libre`                 | E       | vacío                       | Concepto del catálogo que se usa para la mano de obra libre. Se captura su identificador interno (no es el código del producto) y ninguna pantalla lo muestra: pídalo a quien administra el sistema. Vacío: no hay mano de obra libre. |
| `tal.diagnostico_cobrar_al_rechazar`           | E, S    | No                          | Con Sí, se cobra el diagnóstico cuando el cliente rechaza todo el presupuesto.                                                                                                                                                         |
| `tal.concepto_diagnostico`                     | E, S    | vacío                       | Concepto del cargo por diagnóstico; debe ser de tipo Concepto, estar activo y tener precio, o el cargo no se agrega. Se captura su identificador interno, que ninguna pantalla muestra: pídalo a quien administra el sistema.          |
| `tal.calidad_revision_independiente`           | S       | Sí                          | Con Sí, quien trabajó en la orden no puede liberar su control de calidad.                                                                                                                                                              |
| `tal.garantia_mano_obra_dias`                  | E       | vacío                       | Días de garantía que se proponen para la mano de obra. Vacío: no se propone.                                                                                                                                                           |
| `tal.garantia_mano_obra_uso`                   | E       | vacío                       | Kilómetros u horas de garantía que se proponen para la mano de obra.                                                                                                                                                                   |
| `tal.garantia_refaccion_dias`                  | E       | vacío                       | Días de garantía que se proponen para las refacciones.                                                                                                                                                                                 |
| `tal.garantia_refaccion_uso`                   | E       | vacío                       | Kilómetros u horas de garantía que se proponen para las refacciones.                                                                                                                                                                   |
| `ven.almacen_venta`                            | S       | vacío                       | Almacén del que sale la venta cuando la línea no indica uno. Sin él y sin almacén en la línea, la venta se rechaza.                                                                                                                    |
| `ven.lista_precio_por_omision`                 | E, S    | vacío                       | Lista de precios de los clientes que no tienen una propia; también se usa en el alta urgente de productos.                                                                                                                             |
| `ven.cotizacion_vigencia_dias`                 | E, S    | vacío                       | Días (1 a 3650) que vale una cotización. Vacío: no se puede cotizar.                                                                                                                                                                   |
| `ven.cotizacion_publico_general`               | E       | No                          | Con Sí, se puede cotizar a Público en general.                                                                                                                                                                                         |
| `ven.cancelacion_dias`                         | E, S    | vacío                       | Días (0 a 3650) en que se puede cancelar una venta. Vacío: solo el mismo día.                                                                                                                                                          |
| `ven.devolucion_dias`                          | E, S    | vacío                       | Días en que se acepta una devolución sin autorizar el plazo. Vacío: no se revisa el plazo.                                                                                                                                             |
| `ven.almacen_no_vendible`                      | S       | vacío                       | Almacén al que regresa una pieza devuelta como no vendible cuando la línea no indica uno.                                                                                                                                              |

## Catálogos generales

### Ruta y cómo se llega

Administración > Más opciones > **Catálogos**: `/administracion/catalogos`.

### Qué muestra

El título **Catálogos generales**, los selectores **Catálogo** (**Monedas**, **Formas de pago**, **Motivos**, **Divisiones territoriales**) y **Mostrar** (**Todos**, **Activos**, **Inactivos**) y la tabla con **Clave**, **Descripción**, **Estado** y **Acciones**. Motivos agrega **Tipo**; Formas de pago, **Tipo** y **Pide folio**; Divisiones territoriales, **Nivel**.

### Botones y opciones

| Botón u opción                           | Qué hace                                                                | Cuándo se usa             | Permiso                                                                         | Si falla                                                                            |
| ---------------------------------------- | ----------------------------------------------------------------------- | ------------------------- | ------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------- |
| **Nuevo elemento**                       | Abre el alta en el catálogo elegido                                     | Para agregar              | Editar parámetros y catálogos generales <!-- permiso: core.parametro.editar --> | «Ya existe un elemento con esa clave en este catálogo.»                             |
| **Editar**                               | Abre el elemento                                                        | Para corregir             | El mismo                                                                        | «No existe o no tiene acceso.»                                                      |
| **Crear elemento** / **Guardar cambios** | Guarda                                                                  | Al terminar la captura    | El mismo                                                                        | «Elija un tipo de la lista: ningún módulo usa ese.»                                 |
| **Cancelar**                             | Cierra sin guardar                                                      | Para descartar            | El mismo                                                                        | No aplica                                                                           |
| **Desactivar**                           | Deja de ofrecerlo en pantallas nuevas, previa confirmación; no se borra | Cuando ya no se usa       | El mismo                                                                        | «No se puede desactivar: ya se usa en documentos o configuraciones. Déjelo activo.» |
| **Reactivar**                            | Lo vuelve a ofrecer                                                     | Para recuperarlo          | El mismo                                                                        | El mensaje del error                                                                |
| **Recargar**                             | Vuelve a leer el elemento                                               | Si otra persona lo cambió | El mismo                                                                        | «No existe o no tiene acceso.»                                                      |
| **Reintentar**                           | Vuelve a pedir la lista                                                 | Si no cargó               | El mismo                                                                        | El mensaje del error                                                                |

Sin permiso dice «No tienes permiso para editar los catálogos». Si el catálogo está vacío, «Este catálogo no tiene elementos».

### Campos y filtros

- **Clave** y **Descripción**, obligatorias: «Escribe la clave.», «Escriba la descripción.».
- Motivos: **Tipo de motivo**, obligatorio: «Elija el tipo de la lista.». Los tipos que ofrece dependen de los módulos: Movimiento de caja; Ajuste de inventario; Cancelación de venta, Devolución de venta, Devolución de anticipo, Pérdida de cotización; Devolución a proveedor, Corrección de recepción, Cancelación de requisición, Rechazo de requisición, Cancelación de orden de compra, Cierre de orden de compra, Cancelación de documento del proveedor; Reversa de abono, Reversa de saldo inicial, Forma de pago a proveedor, Reversa de pago a proveedor; Pérdida de oportunidad. Un tipo que ningún módulo usa se ve con «(ningún módulo lo usa hoy)».
- Formas de pago: **Tipo de forma de pago** (**Efectivo**, **Electrónico (tarjeta, transferencia)**, **Otro**), obligatorio, y la casilla **Pide el folio de aprobación de la terminal**.
- Divisiones territoriales: **Nivel** e **Identificador de la división superior (opcional)**.

Un elemento inactivo muestra «Este elemento está inactivo: no se ofrece en las pantallas nuevas, pero se conserva su historia.». Con turnos de caja abiertos no se cambia la forma de pago en efectivo: «No se puede cambiar cuál es la forma de pago en efectivo mientras haya turnos de caja abiertos. Se hace al cerrar los turnos.». Avisos al guardar: «Elemento creado», «Elemento guardado», «Elemento desactivado», «Elemento reactivado».

### Atajos de teclado

No tiene atajos propios.

## Series de folios

### Ruta y cómo se llega

Administración > Más opciones > **Series de folios**: `/administracion/series`.

### Qué muestra

Las series de la sucursal: **Tipo de documento**, **Prefijo**, **Siguiente**, **Longitud**, **Estado** (Activa o Inactiva) y **Acciones**.

### Botones y opciones

| Botón u opción                        | Qué hace                | Cuándo se usa              | Permiso                                                               | Si falla                                                                                                |
| ------------------------------------- | ----------------------- | -------------------------- | --------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------- |
| **Nueva serie**                       | Abre el alta            | Cuando falta una serie     | Administrar series de folios <!-- permiso: core.folio.administrar --> | «Ya hay una serie para esta sucursal y este tipo de documento.»                                         |
| **Editar**                            | Abre la serie           | Para corregir o desactivar | El mismo                                                              | «La serie ya entregó folios: su prefijo y su longitud no se cambian. Cree otra serie o desactive esta.» |
| **Crear serie** / **Guardar cambios** | Guarda                  | Al terminar                | El mismo                                                              | «Otra serie de la empresa ya usa ese prefijo.»                                                          |
| **Cancelar**                          | Cierra sin guardar      | Para descartar             | El mismo                                                              | No aplica                                                                                               |
| **Recargar**                          | Vuelve a leer la serie  | Si otra persona la cambió  | El mismo                                                              | «No existe o no tiene acceso.»                                                                          |
| **Reintentar**                        | Vuelve a pedir la lista | Si no cargó                | El mismo                                                              | El mensaje del error                                                                                    |

Sin permiso dice «No tienes permiso para administrar series». Sin series, «Todavía no hay series».

### Campos y filtros

- **Tipo de documento**: obligatorio al crear («Escriba el tipo de documento.»), no se cambia después. Se escribe la clave del documento: ven.documento (venta), ven.cotizacion, ven.devolucion, ven.anticipo, pos.corte (corte de caja), com.compra, com.recepcion, com.devolucion, com.requisicion, com.orden (orden de compra), fin.abono, fin.pago_proveedor, inv.conteo, inv.ajuste, inv.traspaso, fis.ingreso (factura), fis.global, fis.egreso (nota de crédito), tal.orden (orden de taller).
- **Prefijo**: obligatorio, hasta 10 caracteres y sin terminar en dígito; si no, «Revisa los datos: alguno no es válido.» seguido del motivo.
- **Siguiente folio**: entero de 1 en adelante («El siguiente folio debe ser un número entero de 1 en adelante.»); al editar no puede retroceder: «El siguiente folio no puede ser menor que el actual: los folios no se reutilizan.». La ayuda dice «Solo puede avanzar: el folio vigente es …».
- **Longitud**: cifras del número, rellenadas con ceros; entero de 1 a 18 («La longitud debe ser un número entero de 1 en adelante.»). Una serie nueva propone 6.
- **Serie activa**: solo al editar.

Si una serie necesaria está inactiva o falta, al hacer el documento verá «No hay una serie de folios activa para este documento en la sucursal. Pida al administrador que la active en Series.». Las series internas de inventario y la de taller se crean solas. Avisos: «Serie creada», «Serie guardada».

### Atajos de teclado

No tiene atajos propios.

## Módulos

### Ruta y cómo se llega

Administración > Más opciones > **Módulos**: `/administracion/modulos`.

### Qué muestra

Cada módulo con sus siglas (la pantalla no muestra un nombre largo), **Habilitado** o **Deshabilitado**, **Obligatorio** cuando aplica y «Requiere: …» o «Sin dependencias».

| Siglas | De qué trata                           | Requiere      |
| ------ | -------------------------------------- | ------------- |
| CORE   | Núcleo (obligatorio)                   | ninguno       |
| SYN    | Sincronización y equipos (obligatorio) | CORE          |
| TER    | Clientes y proveedores                 | CORE, CAT     |
| CAT    | Catálogo                               | CORE          |
| INV    | Inventarios                            | CAT           |
| COM    | Compras                                | TER, INV      |
| VEN    | Ventas                                 | TER, CAT      |
| POS    | Caja                                   | VEN           |
| FIN    | Finanzas operativas                    | TER           |
| CRM    | Seguimiento de clientes                | TER           |
| REP    | Reportes                               | CORE          |
| FIS    | Facturación                            | VEN           |
| AUT    | Automotriz                             | CAT, TER      |
| TAL    | Taller                                 | TER, CAT, VEN |

### Botones y opciones

| Botón u opción   | Qué hace                                              | Cuándo se usa       | Permiso                                                                  | Si falla                                                                         |
| ---------------- | ----------------------------------------------------- | ------------------- | ------------------------------------------------------------------------ | -------------------------------------------------------------------------------- |
| **Habilitar**    | Enciende el módulo en la empresa, previa confirmación | Cuando se va a usar | Habilitar y deshabilitar módulos <!-- permiso: core.modulo.habilitar --> | «No se puede habilitar: antes hay que habilitar los módulos de los que depende.» |
| **Deshabilitar** | Apaga el módulo, previa confirmación; no borra datos  | Cuando ya no se usa | El mismo                                                                 | «No se puede deshabilitar: otros módulos habilitados dependen de este.»          |
| **Actualizar**   | Vuelve a pedir la lista                               | Tras un error       | El mismo                                                                 | El mensaje del error                                                             |

Los módulos obligatorios no tienen botón. Si hay trabajo abierto verá «No se puede deshabilitar: el módulo tiene procesos abiertos. Ciérrelos primero.», con la lista de pendientes (de caja: turnos abiertos; de finanzas: documentos por cobrar o por pagar con saldo y saldos a favor; de facturación: comprobantes en cola, por confirmar o en cancelación; de inventarios: traspasos sin cerrar, conteos y ajustes sin resolver, reservas activas y existencias negativas sin regularizar; de taller: órdenes de servicio abiertas). Un módulo no contratado en la licencia responde «No se pudo completar la operación porque no cumple una regla.». Sin permiso dice «No tienes permiso para habilitar módulos». Mientras carga, «Cargando módulos…».

La confirmación de **Deshabilitar** advierte: el módulo «dejará de estar disponible: sus pantallas y operaciones responderán que está deshabilitado. Si otro módulo lo necesita o tiene procesos abiertos, no se podrá.».

### Campos y filtros

No tiene campos ni filtros.

### Atajos de teclado

No tiene atajos propios.

## Licencia

### Ruta y cómo se llega

Administración > Más opciones > **Licencia**: `/administracion/licencia`, o **Ver la licencia** en el aviso de arriba.

### Qué muestra

**Estado** (**Activa** o **Sin licencia**), **Número**, **Organización** y **Contacto** («Sin dato» si no hay); la tabla **Derechos** (**Derecho**, **Alcance**, **Usado**, **Tope**, **Modalidad** como Renta, Pago único, Prueba o Cortesía, **Hasta** («No vence» si no tiene fecha), **Estado**: Por iniciar, Vigente, Por vencer, En gracia o Vencido); y **Reloj del servidor** (**Lectura** Normal, Atrasado o Dudoso, **Fecha efectiva**, **Última hora confiable**, **Mayor hora vista**, **Días operados desde la hora confiable**). Sin derechos dice «No hay derechos que mostrar.». Los avisos de vencimiento del servidor aparecen arriba, con el derecho, la fecha y el contacto.

### Botones y opciones

| Botón u opción           | Qué hace                                                    | Cuándo se usa                | Permiso                                                                         | Si falla                                                                                                                                      |
| ------------------------ | ----------------------------------------------------------- | ---------------------------- | ------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| **Actualizar**           | Vuelve a leer la licencia                                   | Si no cargó                  | Editar parámetros y catálogos generales <!-- permiso: core.parametro.editar --> | El mensaje del error                                                                                                                          |
| **Archivo de licencia**  | Comprueba el archivo y muestra lo que traería, sin instalar | Al recibir una licencia      | Habilitar y deshabilitar módulos <!-- permiso: core.modulo.habilitar -->        | «El archivo de licencia no es válido. La licencia instalada no cambió.» <!-- error: core.licencia.no_valida -->                               |
| **Confirmar e instalar** | Instala la licencia comprobada                              | Tras revisar la propuesta    | El mismo                                                                        | «El archivo no sustituye a la licencia instalada: el número solo sube. La instalada no cambió.» <!-- error: core.licencia.numero_anterior --> |
| **Cancelar**             | Descarta la propuesta                                       | Si no es el archivo correcto | El mismo                                                                        | No aplica                                                                                                                                     |

Junto al mensaje de rechazo, el servidor explica el motivo. Si el archivo no se puede leer: «No se pudo leer el archivo elegido.». Si no se sabe el resultado: «No se supo si la licencia quedó instalada.» y «Vuelva a confirmar: instalar el mismo archivo otra vez no cambia nada.». Al instalar verá «Licencia … instalada», con su número. Sin permiso de ver: «No tienes permiso para ver la licencia».

### Campos y filtros

**Archivo de licencia** es el único campo. La propuesta muestra número, fecha de emisión, contacto y derechos, con «Comprobada: todavía no está instalada.».

### Atajos de teclado

Al aparecer la propuesta el foco queda en **Cancelar**; Esc sobre sus botones la descarta.

## Versiones en espera

### Ruta y cómo se llega

Administración > Más opciones > **Versiones en espera**: `/administracion/versiones-en-espera`.

### Qué muestra

El «Umbral de confirmación: … %.» y una lista con «Versión … de Empresa» o «de Automotriz», «Proporción: … %», «… de … precios cambian» (o «Precios que cambian: sin dato») y «En espera desde …». Sin versiones: «No hay versiones en espera». Sin umbral: «Umbral sin capturar: las versiones se aplican sin pedir confirmación.», con el enlace **Capturarlo en Parámetros** si puede editarlos.

### Botones y opciones

| Botón u opción       | Qué hace                                           | Cuándo se usa            | Permiso                                                                                                                     | Si falla                                                                                         |
| -------------------- | -------------------------------------------------- | ------------------------ | --------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------ |
| **Actualizar**       | Vuelve a leer la lista                             | Para ver lo más reciente | Confirmar o rechazar en la sucursal una versión del central que espera confirmación <!-- permiso: syn.version.confirmar --> | El mensaje del error                                                                             |
| **Confirmar**        | Aplica la versión ya, previa confirmación          | Tras revisar los cambios | El mismo                                                                                                                    | «Ya no está en espera: llegó una más nueva o alguien la resolvió. La lista ya está actualizada.» |
| **Rechazar**         | Abre el formulario del motivo                      | Si no debe aplicarse     | El mismo                                                                                                                    | El mensaje del error                                                                             |
| **Rechazar versión** | Rechaza; la sucursal sigue con la versión anterior | Con el motivo escrito    | El mismo                                                                                                                    | «Escriba el motivo del rechazo.»                                                                 |
| **Cancelar**         | Cierra el formulario del motivo                    | Para arrepentirse        | El mismo                                                                                                                    | No aplica                                                                                        |

Sin permiso dice «No tiene permiso para confirmar versiones». Mientras carga, «Cargando versiones…». Avisos: «Versión … de … confirmada: los precios cambian ya en esta sucursal.» y «Versión … de … rechazada: la sucursal sigue vendiendo con la versión anterior.».

### Campos y filtros

**Motivo del rechazo**, obligatorio y de 500 caracteres como máximo. No hay filtros.

### Atajos de teclado

Esc dentro del motivo cancela el rechazo.
