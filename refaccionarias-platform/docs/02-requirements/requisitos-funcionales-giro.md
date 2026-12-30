# Requisitos funcionales — localización, giro automotriz y taller

Fase 2 — 2026-11-29 — Estado del documento: borrador para aprobación

Convenciones de lectura: ver el inicio de `requisitos-funcionales.md`. Nada de lo que aparece en este archivo debe ser necesario para que el núcleo o los módulos generales funcionen.

## 1. FIS — Fiscal México

Objetivo: convertir documentos de venta en comprobantes fiscales válidos (CFDI 4.0) sin detener la operación.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-FIS-001 | Datos fiscales del receptor | Capturar y validar RFC, nombre o razón social, régimen, código postal y uso del comprobante; apoyarse en la constancia de situación fiscal | ACT-09, ACT-06 | BR-FIS-001 | E1 | FR-TER-005 | CAP-110 | CONFIRMADO | UC-FIS-01 |
| FR-FIS-002 | Claves fiscales | Asignar clave de producto o servicio y clave de unidad por concepto o por categoría | ACT-02, ACT-14 | BR-FIS-005 | E1 | FR-CAT-001 | CAP-112 | CONFIRMADO; valores a validar por el contador | UC-FIS-01 |
| FR-FIS-003 | Factura individual | Emitir el comprobante de una venta a través del PAC; generar PDF y XML; imprimir y enviar por correo. En E1 se descarga e imprime; el correo queda para después (DEC-194, SC-017) | ACT-06, ACT-09 | BR-FIS-002 | E1 | 001, 002, 013 | CAP-111 | CONFIRMADO; PAC PENDIENTE (DP-15) | UC-FIS-01 |
| FR-FIS-004 | Una venta, una factura | Impedir facturar dos veces el mismo documento, incluso ante reintentos | ACT-16 | BR-FIS-002 | E1 | 003 | CAP-113 | CONFIRMADO | UC-FIS-01 |
| FR-FIS-005 | Factura global | Emitir por periodo la factura de las ventas no facturadas individualmente | ACT-09 | BR-FIS-001 | E1 | 003 | CAP-113 | CONFIRMADO | UC-FIS-02 |
| FR-FIS-006 | Nota de crédito | Emitir el comprobante de egreso relacionado cuando se devuelve una venta facturada | ACT-09, ACT-16 | BR-FIS-003 | E1 | 003, FR-VEN-010 | CAP-114 | CONFIRMADO | UC-FIS-03 |
| FR-FIS-007 | Cancelación | Cancelar un comprobante con motivo y, cuando corresponde, sustitución; bitácora fiscal de cada intento | ACT-09 | BR-CORE-003 | E1 | 003 | CAP-114 | CONFIRMADO | UC-FIS-03 |
| FR-FIS-008 | Timbrado pendiente | Encolar las facturas solicitadas sin conexión y timbrarlas en orden al recuperarla; mostrar la cola | ACT-16, ACT-09 | BR-FIS-004 | E1 | 003 | CAP-115 | CONFIRMADO | UC-FIS-01 |
| FR-FIS-009 | Autofacturación | Código en el comprobante de venta para que el cliente solicite su factura | ACT-15 | BR-FIS-002 | V1 | 003, FR-SYN-015 | CAP-116 | CONFIRMADO | — |
| FR-FIS-010 | Complemento de pago | Emitir el complemento por cobros de facturas a crédito | ACT-09 | — | V1 | 003, FR-FIN-004 | CAP-116 | CONFIRMADO | — |
| FR-FIS-011 | Factura de orden de servicio | Facturar el documento comercial de una orden con sus líneas de mano de obra y refacciones | ACT-09, ACT-10 | BR-FIS-002 | E2 | 003, FR-TAL-041 | CAP-117 | CONFIRMADO | UC-FIS-01 |
| FR-FIS-012 | Factura consolidada | Facturar en un comprobante varios consumos de un cliente de flotilla | ACT-09 | — | V2 | 003, FR-VEN-017 | CAP-086 | CONFIRMADO | — |
| FR-FIS-013 | Emisor | Configurar por empresa los datos del emisor, certificados, series fiscales y credenciales del PAC, guardados como secretos | ACT-02 | BR-CORE-010, BR-FIS-005 | E1 | FR-CORE-002 | D-07 | CONFIRMADO | — |

