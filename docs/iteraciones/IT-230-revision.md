# IT-230 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (con 1 menor de dinero que conviene cerrar). Revisados `91cfef39`, `5bd18826`, `91ef9956`, `c4f77bce` y `d091a210`, solo lectura. `F` = `refaccionarias-platform/src/frontend`, `A` = `F/aplicacion/src/app`.

- **Reserva:** PASA. Todos los archivos están en la reserva o en su ampliación (`19293cff`).
- **T1 (prueba de rol):** PASA por lectura. Exige 403 `core.permiso.denegado` y 422 `core.autorizacion.no_valida`.
- **T2 `A/ventas/cobro.ts`:** PASA. El contador de envíos por documento cierra el envío que sale y termina durante la consulta; prueba CP-POS-56.
- **T2 `A/credito/abono-formulario.ts`:** PASA. Se muestran todos los registrados, cada uno con su comprobante y marca de copia; lo que sigue en duda se avisa y se consulta; una lectura fallida no oculta las demás. Pruebas de los cuatro casos.
- **T3 pase a cotización:** PASA. La persona se lee antes de esperar (`A/automotriz/ficha-parte.ts:381`); los otros llamadores no esperan antes de `agregar`. Prueba BR-AUT-008 presente.
- **T4 registro de captura:** PASA. Los únicos `registrar` directos son la importación de terceros y la entrada de ticket, ambos en servicios raíz que sobreviven a la navegación. Toda captura de pantalla pasa por `capturaDeLaSesion` (`registrarDePantalla`). Cierre de sesión y terminal no autorizada siguen usando `hay()`. Ninguna captura real deja de preguntar al salir.

**Bloqueantes:** ninguno.

**Menores**
1. Dinero, ventana estrecha introducida por `c4f77bce` (`A/credito/abono-formulario.ts:392-415` y `:588-601`): antes, al resolverse un abono como registrado, `abonoId` tomaba ese identificador antes de leerlo. Ahora conserva el nuevo. Mientras `GET /fin/abonos/{id}` no responde, el formulario sigue visible y «Cobrar abono» habilitado (`:500`: ni `sinRespuesta` ni `bloqueado`), sin aviso de que quedó registrado. Un cobro capturado en ese lapso saldría como abono distinto; antes el servidor lo rechazaba con `fin.abono.ya_registrado`. Además, el `nuevaVenta()` de `:601` podría limpiar la fase `registrado` de ese segundo cobro y no mostrarlo. Requiere una lectura lenta y una recaptura completa. Sugerencia: bloquear la captura mientras `terminar` lee, con prueba que retenga el GET.
2. La integración de `ReembolsoDeAnticipoPorRolPruebas` no tiene una corrida local 3/3 (reporte del programador).

**No verificado:** compilación, pruebas, lint, build y mutaciones (instrucción de solo lectura; sin push ni PR, no hay CI). Por lectura, hay pruebas que matan las tres mutaciones de la ficha. La CI (Linux y Windows) debe quedar en verde antes de fusionar.

Limpieza: sin procesos ni contenedores propios.

## Ciclo 2 y segunda revisión de dinero (DEC-170)

**Veredicto: PASA.** Revisados `f2a43e1e` y lo de dinero de `c4f77bce`, solo lectura y sin compilar. `A` = `refaccionarias-platform/src/frontend/aplicacion/src/app`.

- **Reserva:** PASA. `f2a43e1e` toca solo `A/credito/abono-formulario.ts`, su `.spec.ts` y la ficha.
- **Menor 1 del ciclo 1, cerrado:** PASA. `terminar` sube `lecturas` antes de leer (`A/credito/abono-formulario.ts:605`) y `bloqueado` la incluye (`:320-325`). El botón (`:255`) y `cobrar` (`:514`) lo respetan. Durante la lectura no puede salir un segundo abono distinto, y el `nuevaVenta()` de `:616` ya no puede pisar un cobro nuevo.
- **Sin cobro oculto:** PASA. Al terminar con algo leído se muestra la vista de registrados (`:70`), que no tiene «Cobrar abono». Una lectura fallida avisa «El abono quedó registrado» (`:610`) y no detiene las demás.
- **Sin bloqueo sin salida:** PASA. `obtenerAbono` no lanza: `llamarApi` convierte todo error en `ok: false`. Hay tres salidas: decrementar `:619`, cerrar con `cerrar(true)` sin pasar por la guardia (`:618`), o `olvidar` (cambio de sesión), que pone `lecturas` en 0 (`:373`) antes del `return` por vigencia de `:609`. Con lecturas concurrentes solo cierra la última.
- **Prueba:** cubre los 4 casos (recargar o consultar; la lectura responde o falla). Retiene el GET, exige el botón deshabilitado, que no se abra el diálogo y que no salga ningún `POST /pos/cobros`. Por lectura, mata la mutación que quita `lecturas() > 0` de `bloqueado`.
- **Residual, no bloqueante:** un GET que nunca responde deja «Leyendo…» sin tope. La salida sigue siendo Esc, con la guardia de captura.

**No verificado:** compilación, pruebas, lint y mutaciones (solo lectura). La CI Linux y Windows debe quedar en verde antes de fusionar.

Limpieza: sin procesos ni contenedores propios.
