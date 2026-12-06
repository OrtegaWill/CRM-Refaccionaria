# Historias de usuario — taller

Fase 4 — 2026-11-29 — Estado de aprobación: **aprobadas** las historias de la entrega 2, con SPEC-TAL-001 a 004 (DEC-182), SPEC-TAL-005 (DEC-209) y DEC-224 (H-09); la aprobación no autoriza programar mientras siga DEC-182. **Pendientes** las de V1 y posteriores

Convenciones de lectura: ver el inicio de `historias-usuario.md`. Aquí se agrega la columna **Precondición**, porque en el taller casi todo depende del estado de la orden. Las 23 historias que D-15 §4.3 exige están marcadas con ◆ y su correspondencia aparece al final.

Todas dependen de la decisión de dos entregas (DEC-036) y del esquema de inventario del taller (DEC-050, DEC-051).

## Entrega 2

### EP-TAL-01 Recepción y expediente

| ID | Historia | Precondición | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|---|
| US-TAL-001 ◆ | Como asesor de servicio quiero registrar la unidad del cliente desde la recepción para no salir de la pantalla cuando es la primera visita | Cliente identificado | FR-TER-012, FR-AUT-011 | BR-TER-004 | Dada una recepción en curso con cliente nuevo, cuando registro la unidad, entonces queda ligada al cliente y seleccionada en la recepción. CP-TAL-50 | UC-TAL-02 (FA2), UC-TER-05 | US-TER-005 | M | 3 |
| US-TAL-002 ◆ | Como asesor quiero consultar el expediente de la unidad antes de recibirla para conocer sus servicios, garantías activas y recomendaciones pendientes | Unidad registrada | FR-TAL-010 | BR-TER-004 | AC-TAL-22, AC-TER-02 | UC-TAL-14 | US-TAL-004 | M | 5 |
| US-TAL-003 ◆ | Como asesor quiero registrar la recepción con ficha de ingreso, lista de verificación, pertenencias, daños, fotografías y la firma del cliente para dejar constancia de cómo llegó la unidad | Cliente y unidad identificados | FR-TAL-005, 006, 007, 008, 009 | BR-TAL-020 | AC-TAL-02. Dado que el cliente no firma, cuando registro el motivo, entonces la orden se abre con la marca "sin aceptación". CP-TAL-51 | UC-TAL-02 | US-TAL-027, US-CORE-010 | M | 8 |
| US-TAL-004 ◆ | Como asesor quiero que al confirmar la recepción se genere la orden de servicio con folio para iniciar el trabajo formalmente | Datos mínimos completos | FR-TAL-004, 011, 012, 013 | BR-TAL-001, 002, 020 | AC-TAL-01, AC-TAL-03 | UC-TAL-02 | US-CORE-008, US-TER-005 | M | 8 |
| US-TAL-024 ◆ | Como asesor quiero agendar, reprogramar y cancelar citas, y convertir la cita en recepción, para ordenar la llegada de unidades | Cliente identificado | FR-TAL-001, 003 | — | Dada una cita para hoy, cuando llega el cliente, entonces la recepción se abre con los datos de la cita y la cita queda cumplida. Dada una cita cancelada, entonces exige motivo. CP-TAL-52 | UC-TAL-01 | US-TER-005 | S | 5 |
| US-TAL-027 | Como jefe de taller quiero mantener técnicos, bahías y listas de verificación para configurar mi taller | Módulo habilitado | FR-TAL-025, 026, 006, 051 | — | Dado un técnico inactivo, entonces no aparece para asignar. Dada una lista de verificación por tipo de unidad, entonces la recepción de ese tipo la presenta. CP-TAL-53 | UC-TAL-05 | US-CORE-009 | M | 5 |
| US-TAL-031 | Como asesor o mecánico quiero usar la recepción, el diagnóstico y las actividades en tableta o teléfono, con cámara, para trabajar junto a la unidad | — | FR-TAL-048 | — | Dada una tableta de 768 de ancho, entonces las pantallas de recepción, diagnóstico y actividades son utilizables y permiten tomar fotografías (NFR-USA-03). CP-TAL-54 | — | US-TAL-003 | S | 5 |

