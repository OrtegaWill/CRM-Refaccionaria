# IT-184 — Revisión acotada (ciclo 1 de 2)

**Revisor, 2026-12-04. Solo lectura, sin compilar (carga alta). Veredicto: PASA.** Diff `f6345991..c729dd60`; IT-182 no se repitió.

- Reserva: PASA. 4 archivos (`cobro.ts`, `cobro.spec.ts`, `LEEME-correcciones.md`, ficha), todos reservados.
- Tarea 1 (respuesta tardía): PASA. `cobro.ts:213,224,168,241,292,321,367,387`. Pruebas en `cobro.spec.ts` (consultar, recuperar, apartado, anticipo a media consulta).
- Tarea 2 (404 con envío en el aire): PASA. `cobro.ts:385-393` y `:463-470`; el `finally` libera el conjunto.
- Tarea 3 (latido por envío): PASA. `cobro.ts:463-470`; `descartar()` no lo toca. Prueba con reloj falso para envío y reintento.
- Tarea 4: no se montó sobre `OperacionConDiario`, con motivo en la ficha. Permitido.
- Consumidores (diálogo, mostrador, anticipos, pendientes, abono, reversa): tras `descartar()` la fase queda en `captura` y `error`/`resuelto` en nulo; ninguno cancela ni resuelve con eso, y el diálogo se puede cerrar. Diario conservado.
- Un envío que nunca responde deja su 404 en «desconocido» y su latido vivo hasta recargar la pestaña. Es la conducta conservadora que pide la ficha.

## Menores (no bloquean; fuera de la reserva, ya anotados por el programador; piden iteración aparte)
- `anticipos.ts:174-188`: el ciclo sigue tras destruir la pantalla. Con 2 o más entradas y sin respuesta, la segunda se aparta en el controlador descartado y su latido no lo detiene nadie (otras pestañas la ven viva hasta recargar). Reproducir: dos anticipos en el diario, red caída, salir de la pantalla durante la primera consulta. En main pasaba ya con una sola.
- `pendientes.ts:104`: no llama a `descartar()` al cambiar la sesión ni al destruirse.
- `cobro.ts:213,224,168`: comprobaciones defensivas sin prueba que las distinga (declarado).

## No verificado
- Pruebas, lint y mutaciones: no se corrieron. Las cifras son del reporte del programador. No se encontró pull request de la rama, así que no hay CI: nada se fusiona sin Linux y Windows en verde.
- Falta la segunda revisión con Opus (DEC-170).

Limpieza: sin procesos ni contenedores propios.
