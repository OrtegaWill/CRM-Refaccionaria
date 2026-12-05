# IT-228 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA.** Revisados `49c2636e` y `3dff6aeb`, solo lectura. Rutas relativas a `refaccionarias-platform/src/frontend/aplicacion/src/app/`.

- **Permiso:** ruta y subsección con `ter.tercero.importar` (`ter-cat/rutas.ts:27`, `:82-88`); pruebas IMP-5 en `ter-cat/rutas.spec.ts`.
- **Entre usuarios y sesiones:** `terceros/importacion-terceros.estado.ts` limpia al terminar la sesión, con terminal no autorizada o con otro usuario; las respuestas tardías se ignoran (envío, lectura, lista y consultas de avance). La reautenticación conserva el estado y es del mismo usuario.
- **Doble aplicación u otro archivo:** `elegir` y `verCarga` bloqueados con envío en camino o por confirmar; el reintento repite clave e `id`; elegir archivo o ver otra carga borra la `huella`, y aplicar con éxito también.
- **Reserva:** `docs/estado.md` reserva `app/ter-cat/` y `app/terceros/` completas; `terceros.ts` (contenía vista y entrada) y `LEEME.md` quedan dentro. Los commits de IT-227 no tocan el frontend.

**Menores (no bloquean):**
1. La ficha no nombra `terceros.ts`, `LEEME.md` ni el archivo eliminado; L63 pide el LEEME en la ficha. Es del coordinador.
2. Aviso global: con un envío de importación en camino o sin confirmar, salir de Venta o de una captura de inventario muestra «Captura sin guardar... Salir y descartarla» (`inventarios/captura-sesion.ts:64-71`, `ventas/rutas.ts:157`), aunque salir no descarta la importación. No hay pérdida de datos; el texto confunde. Requiere seguimiento en `nucleo/captura`. En cierre de sesión y recarga la pregunta sí corresponde.
3. Sin prueba específica de entrada de otro usuario sin cierre previo (hoy el servicio de sesión no ofrece ese camino fuera del cierre).

**No verificado:** pruebas, lint, build y mutaciones (instrucción de no compilar; sin push ni PR, no hay CI). Por lectura, las pruebas nuevas cubren las dos mutaciones de la ficha. La CI debe quedar en verde antes de fusionar.

Limpieza: sin procesos ni contenedores propios.