### EP-TAL-02 Diagnóstico, presupuesto y autorización

| ID | Historia | Precondición | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|---|
| US-TAL-005 ◆ | Como mecánico quiero registrar el diagnóstico como hallazgos con gravedad y fotografías, distinguiendo lo necesario de lo recomendado, para sustentar el presupuesto | Orden Recibida o En diagnóstico; diagnóstico asignado a mí | FR-TAL-015, 016 | — | Dado un hallazgo marcado como recomendación, entonces no entra al presupuesto obligatorio y queda en el expediente. Dado un mecánico no asignado, entonces no puede registrar. CP-TAL-55 | UC-TAL-03 | US-TAL-004, US-TAL-010 | M | 5 |
| US-TAL-006 ◆ | Como asesor quiero elaborar el presupuesto con mano de obra, refacciones y conceptos, viendo existencia y precio, con versiones, para presentar al cliente lo que costará | Orden En diagnóstico con hallazgos, o Recibida con trabajo solicitado | FR-TAL-018, 019, 029 | BR-TAL-014, BR-VEN-004 | AC-TAL-15, AC-TAL-16. Dado un presupuesto enviado, cuando lo modifico, entonces se crea la versión siguiente y la anterior queda reemplazada. CP-TAL-56 | UC-TAL-04 | US-TAL-005, US-VEN-001, US-CAT-001 | M | 8 |
| US-TAL-007 ◆ | Como asesor quiero enviar o presentar el presupuesto al cliente y dejar la orden en espera de su respuesta para solicitar la autorización | Presupuesto con al menos una línea y vigencia | FR-TAL-018, 020 | BR-TAL-003 | Dado un presupuesto presentado, entonces la orden está Presupuestada, aparece en el tablero como pendiente de autorización y no admite surtido. CP-TAL-57 | UC-TAL-04 | US-TAL-006 | M | 3 |
| US-TAL-008 | Como asesor quiero registrar la autorización del cliente con su evidencia para poder iniciar el trabajo con respaldo | Orden Presupuestada; versión vigente | FR-TAL-020, 031 | BR-TAL-003, 004, 006 | AC-TAL-04, AC-TAL-05 | UC-TAL-04 | US-TAL-007, US-INV-004 | M | 8 |
| US-TAL-009 ◆ | Como asesor quiero registrar una autorización parcial o un rechazo, línea por línea, para ejecutar solo lo que el cliente aceptó | Orden Presupuestada | FR-TAL-020, 023 | BR-TAL-003, 004 | AC-TAL-04. Dado un rechazo total, entonces la orden pasa a Rechazada y no hay reservas. CP-TAL-58 | UC-TAL-04 (FA1, EX1) | US-TAL-008 | M | 5 |
| US-TAL-017 ◆ | Como mecánico quiero reportar un trabajo adicional y que se presupueste y autorice aparte para no detener lo ya autorizado ni hacer nada sin permiso | Orden En proceso | FR-TAL-022 | BR-TAL-005 | AC-TAL-17. Dado un complementario rechazado, entonces sus líneas quedan como recomendación y el trabajo original continúa. CP-TAL-59 | UC-TAL-11 | US-TAL-008, US-TAL-016 | M | 5 |
| US-TAL-030 | Como asesor quiero solicitar un anticipo ligado a la orden para asegurar trabajos costosos | Orden abierta | FR-TAL-024 | BR-VEN-012 | Dado un anticipo recibido para la orden, cuando se genera el documento comercial, entonces se aplica y reduce lo que queda por cobrar. CP-TAL-60 | UC-VEN-07 | US-VEN-011, US-TAL-020 | S | 3 |

