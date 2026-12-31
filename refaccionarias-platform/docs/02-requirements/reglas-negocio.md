# Reglas de negocio

Fase 2 — 2026-11-29

Cada regla tiene un módulo dueño. Las reglas RN-01 a RN-28 de las fuentes se conservan con su referencia; su texto literal no pudo verificarse contra el FRD, que no está en el repositorio (DEC-039). **Clase**: G = general, válida para cualquier giro; L = localización (México); A = giro automotriz; T = taller.

Estado: CONFIRMADO = está en las fuentes sin contradicción; PROPUESTO = regla nueva del análisis o que depende de un supuesto (se cita la DEC); PENDIENTE = falta dato del negocio.

## 1. Núcleo (CORE)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-CORE-001 | Todo dato de operación pertenece a una empresa y a una sucursal. Ninguna consulta de operación se ejecuta sin ese filtro | G | D-05 §1 | CONFIRMADO |
| BR-CORE-002 | La empresa y la sucursal de una operación se toman de la sesión autenticada, nunca de lo que envía el cliente | G | D-05 §1 | CONFIRMADO |
| BR-CORE-003 | Las acciones sensibles (cancelar, ajustar, autorizar, cambiar precio, reabrir) exigen permiso y quedan en bitácora con usuario, fecha, hora, entidad, acción y valores anterior y nuevo | G | RN-28 | CONFIRMADO |
| BR-CORE-004 | Una acción fuera de política solo procede con una autorización registrada: quién solicita, quién autoriza, motivo y momento | G | RN-12, RN-28 | CONFIRMADO |
| BR-CORE-005 | Las operaciones confirmadas no se borran ni se editan. Se corrigen con cancelación, devolución o movimiento compensatorio | G | DEC-020 | CONFIRMADO |
| BR-CORE-006 | Los folios son consecutivos por sucursal y serie, sin huecos generados por el sistema y sin colisiones. Folio legible, folio provisional e identificador global son tres datos distintos | G | D-05 §1 | CONFIRMADO |
| BR-CORE-007 | Cada operación nace con un identificador global único y con su origen: empresa, sucursal, terminal, usuario, fecha y hora como instante universal, que con la zona de la sucursal basta, y versión del contrato del evento (precisada por DEC-194, SC-018) | G | D-05 §1; DEC-194 | CONFIRMADO |
| BR-CORE-008 | Un módulo solo se habilita si sus dependencias obligatorias están habilitadas. Deshabilitarlo impide operaciones nuevas y conserva los datos consultables | G | D-01 §6.5, D-15 §3.2 | CONFIRMADO |
| BR-CORE-009 | La configuración y los catálogos distribuidos se aplican por versión completa; una versión parcial nunca queda activa | G | D-02 §7.5, RN-24 | CONFIRMADO |
| BR-CORE-010 | Las contraseñas se guardan con algoritmo de derivación resistente; los secretos viven fuera del código y del repositorio | G | D-05 §8 | CONFIRMADO |
| BR-CORE-011 | Nadie autoriza la excepción que solicitó. La autoautorización solo es posible si un parámetro de empresa la permite, y queda marcada | G | Análisis | CONFIRMADO (DEC-204, SC-021) |
| BR-CORE-012 | La bitácora es de solo inserción; no existe operación para modificarla o borrarla | G | Análisis, deriva de RN-28 | CONFIRMADO (DEC-204, SC-021) |
| BR-CORE-013 | Un parámetro definido en la sucursal prevalece sobre el de la empresa, y este sobre el de la organización, solo si el parámetro admite excepción en ese nivel | G | D-01 §6.4 | CONFIRMADO |

## 2. Sincronización y dispositivos (SYN)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-SYN-001 | Un usuario válido en una terminal no autorizada no puede operar. Cada petición lleva la identidad del usuario y la del dispositivo | G | D-05 §2 | CONFIRMADO |
| BR-SYN-002 | El enrolamiento usa un código de un solo uso de 8 dígitos que vence a los 15 minutos | G | D-02 §13 | CONFIRMADO |
| BR-SYN-003 | El tipo de terminal limita los módulos que puede abrir | G | D-05 §2 | CONFIRMADO |
| BR-SYN-004 | Recibir dos veces la misma operación no la duplica: se reconoce por su identificador global | G | D-01 §10 | CONFIRMADO |
| BR-SYN-005 | Cada dato tiene un dueño. Operaciones: la sucursal que las generó. Catálogos, precios y configuración: el nivel central. El que no es dueño no modifica | G | D-01 §10.4 | CONFIRMADO |
| BR-SYN-006 | Una operación hecha sin servidor usa folio provisional reconciliable; al sincronizar no se duplica folio ni timbrado | G | RN-23 | CONFIRMADO (aplica a V2) |
| BR-SYN-007 | La replicación bidireccional de tablas no se usa como mecanismo principal | G | DEC-004 | CONFIRMADO |

