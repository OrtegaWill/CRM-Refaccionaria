# IT-294 — Revisión acotada (commit 979b28a7)

**Veredicto: PASA.** 2026-12-05.

- Reserva: los 5 archivos del cambio están en la ficha (o son la ficha).
- «En espera» (`venta-mostrador.ts:625-650`): solo añade `hayCantidadInvalida()` al bloqueo, el mismo cómputo vigente que ya bloquea Cobrar (se limpia si la línea cambia o se quita). Sin cantidad inválida el botón queda como antes y sin `aria-describedby`. F8 y F9 no cambian: F8 llama a `guardarEnEspera()`, que no envía y avisa (`:1499`).
- `Abono.version` (`finanzas.tipos.ts:177`): el tipo `Abono` solo llega de `GET /abonos` y `GET /abonos/{id}`; ambas arman con `ArmarAsync` y `AbonoDto.Version` es `int` sin omisión (`Finanzas.Aplicacion/Consultas.cs:44-46,243-256`). El cobro y la reversa devuelven otros tipos. La guarda de `reversa-abono.ts:398` se conserva.
- Pruebas corridas (con candado): `venta-mostrador.spec.ts` y `reversa-abono.spec.ts`, 2 archivos, 75 de 75. Lint, build y batería completa: no repetidos aquí; los confirma la CI.
- Sin mutaciones (la ficha no lista; las aserciones nuevas dependen directamente del cambio). Sin secretos ni datos reales.
- Limpieza: sin procesos ni contenedores propios.
