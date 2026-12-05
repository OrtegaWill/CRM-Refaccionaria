# IT-267 — Segunda revisión (DEC-170, dinero)

- **Revisor:** sesión distinta de la del programador, 2026-12-04, solo lectura sobre `563027eb`.
- **Veredicto: PASA**, con tres observaciones que no bloquean (abajo).

## Comprobaciones

1. **Rutas de la sonda = rutas del envío (C4/R5): PASA.** `rutaDeCobro` (`app/ventas/cobro.ts:105`) y `rutaDeOperacion` (`operacion-de-dinero.ts`) contra los `post` reales: venta `/pos/ventas` (`pos.servicio.ts:224`), pendiente y crédito `/ven/documentos` (`ventas.servicio.ts:51`, `cobro.ts:214-222`), cobro y anticipo `/pos/cobros` (`pos.servicio.ts:229`, `anticipos.servicio.ts:67`), reembolso `/pos/reembolsos` (`devoluciones.servicio.ts:120`, `anticipos.servicio.ts:103`), cancelar, devoluciones, aplicar y devolver anticipo con el mismo identificador. Ningún «no» falso por ruta.
2. **Ningún 404 es «no» con sonda (R1): PASA.** `sonda-de-clave.ts` `consultarConSonda`: sin clave → desconocido; 400 → «no» cerrado; 422 → se vuelve a consultar; lo demás desconocido. Las entradas recuperadas llevan clave y latido en las tres pantallas (`operacion-de-dinero.ts:130`, `turno-dialogos.ts:75`, `aplicar-anticipo-dialogo.ts:437`, `cobro.ts:570`).
3. **Recarga y varias pestañas: PASA.** En el aire solo mientras la petición vive (`operacion-con-diario.ts:203-212`); Pendientes revisa el cobro anterior del mismo documento con candado de pestaña (`cobro.ts` `revisarAnterior`). Dos sondas a la vez: la segunda recibe el 400 guardado (mismo cuerpo vacío), mismo «no».
4. **428: PASA.** El plazo va por petición (`llamar-api.ts` `httpConPlazo`); el interceptor espera la autorización dentro de la llamada, así que el vuelo sigue «en el aire» y no se sondea (C3).
5. **24 h (C2): PASA.** `desde` es el envío o el latido (nunca anterior); pasado el plazo manda la consulta, cuyo 404 ya es cierto.
6. **Espera del candado agotada (500 a ~30-37 s): no duplica ni bloquea.** `SondaDeClaveSinCuerpoPruebas.cs:415`: 500 sin guardar nada bajo la clave, luego 422 y un solo `pos_pago`. El cliente vence a los 30 s antes o lo lee como desconocido; la entrada se queda y se vuelve a sondear. Falta que SPEC-CORE-002 §5.1 diga «500 o 409 = desconocido» (lo escribe el coordinador).
7. **Abonos y reversas: no quedan peor que hoy.** Envían por `FinanzasServicio` con `inject(HttpClient)` sin plazo (`nucleo/finanzas/finanzas.servicio.ts:45`, igual en `iter/IT-263-fin-pantallas-saldos`); solo la consulta `GET /pos/pagos` tiene plazo, y su vencimiento es desconocido. El adaptador sin `ruta` no sondea (`credito/adaptador-de-pos.ts`).
8. **Pruebas filtradas:** `ng test` de `nucleo/comun`, `cobro.spec` y `adaptador-de-pos.spec`: 8 archivos, 109 pruebas en verde. Sin integración .NET local (carga 9.6 al empezar); mutaciones: las 11 del programador, no repetidas.
9. **Rama:** 21 commits detrás de `main`, sin archivos en común con lo tocado.

## Observaciones (no bloquean)

- **O1 (condición para después):** no dar plazo a `FinanzasServicio` sin pasar antes la `ruta` en `credito/abono-formulario.ts:281` (`{ tipo: 'cobro' }`) y `credito/reversa-abono.ts:182` (`{ tipo: 'reembolso' }`). Con plazo y sin sonda, un 404 tras vencer sería «no» y podría duplicar un abono o una reversa.
- **O2:** `saldo-favor-dialogo.ts:216` (aplicar saldo a favor) ahora tiene plazo y no tiene diario ni sonda. Dentro del diálogo repite la misma clave y el mismo `aplicacionId` (sin duplicado), pero no verifiqué qué pasa si se cierra y se vuelve a abrir en «por confirmar» (identificador nuevo). Revisar en la próxima iteración de POS.
- **O3 (bajo):** un salto del reloj del equipo de 24 h justo después de un vencimiento haría que C2 dé «no» sin sondear.

Limpieza: sin procesos ni contenedores propios.