## 3. Terceros (TER)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-TER-001 | Una persona o empresa existe una sola vez por empresa, aunque sea cliente, proveedor y prospecto a la vez. Dos terceros con el mismo identificador fiscal no genérico se tratan como duplicado | G | D-15 §3.2 C | PROPUESTO |
| BR-TER-002 | Un tercero con operaciones no se elimina; se inactiva | G | DEC-020 | CONFIRMADO |
| BR-TER-003 | Terceros, condiciones comerciales y crédito se administran a nivel empresa | G | DEC-029, DEC-052 | CONFIRMADO |
| BR-TER-004 | Una unidad conserva su historial cuando cambia de propietario; el propietario anterior deja de verla en su lista activa | G | D-15 §3.2 H.2 | PROPUESTO |
| BR-TER-005 | Cada empresa tiene un tercero "público en general" para ventas sin cliente identificado | G | D-07 (factura global) | CONFIRMADO |

## 4. Catálogo comercial (CAT)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-CAT-001 | El código interno (SKU) es único por empresa | G | D-02 §3.2 | CONFIRMADO |
| BR-CAT-002 | Un cambio de precio aplica a ventas nuevas; las cotizaciones vigentes conservan su precio y las ventas históricas no cambian | G | RN-25 | CONFIRMADO |
| BR-CAT-003 | Los precios por sucursal solo son válidos dentro de la política de la empresa | G | RN-26 | CONFIRMADO (aplica a V2) |
| BR-CAT-004 | Un producto o servicio con operaciones no se elimina; se desactiva o se marca descontinuado o sustituido | G | D-01 §7.1 | CONFIRMADO |
| BR-CAT-005 | Un servicio o un concepto comercial no maneja existencias ni genera movimientos de inventario | G | Análisis | PROPUESTO |
| BR-CAT-006 | Los importes de línea se calculan y guardan con seis decimales, sin llevarlos a centavos; solo los totales del documento se redondean a dos decimales, mitad hacia arriba. El total del comprobante fiscal es siempre el del documento | G | D-05 §5; DEC-142 | CONFIRMADO |
| BR-CAT-007 | La forma de expresar el precio (impuesto incluido o desglosado) es por lista de precios, con el valor de la empresa por omisión (DEC-116 y DEC-125; SC-015), y es consistente en cotización, venta y factura: un documento usa una sola lista y guarda su copia | G | D-05 §5 | CONFIRMADO |

## 5. Inventarios (INV)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-INV-001 | Los movimientos de inventario no se editan ni se borran. Un error se compensa con un movimiento contrario que referencia al original | G | RN-13 | CONFIRMADO |
| BR-INV-002 | La existencia es un saldo calculado por producto y almacén; no es un campo editable. Si el saldo guardado difiere de la suma de movimientos, se reconcilia, no se corrige a mano | G | RN-14 | CONFIRMADO |
| BR-INV-003 | Todo movimiento nace de un documento identificable (compra, venta, traspaso, ajuste, conteo, orden de servicio) | G | D-05 §6 | CONFIRMADO |
| BR-INV-004 | Una reserva no es una salida. Disponible = existencia − reservado | G | D-05 §6 | CONFIRMADO |
| BR-INV-005 | Las diferencias de conteo solo se aplican con autorización y folio | G | RN-15 | CONFIRMADO |
| BR-INV-006 | Vender o surtir sin existencia está prohibido por defecto. La excepción requiere parámetro de sucursal encendido, permiso y registro | G | RN-16, DEC-044 | CONFIRMADO |
| BR-INV-007 | La mercancía en tránsito no está disponible en el destino hasta su recepción. La salida del origen y la entrada del destino pertenecen al mismo traspaso | G | D-05 §6 | CONFIRMADO |
| BR-INV-008 | El costo es promedio ponderado por empresa y sucursal. Un cambio de costo no revalúa operaciones pasadas | G | DEC-045 | CONFIRMADO |
| BR-INV-009 | Una línea de un documento de origen produce como máximo un movimiento por cada tipo de efecto. Repetir la solicitud devuelve el movimiento ya existente | G | D-15 §7 (15), análisis | CONFIRMADO (DEC-204, SC-021) |
| BR-INV-010 | Mostrar existencia a un cliente no reserva. La reserva nace de una cotización aceptada, un pedido, un apartado o una orden autorizada, y tiene vigencia | G | RN-06 | CONFIRMADO |
| BR-INV-011 | Hay una sola fuente de existencia para todos los canales | G | RN-19 | CONFIRMADO |
| BR-INV-012 | Una reserva vencida se libera sin intervención y queda registrada | G | D-02 §4.2 | CONFIRMADO |

