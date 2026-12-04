# IT-185 — Revisión acotada, ciclo 1 de 2

**Revisor, 2026-12-04. Solo lectura, sin compilar ni correr pruebas. Diff `bb423b59..1f815a55`. Veredicto: PASA.**

- Reserva: PASA. Son 10 archivos, todos reservados (`ventas/LEEME-anticipos.md` está permitido). No toca `ventas/cobro*`.
- Tarea 1, abono: PASA. `olvidar` (`abono-formulario.ts:318`) genera otro `abonoId` y limpia captura, avisos, errores y lo registrado. `recuperar` y `terminar` se cortan por `vigencia`.
- Tarea 2, pendientes: PASA. `descartar()` al cambiar la sesión y al destruirse; `ocupado` se libera; un diálogo que sobreviva no cobra.
- Tarea 3, anticipos: PASA. El ciclo de `recuperar` se corta después de cada `await`; los diálogos que sobrevivan no siguen.
- Tarea 4, reversa: PASA. `descartar()` al destruirse; la respuesta descartada no se guarda.
- Flujos colgados: no encontré ninguno. Las salidas tempranas ocurren con el controlador ya en `captura`, y `alResponder` queda sin efecto.
- Datos de otra persona: no encontré caminos alcanzables. Además, `app.ts` cierra y bloquea las superposiciones al salir la sesión.
- Pruebas: cubren los cuatro arreglos con peticiones, diario y latidos reales (reloj falso).

## Mutaciones (juzgadas por lectura, no ejecutadas)
- El abono conserva `abonoId`: muere (`abono-formulario.spec.ts`, `documentoId` distinto y los dos casos de recuperación).
- Pendientes sin `descartar()` al cambiar la sesión: muere (la fase seguiría en `por-confirmar`).
- Ciclo de anticipos sin corte al destruirse: muere (`expectNone` de `an-2`).

## Menores, no bloquean
- `reversa-abono.ts:193,200`: `operacionId` y `pagoIds` sobreviven al cambio de sesión. Si el panel sobreviviera, otra persona reescribiría la entrada del diario de la anterior. Hoy `app.ts` cierra el panel.
- `abono-formulario.ts:579`: `imprimirComprobante` no mira `vigencia` tras leer el comprobante. Es anterior a esta iteración.
- `pendientes.ts:204`: `ofrecerAnticipos` puede intentar abrir su diálogo después del cambio; lo detiene el bloqueo de `app.ts`. El arreglo estaría fuera de la reserva.
- La guarda del diálogo de anticipos que sobreviva no tiene prueba (lo declara el reporte).

## No verificado
`npm run verificar` y las mutaciones ejecutadas: se toma el reporte del programador; falta la CI. Queda la segunda revisión (DEC-170).

Limpieza: sin procesos ni contenedores propios.
