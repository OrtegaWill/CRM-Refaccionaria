# Cola de trabajo (flujo continuo, orden de Ortega del 2026-12-10)

**EN PAUSA (Ortega, 2026-12-10: «ya no lances mas tareas, vamos a esperar a que terminen»):** no lanzar fichas ni agentes nuevos, tampoco desde el control horario, hasta que Ortega lo indique.

**Regla:** al terminar un agente, el coordinador lanza de inmediato: (1) su revisor, si la ficha es compleja; (2) la primera ficha de esta cola cuya dependencia esté cumplida y cuya reserva no choque. Tope por medición: carga ≤6 y ≥2 GB disponibles; en la práctica, 2 programadores de servidor compilando más 1 o 2 ligeros (pantallas, guiones, documentos, revisión). Mantener al menos 3 fichas listas: al lanzar una, escribir la siguiente.

| Orden | Ficha | Tipo | Depende de | Estado |
|---|---|---|---|---|
| — | IT-502 CRM recordatorios | servidor | — | entregada (PR 343), en revisión |
| — | IT-503 SYN versiones | servidor | — | PR 345, en corrección |
| — | IT-504 cortafuegos y CI | ligero | — | revisada (PR 342), en CI |
| — | IT-505 filtro «Hasta» en ventas | servidor | PR 340 | PR 346, en revisión |
| 1 | IT-510 filtro «Hasta» en pendientes de cobro | servidor | PR 346 | en cola |
| — | IT-506 nombre del producto en devoluciones | ligero | PR 339 y 340 | entregada (PR 344), en CI |
| — | IT-508 TAL OC-10 | servidor | PR 341 | PR 347, en revisión |
| — | IT-507 aplicador de INV | servidor | hueco | en curso |
| — | IT-509 indicadores de CRM | servidor | IT-502 | en curso |
| 6 | IT-511 escritura cerrada (CORE y CAT) | servidor | IT-503 | por detallar |

**Del coordinador:** regenerar el instalador y probarlo cuando estén fusionados los PR 339 y 340 (condición G2 del aprobador).

**Por escribir cuando bajen las de arriba:** SYN-06 (tras IT-503), TAL OC-11, marca de unidad de SPEC-VEN-004 en TER, CAT-002 (es V2).

**Fuera (esperan datos de Ortega, cliente o terceros):** timbrado real, factura consolidada, indicadores de taller con horas hábiles, tablero por rol, citas, central en hospedaje real.

**Por escribir también:** los recordatorios de CRM pueden repetirse si la empresa purga avisos leídos (pide migración crm/0006; IT-502).

**Por escribir también:** escritura cerrada en CORE y CAT cuando el central administra el dato (D-503-2, tras IT-503).

**Por escribir (revisión de IT-507, antes de V1):** (a) cargar CAT e INV en el central y conectar la línea base de INV y CAT (§8.6 no está cerrado); (b) eventos de INV completos: negativo pendiente, reserva del movimiento, vigencia de reserva y recepción de red (SPEC-SYN-002 §7.3 y §13.3); (c) en la ficha de IN6, que SYN toma el primer aplicador por tipo.

**Por escribir (DEC-261):** el instalador (Linux y Windows) coloca la clave pública de versiones al dar de alta la sucursal; incluye cómo se genera la pareja de claves en el central, sin llaves en el repositorio.