## 6. Compras (COM)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-COM-001 | Con bodega central activa, las compras entran a ella y las sucursales reciben por traspaso | G | DEC-009 | CONFIRMADO (fuente única; aplica a V1) |
| BR-COM-002 | Recibir más de lo comprado exige autorización | G | Análisis | CONFIRMADO (DEC-204, SC-021) |
| BR-COM-003 | Una devolución a proveedor referencia la recepción de origen y no puede exceder lo recibido | G | Análisis | CONFIRMADO (DEC-204, SC-021) |
| BR-COM-004 | Una orden de compra por encima del monto del rol requiere autorización | G | D-01 §7.4 | CONFIRMADO |
| BR-COM-005 | La recepción actualiza el costo promedio y el historial de costo por proveedor | G | D-01 §7.10 | CONFIRMADO |

## 7. Ventas (VEN) y punto de venta (POS)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-VEN-001 | Toda cotización tiene folio, vigencia y precio firme dentro de su vigencia | G | RN-07 | CONFIRMADO (la obligación de llevar vehículo pasa a BR-AUT-008) |
| BR-VEN-002 | Una cotización aceptada se convierte en venta o pedido sin recapturar y conserva líneas y precios | G | RN-08 | CONFIRMADO |
| BR-VEN-003 | Ninguna venta cobra líneas con faltante sin decidir: venta parcial, traspaso o faltante con anticipo | G | RN-11 | CONFIRMADO |
| BR-VEN-004 | Un solo descuento por línea. Entre los aplicables (cliente, producto, categoría, volumen, promoción, manual) se aplica el de mayor porcentaje; nunca se suman | G | DEC-008 | CONFIRMADO |
| BR-VEN-005 | El descuento manual respeta el límite del rol; excederlo requiere autorización. Un descuento fuera de vigencia o sobre su tope no se aplica | G | D-05 §4, RN-12 | CONFIRMADO |
| BR-VEN-006 | Un precio resultante por debajo del margen mínimo requiere autorización | G | D-05 §4 | CONFIRMADO |
| BR-VEN-007 | Cada línea guarda copia de descripción, código, precio, impuestos, tipo y monto de descuento y autorizador | G | RN-25, D-05 §4 | CONFIRMADO |
| BR-VEN-008 | Encabezado, líneas, pagos y movimientos de inventario de una venta se confirman juntos o no se confirma nada | G | D-01 §3 | CONFIRMADO |
| BR-VEN-009 | Cancelar una venta requiere autorización y motivo, y revierte inventario y pagos con operaciones compensatorias | G | D-01 §8.5 | CONFIRMADO |
| BR-VEN-010 | Las devoluciones se hacen por folio de venta y dentro del plazo de la política (dos semanas). Condiciones del producto, excepciones y forma de reembolso: por definir | G | DEC-012 | PENDIENTE en el detalle (DP-20) |
| BR-VEN-011 | Una línea marcada como surtida por su documento de origen no genera movimiento de inventario al venderse | G | Análisis (resuelve C-22) | PROPUESTO |
| BR-VEN-012 | Un anticipo no es una venta: es dinero del cliente que se aplica después a un documento o se devuelve | G | Análisis (G-ERP-05) | CONFIRMADO (DEC-204, SC-021) |
| BR-VEN-013 | No se puede devolver más cantidad que la vendida menos lo ya devuelto | G | Análisis | CONFIRMADO (DEC-204, SC-021) |
| BR-VEN-014 | Un cliente que lo exige registra la unidad del cliente (dato genérico de TER, ADR-008) en cada consumo y compra contra su límite de crédito por cliente, no por unidad | G | RN-27 | CONFIRMADO (aplica a V2); clase A → G y texto sin «flotilla» por DEC-243 (DV2-14 = A, DV2-15 = A), SC-036 |
| BR-POS-001 | No se cobra sin turno de caja abierto | G | D-01 §8.1 | CONFIRMADO |
| BR-POS-002 | Un pago electrónico no se da por aprobado hasta tener su confirmación | G | D-05 §7 | CONFIRMADO |
| BR-POS-003 | El corte es por usuario y turno; las diferencias se registran y, sobre la tolerancia, requieren autorización | G | D-05 §7 | CONFIRMADO |
| BR-POS-004 | Un turno cerrado solo se reabre con autorización y queda auditado | G | D-05 §7 | CONFIRMADO |
| BR-POS-005 | Una caja tiene un solo turno abierto a la vez | G | Análisis | PROPUESTO |