### EP-TAL-03 Ejecución y refacciones

| ID | Historia | Precondición | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|---|
| US-TAL-010 ◆ | Como jefe de taller quiero asignar el mecánico responsable, y mecánicos de apoyo por actividad, para que cada trabajo tenga dueño | Orden abierta | FR-TAL-025, 027 | BR-TAL-016 | Dada una reasignación, entonces queda registrada con motivo y el mecánico anterior deja de ver la orden. CP-TAL-61 | UC-TAL-05 | US-TAL-027 | M | 3 |
| US-TAL-011 ◆ | Como jefe de taller quiero programar el trabajo asignando bahía y fecha prometida para organizar el taller y comprometer una entrega | Orden Autorizada | FR-TAL-026, 027 | BR-TAL-016 | Dada una bahía con otra orden en proceso, cuando la asigno, entonces el sistema avisa. Dada una fecha prometida, entonces el tablero alerta al vencer. CP-TAL-62 | UC-TAL-05 | US-TAL-010 | M | 3 |
| US-TAL-012 ◆ | Como mecánico quiero solicitar al almacén las refacciones autorizadas de mi orden para tenerlas a tiempo | Líneas de refacción autorizadas | FR-TAL-030 | BR-TAL-003 | AC-TAL-06. Dada una solicitud, entonces el almacenista la ve con las cantidades reservadas por línea. CP-TAL-63 | UC-TAL-06 | US-TAL-008 | M | 3 |
| US-TAL-013 ◆ | Como almacenista quiero registrar la entrega de refacciones al mecánico para que salgan del inventario en ese momento y una sola vez | Línea autorizada con reserva | FR-TAL-032, FR-INV-019 | BR-TAL-007, 008, BR-INV-009 | AC-TAL-07, AC-TAL-08. Dada la misma entrega enviada dos veces, entonces existe una sola salida. CP-TAL-64 | UC-TAL-06 | US-TAL-012, US-INV-002 | M | 8 |
| US-TAL-014 ◆ | Como jefe de taller quiero ver por línea lo presupuestado, autorizado, consumido y cobrado para controlar el consumo de la orden | Orden con entregas | FR-TAL-032, 041 | BR-TAL-019 | AC-TAL-13 | UC-TAL-06 | US-TAL-013 | M | 3 |
| US-TAL-015 ◆ | Como almacenista quiero registrar la devolución de las piezas no utilizadas para que regresen al inventario ligadas a su salida | Línea con piezas entregadas | FR-TAL-033 | BR-TAL-009, BR-INV-001 | AC-TAL-09. Dada una devolución mayor a lo entregado, entonces se rechaza. CP-TAL-65 | UC-TAL-06 (FA2) | US-TAL-013 | M | 5 |
| US-TAL-016 ◆ | Como mecánico quiero registrar el inicio y el fin de cada actividad, con observaciones, evidencia e incidencias, para dejar constancia del trabajo y del tiempo | Orden En proceso; actividad asignada a mí | FR-TAL-037, 038 | — | Dada una actividad iniciada a las 10:00 y terminada a las 11:30, entonces su tiempo real es 90 minutos y se compara con el estimado. Dada una incidencia, entonces aparece en las alertas del tablero (DEC-209, D17). CP-TAL-66 | UC-TAL-07 | US-TAL-011 | M | 5 |
| US-TAL-028 | Como asesor quiero sustituir una refacción por otra equivalente para continuar el trabajo cuando la original no sirve o no hay | Línea autorizada | FR-TAL-034 | BR-TAL-005 | Dada una sustitución por un equivalente registrado que cuesta igual o menos, entonces no requiere nueva autorización del cliente; con precio mayor, sí (DEC-209, D13). CP-TAL-67 | UC-TAL-06 (FA3) | US-TAL-015 | S | 5 |
| US-TAL-029 | Como asesor quiero que la orden quede en espera de refacción cuando falta una pieza, y que salga sola de la espera cuando llegue, para no perderla de vista | Línea autorizada sin existencia | FR-TAL-035 | — | Dada una línea autorizada sin existencia, entonces la orden está En espera de refacción; cuando se registra la entrada, entonces la pieza queda reservada y la orden vuelve a En proceso. CP-TAL-68 | UC-TAL-06 (EX1) | US-TAL-008, US-COM-002 | M | 5 |

