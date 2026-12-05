# IT-244 — Cuarta revisión (verificación final de la corrección tras el segundo fallo)

- **Fecha:** 2026-12-04. Solo lectura, sin compilar ni correr pruebas. Alcance: `23921f8d`.
- **Veredicto: NO PASA.** La pregunta 1 pasa; la pregunta 2 deja al cajero sin salida, y además en el caso más común.

## 1. «Vencido y después 404» ya no habilita una operación nueva — PASA

- La marca se escribe en la entrada al vencer (`cobro.ts:577`, `operacion-con-diario.ts:224`) y se lee de la memoria **o** del diario (`cobro.ts:101-102`, `operacion-con-diario.ts:94`). Todos los usos antiguos de `vencidos.has` y `vencidas.has` se cambiaron (`cobro.ts:224, 347, 355, 496`; `operacion-con-diario.ts:275, 279, 287, 356, 405`).
- Recargar, tomar la entrada desde otra pestaña, repetir la anotación o renovar el latido conservan la marca (`diario-de-envios.ts:214-226`, `tomar` y `renovarLatido` copian la entrada). Solo la quitan una respuesta del servidor (`cobro.ts:544`, `operacion-con-diario.ts:416`) o un 200 (`cobro.ts:423`, `operacion-con-diario.ts:358`).
- Con `usuario === null` ya no sale nada (`cobro.ts:277-281`).
- **Mismo hueco, fuera de la letra de la pregunta.** Si el cajero recarga **antes** de los 30 s, la marca nunca se escribe, porque solo se pone al volver el vencimiento. Tras recargar, `volaba` y `sigueEnElAire` están vacíos, y la consulta da 404 ⇒ `no` (`operacion-con-diario.ts:357`, `cobro.ts:491-499`). Entonces sale otra operación con una clave nueva. El riesgo es pequeño, porque el servidor cancela con `RequestAborted` (`IdempotenciaMiddleware.cs:194`), pero no es cero: un commit puede estar ya en curso. La corrección de abajo también lo cierra.

## 2. ¿Queda el cajero sin salida? — SÍ, BLOQUEA

- **El caso es el más común, no uno raro.** El vencimiento del cliente y la recarga abortan la petición. La operación del servidor corre con `contexto.RequestAborted` (`IdempotenciaMiddleware.cs:194`), así que casi siempre se revierte. La clave se reserva dentro de la misma transacción (`:16-23`, `:234-245`), y los 5xx y el 409 «reintentable» no se guardan (`:270-272`). Resultado: un 404 permanente.
- **Efecto tras recargar.** El envío congelado (el cuerpo) solo vive en memoria, así que `reintentar` no hace nada (`cobro.ts:303`). Cada intento de cobrar el documento termina en `MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER` (`cobro.ts:282-299`): el documento queda **incobrable**. El corte de turno queda bloqueado (`turno-actual.ts:358-373`), y con los movimientos de caja pasa lo mismo (`turno-dialogos.ts:79`). Esto dura hasta que la entrada caduca, a los **7 días** (`diario-de-envios.ts:45`), o hasta que alguien borra `localStorage` a mano.
- **Lo que no sirve:**
  - Guardar el cuerpo contradice SPEC-POS-001 §5.1, punto 3: solo identificadores y ningún importe (`diario-de-cobro.ts:15-18`).
  - Una ventana de tiempo fue descartada por el coordinador.
  - Una salida por permiso que descarte la entrada no la sostiene nada del servidor: sería a ciegas.

## Corrección mínima segura (la admite el servidor tal como está)

- **Qué hacer.** Tras recargar, con la marca y un 404, se deja **capturar de nuevo** el cobro o el movimiento, pero se envía con la **misma clave** guardada en la entrada (`EntradaBase.clave`, `diario-de-envios.ts:25`), el mismo usuario y la misma ruta. Nunca con un `uuidV7` nuevo.
- **Por qué es segura.** La clave se reserva con un `INSERT` único dentro de la transacción. Una segunda petición con la misma clave queda serializada contra la primera:
  - si la primera se confirmó, devuelve la respuesta guardada, o 422 `core.idempotencia.cuerpo_distinto` si el cuerpo cambió: se trata como «ya registrado» y se consulta;
  - si la primera sigue en curso, espera y da 409 `en_proceso`, o 422;
  - si la primera se revirtió, la nueva corre sola.

  Así no puede haber dos operaciones registradas, y no hay cifras de negocio ni cuerpo guardado.
- **Límite.** La vigencia de la clave es de 24 h (`IdempotenciaMiddleware.cs:39`). Pasado ese tiempo, el 404 ya es definitivo, porque la transacción terminó hace mucho, y se resuelve como `no`. Es un dato técnico del servidor, no una cifra de negocio.
- **Lo mismo para la recarga antes del vencimiento.** Toda entrada recuperada sin respuesta del servidor sale con su propia clave.
- **Prueba.** Vencer o recargar en vuelo, aplicar `vi.resetModules`, recibir 404 y capturar de nuevo: el `Idempotency-Key` enviado debe ser el de la entrada, y un 422 `cuerpo_distinto` debe llevar a «registrado» y no a un error.
- **Supuesto por confirmar en el servidor.** Existe el índice único `(usuario_id, ruta, clave)` en `core_idempotencia`; lo indica el `catch` de `DuplicateKeyEntry` en `:296`.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
