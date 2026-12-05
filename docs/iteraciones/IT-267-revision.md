# IT-267 — revisión acotada (ciclo 1 de 2), 2026-12-04

Commits 7bb3d0a9..39fd7d98 y 6cde54a5..563027eb. Solo lectura: sin compilar, sin probar, sin correr mutaciones.

## Veredicto: FALLA

## Bloqueante

- **B1. La reversa de abono se sondea en la ruta equivocada (C4, R5; mutación «ruta equivocada»).**
  - `credito/reversa-abono.ts:311` envía por `controlador.cobrarDocumento`, y `ventas/cobro.ts:517` anota la entrada como `documento` (documentoId = operacionId), aunque el envío sale a `/pos/reembolsos`.
  - Tras recargar o salir sin respuesta, `ventas/venta-mostrador.ts:991-1004` recupera toda entrada que no sea `abono`, con el `PosServicio` real, que ahora tiene `sondar`.
  - `GET /pos/pagos/{pagoId}` da 404 y `rutaDeCobro('documento')` sondea `/pos/cobros` con la clave de la reversa. La clave vale por usuario y ruta: responde 400, o sea un «no» definitivo y falso; se borra la entrada (y deja de bloquear el corte) aunque la reversa pueda confirmarse después.
  - Reproducir: revertir un abono en efectivo, retener la respuesta de `/pos/reembolsos`, recargar y abrir mostrador.
  - La ruta fija del adaptador (`credito/adaptador-de-pos.ts:16-29`) no cubre este camino, y `reversa-abono.ts:182` ni siquiera la pasa. La entrada debe distinguir la reversa (o no sondearse), con una prueba de recuperación desde mostrador.

## Menores

- SPEC-POS-001 está reservada y no se tocó: «Si se pierde la respuesta de un cobro» (punto 2, «404 si no se registró») no menciona plazo ni sonda y contradice R1.
- La precisión de SPEC-CORE-002 §5.1 (coordinador, DEC-214) no aparece en esta rama.
- Abono y reversa siguen sin sonda en sus pantallas (`credito/abono-formulario.ts:281`, `credito/reversa-abono.ts:182`): ahí un 404 sigue valiendo «no». Declarado en la ficha; necesita reserva.
- Mutación «sondear esperando autorización» (C3) no se corrió aparte; `sonda-de-clave.spec.ts:167` solo la cubre por el mecanismo de envío en el aire.
- La espera agotada fija un 500 y no el 409 del diseño: hallazgo declarado, decide el coordinador.

## Comprobado por lectura

- Reserva: todos los archivos del diff están en la reserva o en la ampliación.
- Hay prueba para las demás mutaciones de la ficha (`sonda-de-clave.spec.ts`, `operacion-con-diario.spec.ts`, `cobro.spec.ts`).
- LEEME de `nucleo/comun` y `ventas` coincide con el código leído.

## No verificado

Pruebas, build, lint, .NET y resultado de las mutaciones (solo el reporte del programador). La revisión de dinero la hace otra sesión.

Limpieza: sin procesos ni contenedores propios.
