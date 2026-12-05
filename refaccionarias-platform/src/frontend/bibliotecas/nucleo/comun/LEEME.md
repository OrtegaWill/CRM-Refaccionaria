# `nucleo/comun`: piezas compartidas

| Archivo                    | Qué ofrece                                                                  |
| -------------------------- | --------------------------------------------------------------------------- |
| `llamar-api.ts`            | `llamarApi`: nunca lanza; devuelve `ok` o `error`                           |
| `decimal.ts`, `importe.ts` | Cantidades e importes sin errores de coma flotante                          |
| `identificadores.ts`       | UUID v7 que genera la terminal                                              |
| `pestana.ts`               | Identidad de la pestaña (sobrevive a recargar; Web Locks)                   |
| `diario-de-envios.ts`      | `crearDiario`: diario local, solo identificadores                           |
| `envio-congelado.ts`       | `EnvioCongelado`: mismo cuerpo y misma clave hasta una respuesta definitiva |
| `operacion-con-diario.ts`  | `OperacionConDiario`: envío congelado más diario, pestañas y recuperación   |

## Envío sin respuesta

- Por confirmar: sin red, tiempo agotado, 408, 429, 5xx y `core.idempotencia.en_proceso`; en un reintento, también 401 y 403.
- Nada se reenvía solo. Repetirlo lo pide la persona y sale igual, con la misma clave.
- El diario se escribe antes de salir. La entrada se borra solo con una respuesta o una consulta que confirme qué pasó.

## Descartar con algo en el aire (IT-182)

`descartar()` es para el fin de sesión o la pantalla destruida. Después:

- `enviar` y `reintentar` devuelven `null` al llegar la respuesta, sea cual sea. No hay fase, error ni datos que aplicar: quien llama trata `null` como «nada que hacer».
- `consultar` responde `desconocido`, `recuperar` devuelve una lista vacía y `consultarRecuperadas` no repone nada. Las recuperadas se vacían.
- Una respuesta tardía no borra la entrada del diario, ni siquiera un 2xx: se consulta al volver a abrir.
- Si se descarta antes de que el envío salga, no sale.

## Un 404 con el envío en el aire

Mientras un envío de esta pestaña no responde, un 404 de la consulta de recuperación se toma como `desconocido`: la entrada se queda y bloquea otra operación de la misma clase y grupo. Después de la respuesta, «Comprobar de nuevo» resuelve.

## Plazo y sonda de la clave (H8, IT-267, DEC-214)

- `llamar-api.ts`: `httpConPlazo` corta a los 30 s; vencido es `sin-red` con `cliente.plazo_vencido` (no dice que no se guardó).
- `sonda-de-clave.ts`: ante un 404 de la consulta se manda la misma ruta, clave y persona **sin cuerpo**. 400 `core.peticion_mal_formada` = no (definitivo, la clave queda cerrada); 422 cuerpo distinto = se vuelve a consultar; todo lo demás (409, 428, 401, 403, 5xx, sin red, vencido, 2xx) = desconocido. R1 a R5 y C1 a C4 en el encabezado del archivo.
- `OperacionConDiario`: la sonda es opcional en el adaptador; sin ella (compras, inventarios) el 404 es «no» como antes. Con ella, la clave se toma de la entrada (`clave`, `latido`) y de `clavesRecuperadas`; tras el «no» de la sonda se descarta el envío congelado (R3).
- Servidor (`SondaDeClaveSinCuerpoPruebas.cs`): con el original retenido más de 30 s la sonda recibe 500 (vence el comando antes que la espera de candado de 50 s) y no guarda nada; para el cliente es «desconocido».

## Latido

Cada envío que salió lleva su propio latido hasta que responde, aunque se descarte: así otra pestaña no toma su entrada mientras sigue en el aire. Aparte, la operación mantiene el latido de lo que quedó por confirmar, y ese sí lo detiene `descartar()`.

## Trampas

- La instancia descartada se puede volver a usar: lo viejo no toca lo nuevo.
- `EnvioCongelado` solo, sin `OperacionConDiario`, protege la respuesta del envío, no las consultas ni el diario propio de quien lo usa.

**Vigencia de la clave (N1).** La edad de una entrada se cuenta desde `enviadoEn` (primer envío), no desde el latido: `renovarLatido` y `tomar` lo fijan una sola vez con el latido guardado y luego no lo cambian; volver a anotar la misma clave lo conserva. La C2 (24 h) y la purga de 7 días usan `enviadoEnDe(e)`.
