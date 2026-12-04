# IT-101 — Revisión, ciclo 1 (revisor, Opus, por lectura, 2026-12-03)

**FALLA.** Bloqueante: ninguna prueba protege `anticipos: false` en producción (`herramientas/banderas.prueba.mjs` no la menciona). Menores: el aviso del corte (`turno-actual.ts:74-77`) manda a «Venta», que no muestra anticipos; `MXN` suelto en `anticipos.ts:223`; sin prueba de otra pestaña. Pasan: sin doble cobro ni doble devolución, cambio (DEC-188), permisos, textos.