*Nota a FR-FIS-004 (2026-12-30):* sin cambio de comportamiento; la elegibilidad del descuento por liquidación de crédito (SPEC-FIN-001 §15) depende de este estado: una venta ya facturada, individualmente o en una factura global timbrada, o con solicitud pendiente, no recibe descuento (DEC-349, IT-1348, contrato C7). La facturación sigue siendo por documento; no se introduce facturación parcial.

## 2. AUT — Extensión automotriz

Objetivo: encontrar la parte correcta para un vehículo concreto. Agrega datos y búsquedas sobre CAT y TER; no los modifica.

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-AUT-001 | Taxonomía vehicular | Árbol de marca, modelo, año y motor, con región; datos compartidos por todas las empresas | ACT-01, ACT-16 | BR-AUT-005 | E1 | — | CAP-020 | CONFIRMADO | UC-AUT-02 |
| FR-AUT-002 | Partes de referencia | Categorías, grupos y tipos de parte; partes originales por combinación exacta de vehículo | ACT-01 | BR-AUT-001 | E1 | 001 | CAP-020 | CONFIRMADO | UC-AUT-02 |
| FR-AUT-003 | Importación versionada | Importar el catálogo por paquetes con versión, de forma repetible y sin duplicar; activar solo versiones completas | ACT-02, ACT-17 | BR-AUT-005 | E1 | 001, 002 | CAP-021, DEC-049 | CONFIRMADO | UC-AUT-02 |
| FR-AUT-004 | Vínculo con el catálogo comercial | Relacionar productos con partes de referencia (muchos a muchos), números alternos y tipo de opción (original, equivalente, genérica) | ACT-02, ACT-08 | — | E1 | 002, FR-CAT-001 | CAP-024 | CONFIRMADO | UC-AUT-02 |
| FR-AUT-005 | Referencias cruzadas | Registrar equivalencias entre números de parte y sustituciones con dirección | ACT-02 | BR-AUT-004 | E1 | 004 | CAP-025 | CONFIRMADO | UC-AUT-01 |
| FR-AUT-006 | Aplicaciones | Registrar qué parte aplica a qué vehículo, con posición, lado, fuente, versión y marca de revisión | ACT-02, ACT-08 | BR-AUT-001, BR-AUT-007 | E1 | 001, 002 | CAP-026 | CONFIRMADO | UC-AUT-02 |
| FR-AUT-007 | Normalización de números | Guardar y comparar los números de parte en forma normalizada, con reglas por marca | ACT-16 | BR-AUT-003 | E1 | 004 | CAP-027 | CONFIRMADO | UC-AUT-01 |
| FR-AUT-008 | Buscador automotriz | Buscar por número de parte, texto con sinónimos del giro, código de barras, y por vehículo en contexto; sugerir, desambiguar y manejar la búsqueda sin resultados | ACT-05 | BR-AUT-003, BR-AUT-004 | E1; por número de serie del vehículo y placa en FUT | 007, FR-CAT-016 | CAP-027 | CONFIRMADO | UC-AUT-01 |
| FR-AUT-009 | Navegación por vehículo | Guiar la selección paso a paso hasta el tipo de parte; el motor es obligatorio cuando la parte depende de él | ACT-05 | BR-AUT-002 | E1 | 001, 006 | CAP-028 | CONFIRMADO | UC-AUT-01 |
| FR-AUT-010 | Ficha de parte | Mostrar aplicaciones, alternativas, posición y lado, sustituto vigente, existencia y precio, y permitir pasar a cotización o venta. Si la búsqueda fue por vehículo, este llega a la cotización (BR-AUT-008; DEC-204, SC-022; pendiente de construir) | ACT-05 | BR-AUT-006 | E1 | 006, FR-INV-004 | CAP-029 | CONFIRMADO | UC-AUT-01 |
| FR-AUT-011 | Datos de vehículo de la unidad | Agregar a la unidad del cliente su configuración vehicular, número de serie y placas | ACT-05, ACT-10 | BR-TER-004 | E1 | 001, FR-TER-012 | CAP-082 | CONFIRMADO | UC-TER-05 |
| FR-AUT-012 | Unidades pesadas y equipo | Admitir unidades sin placa o sin número de serie y tipos de unidad distintos del automóvil (tractocamión, remolque, maquinaria), con medición por kilómetros u horas | ACT-10 | — | E2 | 011 | D-02 §5.1, DEC-041 | PENDIENTE (DP-08): la taxonomía para vehículo pesado debe validarse con el cliente | UC-TER-05 |
| FR-AUT-013 | Fuentes externas | Catálogo licenciado y decodificación de número de serie y placa | ACT-16 | — | FUT | 003 | CAP-170 | CONFIRMADO | — |
| FR-AUT-014 | Partes usadas | Piezas usadas como ejemplar único, con grado y vehículo donador | ACT-05 | BR-AUT-009 | FUT | 004 | CAP-162 | CONFIRMADO | — |

