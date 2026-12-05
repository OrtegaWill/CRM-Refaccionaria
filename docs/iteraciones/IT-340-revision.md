# IT-340 — Revisión (dinero, DEC-170; cubre la acotada)

- **Commit revisado:** c2244c6b (sobre IT-320 ya revisada). Revisión del 2026-12-05.
- **Veredicto: PASA.**

## Comprobaciones
1. **Exclusividad: PASA.** El commit toca `ventas/turno-dialogos.ts`, `ventas/turno-actual.spec.ts`, `credito/abonos.ts`, `credito/abono-formulario.ts`, `credito/abonos.spec.ts` y la ficha; todo dentro de la reserva.
2. **F2 corte: PASA.** `turno-dialogos.ts:743-744` avisa a quien abrió también en el éxito; `turno-actual.ts:384` y `turnos.ts:213` releen con `r || dudoso` (una sola lectura con «Listo»). La guardia (`turno-dialogos.ts:704-707`) solo deja de preguntar con `resultado()` puesto: antes del éxito sigue preguntando si hay importes contados, y en vuelo no cierra.
3. **F2 reversa y abono: PASA.** `abonos.ts:270-273` y `:290-293` releen siempre al cerrar. `abono-formulario.ts:367-372`: deja de preguntar solo mientras se lee un abono ya registrado (`lecturas() > 0`, con el cobro bloqueado); con envío sin respuesta (`sinRespuesta`) sigue preguntando.
4. **Pruebas filtradas** (`turno-actual`, `turno-dialogos`, `turnos`, `abonos`, `abono-formulario`, `reversa-abono`; copia propia, candado `angular.lock`): 108 de 108.
5. **Mutaciones (3 de 3 mueren, de forma limpia):**
   - M1 sin `alQuedarEnDuda` en el éxito del corte: muere la prueba IT-340 de `turno-actual.spec.ts`.
   - M2 guardia del corte sin `resultado() === null`: muere la misma prueba (pregunta por captura).
   - M3 `hayCaptura` sin `lecturas() === 0`: muere «abono ya registrado aún leyéndose» de `abonos.spec.ts`.
6. **Seguridad y datos:** sin cambios en permisos, rutas ni llamadas al servidor; sin secretos ni datos reales. **Alcance:** nada fuera de F2.

## Observaciones (no bloquean)
- No hay prueba positiva de que el corte pregunte con importes contados y sin corte registrado; el código lo conserva (comprobado leyendo). Conviene agregarla en una próxima iteración de `ventas/`.
- Sin prueba propia del corte ajeno desde «Turnos» (lo declara el programador); usa el mismo diálogo y la misma relectura con `dudoso`.
- Mientras se lee un abono anterior resuelto como registrado (`alResolverAnterior`), una captura nueva tecleada en ese lapso no se pregunta; al terminar la lectura ya no se preguntaba antes de IT-340 (`registrados().length > 0`). Riesgo bajo: el cobro está bloqueado en ese lapso.

Batería completa: la CI. Limpieza: sin procesos ni contenedores propios.
