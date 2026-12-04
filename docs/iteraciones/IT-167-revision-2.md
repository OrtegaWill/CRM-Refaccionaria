# IT-167: segunda revisión (DEC-170, inventario), 2026-12-04

**Veredicto: PASA.** Solo lectura, sin compilar ni correr pruebas porque el servidor estaba cargado. Me apoyo en la evidencia del programador: integración 44/44 y 4 mutaciones muertas.

## Comprobaciones
- **Exclusividad: PASA.** Todos los archivos del diff están en la reserva. `IT-167-revision.md` es de la primera revisión.
- **Dos envíos a la vez: PASA.** La revisión previa lee sin candado y los dos envíos pueden pasarla. Después los dos esperan el candado de la serie de folios, `Ajustes.cs:220-229` y `Traspasos.cs:206-213`. El perdedor llega al INSERT cuando el otro ya confirmó, recibe el error 1062 de PRIMARY y relee con `FOR SHARE`, que ve lo confirmado: responde 409. La transacción es READ COMMITTED (`ConexionOperacion.cs:108`). Si alguna vez llegan dos al mismo tiempo cuando el primero se revierte, MySQL da un bloqueo mutuo (1213) y `ReintentoDeOperacion` repite la operación completa. La prueba `SolicitudesSinRespuestaPruebas.cs:148` retiene la serie y así ejercita el `catch`.
- **Rollback después de tomar el folio: PASA.** Un `Fallo` revierte la transacción (`ConexionOperacion.cs:116-131`), y el middleware de idempotencia revierte toda respuesta que no sea 2xx (`IdempotenciaMiddleware.cs:270-272`). El folio no se gasta: `siguiente = 2` en `SolicitudesSinRespuestaPruebas.cs:180` y el segundo folio en `:116`.
- **Idempotencia y 428: PASA.** Con otra clave, el 409 o el 422 quedan guardados bajo esa clave, que es lo correcto. Con la misma clave y el mismo cuerpo se repite el 201 (`:98`). Crear no pide autorización: el 428 y el `autorizacionId` solo están en la resolución (`Ajustes.cs:25`, `:341`), que no cambió. Una autorización que corre mientras llega el reintento no se cruza: la revisión previa ve la fila confirmada y responde 409 antes de tocar motivo, folio o movimientos.
- **Traspasos y existencias: PASA.** Al crear, el documento queda «solicitado» y no mueve inventario. El duplicado sale antes del INSERT de líneas y eventos, así que no deja líneas, eventos, bitácora ni movimientos, y la existencia no cambia (`HuellaAsync`, `:60-68`). Origen y destino son de la sucursal de la sesión. Los ajustes que nacen de un conteo o de un traspaso usan identificadores del servidor (`Conteos.cs:702`, `Traspasos.cs:616`), así que un cliente no puede apartar de antemano el identificador de uno de ellos.
- **Aislamiento: PASA.** `ExisteEnLaSucursalAsync` y los GET filtran por empresa y sucursal. Un identificador de otra empresa o sucursal recibe 422 en el campo y no aparecen ni el folio ni `ya_registrado` (`:188-212`). `Seleccion` no tiene joins que escondan la fila.

## Observaciones que no bloquean (para el coordinador)
1. Instalación local-first: la revisión «de otra sucursal» solo ve las filas que están en la misma base. Un identificador que se repite a propósito entre sucursales con base propia chocaría al consolidar en central. El riesgo ya existe con `movimientoId` de caja, y la decisión de no exigir UUID v7 ya está confirmada; le toca a SYN.
2. La diferencia entre 422, 409 y 201 deja saber si un UUID existe en otra empresa de la misma base. No revela ningún dato del documento. El coordinador aceptó el 422.
3. `Utiles.EsLlavePrimaria` (`Comun.cs:56`) reconoce el error buscando el texto «PRIMARY» en el mensaje de MySQL: depende del formato de ese mensaje.

Limpieza: no levanté procesos ni contenedores. No borré nada.
