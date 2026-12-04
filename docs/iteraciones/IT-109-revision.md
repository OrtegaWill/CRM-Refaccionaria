# IT-109 — Revisión (revisor, Opus, por lectura, 2026-12-04)

**Ciclo 1: FALLA.** Sin la marca de pestaña, `consultarRecuperadas()` aún consulta y puede borrar la entrada de un cobro que otra pestaña está enviando; falta su prueba. Menor: `consultar()` ignora el resultado de la marca. En corrección.

**Ciclo 2: PASA** (`508699a3`). Menor abierto: «comprobar de nuevo» sin marca no explica la causa (compras y detalle de anticipo, paneles).
