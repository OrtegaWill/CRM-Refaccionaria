# IT-182 — Segunda revisión (DEC-170, dinero)

**Revisor (Opus), 2026-12-04. Solo lectura, sin compilar. Veredicto: NO PASA.**

- Exclusividad: PASA. Los 6 archivos del diff están en la reserva.
- Respuesta tardía tras `descartar()` (envío, reintento, consulta, recuperación, recuperarAbandonadas): PASA. `vuelta` se revisa después de cada `await` (`operacion-con-diario.ts:439,462,472,482,499,528,579,594`; `envio-congelado.ts:53`). Las pruebas de `operacion-con-diario.spec.ts:222-344` cubren cada camino.
- 404 con el envío en el aire en la MISMA pestaña: PASA (`operacion-con-diario.ts:577-581`). No bloquea para siempre: `finally` lo saca de `enElAire` al responder o fallar, y una recarga vacía el conjunto. Mientras tanto, `bloqueaA` frena solo esa clase y ese grupo, y `consultarRecuperadas` lo puede volver a preguntar.
- **FALLA: otra pestaña borra la entrada mientras el envío descartado sigue en el aire.** `descartar()` detiene el latido (`operacion-con-diario.ts:557`), pero el envío sigue sin responder. Las escrituras no tienen tiempo máximo en el cliente: no hay `timeout` ni `AbortSignal` en `llamar-api`. Si pasan más de `VIGENCIA_DEL_LATIDO_MS` (180 s, `diario-de-envios.ts:36`), otra pestaña de la misma persona ya no ve la entrada como de una pestaña viva (`diario-de-envios.ts:170-171`). `recuperar` la toma con `sinResolver` y `tomar`. Su `enElAire` es de otro contexto, está vacío, y el 404 da «no» y `resolver` (`:581-583`). Si el envío se aplica después, el cobro o el movimiento quedan fuera de la vista y se pueden capturar otra vez. Es justo la mutación de la ficha: «se pierde la entrada del diario sin confirmación».
  - Arreglo: el latido de un envío que salió vive hasta que responde, aunque se descarte. Por ejemplo, un `setInterval` por vuelo dentro del envoltorio de la llamada (`:457-460`), que se limpia en el mismo `finally`. `descartar()` ya no lo detiene. Hace falta una prueba con reloj falso: tras `descartar()` con el envío pendiente, `renovarLatido` se sigue llamando después de 180 s y deja de llamarse cuando responde.
- Fuera de esta iteración (no cambia el veredicto): al recargar, el navegador corta el envío y el conjunto se vacía. Un 404 mientras el servidor aún procesa sigue resolviendo la entrada. Es la ventana de L27 que ya existía.

## `app/ventas/cobro.ts` (ControladorDeCobro): el hueco se confirma, para una iteración aparte
- `consultar()` (`:224-234`) no revisa nada después del `await`. Tras `descartar()` pone la fase en `registrado`, `no-registrado` o `por-confirmar`, y `existe()` (`:345-347`) deja en `resuelto` el folio y el total del cobro anterior a la vista de la siguiente persona. Con `por-confirmar` y `ultimo = null`, la pantalla se queda en ese estado y no se puede reintentar ni consultar.
- `recuperar()` (`:262-281`) sigue después del `await`. Vuelve a llenar `sinConfirmar`, que `descartar()` ya había vaciado, y arranca un `latidosApartados` que nadie detiene. Ese latido es eterno: las demás pestañas quedan bloqueadas mientras viva esta.
- `recuperar()` y `consultarSinConfirmar()` (`:264` y `:290-295`) resuelven con un 404 aunque el envío de esta pestaña siga en el aire. `descartar()` (`:303`) corta el latido del vuelo, igual que la FALLA de arriba.
- Arreglo: aplicar el mismo patrón. Un contador `vuelta` que `descartar()` incrementa, y que `consultar`, `recuperar`, `consultarSinConfirmar` y `confirmarRepetido` revisan después de cada `await`; si cambió, no tocan fase, `resuelto`, `sinConfirmar` ni latidos, y no llaman a `resolverCobro`. Además, un conjunto de `documentoId` en el aire para que un 404 dé «desconocido», y el latido de cada vuelo hasta que responda. Mejor todavía: montar `ControladorDeCobro` sobre `OperacionConDiario`.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).

## Ciclo 2 (commit 18f00955), 2026-12-04: PASA
- Exclusividad: PASA. Los 4 archivos del commit están en la reserva.
- FALLA anterior corregida: PASA. Ahora cada envío que sale tiene su propio latido (`operacion-con-diario.ts:190-197`). `descartar()` no lo detiene, y se limpia en el mismo `finally` que lo saca de `enElAire`. Cada `reintentar()` pasa por el mismo envoltorio, así que también lleva su latido.
- Prueba: PASA. Hay una prueba para el envío y otra para el reintento (`operacion-con-diario.spec.ts:364-397`). Usa reloj falso: el latido sigue después de 180 s con el id correcto, se detiene cuando llega la respuesta y no deja temporizadores (`getTimerCount() === 0`). Sin el arreglo, la primera comprobación falla; sin el `clearInterval`, falla la última.
- Nota menor, no bloquea: si `llamada` lanzara una excepción síncrona, el intervalo quedaría vivo. `llamarApi` devuelve siempre una promesa.
- `cobro.ts` sigue pendiente para una iteración aparte, como se dijo arriba.
