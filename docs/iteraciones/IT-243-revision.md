# IT-243 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA.** Cambio revisado: `dc0ac3b5..c1439207`, sobre IT-236. Revisión por lectura: no compilé ni corrí pruebas.

## Reserva

Cumple: `cobro-dialogo.ts`, `pendientes.ts`, `venta-mostrador.ts`, `LEEME.md`, `pendientes.spec.ts`, `venta-mostrador.spec.ts`, `venta-credito.spec.ts` (pruebas de la venta) y la ficha. `cobro.ts` no cambió.

## Criterios

- H1, H2, H7, A1 a A4: resueltos en el código y cada uno con prueba que lo ejerce.
- Abonos (`credito/abono-formulario.ts`): sin regresión por lectura. El diálogo compartido muestra el aviso y deshabilita «Cobrar» (`cobro-dialogo.ts:293`); la fase sigue en captura, así que se puede cerrar sin perder el formulario, y al volver el servidor se habilita solo. Repetir y consultar un envío sin respuesta siguen disponibles. «Cobrar abono» del formulario queda habilitado y abre el diálogo, que dice por qué no cobra. Anticipos recibe el mismo efecto. No hay prueba propia en Abonos ni en Anticipos; el bloqueo lo cubre la de Pendientes (H7).

## Mutaciones de la ficha (analizadas sobre las pruebas, no ejecutadas por mí)

| Mutación | La mataría |
|---|---|
| Cobrar con cantidad inválida (quitar la condición de `cobrable`, `venta-mostrador.ts:846`) | A1: botón «Cobrar» deshabilitado |
| Estado de otro documento (quitar el bloqueo por `porResolver`) | H1: «Cobrar A-000778» deshabilitado |
| Segundo original (`copia=false` fijo) | H2: `['false','true']` |
| Cobrar sin servidor (quitar la condición de `cobro-dialogo.ts:293`) | H7: botón deshabilitado y sin `POST /pos/cobros` |

El programador reporta las cuatro en rojo y 414 de 414 en `ventas/*.spec.ts`.

## Bloqueantes

Ninguno.

## Menores

1. `venta-mostrador.spec.ts`, A1: la prueba dice «ni cotizado», pero no elige cliente; sin cliente `Alt+G` nunca envía. Quitar `!this.hayCantidadInvalida()` de `puedeGuardarCotizacion` (`venta-mostrador.ts:1356`) sobreviviría.
2. Sin prueba del bloqueo sin servidor en «Cobrar con anticipo» (`venta-mostrador.ts:585` y `:1625`, evita dejar el documento pendiente) ni en «Cobrar de contado» (`:473`).
3. `pendientes.ts:218-223`: un cobro resuelto como registrado desde la página dice el folio, pero `nuevaVenta()` descarta el cambio que trajo el reintento y no se ofrece imprimir el comprobante.

## No verificado

Ejecución de pruebas, lint, formato y axe: quedan a la CI antes de fusionar.
