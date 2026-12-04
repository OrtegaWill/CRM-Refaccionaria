# IT-166 — Revisión acotada (DEC-105)

- **Revisado:** commit `97c8e734` de `iter/IT-166-pos-atajos-y-reembolso` contra `origin/main`.
- **Revisor:** sesión de revisión (Haiku 5.5), distinta de la del programador.
- **Veredicto: NO PASA.** Ciclo 1 de 2.

## Reserva (criterio 1)

PASA. Los 12 archivos del diff están en la reserva de la ficha o en su ampliación (`venta-mostrador*`, `documentos*`, `reembolsos-por-ver*`, `estado-fiscal*`, `cancelacion-panel*`, `devolucion-panel*`, `LEEME-correcciones.md`, ficha). No hay cambios en `src/backend`.

## Criterios de la ficha

- **Tarea 1, `Alt+G`:** PASA por lectura. Se registra solo con `puedeCotizar()` y la acción llama a `guardarCotizacion()`, que se corta con `puedeGuardarCotizacion`. Botón con `kbd`. Prueba: `venta-mostrador.spec.ts` (IT-166 Alt+G).
  - Menor: `venta-mostrador.ts:811` lee `puedeCotizar()` una sola vez al construir el componente. Si los permisos llegan después, `Alt+G` nunca se registra. No verificado si la ruta garantiza permisos listos antes (`permisosListos`).
- **Tarea 2, `Alt+U`:** PASA por lectura. `estado-fiscal.ts`: el atajo existe solo mientras `puedeFacturar()`; alcance `dialogo`; `facturarPorTecla()` exige que el overlay del diálogo de arriba contenga el propio elemento, así que con el diálogo de facturar abierto no factura otra vez. Prueba: `estado-fiscal.spec.ts` (abre una vez con tres pulsaciones, sin peticiones que no sean GET fuera del `preparacion`).
- **Tarea 3, reembolso:** PASA por lectura en la anotación. `yaRegistrada(r)` y `pagoIds.length > 0` anotan solo con respuesta confirmada (ok o `ya_registrada`); con error, sin respuesta o sin caja no anotan. No hay llamadas `POST`/cobro nuevas. No hay `localStorage` ni `sessionStorage` en el diff.

## Hallazgos

**Bloqueante (FALLA del criterio de sesión):**
1. `reembolsos-por-ver.ts:17-18`: `ReembolsosPorVer` es un servicio raíz con un mapa en memoria (ahora una señal) y ningún camino lo vacía. Revisé el diff y no hay limpieza al cerrar sesión (`cascaron.ts:314` solo llama a `sesion.solicitarCierre()`, y no encontré en el código de esta rama el reinicio de los servicios raíz). Si el cierre no recarga la página, un segundo usuario del mismo navegador ve el botón «Ver comprobante de reembolso» en los documentos cuyo id quedó anotado. El servidor sigue autorizando la consulta, así que no es fuga de datos, pero la ficha exige que no se filtre entre usuarios al cerrar sesión. Cómo se reproduce: sesión A, cancelar con reembolso confirmado y cerrar sin imprimir, cerrar sesión, entrar como B y abrir el mismo documento. Acción: el coordinador confirma si `solicitarCierre` recarga la aplicación; si no, falta limpiar el mapa al cerrar sesión y una prueba que lo demuestre.

**Menores / no verificados:**
2. `venta-mostrador.ts:811`: registro de `Alt+G` único al construir (ver arriba).
3. Fuera de reserva, visto al leer (lo declara el programador): si la sesión termina con un envío en vuelo, `descartar()` vacía `nucleo/comun/envio-congelado.ts` y `operacion-con-diario.ts` podría usar nulos al llegar la respuesta. Ese camino es el que ahora anota el reembolso. No se probó. Lo decide el coordinador.

## Mutaciones

No corrí mutaciones ni pruebas: la integración de estas pantallas la cubre la CI y el programador reporta las suyas (`npm run verificar` en verde, mutaciones sin permiso de cotizar, `Alt+U` sin guarda y sin botón, y sin anotación de cancelación). Mutaciones no repetidas aquí: no verificado por mí.

## Pruebas de la CI

No consulté `gh pr checks`: no hay PR abierto en esta revisión. Pendiente para el coordinador.

## Ciclo

1 de 2. Al corregir el punto 1, el programador vuelve a entregar y se revisa de nuevo solo lo cambiado.

Limpieza: sin procesos ni contenedores propios (no levanté servidores ni contenedores; la copia es solo de lectura).
