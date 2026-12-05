# IT-244 — Tercera revisión (ciclo 2 de 2, dinero)

- **Fecha:** 2026-12-04. Solo lectura, sin compilar ni correr pruebas. Alcance: `4bc93673`, `75d607e9`, `ff89019b`.
- **Veredicto: NO PASA.** Segundo fallo: decide el coordinador (DEC-105).

## Comprobaciones

1. **Exclusividad — PASA.** Los 12 archivos están en la reserva, su ampliación o el ciclo 2 (`finanzas.servicio.ts`; `operacion-con-diario.ts` de `nucleo/comun`, confirmado por el coordinador).
2. **Vencido y después 404, en la misma pestaña — PASA.** Se marca al volver el envío (`cobro.ts:558`, `operacion-con-diario.ts:206-209`). Con la marca, el 404 no da `no`: `cobro.ts:474-478` (`preguntar`, que usan `consultar`, `consultarSinConfirmar` y `recuperar`) y `operacion-con-diario.ts:259` y `:340-341`. No se puede cancelar: `cobro.ts:344` y `operacion-con-diario.ts:271`. «Capturar otro» y `uuidV7` solo salen de `no-registrada`, que ya no se alcanza. La marca solo se borra con una respuesta del servidor (`cobro.ts:525`, `operacion-con-diario.ts:400`) o con un 200. `409 en_proceso` y la caída de red la conservan. Los abonos pasan el código: `credito/adaptador-de-pos.ts:16` y `finanzas.servicio.ts:46` (`httpConPlazo`). Hay pruebas: `cobro.spec.ts:405`, `:441`, `operacion-con-diario.spec.ts:416`, `:455` y `cancelar-devolver.spec.ts:290`.
3. **Límite declarado: la marca solo vive en la memoria de la pestaña — FALLA (bloqueante).** `vencidos` (`cobro.ts:95`) y `vencidas` (`operacion-con-diario.ts:86`) son conjuntos del módulo. La entrada del diario sí persiste en `localStorage`, pero no guarda el vencimiento.
   - **Reproducción:** un retiro de caja vence a los 30 s; el servidor sigue en espera de bloqueo (hasta 50 s); el cajero recarga (F5) o cierra la pestaña y la abre.
   - **Qué pasa:** `recuperar` consulta y recibe 404. En `operacion-con-diario.ts:340-342` resulta `vencio = false`, así que da `no` y `diario.resolver(e.id)` borra la entrada. La pantalla muestra «no registrada» y deja capturar otro movimiento con un identificador nuevo (`turno-dialogos.ts`). En el cobro pasa lo mismo por `sinAnteriorDe`, en `cobro.ts:266-273` (`no-registrado`, que libera el cobro y deja salir uno nuevo). Si el primero se registra después, el dinero se duplica.
   - **Por qué bloquea:** recargar es la reacción natural ante «no contestó». La regla del ciclo 2 no exceptúa la recarga, y es el mismo agujero que dejó abierto H8.
4. **Consulta previa del diario antes de cobrar — PASA,** salvo lo del punto 3. `cobro.ts:249-282`:
   - si otra pestaña viva tiene el documento, no sale nada;
   - si el diario lo tiene, se consulta: con `si` no se cobra, y con `desconocido` se muestra `MENSAJE_COBRO_ANTERIOR_SIN_RESOLVER` y se vuelve a preguntar en cada intento;
   - solo un `no` libera el cobro.

   Pruebas: `cobro.spec.ts:441` y la de IT-243 rev. 2. Menor: con `usuario === null` (`cobro.ts:262`) deja pasar sin revisar el diario.

## Corrección mínima (toca `comun/diario-de-envios.ts` y el diario de cobros, fuera de la reserva)

- **Guardar la marca en la entrada del diario.** Al vencer, la entrada guarda `vencidoEn`. Mientras la tenga, `consultarEntrada` y `preguntar` responden `desconocido` ante un 404.
- **Salida.** Se borra la marca cuando el servidor contesta al mismo envío (la entrada ya guarda la clave) o con un 200. Si no, cuando pasa una ventana mayor que el tope del servidor; el valor lo fija el coordinador.
- **Alternativa.** Un tope del servidor menor que el plazo del cliente.
- **Prueba.** Vencer, olvidar la memoria del módulo (`vi.resetModules`) y responder 404 en la recuperada: no debe dar `no` ni habilitar la captura.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
