# IT-092 — Revisión, ciclo 1 (revisor, Opus, 2026-12-03)

**FALLA.** Bloqueantes: CP-FIS-81 sin prueba ni medida (unas 3 inserciones por venta, `FacturaGlobal.cs:497`); CP-FIS-70 no prueba un cambio de horario; falta el aviso a 24 horas del cierre (punto 12).

Menores: venta tardía en periodo ya emitido responde `propuesta_desactualizada` sin fin; la forma propuesta puede diferir de la emitida; todas las partes en una transacción (el texto pide una por parte; se acepta por más segura, a confirmar); el objeto de impuesto se evalúa con fechas distintas; `FacturaGlobal.cs:268` sin `empresa_id`; LEEME desactualizado. Dudas de negocio: empate de formas o sin pagos; periodicidad por descripción.

## Ciclo 2 (2026-12-03)

**PASA** por lectura; fusionar exige la CI en Linux y Windows sobre `5df7b801`. Antes de cerrar la ola: escribir en SPEC-FIS-001 el campo `avisos`, los códigos `fis.global.plazo_por_vencer`, `plazo_vencido` y `periodo_ya_emitido`.