### EP-TAL-04 Calidad, cierre y entrega

| ID | Historia | Precondición | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|---|
| US-TAL-018 ◆ | Como jefe de taller quiero registrar las pruebas realizadas a la unidad y su resultado para sustentar la liberación | Actividades terminadas | FR-TAL-039 | — | Dada una orden en control de calidad, cuando registro una prueba con resultado, entonces queda en la revisión con quién la hizo y cuándo. CP-TAL-69 | UC-TAL-08 | US-TAL-016 | M | 3 |
| US-TAL-019 ◆ | Como jefe de taller quiero aplicar la lista de verificación de calidad y aprobar o regresar el trabajo para no entregar algo mal hecho | Orden En control de calidad | FR-TAL-039 | BR-TAL-018 | AC-TAL-18. Dado un resultado "no pasa", entonces la orden regresa a En proceso con motivo. CP-TAL-70 | UC-TAL-08 | US-TAL-018, US-TAL-027 | M | 5 |
| US-TAL-020 ◆ | Como jefe de taller quiero cerrar técnicamente la orden, y que se genere su documento comercial sin recaptura, para pasarla a cobro | Control de calidad aprobado | FR-TAL-040, 041 | BR-TAL-010, 011, 012, 021 | AC-TAL-11, AC-TAL-12, AC-TAL-13 | UC-TAL-09 | US-TAL-019, US-VEN-012 | M | 8 |
| US-TAL-021 ◆ | Como asesor quiero entregar la unidad registrando lectura de salida, fotografías y la firma del cliente, solo cuando el pago está resuelto, para cerrar el servicio | Orden Lista para entrega | FR-TAL-042 | BR-TAL-013 | AC-TAL-14, AC-TAL-10 | UC-TAL-10 | US-TAL-020, US-POS-007 | M | 5 |
| US-TAL-023 ◆ | Como asesor quiero registrar en la entrega la garantía de cada trabajo y refacción para saber después qué está cubierto | Orden en entrega | FR-TAL-043 | BR-TAL-015 | AC-TAL-20 | UC-TAL-10 | US-TAL-021 | M | 3 |
| US-TAL-026 | Como asesor quiero cancelar una orden con motivo (y, si no puedo cancelar por mí mismo, con autorización), liberando reservas, para cerrar los casos que no continúan | Orden sin trabajo ejecutado | FR-TAL-014 | BR-TAL-017 | AC-TAL-19. Dada una orden con piezas entregadas y no devueltas, entonces no se cancela hasta devolverlas o clasificarlas. CP-TAL-71 | UC-TAL-12 | US-TAL-008, US-CORE-005 | M | 5 |

### EP-TAL-05 Control del taller

| ID | Historia | Precondición | FR | Reglas | Criterios | UC | Dep. | Pr. | T. |
|---|---|---|---|---|---|---|---|---|---|
| US-TAL-022 ◆ | Como asesor quiero consultar el historial de servicios de un cliente y de cada una de sus unidades para atenderlo con contexto y vender lo pendiente | Cliente con órdenes | FR-TAL-010, FR-TER-009 | BR-CRM-004 | Dado un cliente con dos unidades y cinco órdenes, cuando abro su ficha, entonces veo las órdenes agrupadas por unidad con fecha, trabajos y total. CP-TAL-72 | UC-TAL-14, UC-TER-04 | US-TAL-021, US-TER-004 | M | 3 |
| US-TAL-025 | Como jefe de taller quiero un tablero con las órdenes por estado y sus alertas para dirigir el día | Órdenes abiertas | FR-TAL-045 | BR-REP-001 | AC-TAL-21 | UC-TAL-15 | US-TAL-004 | M | 5 |

