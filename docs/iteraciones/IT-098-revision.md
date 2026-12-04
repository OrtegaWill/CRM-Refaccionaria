# IT-098 — Revisión, ciclo 1 (revisor, Haiku, por lectura, 2026-12-03)

**FALLA.** Bloqueante: `navegador/facturacion.mjs:128` registra `hayBotonPdf` y no lo afirma; el recorrido da 32/32 sin descargar el PDF desde la pantalla. Menores: el filtro del 404 (`:370-373`) vale para toda la corrida; el emisor se inserta por SQL y no cubre la opción «Simulado» (`:204`). Reserva, datos y secretos: pasan. Mutaciones sin correr.

**Decisión del coordinador:** se corrige dentro de IT-099.

## Ciclo 2 (Haiku, por lectura)

**PASA**; recorrido de facturación 33/33 en local (IT-099).