## 8. Finanzas (FIN)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-FIN-001 | El límite de crédito de un cliente es uno solo para toda la empresa | G | DEC-011 | CONFIRMADO (fuente única) |
| BR-FIN-002 | Un cliente con saldo vencido o sin crédito disponible no compra a crédito sin autorización | G | D-02 §3.10 | CONFIRMADO |
| BR-FIN-003 | Un abono no excede el saldo y se aplica a documentos concretos | G | Análisis | CONFIRMADO (DEC-204, SC-021) |
| BR-FIN-004 | Los saldos de clientes y proveedores se derivan de sus movimientos; no se editan | G | Análisis, por analogía con RN-14 | CONFIRMADO (DEC-204, SC-021) |

## 9. CRM

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-CRM-001 | Un prospecto es un tercero con rol de prospecto. Convertirlo en cliente cambia el rol; no crea otro registro | G | D-15 §3.2 B y C | PROPUESTO |
| BR-CRM-002 | Toda actividad tiene responsable, fecha compromiso y tercero relacionado | G | Análisis | PROPUESTO |
| BR-CRM-003 | Cerrar una oportunidad como perdida exige motivo | G | Análisis | PROPUESTO |
| BR-CRM-004 | El CRM consulta ventas, cotizaciones y órdenes; no las modifica | G | D-15 §3.2 B | PROPUESTO |

## 10. Fiscal México (FIS)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-FIS-001 | Si el comprador **no pidió factura**, sin datos fiscales válidos no hay factura individual y la venta se incluye en la factura global del periodo. Si **la pidió** y faltan sus datos, la operación queda **pendiente de información fiscal**: no pasa sola a público en general ni a la global (sale completando los datos, o pasándola a público en general con permiso y bitácora). La venta nunca se bloquea por esto | L | RN-17; DEC-353 | CONFIRMADO |
| BR-FIS-002 | La venta conserva un identificador único, y lo ya facturado no se vuelve a facturar. Cada abono tiene una aplicación fiscal identificable, y un importe cobrado no se incorpora dos veces a un CFDI. Una venta de público en general puede tener importes en distintas globales, conforme se reciben sus abonos. Los reintentos no duplican aplicaciones fiscales ni timbrados | L | RN-18; DEC-353 | CONFIRMADO |
| BR-FIS-003 | La devolución de una venta facturada genera una nota de crédito relacionada | L | RN-18 | CONFIRMADO |
| BR-FIS-004 | El timbrado pendiente se procesa en orden al recuperar la conexión, sin duplicar | L | D-07 §8 | CONFIRMADO |
| BR-FIS-005 | El PAC y las claves fiscales no se inventan: se configuran con datos validados por el contador | L | D-07 | CONFIRMADO |

*Nota a BR-FIS-002 (2026-12-30):* sin cambio de comportamiento; la elegibilidad del descuento por liquidación de crédito (SPEC-FIN-001 §15) depende de este estado: una venta ya facturada, individualmente o en una factura global timbrada, o con solicitud pendiente, no recibe descuento (DEC-349, IT-1348, contrato C7). La facturación sigue siendo por documento; no se introduce facturación parcial. **Precisada por DEC-353** (abajo): el descuento ya no se niega por venta completa, sino que se aplica solo a lo pendiente de facturación.

