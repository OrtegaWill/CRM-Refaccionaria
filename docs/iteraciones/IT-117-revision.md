# IT-117 — Revisión (revisor, Opus, por lectura, 2026-12-04)

**Ciclo 1: FALLA.** Bloqueante: las devoluciones que esperan más de 24 h (parámetros del contador vacíos, forma 99, tarea detenida) no vuelven a considerarse y nunca tendrían nota de crédito. Además: falta la prueba del egreso de una venta en la global; un error cualquiera se cuenta como carrera; no hay tope propio contra el total de la factura. En corrección.

**Ciclo 2: FALLA** solo por falta de prueba que cruce el tope. El bloqueante y el egreso de la global quedaron cerrados. Observación: la vuelta completa crece con el historial, sin prueba de volumen. **Decisión del coordinador (DEC-105):** un encargo corto para la prueba del tope y su mutación; no hay tercer ciclo.
