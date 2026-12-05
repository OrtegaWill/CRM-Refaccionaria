# IT-346 — Revisión (precios y sesión, DEC-170; cubre la acotada)

**Veredicto: PASA.** Revisor, 2026-12-05, commits ca6b8575 y 926badcd sobre IT-331.

- Exclusividad PASA: los 6 archivos de código están en la reserva y su ampliación (051e40d0); `docs/estado.md` lo cambió el coordinador.
- Aviso solo en vuelo o sin respuesta PASA: `cambio-masivo.ts:117` (`aplicando || porConfirmar()`); pruebas `cambio-masivo.spec.ts:35` y `:46`.
- No queda registrado al resolverse PASA: `aplicando` vuelve a false (`cambio-masivo.ts:129`) y `EnvioCongelado.resolver` descarta; prueba `cambio-masivo.spec.ts:62`.
- El diálogo no cambia para otras capturas PASA: rama `@else` con el texto anterior (`confirmar-cierre.html:145`); prueba `confirmar-cierre.spec.ts:39`.
- Sin datos ni clave para la siguiente persona PASA: `capturaDeLaSesion` llama `envio.descartar()` (clave y datos a null, `vuelta++` anula la respuesta tardía); los paneles se cierran al salir (`app.ts:97`) y `DestroyRef` quita ambos registros; prueba `cambio-masivo.spec.ts:58-59`.
- Pruebas filtradas (cambio-masivo, confirmar-cierre, precios, captura-sesion) con `flock angular.lock`: 42 de 42.
- Mutaciones, 3 de 3 mueren: M1 `aplicando` nunca true (1 falla); M2 `aplicando` no se limpia (2 fallas); M3 el diálogo siempre con el aviso (2 fallas).
- Observación menor, no bloquea: la prueba de `:62` no afirma `hayEnvioSinRespuesta()` falso tras aplicar (lo cubre M2 vía recarga).
- Sin secretos ni datos reales. Carga 11 (>8): batería completa a la CI; `node_modules` enlazado de forma temporal y quitado.
- Limpieza: sin procesos ni contenedores propios.
