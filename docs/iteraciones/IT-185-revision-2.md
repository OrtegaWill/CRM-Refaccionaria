# IT-185 — Segunda revisión (DEC-170, dinero)

**Revisor (Opus), 2026-12-04. Solo lectura, sin compilar. Diff `bb423b59..1f815a55`. Veredicto: PASA.**

- Exclusividad: PASA. Toca 10 archivos, todos de la reserva: `credito/abono-formulario*`, `reversa-abono*`, `ventas/pendientes*`, `anticipos*`, `LEEME-anticipos.md` y la ficha. No toca `cobro*`, `LEEME-correcciones.md` ni `bibliotecas/`.
- Tarea 1, abono: PASA.
  - `olvidar()` (`abono-formulario.ts:318-340`) regenera `abonoId` y limpia la captura, el aviso, los errores y lo registrado.
  - `vigencia` se revisa después de cada `await`: `recuperar` (`:348-361`), el `enviar` del diálogo (`:496`) y `terminar` (`:562-564`).
  - Si la sesión cambia mientras `recuperar` espera, `olvidar` escribe el id nuevo después de que se adoptó `e.documentoId`, así que gana el nuevo.
- La persona anterior **no pierde de vista** su abono:
  - `ControladorDeCobro.descartar()` (`cobro.ts:337-348`) no llama a `resolverCobro`, y la entrada sigue en el diario con su `usuarioId` y su `documentoId`.
  - El abono de la persona siguiente lleva otro `documentoId` y otra clave, así que `anotarCobro` crea otra entrada y no reescribe la de la anterior.
  - Al volver a abrir el panel, `recuperar` adopta ese id y lo consulta (`:355-358`). La prueba `abono-formulario.spec.ts:124` comprueba que la entrada sigue.
- Sin duplicados por el id nuevo. Antes, dos abonos distintos compartían `documentoId`. Ahora cada captura tiene el suyo, y el envío en el aire de la persona anterior nunca se reenvía: su `EnvioCongelado` se descartó.
- Tarea 2, pendientes: PASA.
  - Llama a `capturaDeLaSesion` y `onDestroy` con `descartar()` (`pendientes.ts:161-178`).
  - Revisa la vigencia después de `ofrecerAnticipos` (`:212`) y en el `enviar` del diálogo (`:231`).
- Tarea 3, anticipos: PASA. El ciclo de `recuperar` se corta (`anticipos.ts:186-189`) y no arranca latidos apartados. También hay guardas en recibir y en el `enviar` del diálogo (`:238,262`).
- Tarea 4, reversa: PASA.
  - `onDestroy(cortar)` está en `reversa-abono.ts:236`.
  - El adaptador no guarda la respuesta descartada (`:184-187`).
  - `cortar` pone `respuesta` en `null`.
- Cambio de persona sin pasar por la salida de sesión: revisado, no se puede dar. `desbloquear` usa la misma persona (`sesion.servicio.ts:237-249`). Toda otra entrada pasa por `cerrarLocal` (`sin-sesion`), que siempre llama a `limpiar` (`captura-sesion.ts:39-41`). Además, `app.ts:92-108` cierra los paneles y navega a `/`, así que que `inicial` sea fijo no deja ningún hueco.
- Pruebas: hay 16 rotuladas «SPEC-POS-001, IT-185». Cubren el id nuevo con el abono en el aire, apartado y consultándose, el diálogo que sobrevive, el abono que se estaba leyendo, la respuesta tardía de la reversa y el latido al destruirse. Las 3 mutaciones de la ficha mueren según el reporte; no las volví a correr.
- Notas menores, no bloquean:
  1. La guarda del diálogo de anticipos no tiene prueba propia; está declarado en la ficha.
  2. `recuperar` del abono toma solo la primera entrada de tipo abono (`.find`). Ya era así antes; las demás siguen en el diario.
  3. La nota de `volaba` en `cobro.ts` sigue pendiente, fuera de la reserva.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
