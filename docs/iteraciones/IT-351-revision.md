# IT-351 — Revisión acotada (2026-12-05, commit 7f0f84a0)

**Veredicto: PASA.**

- Reserva: el commit toca solo `ventas/{venta-mostrador,carrito}.ts`, sus `spec` y la ficha.
- `ng test` filtrado (los dos `spec`), con candado, en copia propia: pasa.
- Mutación 1, `limpiar()` sin `quitada.set(null)`: muere (1 prueba).
- Mutación 2, `reponer()` sin `quitada.set(null)` (doble pulsación): muere (2 pruebas).
- Otra venta: cobrar, suspender, cancelar, guardar cotización, cambiar de persona y toda carga pasan por `limpiar()`, que olvida la línea (por lectura).
- Congelado: botón apagado y `reponer()` no actúa.
- Autorizaciones: la línea capturada no guarda ninguna autorización; solo ajuste y decisión de faltante, y se recalcula. Cambiar de cliente es el mismo ticket: la línea vuelve igual que quedan las demás.
- Foco y teclado: botón nativo; al deshacer, el foco vuelve a la búsqueda. Regiones vivas fijas (§9).

## Observación (baja, no bloquea; por lectura)
- `venta-mostrador.ts`, `quitar()`: no borra `erroresDeCantidad[lineaId]`. Si se quita una línea con cantidad mal escrita y se deshace, el campo muestra la última cantidad válida junto al error viejo y el cobro sigue apagado hasta volver a escribirla. Falla del lado seguro.

Batería completa: pendiente de la CI (sin PR todavía).
