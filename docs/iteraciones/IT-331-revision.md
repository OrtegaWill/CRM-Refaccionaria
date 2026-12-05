# IT-331 — Revisión (precios, DEC-170; cubre la acotada)

**Veredicto: PASA.** Ciclo 1 de 2. Commits revisados: `04eaf38e` y `d9f86c24` (base `76cd6117`).

- **Reserva:** PASA. Los 8 archivos del cambio están en la ficha (`catalogo/{cambio-masivo,precios}`, `terceros/{contacto,direccion}-formulario`, sus `spec` y la ficha).
- **K3, en vuelo:** PASA. `cambio-masivo.ts:237` la guardia niega el cierre con `ocupado()`; «Cancelar» usa `intentarCerrar` y queda deshabilitado (`:189-195`). Prueba `cambio-masivo.spec.ts:216`.
- **K3, doble aplicación:** PASA. Sin respuesta, `EnvioCongelado` congela cuerpo y clave; «Reintentar» llama `reintentar()` (`:369`), el formulario y «Simular» quedan bloqueados (`:71`, `:198`). Prueba `cambio-masivo.spec.ts:228` compara cuerpo y `Idempotency-Key` del reintento con los del original.
- **K3, relectura:** PASA. `precios.ts:323-325` relee siempre al cerrar. Prueba `cambio-masivo.spec.ts:260`.
- **K6:** PASA. `contacto-formulario.ts:100-103` y `direccion-formulario.ts:97-100`: guardia con `ocupado()` y «Cancelar» con `intentarCerrar`, deshabilitado. Pruebas `contacto-formulario.spec.ts:56,71` y `direccion-formulario.spec.ts:49,64`.
- **Ningún diálogo queda sin salida:** PASA. La guardia solo niega mientras hay petición en el aire, y la petición tiene tiempo máximo (`llamar-api.ts:35`). Al quedar sin respuesta, cerrar pregunta y deja cerrar con «Cerrar sin confirmar». Tras un rechazo se vuelve a cerrar (pruebas `:71` y `:64`).
- **Cierre de sesión con envío congelado:** no bloquea. `app.ts:97` usa `cerrarTodo()` (`closeAll`), que no pasa por la guardia: el panel se cierra, la clave muere con él y no pasa a la siguiente persona (mismo criterio que DEC-088 a e IT-182). El riesgo que queda: el cierre de sesión no avisa que el cambio pudo aplicarse. Si la persona vuelve a entrar, simula y aplica, el ajuste se suma dos veces. Lo mitigan que la tabla se relee y que la simulación muestra los precios ya cambiados. Hace falta una persona que cierre sesión a propósito con el aviso rojo en pantalla. **Menor, para una iteración posterior:** registrar el envío congelado en `CapturaServicio`, para que el cierre de sesión pregunte.
- **Menor (fuera de K6, lo declara el programador):** en contacto y dirección, tras un fallo de red se puede cerrar y la clave se pierde.
- **Seguridad y contrato:** solo cambian las pantallas. El servidor, el contrato, los permisos y el aislamiento no cambian. No hay secretos ni datos reales.
- **Pruebas filtradas** (cambio-masivo, precios, contacto y dirección), en una copia propia con `flock angular.lock`: 28 de 28.
- **Mutaciones (3 de 3 muertas, falla limpia, sin cuelgue):**
  - M1: quitar `if (this.ocupado()) return false` de la guardia. Muere en `:216`.
  - M2: reintentar con clave nueva (`descartar()` y luego un envío nuevo). Muere en `:228`.
  - M3: `precios.ts` relee solo con `true`. Muere en `:260`.
- **No verificado aquí:** `ng lint`, `ng build` y prettier; los repite la CI. La rama está al día con `main` salvo dos commits de documentación (`709e0a47`, `899aa932`).

Limpieza: sin procesos ni contenedores propios.
