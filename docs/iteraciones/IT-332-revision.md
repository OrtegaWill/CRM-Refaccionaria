# IT-332 — Revisión (DEC-170, autorizaciones y dinero; cubre la acotada)

- **Veredicto: PASA.** Ciclo 1 de 2. Commit revisado: a8428367.
- **Reserva:** PASA. Diff contra main: la ficha, `interceptor.spec.ts` y `autorizacion.interceptor.ts`; nada fuera.
- **Sonda sin cuerpo nunca ejecuta:** PASA. `autorizacion.interceptor.ts:158` deja salir intacta la petición sin cuerpo cuya clave tiene una autorización recordada de la operación con cuerpo; además `:48-49` recuerda `"<método> sin-cuerpo"`, así que `:159` tampoco le adjunta `autorizacionId`. Prueba: `interceptor.spec.ts` «la sonda … sale SIN cuerpo» (`body` nulo, misma clave).
- **BR-CORE-004, no reutilizable:** PASA. La autorización sigue ligada a clave, método, ruta y persona (`autorizaciones-recordadas.ts:35-41`); una clave nueva no la hereda (prueba «otra operación (clave nueva) no hereda»).
- **BR-CORE-004, no perdida:** PASA. La sonda (400, 428 o 2xx) no abre diálogo ni olvida lo recordado; el reenvío con la misma clave lleva `aut-9`. Una operación que de por sí va sin cuerpo sigue repitiendo su autorización.
- **Reenvío real tras «no registrado»:** según `sonda-de-clave.ts` (R3), tras el «no» la clave queda cerrada y el envío congelado se descarta; si aun así se reenviara, sale con la misma clave y su autorización, y el servidor responde por idempotencia (no hay doble ejecución ni reutilización en otra operación). La operación nueva necesita autorización nueva: correcto por BR-CORE-004.
- **Pruebas filtradas:** `ng test --include '**/app/autorizacion/interceptor.spec.ts'`: 27/27 en verde (bajo `flock` de angular.lock).
- **Mutaciones (ficha):** M1 quitar el paso intacto de `:158`: muere (2 fallas; la del 2xx limpia en 8 ms). M2 nunca adjuntar a petición sin cuerpo: muere (1 falla). M3 olvidar al pasar la sonda: muere (3 fallas). La 4 no se corrió (tope de 3).

## Menores (no bloquean)

1. `interceptor.spec.ts`, caso «sonda respondida con 428»: con M1 falla por tope de 5 s (diálogo esperando), no de forma limpia; la mutación la mata limpia el caso 2xx. Conviene que el caso 428 afirme sin esperar al diálogo.
2. Tras un «no» la entrada de la clave cerrada queda en memoria hasta el tope de 20 o el cierre de sesión. Inofensivo (la clave ya no sirve), pero podría olvidarse al descartar el envío.
3. No hay sonda de ruta cuya operación original vaya sin cuerpo (todas las de `rutaDeSonda` mandan cuerpo); si un día la hubiera, `:159` le adjuntaría la autorización a la sonda. Anotarlo en `sonda-de-clave.ts` cuando se toque.

- No verificado en local: lint, formato y batería completa (CI).
- Limpieza: sin procesos ni contenedores propios.