*Nota de versión de BR-FIS-001 y BR-FIS-002 (DEC-353, 2026-12-30).* Texto anterior de BR-FIS-001: «Sin datos fiscales válidos no hay factura individual; la venta se incluye en la factura global del periodo. La venta nunca se bloquea por esto». Ahora se aplica solo cuando el comprador no pidió factura. La clasificación es **por operación**, según lo que pida el comprador, y no por tener RFC en el catálogo (DEC-353 punto 1). Texto anterior de BR-FIS-002: «Un documento de venta se factura una sola vez, aunque el timbrado se reintente». Ahora se distinguen la **unicidad de la operación comercial** (el identificador de la venta, `ven_documento`) y la **unicidad de la aplicación fiscal de sus importes** (cada abono, con su relación con el CFDI, el complemento o la global que lo incorporó). La facturación parcial a voluntad, por concepto o cantidad elegidos a mano, sigue fuera. La única aplicación parcial admitida es la del flujo de efectivo: globales por lo cobrado y complementos de pago. BR-FIS-003 no cambia. Mientras no estén aprobadas y construidas las especificaciones de DEC-353 punto 13, el código conserva el comportamiento anterior (una venta, un comprobante vivo, `fis_comprobante_documento.activo`) y la venta a crédito no se factura (`fis.facturar_credito` apagado).

*Nota a BR-FIS-002 y BR-FIS-003 (DEC-355, 2026-12-30; borrador: requiere validación del contador antes del timbrado productivo):* **sin cambio del texto aprobado.** Una venta incluida en una global vigente no recibe un nominativo directo (BR-FIS-002; CP-FIS-52). Si el cliente lo pide, se abre una regularización controlada: cancelación con motivo 04 y reexpedición de la global sin esa operación, y después el nominativo. Ningún importe queda a la vez en la global vigente y en el nominativo, y ninguno se excluye dos veces. La devolución de una venta en la global sigue con nota de crédito relacionada (BR-FIS-003), sin cancelar la venta. Detalle: SPEC-FIS-001, «Enmienda DEC-355».

## 11. Extensión automotriz (AUT)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-AUT-001 | La compatibilidad se determina solo por la tabla de aplicaciones; nunca por parecido de nombre | A | RN-01 | CONFIRMADO |
| BR-AUT-002 | El motor es obligatorio antes de listar partes que dependen de la versión | A | RN-02 | CONFIRMADO |
| BR-AUT-003 | Los números de parte se comparan normalizados: mayúsculas, sin guiones, espacios ni ceros decorativos definidos por marca | A | RN-03 | CONFIRMADO |
| BR-AUT-004 | La referencia cruzada es bidireccional para buscar; la sustitución puede ser direccional | A | RN-04 | CONFIRMADO |
| BR-AUT-005 | El catálogo se importa por versión completa; reimportar no duplica | A | RN-24 | CONFIRMADO |
| BR-AUT-006 | Sin existencia en la red, la ficha no promete precio ni entrega; deriva a cotización | A | RN-05 | CONFIRMADO |
| BR-AUT-007 | Una aplicación sin revisión humana se muestra con la marca "verificar" | A | D-06 §2 | CONFIRMADO |
| BR-AUT-008 | Con la extensión automotriz activa, la cotización registra el vehículo cuando la búsqueda se hizo por vehículo | A | RN-07 | CONFIRMADO. El flujo que lleva el vehículo de la búsqueda a la cotización entra en E1 (DEC-204, SC-022): pendiente de construir |
| BR-AUT-009 | Una pieza usada es un ejemplar único y su venta registra grado y vehículo donador | A | RN-09, RN-10 | CONFIRMADO (futuro) |

