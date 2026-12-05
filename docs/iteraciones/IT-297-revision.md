# IT-297 — Revisión acotada

**Veredicto: PASA.** Commit revisado: `78999422`. 2026-12-05.

- Reserva: cambian `compra-formulario.ts`, su spec y la ficha. Dentro.
- C1: la señal `agregando` bloquea «Agregar», «Registrar» y el envío por Enter (`compra-formulario.ts:353,377-379,418`).
- C2: si el GET falla tras «ya registrada», avisa y cierra (`compra-formulario.ts:491-495,503-507`).
- Mutación (componente anterior con las pruebas nuevas): fallan C1 y C2; 101 pasan.
- Con el cambio: `compras/**` 103/103; eslint y prettier de `app/compras` en verde.
- Build y batería completa: quedan para la CI (no corridos aquí).
- Seguridad, secretos y alcance: sin observaciones.
- Seguimiento (no bloquea, fuera de reserva): `compras/compras.ts:166` solo recarga la lista si el panel cierra con compra; con `false` (C2 y `consultar()`) la compra no aparece hasta recargar.
- Limpieza: sin procesos ni contenedores propios.