## 3. TAL — Taller y servicio

Objetivo: administrar el trabajo sobre la unidad de un cliente desde la cita hasta la garantía, como subsistema con ciclo de vida propio. La orden de servicio, el consumo de inventario y el documento comercial son tres objetos distintos (`01-discovery/analisis-taller.md` §3).

### 3.1 Agenda y recepción (H.1, H.11)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-001 | Cita | Registrar una cita con cliente, unidad, motivo, fecha y hora; verla en un calendario por día | ACT-10 | — | E2 | FR-TER-012 | G-TAL-01, D-15 §3.2 H.11 | PROPUESTO | UC-TAL-01 |
| FR-TAL-002 | Agenda con capacidad | Controlar la capacidad por bahía y técnico al agendar; avisar de sobrecupo; priorizar | ACT-10, ACT-11 | BR-TAL-016 | V1 | 001, 025, 026 | D-15 §3.2 H.11 | PROPUESTO | UC-TAL-01 |
| FR-TAL-003 | Reprogramar y cancelar cita | Reprogramar o cancelar con motivo; convertir la cita en recepción | ACT-10 | — | E2 | 001 | D-15 §3.2 H.11 | PROPUESTO | UC-TAL-01 |
| FR-TAL-004 | Recepción y apertura de orden | Abrir una orden de servicio con folio al recibir la unidad, con o sin cita; registrar cliente, unidad, motivo de ingreso, síntomas reportados, fecha, hora y quien recibe | ACT-10 | BR-TAL-001, BR-TAL-020 | E2 | FR-TER-012, FR-CORE-013 | CAP-120 | CONFIRMADO | UC-TAL-02 |
| FR-TAL-005 | Ficha de ingreso | Registrar lectura de uso (kilómetros u horas), nivel de combustible, condiciones generales y observaciones; los campos obligatorios se configuran por tipo de unidad | ACT-10 | BR-TAL-020 | E2 | 004 | CAP-120, CAP-121 | CONFIRMADO; la configuración de obligatoriedad es PROPUESTA | UC-TAL-02 |
| FR-TAL-006 | Lista de verificación de ingreso | Aplicar una lista de verificación configurable según el tipo de unidad | ACT-10 | — | E2 | 004 | CAP-121 | CONFIRMADO | UC-TAL-02 |
| FR-TAL-007 | Pertenencias y daños | Registrar accesorios y pertenencias entregados y daños visibles | ACT-10 | — | E2 | 004 | CAP-121 | CONFIRMADO | UC-TAL-02 |
| FR-TAL-008 | Fotografías | Adjuntar fotografías en recepción, durante el trabajo y al terminar | ACT-10, ACT-12 | — | E2 | FR-CORE-016 | CAP-133 | CONFIRMADO | UC-TAL-02 |
| FR-TAL-009 | Aceptación y comprobante de recepción | Captar la firma o aceptación del cliente y emitir el comprobante de recepción | ACT-10, ACT-15 | BR-TAL-004 | E2 | 004, FR-CORE-016 | CAP-121 | CONFIRMADO | UC-TAL-02 |

