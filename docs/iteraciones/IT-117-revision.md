# IT-117 — Revisión (revisor, Opus, por lectura, 2026-12-04)

**Ciclo 1: FALLA.** Bloqueante: las devoluciones que esperan más de 24 h (parámetros del contador vacíos, forma 99, tarea detenida) no vuelven a considerarse y nunca tendrían nota de crédito. Además: falta la prueba del egreso de una venta en la global; un error cualquiera se cuenta como carrera; no hay tope propio contra el total de la factura. En corrección.
