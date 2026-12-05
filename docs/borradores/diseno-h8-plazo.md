# H8: plazo en las peticiones de caja y venta (diseño de IT-251)

Borrador del 2026-12-04, hecho por lectura (sin compilar). IT-244 se cerró sin integrar tras tres
revisiones (`IT-244-revision*.md` en la rama `iter/IT-244-pos-turno-devolucion`). Nada de H8 está en
`main`.

## Huecos que quedan sin resolver

- Recargar antes de los 30 s: un 404 cuenta como «no registrado» y sale otra operación con clave
  nueva. Puede duplicar dinero.
- Vencido y luego recargar, o salir y volver a Pendientes: 404 «desconocido» sin cuerpo que repetir.
  Documento incobrable y corte bloqueado hasta que la entrada caduca (7 días).
- Venta de mostrador: al recargar se pierde el ticket; ninguna recaptura resuelve la entrada vieja.

## Opciones

| Opción | Juicio |
|---|---|
| A. Repetir la captura con la clave guardada | No duplica, pero no libera lo que nunca se recaptura. Insuficiente sola |
| **B1. Sondear con la clave guardada (recomendada)** | Respuesta definitiva con recarga, con Pendientes y sin ventana de tiempo; sin cambio de producción en el servidor |
| B2. Tope en el servidor menor que el plazo | Cancelar no corta un COMMIT que ya salió; exige una ventana de tiempo. Descartada |
| C. Solo avisar, sin abortar | Una conexión colgada no termina nunca. Descartada |

## B1

Ante un 404 de la consulta por identificador, se manda la misma ruta, con la misma clave y la misma
persona, **sin cuerpo**.

| Respuesta a la sonda | Resultado |
|---|---|
| 400 `core.peticion_mal_formada` | «No registrado», definitivo: la clave queda tomada y el envío original ya no puede confirmarse |
| 422 `core.idempotencia.cuerpo_distinto` | La clave ya tenía respuesta: se consulta otra vez (200 sí; 404 no) |
| 409 en proceso o reintentable, 428, 401, 403, 5xx, sin red, vencido, 2xx | Desconocido: no se borra nada y se puede volver a sondear |

Reglas:
- R1. Ningún 404 significa «no registrado» por sí solo cuando hay sonda. Compras e inventarios
  siguen como hoy.
- R2. No se sondea con el envío en el aire en la pestaña ni con la entrada tomada por otra pestaña.
- R3. Tras un «no», se descarta el envío congelado antes de dejar capturar.
- R4. Primero se consulta, luego se sondea.
- R5. La sonda usa el mismo plazo; la ruta sale de los datos de la entrada (venta con pagos
  `/pos/ventas`; pendiente o crédito `/ven/documentos`; documento, abono y anticipo `/pos/cobros`).

## Por qué no duplica

Verificado en el código: índice único `(usuario_id, ruta, clave)` en `core/0005:47`; la clave se
reserva con un INSERT en la misma transacción que la operación (`IdempotenciaMiddleware.cs`); las
respuestas 4xx se guardan salvo 428 y 409 reintentable.

## Supuestos sin verificar (se prueban antes de programar)

- Que las rutas de movimientos, reembolsos, cancelar, devoluciones y anticipos respondan 400
  guardado a una petición sin cuerpo (en `/pos/ventas` el permiso se revisa antes de leerlo).
- Que la consulta por identificador vea todo lo confirmado del mismo usuario (p. ej. pago de un
  turno ya cerrado).
- El servidor en espera del original: la sonda responde según cómo termine.

## Archivos y pruebas

Reserva: `bibliotecas/nucleo/comun/operacion-con-diario.ts` y `comun/sonda-de-clave.ts` (nuevo);
`nucleo/pos/pos.servicio.ts`, `nucleo/ventas/ventas.servicio.ts` y `anticipos.servicio.ts`;
`ventas/cobro.ts`, `turno-dialogos.ts`, `operacion-de-dinero.ts`, `aplicar-anticipo-dialogo.ts`,
`envio-sin-respuesta.ts`; una prueba .NET en `Pruebas/Integracion/Transversales/`. El plazo de IT-244
(`llamar-api.ts` y servicios) se vuelve a traer junto con la sonda.

Mutaciones que deben morir: 404 sin sonda da «no»; sonda con clave nueva; cualquier 4xx cuenta como
«no»; «cuerpo distinto» sin volver a consultar; sondear con el envío en el aire; «desconocido» borra la
entrada; ruta equivocada para pendiente o crédito; no descartar el envío congelado tras «no».

## Para decidir

La sonda pasa a ser un contrato: «la misma clave sin cuerpo cierra la clave» (enmienda a SPEC-CORE-002
§5.1). Es dinero: se pide aprobación al dueño del producto antes de programar el cliente. Las pruebas
del servidor que verifican los supuestos no cambian producto y pueden hacerse ya.

## Resultado de IT-251 (pruebas en el servidor, commit 75b3408e)

Los tres supuestos se cumplen: la sonda sin cuerpo guarda un 400 y el original que llegue después
recibe 422; tras un éxito la sonda recibe 422 (saldo a favor, sin probar); con el original en curso,
la sonda espera (422 si confirma, 400 si revierte). Condiciones que salen de las pruebas:

- C1. Sin el permiso de la ruta, la sonda guarda un 403 en la clave: la entrada queda «desconocido».
- C2. La clave dura 24 h y el diario 7 días: siempre se consulta antes de sondear (R4); pasadas
  las 24 h no se sondea y manda la consulta.
- C3. No se sondea mientras se espera una autorización (428).
- C4. La sonda va solo a la misma ruta y con la misma persona; otra ruta u otra persona dan un «no»
  falso.
- Sin cubrir: espera agotada del candado y más de 200 movimientos. Ciclo 2 (commit 7309d0a8, revisado: PASA): cancelación, anticipos, pagos negativos y venta a crédito, la consulta ve lo confirmado.