### 3.2 Expediente y orden (H.2, H.3)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-010 | Expediente de la unidad | Buscar por placa, número de serie, cliente o folio y consultar el historial de órdenes, trabajos, refacciones instaladas, lecturas de uso, costos, garantías y observaciones, aunque la unidad haya cambiado de propietario | ACT-10, ACT-11 | BR-TER-004 | E2 | FR-TER-012 | CAP-130 | CONFIRMADO | UC-TAL-14 |
| FR-TAL-011 | Ciclo de vida de la orden | Estados: Recibida, En diagnóstico, Presupuestada, Autorizada, Rechazada, En proceso, En espera de refacción, En control de calidad, Terminada, Lista para entrega, Entregada, Cancelada. Solo se permiten las transiciones del diagrama de `03-business-processes/procesos-taller.md` §2 | ACT-16 | BR-TAL-002 | E2 | 004 | CAP-123, D-15 §3.2 H.3 | CONFIRMADO en ocho estados; los cuatro agregados son PROPUESTOS | UC-TAL-02 a UC-TAL-12 |
| FR-TAL-012 | Bitácora de la orden | Registrar cada evento de la orden con fecha, hora, usuario y acción | ACT-16 | BR-CORE-003 | E2 | 004 | CAP-124 | CONFIRMADO | — |
| FR-TAL-013 | Tipos de orden | Distinguir orden de servicio a cliente, de garantía (ligada a una orden original) e interna | ACT-10 | BR-TAL-015 | E2 cliente; V1 garantía e interna | 004 | Análisis | PROPUESTO | UC-TAL-13 |
| FR-TAL-014 | Cancelación de la orden | Cancelar con motivo; quien no puede cancelar por sí mismo, además, con autorización; liberar reservas; exigir devolución o declaración de lo consumido | ACT-10, ACT-11 | BR-TAL-017 | E2 | 011 | D-15 §3.2 H.3 | PROPUESTO | UC-TAL-12 |

### 3.3 Diagnóstico, presupuesto y autorización (H.4, H.5)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-015 | Inspección y diagnóstico | Registrar la inspección inicial y el diagnóstico técnico como hallazgos, cada uno con descripción, gravedad y fotografías | ACT-12, ACT-11 | — | E2 | 004, 008 | CAP-133, D-15 §3.2 H.4 | CONFIRMADO | UC-TAL-03 |
| FR-TAL-016 | Recomendaciones | Registrar trabajos recomendados que el cliente no autoriza ahora; quedan en el expediente y disponibles para seguimiento | ACT-12, ACT-10 | — | E2 | 015 | D-15 §3.2 H.4 | PROPUESTO | UC-TAL-03 |
| FR-TAL-017 | Catálogo de fallas | Clasificar hallazgos con un catálogo de fallas y procedimientos | ACT-11 | — | V2 | 015 | D-15 §3.2 H.4 | PROPUESTO; opcional | — |
| FR-TAL-018 | Presupuesto | Elaborar el presupuesto con líneas de mano de obra, refacciones, servicios de terceros y conceptos, con descuentos, impuestos, total y vigencia; consulta de existencia por línea | ACT-10 | BR-VEN-004, BR-TAL-014 | E2 | 015, FR-CAT-004, FR-INV-004 | CAP-134 | CONFIRMADO | UC-TAL-04 |
| FR-TAL-019 | Versiones del presupuesto | Cada cambio posterior al envío crea una versión; se conserva el historial | ACT-16 | BR-TAL-004 | E2 | 018 | D-15 §3.2 H.5 | PROPUESTO | UC-TAL-04 |
| FR-TAL-020 | Autorización | Registrar la autorización total, parcial por línea o el rechazo, con la evidencia: quién, cuándo, medio (presencial con firma, teléfono, mensaje) y versión | ACT-10, ACT-15 | BR-TAL-003, BR-TAL-004 | E2 | 019 | CAP-134 | CONFIRMADO (aprobación); el detalle de evidencia es PROPUESTO | UC-TAL-04 |
| FR-TAL-021 | Aprobación remota | Enviar al cliente una liga para ver el presupuesto con fotografías y autorizar o rechazar por línea | ACT-15 | BR-TAL-004 | V1 | 020, FR-SYN-015 | CAP-134 | CONFIRMADO | — |
| FR-TAL-022 | Trabajo adicional | Durante la ejecución, registrar un hallazgo nuevo y generar un presupuesto complementario que sigue el mismo proceso de autorización | ACT-12, ACT-10 | BR-TAL-005 | E2 | 020 | CAP-134 | CONFIRMADO | UC-TAL-11 |
| FR-TAL-023 | Cargo por diagnóstico | Si el cliente rechaza, cobrar el diagnóstico cuando la política de la sucursal lo establezca | ACT-10 | — | E2 | 020, FR-CAT-017 | Análisis | PENDIENTE (pregunta 4 de `analisis-taller.md` §9) | UC-TAL-04 |
| FR-TAL-024 | Anticipo de la orden | Solicitar y recibir un anticipo ligado a la orden | ACT-10, ACT-06 | BR-VEN-012 | E2 | FR-VEN-013 | D-15 §3.2 H.5 | PROPUESTO | UC-VEN-07 |

