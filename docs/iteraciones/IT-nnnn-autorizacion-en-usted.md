# IT-nnnn: textos de la autorización de otra persona en usted (número lo asigna el coordinador)

- **Estado:** Escrita (2026-12-29, duet, a pedido del coordinador en 2d9aadd), sin lanzar. **Tipo:** simple (solo textos de pantalla; DEC-104). **Programa sugerido:** `duet`. **Modelo:** Haiku. **Revisor:** ninguno (simple); el coordinador fusiona con la CI en verde. **Rama:** `iter/IT-nnnn-autorizacion-en-usted`, base `main`; PR en borrador. **Prioridad:** baja, después del instalador de fase 2.
- **Hueco:** el aviso que sale cuando una operación necesita la autorización de otra persona está en tú («…cuando la autorice, **vuelve a guardar** con los mismos datos…»; «Si **eliges** «Esperar a otra persona»…»). La regla de textos pide usted formal (Ortega; IT-1246 y IT-1248 ya escriben en usted). Lo vio la revisión del PR 1049.

## Objetivo
Que los textos de la autorización de otra persona digan lo mismo en usted, sin cambiar el comportamiento.

## Alcance
- **Sí** (solo estas cadenas, en usted, mismo sentido):
  1. `aplicacion/src/app/autorizacion/dialogo-autorizacion.ts` líneas 31-32 y 116-117: «…cuando la autorice, vuelva a guardar con los mismos datos y la operación termina.» y «Si elige «Esperar a otra persona», …».
  2. `bibliotecas/nucleo/autorizacion/autorizacion.interceptor.ts:24` `MENSAJE_SOLICITUD_PENDIENTE`: «…vuelva a guardar con los mismos datos…».
  3. `bibliotecas/nucleo/administracion/administracion.errores.ts:55` `MENSAJE_REQUIERE_AUTORIZACION`: «…vuelva a guardar con los mismos datos…».
  4. Las pruebas que citan esos textos: `dialogo-autorizacion.spec.ts` (:267, :285), `interceptor.spec.ts` (:113) y `credito/abono-formulario.spec.ts` (:1257, la que IT-1248 B añadió), con el texto nuevo literal.
  5. Si alguna otra cadena del diálogo de autorización está en tú, entra aquí; nada fuera del diálogo y esos dos mensajes.
- **No:** cambiar comportamiento, claves, `data-*` ni orden de botones; los demás textos en tú de la app (lista abajo, ficha aparte si el coordinador la quiere).

## Criterios (pasa / falla)
- AC-1: `git grep -nE "vuelve a guardar|Si eliges" -- 'refaccionarias-platform/src/frontend/**/*.ts'` sin coincidencias fuera de comentarios.
- AC-2: las pruebas citadas pasan con el texto nuevo literal; `ng test` filtrado a `autorizacion` y `credito/abono-formulario` en local y `semaforo-local.sh frontend` en PASA.
- AC-3: el recorrido `todos` no cambia sus cifras (ningún recorrido compara estos textos; comprobarlo con `git grep` en `herramientas/`).
- Mutación: volver a «vuelve» en `MENSAJE_SOLICITUD_PENDIENTE` hace fallar `interceptor.spec.ts`.

## Archivos reservados
Bajo `refaccionarias-platform/src/frontend/`: `aplicacion/src/app/autorizacion/dialogo-autorizacion.ts` y su `.spec.ts`, `bibliotecas/nucleo/autorizacion/autorizacion.interceptor.ts` y `aplicacion/src/app/autorizacion/interceptor.spec.ts`, `bibliotecas/nucleo/administracion/administracion.errores.ts` (solo la línea 55), `aplicacion/src/app/credito/abono-formulario.spec.ts` (solo la cadena citada). Esta ficha.

## Otros textos en tú vistos de paso (no entran; para una ficha aparte)
`credito/abono-formulario.ts:269` («Resuélvelo allá o vuelve a intentarlo»), `credito/estado-cuenta.ts:142` y `estado-cuenta-proveedor.ts:153` («vuelve a intentarlo»), `ventas/cobro.ts:101` («vuelve a intentarlo»), `administracion.errores.ts:56` («Revisa los datos e inténtalo de nuevo») y `:101` («Haz el corte… y vuelve a intentarlo»). Una búsqueda completa de tú en la app daría más.

## Dependencias
Ninguna. Va después de que `main` cierre su CI del instalador de fase 2. **Datos del negocio:** ninguno.

## Reporte del programador

## Reporte del revisor
