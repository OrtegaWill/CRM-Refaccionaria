# IT-184 — Segunda revisión (DEC-170, dinero)

**Revisor (Opus), 2026-12-04. Solo lectura, sin compilar. Commits `a2648cf0` y `c729dd60`. Veredicto: PASA.**

- Exclusividad: PASA. El diff contra `f6345991` tiene 4 archivos: `cobro.ts`, `cobro.spec.ts`, `LEEME-correcciones.md` de `app/ventas` y la ficha. Todos están en la reserva. No toca `bibliotecas/nucleo/comun/`.
- Tarea 1, respuesta tardía tras `descartar()`: PASA. `vuelta` se revisa después de cada `await`:
  - `lanzar` y `reintentar` (`cobro.ts:213,224`);
  - `confirmarRepetido` (`:168`);
  - `consultar`, a través de `preguntar`, que devuelve `null` (`:241,387`);
  - `recuperar` (`:292`);
  - `consultarSinConfirmar` (`:321`);
  - la segunda pregunta del anticipo (`:367`).

  Sin `aplicar`, nada llama a `resolverCobro`, y la entrada se queda a nombre de quien la envió. `recuperar` ignora las entradas de otra persona (`:279`).
- Tarea 2, 404 con el envío en el aire: PASA (`:79-81`, `:385-393`). El conjunto es de la pestaña, así que también cubre a otro controlador.
- Tarea 3, latido por envío: PASA. `enVuelo` (`:463-471`) lo limpia en `finally`, y `descartar()` (`:337-348`) no lo toca.
- Tarea 4: se justifica no montarlo sobre `OperacionConDiario`.
- Pruebas: `cobro.spec.ts` cubre cada camino, más el reloj falso pasados 180 s. Las 3 mutaciones de la ficha mueren, según el reporte (9, 2 y 2). No las volví a correr.
- Caminos de cobro duplicado: no encontré ninguno en `cobro.ts`. Mientras se consulta, la interfaz no ofrece reintentar ni cancelar (`envio-sin-respuesta.ts:13-75`, `cobro-dialogo.ts:323`).
- Nota menor, no bloquea: `volaba` se calcula solo antes del `await` (`:385`). Un envío del mismo documento que sale durante la consulta no cuenta. Ninguna pantalla actual lo provoca. Arreglo: `volaba || sigueEnElAire(...)` también después.

## Pendientes fuera de la reserva: juicio
1. **`credito/abono-formulario.ts`: DEFECTO REAL, el más grave.** El `limpiar` de `capturaDeLaSesion` (`:300-306`) llama a `descartar()`, pero no regenera `abonoId` (`:258`). Ese id se adoptó en `recuperar` (`:325`, cuando la entrada queda apartada) o es el del abono que quedó en el aire. Así, la persona siguiente envía su abono con el `documentoId` de la anterior (`:464`), con otra clave y otros pagos. Puede pasar:
   - que el abono de B quede registrado con el id de A, y que A, al consultar, reciba «sí quedó» por un abono que no es el suyo (cobro de A perdido de vista);
   - que A llegue primero y B vea un rechazo, o el folio de A.

   Arreglo: en `limpiar`, `abonoId = uuidV7()` y `aviso` en `null`.
2. **`ventas/pendientes.ts`: DEFECTO REAL.** No usa `capturaDeLaSesion` ni `DestroyRef`. Si cambia la sesión con un cobro en `por-confirmar`, la persona siguiente ve el envío de la anterior y puede «Reintentar». `anotar` (`cobro.ts:407-417`) reescribe la entrada a su nombre: la persona anterior la pierde de vista, y la siguiente ve su folio. Además, al destruirse la pantalla, `latido` queda vivo para siempre.

   Arreglo: `capturaDeLaSesion(() => controlador.sinRespuesta, () => controlador.descartar())` y `onDestroy(descartar)`.
3. **`ventas/anticipos.ts`: DEFECTO REAL, de gravedad media.** El ciclo `for … await recuperar(e)` (`:174-186`) sigue después de que `onDestroy` llamó a `descartar()`. En las entradas siguientes, `vuelta` ya no cambia: aparta y arranca `latidosApartados` (`cobro.ts:309-312`), que nadie detiene. Las otras pestañas quedan bloqueadas mientras viva esta. No duplica dinero.

   Arreglo: una bandera `destruida`, o la sesión inicial, que corte el ciclo. Es la trampa que ya anota el LEEME.
4. **`credito/reversa-abono.ts`: menor, sin duplicado.** `operacionId` y `pagoIds` sobreviven a `descartar()`, y el servidor responde idempotente. Faltan dos cosas:
   - `onDestroy(descartar)`, para que el latido no quede vivo;
   - que el adaptador (`:184`) no escriba `this.respuesta` tras descartar, porque `terminar` (`:319`) podría enseñar los documentos reabiertos de la persona anterior.

## Reserva mínima de IT-185
`credito/abono-formulario.ts` y su `.spec.ts`, `ventas/pendientes.ts` y su `.spec.ts`, `ventas/anticipos.ts` y su `.spec.ts`. Si se incluye el punto 4: `credito/reversa-abono.ts` y su `.spec.ts`. `cobro.ts` no hace falta, salvo la nota menor de `volaba`. Mutaciones que deben morir:
- el cambio de sesión conserva `abonoId`;
- `pendientes` sin `descartar()` al cambiar la sesión;
- el ciclo de anticipos no se corta al destruirse.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