### 3.4 Técnicos, bahías y ejecución (H.6, H.8)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-025 | Técnicos | Catálogo de técnicos ligado al usuario, con especialidades y estado | ACT-11 | — | E2 catálogo; V1 especialidades y habilidades | FR-CORE-004 | CAP-122, D-15 §3.2 H.6 | CONFIRMADO | UC-TAL-05 |
| FR-TAL-026 | Bahías | Catálogo de bahías o espacios de trabajo por sucursal, con tipo de unidad que admiten | ACT-11 | — | E2 | — | CAP-122 | CONFIRMADO | UC-TAL-05 |
| FR-TAL-027 | Asignación | Asignar técnico responsable, técnicos adicionales por actividad y bahía; reasignar con registro | ACT-11 | BR-TAL-016 | E2 | 025, 026 | CAP-122, D-15 §3.2 H.6 | CONFIRMADO; varios técnicos por orden es PROPUESTO | UC-TAL-05 |
| FR-TAL-028 | Disponibilidad y carga | Ver la carga de trabajo por técnico y bahía; impedir asignaciones incompatibles | ACT-11 | BR-TAL-016 | V1 | 027 | D-15 §3.2 H.11 | PROPUESTO | — |
| FR-TAL-029 | Mano de obra | Agregar mano de obra de catálogo o libre, con técnico, tiempo estimado y precio; aplicar la regla de precio mínimo | ACT-10, ACT-11 | BR-TAL-014 | E2 | FR-CAT-004 | CAP-125 | CONFIRMADO | UC-TAL-04 |
| FR-TAL-037 | Actividades y tiempos | Registrar por actividad: técnico, inicio, fin, observaciones y evidencia; comparar tiempo estimado y real | ACT-12, ACT-11 | — | E2 inicio y fin; V1 productividad | 027 | CAP-124 | CONFIRMADO | UC-TAL-07 |
| FR-TAL-038 | Incidencias y pendientes | Registrar incidencias durante el trabajo y trabajos que quedan pendientes | ACT-12 | — | E2 | 037 | D-15 §3.2 H.8 | PROPUESTO | UC-TAL-07 |