## 12. Taller (TAL)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-TAL-001 | Toda orden de servicio tiene un cliente y una unidad | T | D-02 §5.1 | CONFIRMADO |
| BR-TAL-002 | La orden solo cambia de estado por las transiciones definidas en FR-TAL-011 | T | D-15 §3.2 H.3 | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-003 | No se ejecuta ni se surte ningún concepto que no esté autorizado por el cliente | T | D-02 §5.3 ("trabajos autorizados") | CONFIRMADO |
| BR-TAL-004 | Cada autorización guarda quién autorizó, cuándo, por qué medio, qué versión del presupuesto y qué líneas | T | D-15 §3.2 H.5 | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-005 | Un trabajo adicional requiere un presupuesto complementario autorizado antes de ejecutarse | T | D-02 §5.3 | CONFIRMADO |
| BR-TAL-006 | Al autorizarse una línea de refacción se reserva la cantidad a nombre de esa línea | T | DEC-050 | CONFIRMADO |
| BR-TAL-007 | La refacción sale del inventario únicamente cuando el almacén la entrega al técnico, con referencia a la línea de la orden | T | DEC-050 | CONFIRMADO |
| BR-TAL-008 | La salida neta de una línea (entregado − devuelto) no supera la cantidad autorizada | T | DEC-050 | CONFIRMADO |
| BR-TAL-009 | La devolución de un sobrante es una entrada que referencia la salida original | T | DEC-050, RN-13 | CONFIRMADO |
| BR-TAL-010 | El cobro de una orden no genera movimientos de inventario | T | DEC-050 | CONFIRMADO |
| BR-TAL-011 | Cierre técnico: todas las líneas autorizadas están realizadas o canceladas con motivo; no hay reservas vivas; el consumo está conciliado; el control de calidad está aprobado. Una orden rechazada, sin trabajo ejecutado, se cierra sin control de calidad | T | D-15 §3.2 H.3 | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-012 | Cada **cantidad** a cobrar de una línea está en un solo documento vigente | T | DEC-051 | CONFIRMADO |
| BR-TAL-013 | La unidad se entrega solo con el documento pagado, con crédito aprobado o con autorización expresa de entrega con saldo, o cuando el cierre no generó documento porque no hay nada que cobrar | T | Análisis | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-014 | Mano de obra: de catálogo con su precio, o libre con descripción y precio. Por debajo del precio mínimo requiere autorización. El mismo servicio dos veces son dos líneas | T | DEC-028 | CONFIRMADO |
| BR-TAL-015 | La garantía nace en la entrega. Una reclamación abre una orden nueva de tipo garantía ligada a la original (reclamación y orden ligada: V1; en E2, orden de tipo cliente) | T | Análisis | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-016 | No se asigna un técnico o una bahía no disponible o incompatible con el tipo de unidad | T | D-15 §3.2 H.11 | PROPUESTO (aplica a V1) |
| BR-TAL-017 | Cancelar una orden libera sus reservas y exige devolver o declarar lo ya consumido | T | Análisis | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-018 | El control de calidad lo libera una persona distinta del técnico que ejecutó, salvo parámetro de sucursal | T | D-15 §3.2 H.8 ("validación del supervisor") | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-019 | Por cada línea se conservan cuatro cantidades: presupuestada, autorizada, consumida y cobrada | T | Análisis | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-020 | Datos mínimos de recepción: cliente, unidad, motivo de ingreso, fecha y hora, quien recibe. Los demás campos son obligatorios u opcionales según configuración por tipo de unidad | T | D-15 §3.2 H.1 | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-021 | Una refacción consumida y no cobrada debe clasificarse: garantía, cortesía o cargo interno | T | Análisis | CONFIRMADO (DEC-224, H-08) |

## 13. Reportes (REP)

| ID | Regla | Clase | Origen | Estado |
|---|---|---|---|---|
| BR-REP-001 | Los reportes no modifican datos. Un reporte consolidado muestra la antigüedad del dato de cada sucursal | G | D-02 §7.9 | CONFIRMADO |

## 14. Correspondencia RN → BR

| RN | BR | RN | BR | RN | BR | RN | BR |
|---|---|---|---|---|---|---|---|
| RN-01 | BR-AUT-001 | RN-08 | BR-VEN-002 | RN-15 | BR-INV-005 | RN-22 | FR-FUT-003 |
| RN-02 | BR-AUT-002 | RN-09 | BR-AUT-009 | RN-16 | BR-INV-006 | RN-23 | BR-SYN-006, BR-FIS-004 |
| RN-03 | BR-AUT-003 | RN-10 | BR-AUT-009 | RN-17 | BR-FIS-001 | RN-24 | BR-AUT-005, BR-CORE-009 |
| RN-04 | BR-AUT-004 | RN-11 | BR-VEN-003 | RN-18 | BR-FIS-002, BR-FIS-003 | RN-25 | BR-CAT-002, BR-VEN-007 |
| RN-05 | BR-AUT-006 | RN-12 | BR-CORE-004, BR-VEN-005 | RN-19 | BR-INV-011 | RN-26 | BR-CAT-003 |
| RN-06 | BR-INV-010 | RN-13 | BR-INV-001 | RN-20 | FR-FUT-004 | RN-27 | BR-VEN-014 |
| RN-07 | BR-VEN-001, BR-AUT-008 | RN-14 | BR-INV-002 | RN-21 | FR-FUT-003 | RN-28 | BR-CORE-003 |

Las 28 reglas de origen tienen destino. RN-20, RN-21 y RN-22 pertenecen a módulos futuros y se conservan en el requisito correspondiente.

## 15. Resumen

112 reglas: 73 confirmadas por las fuentes, 38 propuestas y 1 pendiente en su detalle. De las propuestas, 17 son del taller: ahí estaba la mayor brecha.