## Primera versión comercial y posteriores

| ID | Épica | Historia | FR | Entrega | T. |
|---|---|---|---|---|---|
| US-TAL-040 | EP-TAL-05 | Como asesor quiero agendar contra la capacidad real de bahías y técnicos | FR-TAL-002, 028 | V1 | 8 |
| US-TAL-041 | EP-TAL-02 | Como cliente quiero ver el presupuesto con fotografías y autorizar por línea desde una liga | FR-TAL-021 | V1 | 8 |
| US-TAL-042 | EP-TAL-04 | Como asesor quiero registrar una reclamación de garantía y abrir la orden ligada | FR-TAL-044, 013 | V1 | 8 |
| US-TAL-043 | EP-TAL-05 | Como administrativo quiero calcular las comisiones de los técnicos | FR-TAL-046 | V1; reglas pendientes (DP-29) | 5 |
| US-TAL-044 | EP-TAL-05 | Como asesor quiero programar el siguiente servicio preventivo de una unidad | FR-TAL-049 | V1 | 5 |
| US-TAL-045 | EP-TAL-03 | Como jefe de taller quiero enviar un trabajo a un tercero y cobrarlo en la orden | FR-TAL-052 | V1 | 5 |
| US-TAL-046 | EP-TAL-05 | Como cliente quiero recibir avisos del avance de mi unidad | FR-TAL-047 | V1 | 5 |
| US-TAL-047 | EP-TAL-05 | Como jefe de taller quiero los indicadores completos de productividad, ocupación y rentabilidad | FR-TAL-050 | V1 | 8 |
| US-TAL-048 | EP-TAL-02 | Como jefe de taller quiero clasificar hallazgos con un catálogo de fallas | FR-TAL-017 | V2 | 5 |

Sin historia: tratamiento de refacciones del cliente e insumos generales (FR-TAL-036), fuera de E2 (DEC-209, D21; si el cliente pide control, se escribe como historia de V1), y cargo por diagnóstico al rechazar (FR-TAL-023, hoy cubierto solo como parámetro en US-TAL-009).

## Correspondencia con las historias exigidas por D-15 §4.3

| Exigida | Historia | Exigida | Historia |
|---|---|---|---|
| Registrar vehículo | US-TAL-001 | Entregar refacciones | US-TAL-013 |
| Consultar expediente | US-TAL-002 | Registrar consumo | US-TAL-014 |
| Registrar recepción | US-TAL-003 | Registrar devolución | US-TAL-015 |
| Generar orden de servicio | US-TAL-004 | Registrar actividades | US-TAL-016 |
| Registrar diagnóstico | US-TAL-005 | Agregar trabajos adicionales | US-TAL-017 |
| Generar presupuesto | US-TAL-006 | Ejecutar pruebas | US-TAL-018 |
| Solicitar autorización | US-TAL-007 | Realizar control de calidad | US-TAL-019 |
| Autorizar parcialmente | US-TAL-009 | Cerrar orden | US-TAL-020 |
| Asignar mecánico | US-TAL-010 | Entregar vehículo | US-TAL-021 |
| Programar trabajo | US-TAL-011 | Consultar historial | US-TAL-022 |
| Solicitar refacciones | US-TAL-012 | Registrar garantía | US-TAL-023 |
| | | Gestionar citas | US-TAL-024 |

Las 23 están cubiertas. Además hay ocho historias de E2 que D-15 no lista y que el flujo necesita: registrar la autorización total (US-TAL-008), tablero (US-TAL-025), cancelar (US-TAL-026), catálogos del taller (US-TAL-027), sustituir (US-TAL-028), espera de refacción (US-TAL-029), anticipo (US-TAL-030) y uso en tableta (US-TAL-031).