### 3.5 Refacciones (H.7)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-030 | Solicitud de refacciones | Generar al almacén la solicitud de las refacciones de las líneas autorizadas; el técnico puede pedir el surtido | ACT-12, ACT-10 | BR-TAL-003 | E2 | 020 | D-15 §3.2 H.7 | PROPUESTO | UC-TAL-06 |
| FR-TAL-031 | Reserva | Reservar automáticamente al autorizar; si no hay existencia, la línea queda pendiente de surtir | ACT-16 | BR-TAL-006 | E2 | 020, FR-INV-006 | CAP-062, DEC-050 | CONFIRMADO | UC-TAL-06 |
| FR-TAL-032 | Entrega al técnico | El almacén entrega la pieza al técnico: genera la salida por consumo y consume la reserva | ACT-07 | BR-TAL-007, BR-TAL-008 | E2 | 031, FR-INV-019 | CAP-062, DEC-050 | CONFIRMADO | UC-TAL-06 |
| FR-TAL-033 | Devolución de sobrante | Devolver al almacén lo no utilizado: genera entrada referida a la salida | ACT-12, ACT-07 | BR-TAL-009 | E2 | 032 | D-15 §3.2 H.7 | PROPUESTO | UC-TAL-06 |
| FR-TAL-034 | Sustitución | Cambiar una refacción por otra equivalente; si cuesta más o no es equivalente registrada, requiere nueva autorización | ACT-10, ACT-07 | BR-TAL-005 | E2 | 032, 033 | D-15 §3.2 H.7 | PROPUESTO | UC-TAL-06 |
| FR-TAL-035 | Refacción sin existencia | Marcar la orden en espera de refacción; origen del faltante visible; en V1, generar compra dirigida o traspaso | ACT-10, ACT-08 | — | E2 espera; V1 compra dirigida | 031, FR-COM-013 | CAP-123, G-TAL-05 | CONFIRMADO (estado); compra dirigida PROPUESTA | UC-TAL-06 |
| FR-TAL-036 | Refacción del cliente e insumos | Registrar piezas que aporta el cliente (sin inventario ni cobro) y definir el tratamiento de insumos de consumo general | ACT-10 | BR-TAL-021 | V1, solo si el cliente pide control; en E2 la pieza se anota en la mano de obra y los insumos van como concepto con precio | 018 | Análisis | PENDIENTE: solo si el cliente pide control (DEC-209, D21) | — |

### 3.6 Calidad, cierre, entrega y garantía (H.9, H.10, H.12)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-039 | Control de calidad | Aplicar una lista de verificación y registrar pruebas y resultado; aprobar o devolver a proceso con motivo | ACT-11 | BR-TAL-018 | E2 lista simple; V1 pruebas configurables | 037 | D-15 §3.2 H.9 | PROPUESTO | UC-TAL-08 |
| FR-TAL-040 | Cierre técnico | Cerrar técnicamente la orden solo si se cumplen las condiciones; mostrar cuáles faltan | ACT-11, ACT-10 | BR-TAL-011 | E2 | 039 | D-15 §3.2 H.3 | PROPUESTO | UC-TAL-09 |
| FR-TAL-041 | Documento comercial | Al cierre técnico, generar el documento de venta con las líneas a cobrar, sin recaptura, aplicando anticipos; las refacciones van como surtidas por taller | ACT-16, ACT-10 | BR-TAL-012, BR-TAL-010, BR-VEN-011 | E2 | 040, FR-VEN-014 | CAP-129, CAP-105 | CONFIRMADO | UC-TAL-09 |
| FR-TAL-042 | Entrega | Entregar la unidad registrando lectura de uso de salida, fotografías, firma o aceptación, fecha y hora, cuando el documento está pagado, a crédito o con autorización de entrega con saldo | ACT-10, ACT-15 | BR-TAL-013 | E2 | 041 | CAP-129, D-15 §3.2 H.9 | CONFIRMADO; condiciones PROPUESTAS | UC-TAL-10 |
| FR-TAL-043 | Garantía otorgada | Registrar en la entrega la garantía de cada línea de mano de obra y de refacción: vigencia por tiempo o por uso y condiciones; consultar garantías activas | ACT-10 | BR-TAL-015 | E2 | 042 | CAP-131 | CONFIRMADO | UC-TAL-10 |
| FR-TAL-044 | Reclamación de garantía | Registrar la reclamación, validarla contra la vigencia, abrir la orden de garantía ligada y clasificar quién absorbe el costo | ACT-10, ACT-11 | BR-TAL-015, BR-TAL-021 | V1 | 043, 013 | D-15 §3.2 H.10 | PROPUESTO | UC-TAL-13 |

### 3.7 Control, comunicación e indicadores (H.13)

