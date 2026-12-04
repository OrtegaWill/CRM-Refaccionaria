# IT-164 — Revisión (ciclo 1, por lectura, 2026-12-04)

**PASA** (`0db56c5f`, `0115ef28`, `d3b709b3`). Sin compilar ni correr pruebas; la batería queda a la CI.

- Reserva (ampliada) respetada.
- Sin sesión: no salen cobro con pagos (`cobro.ts:192`), devolución con pagos (`operacion-de-dinero.ts:93`), anticipo (`aplicar-anticipo-dialogo.ts:258`); retiro y depósito ya se bloqueaban (`turno-dialogos.ts:328`). Sin pagos sigue saliendo: no bloquea de más.
- H6 (`turnos.ts:197-201`): solo da por reabierto con estado `abierto` y más reaperturas; si la relectura falla, muestra el error.
- F4 (`venta-mostrador.ts:782`, `902-911`): sin otro registro de F4, callado con diálogo abierto; solo llama a `precios/calcular`, no toca el ticket.
- Menores: aplicar anticipo sin sesión sin prueba propia; H6 sin prueba de los casos `version` y relectura fallida.
