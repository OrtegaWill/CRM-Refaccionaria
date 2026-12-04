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

## Ciclo 2 de 2 (commit `a32fb67e`)

- **Veredicto del ciclo 2: PASA.** Revisor: Haiku 5.5, sesión distinta a la del programador. Alcance: solo el commit `a32fb67e`.
- **Reserva:** PASA. Los archivos del commit están en la ampliación (`cancelacion-panel*`, `devolucion-panel*`, `reembolsos-por-ver*`, `venta-mostrador*`, `documentos*`, `LEEME-correcciones.md`) y la ficha.
- **1. Lo anotado no pasa a otra sesión:** PASA. La memoria de `reembolsos-por-ver.ts` (raíz) se vacía cuando `SesionServicio.conAcceso()` pasa a falso (solo `sin-sesion`). Cada instancia por componente guarda `sesionDeOrigen`, y `poner` no anota si cambió la sesión o no hay acceso. Pruebas que pasan: `cancelacion-panel.spec.ts` «BR-CORE-002: lo anotado por una sesión no lo ve quien entra después» y «una respuesta que llega tras cerrar, antes/después de que entre otra persona, no se anota».
- **2. Una por componente sin romper IT-123 e IT-166:** PASA. `documentos.spec.ts` «consultado y cerrado sin imprimir» (reabre dos veces, sin POST), «cerrado antes de que responda la consulta» y `cancelacion-panel.spec.ts` «primer envío con éxito» (destruye el panel y ofrece el comprobante en la misma sesión).
- **3. Bloqueo y reautenticación:** PASA. `bloqueada` y `reautenticacion` mantienen `conAcceso` verdadero. Prueba «C7: bloquear la pantalla / volver a autenticarse con la misma persona conserva lo anotado».
- **4. `Alt+G` reactivo:** PASA. El `effect` con `alLimpiar` registra solo con `puedeCotizar()`, da de baja al cambiar el permiso y al destruir, así que no hay registro doble. Pruebas en `venta-mostrador.spec.ts`: «sigue a los permisos que cambian», «sin permiso de cotizar no se registra la tecla ni guarda», «al salir de la pantalla la tecla se da de baja».
- **Ejecución:** `ng test` filtrado de los cuatro specs tocados (`cancelacion-panel`, `devolucion-panel`, `documentos`, `venta-mostrador`): 78 de 78 pasan, 4 de 4 archivos. Bajo `flock -o -w 900 /tmp/claude-0/compilar.lock`, con `nice`. Registro: `/tmp/claude-0/it166-c2/ng.log`. Con `uptime` en 10.18 no corrí mutaciones ni lint ni formato: los verifica la CI.
- **Menor, no bloquea:** la limpieza depende de que el `effect` vea la transición a `sin-sesion` antes de una nueva activa. El reingreso exige interacción y detección de cambios, así que el riesgo es bajo. Una comparación por identidad de sesión lo volvería robusto; queda para una iteración posterior.
- **Fuera de reserva, sin cambios:** `nucleo/comun/envio-congelado.ts` y `operacion-con-diario.ts` (punto 3 del ciclo 1). Lo decide el coordinador.
- **Ciclo:** 2 de 2. Sin escalar: el veredicto cierra la revisión acotada de IT-166.

Limpieza: sin procesos ni contenedores propios (`ng test` terminó con código 0; no levanté servidores).