| ID | Requisito | Descripción | Actor | Reglas | Entrega | Dep. | Fuente | Estado | UC |
|---|---|---|---|---|---|---|---|---|---|
| FR-TAL-045 | Tablero del taller | Ver las órdenes abiertas agrupadas por estado, con folio, unidad, cliente, técnico, bahía, fecha prometida y alerta de retraso | ACT-11, ACT-10, ACT-03 | BR-REP-001 | E2 | 011 | D-15 §11, G-TAL-12 | PROPUESTO | UC-TAL-15 |
| FR-TAL-046 | Comisiones | Calcular comisiones a técnicos según la mano de obra realizada | ACT-09 | — | V1 | 037 | CAP-126 | CONFIRMADO; reglas PENDIENTES (DP-29) | — |
| FR-TAL-047 | Avisos al cliente | Avisar al cliente los cambios de estado relevantes (presupuesto listo, lista para entrega) y enviar documentos por mensajería | ACT-16 | — | V1 correo; FUT mensajería | FR-CORE-017 | CAP-135 | CONFIRMADO | — |
| FR-TAL-048 | Uso en tableta y teléfono | Recepción, diagnóstico y registro de actividades utilizables en tableta y teléfono con cámara | ACT-10, ACT-12 | — | E2 como aplicación web adaptable; app nativa FUT | 004 | CAP-136 | CONFIRMADO | — |
| FR-TAL-049 | Servicio preventivo | Definir por unidad o tipo de servicio el siguiente servicio por fecha o por uso y generar la alerta | ACT-10, ACT-16 | — | V1 | 010 | CAP-132 | CONFIRMADO | — |
| FR-TAL-050 | Indicadores | Los doce indicadores de D-15 §3.2 H.13, con las fórmulas de `06-modules/taller/README.md` §8 | ACT-11, ACT-13 | BR-REP-001 | E2: órdenes abiertas, terminadas, pendientes de autorización, cumplimiento de fecha prometida; V1: resto | 011 | CAP-127 | CONFIRMADO; fórmulas PROPUESTAS | — |
| FR-TAL-051 | Servicios iniciales | Cargar el catálogo de servicios del cliente de validación (muelles) como datos iniciales | ACT-17 | — | E2 | FR-CAT-004 | CAP-128 | CONFIRMADO; es dato de configuración, no función | — |
| FR-TAL-052 | Trabajos con terceros | Enviar un trabajo a un proveedor externo, registrar su costo y cobrarlo como línea de la orden | ACT-11, ACT-08 | — | V1 | 018, FR-COM-002 | D-15 §3.2 H.5 | PROPUESTO | — |

## 4. FUT — Capacidades de módulos futuros

Se conservan para que ninguna funcionalidad de las fuentes se pierda. No se especifican en este expediente.

| ID | Capacidad | Módulo futuro | Reglas de origen | Fuente | Estado |
|---|---|---|---|---|---|
| FR-FUT-001 | Sitio comercial de la plataforma | Sitio comercial | — | CAP-160 | CONFIRMADO, posterior |
| FR-FUT-002 | Cotización asistida por mensajería | Mensajería + VEN | RN-07, RN-08 | CAP-161 | CONFIRMADO, posterior |
| FR-FUT-003 | Agente de atención al cliente final | Mensajería | RN-21, RN-22 | CAP-163 | CONFIRMADO, posterior |
| FR-FUT-004 | Venta en mercados en línea | Canales | RN-19, RN-20 | CAP-164 | PENDIENTE (DP-31) |
| FR-FUT-005 | Contabilidad general | Contabilidad | — | CAP-165 | CONFIRMADO, posterior |
| FR-FUT-006 | Tienda en línea | Canales | RN-19 | CAP-166 | CONFIRMADO, posterior |
| FR-FUT-007 | Aplicación móvil nativa | Canal móvil | — | CAP-167 | CONFIRMADO, posterior |
| FR-FUT-008 | Asistente gerencial | Mensajería + REP | — | CAP-168 | CONFIRMADO, posterior |
| FR-FUT-009 | Nómina y recursos humanos | Nómina | — | CAP-169 | CONFIRMADO, posterior |
| FR-FUT-010 | Reconocimiento de piezas por imagen y voz | Mensajería | — | CAP-171 | CONFIRMADO, posterior |

## 5. Resumen de la Fase 2

| Módulo | Requisitos | Módulo | Requisitos |
|---|---|---|---|
| CORE | 23 | FIN | 12 |
| SYN | 15 | CRM | 14 |
| TER | 13 | REP | 12 |
| CAT | 17 | FIS | 13 |
| INV | 20 | AUT | 14 |
| COM | 13 | TAL | 52 |
| VEN | 18 | FUT | 10 |
| POS | 13 | **Total** | **259** |
