# Módulo Caja (POS) — resumen

Servidor de la caja: cajas, turnos, movimientos, arqueo, corte, reapertura, venta con cobro, cobro de documentos y ventas en espera (SPEC-POS-001). Proyectos: `Caja.Dominio` (reglas puras), `Caja.Contratos` (permisos, eventos, declaración), `Caja.Aplicacion` (casos de uso con SQL directo), `Caja.Api` (rutas bajo `/api/v1/pos`).

## Rutas
- Cajas: `GET/POST /cajas`, `GET/PUT /cajas/{id}`.
- Turnos: `POST /turnos`, `GET /turnos`, `GET /turnos/actual`, `GET /turnos/{id}`, `POST /turnos/{id}/movimientos` (y `GET`), `/arqueo`, `/corte`, `/reabrir`.
- Cobro: `POST /ventas` (confirma en VEN y cobra, una transacción), `POST /cobros` (documento pendiente), `GET /pagos/{pagoId}`, `GET /pendientes-cobro`, `GET /comprobantes/{documentoId}`.
- Ventas en espera: `/ventas-espera` (crear, listar, leer, recuperar con DELETE).
- Mutaciones con `Idempotency-Key`; permisos en `PermisosDeCaja` (turno abrir, movimiento, corte, autorizar diferencia, reabrir, cobro).

## Contratos
- Implementa `IPagosRecibidosDeDocumento` (VEN, IT-067; `ConsultarPagosRecibidos`): sin sesión, un renglón por pago positivo de `ven.documento`, importe menos cambio; sin reembolsos.
- Ofrece `ITurnoAbiertoDelEquipo` (CORE, IT-858; SPEC-SYN-001 DEC-314 §6.6): SYN pregunta, antes de reasignar un equipo de sucursal, si tiene turno abierto en la caja asignada (`pc_id`) o abierto desde él (`pos_turno.dispositivo_id`), solo en la empresa y sucursal dadas; `FOR SHARE OF t`. Prueba: `TurnoAbiertoDelEquipoPruebas`.
- Ofrece: `ITurnosConEfectivoAbiertos` (CORE) e `IProcesosAbiertos` (`ProcesosDeCajaAbiertos`, IT-232: con turnos abiertos en cualquier sucursal de la empresa no se deshabilita POS; 422 `core.modulo.procesos_abiertos`; lectura sin bloqueo; las ventas en espera no cuentan); nadie depende de POS; eventos `pos.*` (ver `EventosDeCaja`).
- Usa: `IConfirmacionVentas`, `IConsultaDeDocumentos`, `IPagosDeDocumento`, `IAnticipos` (VEN), `IFormasDePago`, `IAutorizaciones`, `IParametros`, `IUsuarios`, `IPermisos`, `IZonaDeLaSucursal` (CORE). FIN es opcional.

## Tablas (migraciones `database/migrations/pos/`)
`pos_caja`, `pos_turno`, `pos_movimiento_caja`, `pos_corte`, `pos_corte_forma`, `pos_corte_intento`, `pos_pago`, `pos_venta_espera`; `pos_anticipo_cobrado` (pos/0006, ver Anticipos); `pos_abono_cobrado` (pos/0003, copia del abono: folio, cliente y su nombre al abonar, moneda de la empresa al abonar (la misma fuente que VEN), importe, cambio, saldo restante y aplicaciones; sin edición ni borrado). Toda consulta lleva `empresa_id` y `sucursal_id` de la sesión.

## Orden de bloqueos
Cobro y movimiento: turno `FOR SHARE` (se busca sin bloqueo y se bloquea por llave primaria); después VEN bloquea el documento. Corte y reapertura: turno `FOR UPDATE`; la reapertura además bloquea la caja. El corte espera a cobros en vuelo o los deja fuera completos. No invertir el orden turno → documento.
- **Documento antes que pagos (IT-145, H1):** `CobrarDocumentos` aplica el pago en VEN (que bloquea `ven_documento`) y solo después inserta los `pos_pago`, igual que el reembolso (documento → pagos `FOR UPDATE`). Al revés, un cobro y una cancelación o devolución del mismo documento se interbloqueaban (1213). Prueba: `CobroYReembolsoSimultaneosPruebas` (disparador que pausa la inserción del pago).
- **Reintento:** POS es el dueño de la transacción en `/ventas`, `/cobros` (documento, abono y anticipo) y `/reembolsos`: las rutas usan `ReintentoDeOperacion` (1205/1213). Con `Idempotency-Key` reintenta el filtro; agotados los intentos responde 409 `core.operacion.reintentable` y no guarda nada bajo la clave, así que reenviar con la misma clave es seguro.

## Reglas que conviene recordar
- Corte a ciegas: el esperado solo sale con `pos.corte.autorizar_diferencia` o con el turno cerrado.
- La autorización de la diferencia se liga a una huella del turno y de la diferencia con signo por forma fuera de tolerancia (`HuellaDeLaDiferencia`): un faltante no sirve para un sobrante, ni lo de un turno en otro.
- `declaraciones` cuenta los intentos desde la última apertura o reapertura (los intentos posteriores al último corte anulado).
- Un corte repetido (`corteId`) solo se devuelve a quien lo hizo y en su turno; para los demás es 404.
- Fondo y movimientos van a la forma de efectivo de clave menor, activa o no (`IFormasDePago.ClaveDeEfectivoAsync`): desactivarla con turno abierto no los pierde.
- Un `pagoId` repetido con otro importe, forma o referencia es 409 `pos.pago.ya_registrado`; una venta sin pagos (crédito o pendiente) repetida con otra clave devuelve la misma venta.
- La referencia de un pago no puede contener un número de tarjeta (13 a 19 dígitos, Luhn, con cualquier separador).

## Cierre de caja (IT-045 parte 1; DEC-149, DEC-153)
- **Corte ajeno:** `POST /turnos/{id}/corte` acepta `motivo` (<=300). Un turno de otra persona solo lo corta quien tiene `pos.corte.autorizar_diferencia` (`AccesoATurnos.PuedeCortarAjenosAsync`; el permiso `pos.corte.realizar` no distingue alcance, se reutiliza lo que ya da ver todos los turnos); los demás reciben 404. Sin motivo, 422 `pos.turno.motivo_requerido`. El turno conserva a su cajero; `pos_corte.motivo` (pos/0002), `corte.motivo` y `realizadoPor` en la respuesta; bitácora y evento `pos.turno.cerrado` llevan a ambos con nombre.
- **Diferencia reservada:** el 428 del corte pide la autorización con `ReservadoParaQuienAutoriza` cuando quien corta no tiene el permiso de autorizar. CORE (core/0011, columna `reservada`) guarda todo completo, pero el 428, su repetición y las consultas de quien la pidió salen sin valor, límite, formas ni huella (`documentoId` vacío); la bitácora de la solicitud no lleva el valor. Quien autoriza ve todo.
- **Retiro rechazado:** `pos.movimiento.excede_efectivo` deja bitácora `pos_movimiento_caja`/`rechazar` con el importe pedido (nunca el efectivo), en una segunda transacción tras revertir la primera.
- **Comprobante:** `documento.unidad?` (`identificador`, `descripcion`) es la copia de VEN (`DocumentoVentaDetalle.Unidad`) y se omite si no hay (IT-754). `ConsultarComprobantes` usa `IDatosDelComprobante` (CORE) para `empresa` y `sucursal`; es opcional (nulo si CORE no lo registra; falta una línea en `CoreModulo.cs`). La dirección no existe en CORE y se omite. `leyendas` solo lleva `DOCUMENTO DE PRUEBA` (provisional; H-06, DEC-224, CP-POS-58). Los retiros y salidas piden `pos.movimiento.autorizar_retiro` (IT-380, DEC-234, provisional; ver abajo).

## Retiros y salidas con autorización (IT-380; DEC-234, SPEC-POS-001 N7; provisional)
- `POST /turnos/{id}/movimientos` con `tipo` `retiro` o `salida` exige `pos.movimiento.autorizar_retiro` (Administrador de empresa, Gerente, Supervisor; no el Cajero) además de `pos.movimiento.registrar`. La entrada no. `pos.corte.autorizar_diferencia` no basta.
- Quien lo tiene autoriza con el propio acto (patrón del corte), sin pedir a otra persona ni crear `core_autorizacion`. La bitácora (`pos_movimiento_caja`/`registrar`) y el evento `pos.movimiento.registrado` llevan `autorizadoPor` (nulo en entradas).
- Sin el permiso: 403 `core.permiso.denegado` con `permiso`, antes de tocar el turno; deja bitácora `rechazar` con causa `core.permiso.denegado` (segunda transacción, como el exceso de efectivo). Sin topes ni motivos inventados.
- Pruebas: `RetirosAutorizadosPruebas` (literales propios); `EscenarioCaja.PermisosDeCajero` ya incluye el permiso, `PermisosDeCajeroSinRetiros` es el cajero real.

## Tanteo del corte (DEC-157)
- Tras una declaración con diferencia, otra distinta en el mismo turno exige autorización aunque cuadre (`tanteo` en `Cortes.cs`), salvo a quien tiene `pos.corte.autorizar_diferencia`. Su 428 es idéntico al de la diferencia (mismo permiso, documento `pos.turno`, reservado); la autorización de la que cuadra va ligada a la huella de lo declarado (`HuellaDeLaDeclaracion`), con valor 0.
- Rastro: `pos_corte_intento` (con `huella_declaracion`, pos/0004). Se lee y se escribe en una conexión aparte y se escribe antes de soltar el turno (`FOR UPDATE`), así sobrevive al 428 y dos declaraciones simultáneas se ordenan; no depende de `corteId` ni de la clave de idempotencia. Repetir la misma declaración ya autorizada no cambia. Los arqueos no cuentan (no devuelven nada). La reapertura (acto de quien tiene `pos.turno.reabrir`, con motivo y bitácora) reinicia la regla y el conteo `declaraciones`; la variante más estricta (no reiniciar) rompería BR-POS-003 «cuentan desde la reapertura».

## Abono por caja (IT-045 parte 2; SPEC-POS-001 5.1, SPEC-FIN-001 5.1)
- `POST /pos/cobros` con `documentoTipo: "fin.abono"` y bloque `abono` (`terceroId`, `aplicaciones[]` opcionales, `excedente`: `saldoFavor` o `cambio`, `observaciones`). Exige `pos.cobro.registrar` y `fin.abono.registrar`. El `documentoId` es el `abonoId` que genera la terminal.
- Respuesta 201: `documentoTipo`, `documentoId`, `folio`, `aplicado`, `cambio`, `pagos`, `turnoId` y `abono` (`terceroNombre`, `moneda`, `aplicaciones`, `saldoFavor`, `saldoRestanteDelCliente`). Clave repetida con otro cuerpo: 409 `fin.abono.ya_registrado` con el registro original.
- Orden de bloqueos: turno `FOR SHARE` primero, después FIN (`IAbonos.RegistrarAsync`) bloquea línea y documentos. Nunca al revés. El pago y la copia se guardan en la misma transacción; un fallo deja todo sin efecto.
- POS no depende de TER: el nombre del cliente lo devuelve FIN en `AbonoRegistrado.TerceroNombre` y POS lo guarda como copia del momento. El comprobante (`GET /comprobantes/{abonoId}`) trae `abono` con `terceroNombre` y `moneda` y sale solo de la copia, sin costo.
- Descuento por liquidación (SPEC-FIN-001 §15, IT-1245): `abono.descuento` `{ tipo, valor }` y `autorizacionId` al nivel del cobro. POS revisa solo la forma; FIN calcula, reparte y exige `fin.abono.autorizar_descuento`. Los pagos son solo lo cobrado: el descuento no es pago ni entra al corte. La copia lo guarda en el JSON `aplicaciones` (`descuento` por documento y `otorgado` en la primera); las copias anteriores se leen igual.
- El abono suma al efectivo esperado del turno por los pagos en efectivo (menos el cambio).
- Corte de turno ajeno: necesita ambos permisos de cierre (`pos.corte.realizar` y `pos.corte.autorizar_diferencia`) y motivo; ver Cierre de caja.

## Trampas
- Pruebas de integración: el marco de cobro (`MarcoDeCobro`) usa `Fallas` para inyectar fallos por paso; el fallo de idempotencia se prueba con un disparador de MySQL.
- Una consulta nueva a `pos_caja` sin `empresa_id` rompe el aislamiento: añadirlo siempre.

## Reembolsos (IT-050 parte 2; SPEC-POS-001 5.1, SPEC-VEN-003 5.1)
- `POST /pos/reembolsos` (`Reembolsar`, `RutasDeReembolsos`; `pos.cobro.registrar` + `ven.venta.cancelar` o `ven.devolucion.registrar` según `tipo`; `cancelacion`, `devolucion`, `anticipo` y `abono` (ver abajo)). Idempotente; la ruta usa `ReintentoDeOperacion`. Cuerpo: `tipo, operacionId, documentoId, motivoId, observaciones, lineas[{lineaId,cantidad,destino,almacenId}] (devolución), version, reembolsos[{pagoId,compensaAPagoId,formaPagoId,importe,referencia}], autorizacionIds`. 201: `tipo, operacionId, documentoId, folio, importeAReembolsar, reembolsos, turnoId, resultado` (la respuesta de VEN).
- **Orden de bloqueos:** turno de quien atiende `FOR UPDATE` (un reembolso en efectivo baja el esperado como una salida; `RegistroDePagos.TurnoParaCobrarAsync(..., bloqueo)`) -> VEN (documento, INV, FIN, folio) -> pagos originales `FOR UPDATE` -> inserción de negativos -> `RevertirAsync`. Cobrar y abonar toman el turno `FOR SHARE` al mismo nivel: sin ciclo.
- Reglas: forma igual a la del pago original (`pos.reembolso.forma_no_permitida`); tope por pago `importe - cambio - reembolsado` (`pos.reembolso.excede_pagado`); orden de cobro por momento del cobro, sin orden entre pagos del mismo cobro (`pos.reembolso.orden_no_valido`); efectivo <= esperado del turno (`pos.reembolso.excede_efectivo`, sin monto); referencia en electrónicos (BR-POS-002). Pago negativo con `compensa_a_id`, estado `confirmado`; el original no cambia. Evento `pos.pago.devuelto`, bitácora `pos_pago/devolver`. El comprobante (`GET /pos/comprobantes/{documentoId}`) trae `reembolsos`; con `?reembolso={pagoId}` repetido (los pagos de **una** operación, 1 a 20) cada uno trae `deEstaOperacion`. No se guarda `operacionId`: la guarda es mismo `turno_id` y `creado_en`; un 422 no deja bitácora (SPEC-POS-001 §5.1, CP-POS-57).
- Trampa de prueba: el reloj del escenario es fijo, así que dos cobros comparten `creado_en`; para probar el orden, atrasa el primero con SQL. Las fallas de prueba `inv`, `folio` y `bitacora` de `Fallas` no cubren devoluciones: usa disparadores de MySQL.
- **Pagos reembolsables:** `GET /pos/reembolsos/pagos-reembolsables?documentoTipo&documentoId` (`pos.cobro.registrar`): por pago `importe`, `reembolsado`, `reembolsable`, forma, turno; nunca el esperado del turno. Una consulta por documento sobre `ix_pos_pago_pagado_tipo_pagado_id` y `compensa_a_id` (EXPLAIN en `VolumenDeCorreccionesPruebas`, `PLATAFORMA_VOLUMEN_VEN=1`, fuera de la CI).
- **Abonos y saldo a favor:** un abono por caja de FIN (`fin.abono`) tiene su propio turno `FOR SHARE`; lo devuelto de un crédito pagado con abonos va a saldo a favor, no a caja.
- **Reembolsar y cortar a la vez:** ambos toman el turno `FOR UPDATE`; gana uno. Si el corte gana, el turno cierra sin el reembolso (que se rechaza); si el reembolso gana, el corte con el esperado anterior pide autorización y el esperado queda al centavo.
- **Sin FIN:** los reembolsos de contado no dependen de FIN.

## PC de la caja (IT-059; SPEC-POS-001 T8, DEC-164)
- Al crear una caja o cambiarle la PC, `IDispositivoDeLaSucursal` (puerto de CORE que implementa SYN; POS no depende de SYN) debe decir que la PC existe, está activa y es de la empresa y la sucursal de la sesión. Si no: 422 `pos.caja.dispositivo_invalido`, igual para inexistente, pendiente, suspendida, revocada, de otra sucursal o de otra empresa.
- Solo se valida la PC que cambia: una caja cuya PC se dio de baja se edita sin tocar `dispositivoId` (o mandando la misma) y se puede liberar con `null`.
- `VerificacionDeArranqueDeCaja` hace fallar el arranque si SYN no registró el puerto: nunca se acepta cualquier PC.
- Pruebas: `EscenarioCaja.PcAsync(estado, empresa, sucursal)` siembra una PC real de SYN; no se usan identificadores inventados.
- Una PC puede revocarse justo después de asignarla: la caja queda como la que ya tenía una PC dada de baja (se puede editar sin tocar `dispositivoId` o liberar con `null`); no hay bloqueo cruzado con SYN.

## Anticipos por caja (IT-084, SPEC-VEN-003 §5.1)
- `POST /pos/cobros` con `documentoTipo: "ven.anticipo"` y bloque `anticipo` (`clienteId`, `origenTipo`/`origenId` juntos o ninguno, `motivoId`, `observaciones`); `documentoId` es el `anticipoId` de la terminal. Exige `pos.cobro.registrar` y `ven.anticipo.recibir`. El anticipo vale `anticipo.importe` (mayor que cero y no mayor que Σ pagos, si no 422 `core.datos_invalidos`); el cambio es Σ pagos − importe, solo del efectivo recibido (422 `ven.documento.cambio_mayor_al_efectivo`), y baja el efectivo esperado como en un cobro (DEC-188). Orden: turno `FOR SHARE` -> `IAnticipos.RecibirAsync` -> pagos (`pagado_tipo = ven.anticipo`).
- `POST /pos/reembolsos` con `tipo: "abono"` exige `version` (la del abono; IT-285, SPEC-FIN-001 §5.1): sin ella 422 en `version`; FIN compara y una vieja es 409 antes del 428.
- `POST /pos/reembolsos` con `tipo: "anticipo"` y `anticipoId` (sin `documentoId` ni `lineas`; `version` del anticipo): `IAnticipos.DevolverAsync` y pagos negativos con el tope por pago de siempre; no llama a `RevertirAsync`. La nota «anticipo es E2» de Reembolsos queda sin efecto.
- `GET /pos/reembolsos/pagos-reembolsables` admite `documentoTipo` `ven.documento` o `ven.anticipo` (solo `pos.cobro.registrar`). Un anticipo sin pagos en la empresa y sucursal de la sesión es 404. `reembolsable` es por pago; el saldo del anticipo lo topa VEN al devolver.
- **Comprobante del anticipo (IT-100):** `GET /pos/comprobantes/{anticipoId}?copia&formato` (misma ruta, permiso y reglas que el abono) trae `anticipo` (`id`, `folio`, `creadoEn`, `clienteId`, `clienteNombre`, `moneda`, `importe`, `cambio`, `origen{tipo,id}` solo si tiene), más `pagos`, `reembolsos` si se devolvió dinero, `cajero` y `caja`; sin `documento`. Sale solo de `pos_anticipo_cobrado` (pos/0006, sin edición ni borrado), escrita al cobrar en la misma transacción; el nombre y la moneda vienen en `AnticipoRecibido`, la respuesta de `IAnticipos.RecibirAsync` (IT-107; el cobro no relee los anticipos del cliente). Un anticipo cobrado antes de pos/0006 no tiene copia: 404.

## Lectura con el módulo apagado (IT-260, DEC-212)

Con POS apagado solo responden `GET /pagos/{pagoId}`, `/comprobantes/{documentoId}` (la reimpresión con `copia=true` sigue anotando en bitácora), `/turnos`, `/turnos/{id}` y `/turnos/{id}/movimientos`. `/cajas`, `/turnos/actual`, pendientes, reembolsables y ventas en espera quedan negadas. Esas rutas llevan `.LecturaHistorica()`; permiso, tipo de PC y aislamiento siguen igual. Una ruta nueva nace negada; la lista está en `docs/borradores/rutas-lectura-modulo-apagado.md`.

## Reversa de abono (IT-283; SPEC-FIN-001 §5.1, BR-FIN-003)
- `POST /pos/reembolsos` con `tipo: "abono"` y `abonoId` (sin `documentoId`, `anticipoId` ni `lineas`; `version` opcional, la compara FIN). Exige además `fin.abono.registrar`. `GET /pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono&documentoId={abonoId}` da los pagos del abono; sin pagos en esta sucursal, 404.
- Orden: turno `FOR UPDATE` -> copia `pos_abono_cobrado` de la sucursal (si no está, 404 antes de llamar a FIN: FIN no distingue sucursal) -> `IAbonos.RevertirAsync` (origen `fin.abono`/`operacionId`; FIN bloquea cliente, abono y documentos, exige y consume `fin.abono.autorizar_reversa`, 428 sin ella) -> pagos originales `FOR UPDATE` -> negativos. Sin FIN: 422 `pos.cobro.documento_tipo_no_valido`.
- Es total: los reembolsos suman lo que FIN revirtió y todo lo reembolsable; si no, 422 en `reembolsos` y se deshace todo (la autorización no se gasta). Otra reversa: `fin.abono.ya_revertido`; la misma con otros `pagoId`: 409 `pos.pago.ya_registrado`. No llama a `IPagosDeDocumento.RevertirAsync` (no es venta).
- Pruebas: `ReversaDeAbonoPorCajaPruebas`.

## Lista de turnos en lote (IT-376, C4)
- `AccesoATurnos.ComoDtosAsync` arma la lista y también un solo turno (`ComoDtoAsync`): un campo nuevo de `TurnoDto` se carga ahí para toda la página, nunca con una consulta por renglón. Órdenes SQL por petición (3 y 8 renglones): supervisor 37 y 75 antes, 17 y 17 después; cajero 23 y 51 antes, 14 y 14 después.
- Corte a ciegas: el esperado de los turnos abiertos solo se consulta para quien tiene `pos.corte.autorizar_diferencia`; el de los cerrados sale del corte vigente.
- La zona se lee una vez por página (`IZonaDeLaSucursal.ZonaHorariaAsync`) y el día local se calcula en Caja con la misma regla de CORE (zona desconocida = UTC).
- Los pendientes capturados salen de `IConsultaDeDocumentos.ContarPendientesDeCobroAsync` (VEN). Pruebas: `ListaDeTurnosPruebas`.

## Modo emergencia (IT-597, IT-610; SPEC-SYN-005, ADR-015 punto 1)
`POST /pos/ventas`, `POST /pos/cobros` y `POST /pos/reembolsos` llevan `.SuspendibleEnEmergencia()` antes de `.Idempotente()`: con la venta suspendida por `suspenderVenta` responden 409 `syn.emergencia.activa` sin ejecutar nada, y el 409 no queda bajo la clave (el mismo reintento cobra al reabrir). Va después del permiso: sin permiso sigue siendo 403. Turnos, cortes y movimientos de turno no la llevan (decisión del coordinador, SPEC-SYN-005 §7). Pruebas: `Pruebas/Integracion/Sincronizacion/EmergenciaEnEscriturasPruebas.cs`.

## Aplicación en el central (IT-653; SPEC-SYN-002 §8.3 y §14 paso 4)
- `Sincronizacion/AplicadorDeCaja` (`IAplicadorDeEvento`) aplica los nueve `pos.*`: caja registrada/actualizada, turno abierto/cerrado/reabierto, movimiento, arqueo, pago registrado/devuelto. Lo registra `CajaModulo.RegistrarParaElCentral`, que llama `AnfitrionCentral` (referencia `Caja.Api`); la prueba `CP_SYN_63_el_anfitrion_central_real…` falla sin ese registro.
- Copia sin recalcular (esperado y diferencia del corte salen del evento); usuario y PC, del sobre. Idempotente: lo que ya está no se repite; caja y turno solo avanzan de versión (gana la mayor). El cierre inserta el corte y sus renglones (id propio del central); la reapertura anula el corte solo si está vigente.
- `Falta`: caja del turno (D1, sin relleno; la línea base es IT-655), turno de movimiento/arqueo/pago/cierre, pago que compensa un reembolso, corte que anula la reapertura. `OtraEmpresa` si la fila es de otra empresa o sucursal (mira todas las empresas a propósito).
- Claves: `pos.caja`, `pos.turno`, `pos.pago` (y el pago compensado). Un devuelto con importe ≥ 0 o sin `compensaAId`, o un registrado negativo o con `compensaAId`, es `Error` (revisión).
- No viajan por eventos: `pos_corte_intento`, `pos_abono_cobrado`, `pos_anticipo_cobrado`, `pos_venta_espera`. Pruebas: `Pruebas/Integracion/Sincronizacion/Central/AplicacionDeCajaPruebas.cs`.

## Línea base y conciliación (IT-655; SPEC-SYN-002 §7.2, §8.6 y §8.10)
- `Sincronizacion/LineaBaseDeCaja` (`ExportadorDeLineaBaseDeCaja`, módulo `pos`), registrado en `RegistrarParaElCentral` (sucursal y central). Patrón de `LineaBaseDeVentas`: columnas de lista cerrada, sin las calculadas, bloques de 500 por id.
- Orden de carga: `pos_caja`, `pos_turno`, `pos_movimiento_caja`, `pos_corte`, `pos_corte_forma`, `pos_pago` (primero los originales, luego los que compensan), `pos_abono_cobrado`, `pos_anticipo_cobrado`. Toda la historia de la sucursal (D1). No viajan ventas en espera ni intentos de corte.
- Carga: solo inserta lo que falta (por id; `pos_corte_forma` también por corte y forma, porque el aplicador les da id propio). Lo que el central ya avanzó por eventos no se pisa. Fila, id o padre de otra empresa o sucursal, o padre sin cargar: `pos.linea_base.rechazada` y el bloque completo no entra. Tabla desconocida: `pos.linea_base.formato_no_soportado`.
- Totales por día local (`IPeriodosDeReporte`): `pagos`/`importePagos` y por forma (`pagos.<forma>`, importe menos cambio; los reembolsos restan); `movimientos` y por tipo. Con todo el historial, además `filas.<tabla>`, `fondoInicial`, `declaradoEnCortes`, `importeAbonosCobrados`, `importeAnticiposCobrados`.
- Pruebas: `Pruebas/Integracion/Sincronizacion/Central/LineaBaseDeCajaPruebas.cs` (incluye CP-SYN-71 con cobros reales alrededor del corte).

## Caja de una PC desde el portal (IT-694; SPEC-SYN-002 §10; BR-POS-005)
- Ofrece `ICajasDelPortal` (Core.Contratos) en el central: `Sincronizacion/CajasDelPortal` lee la copia (`ListarAsync`, `ComprobarReasignacionAsync`). Lo registra `RegistrarParaElCentral`.
- `Sincronizacion/ReasignarPcPorOrden : IOrdenDelCentral` (tipo `"reasignarPc"` literal; POS no ve SYN), en `RegistrarServicios`. Corre en la transacción de la orden; empresa y sucursal salen de `OrdenDelCentral` (las del enlace). Orden: PC activa (`IDispositivoDeLaSucursal`; si no, `syn.dispositivo.transicion_invalida`, `ErroresCaja.CodigoPcNoActiva`) → cajas actual y destino `FOR UPDATE` por id → turnos `FOR SHARE` → reglas (`ReglasDeReasignacion.Evaluar`: inexistente o ajena `core.no_existe`; turno en origen o destino `pos.caja.con_turno_abierto`; destino ocupada `pos.caja.dispositivo_ya_asignado`, nunca se intercambia; destino inactiva `pos.caja.inactiva`). Todo se comprueba antes de escribir: la transacción de la orden se confirma aunque se rechace.
- Quita primero y asigna después (`uq_pos_caja_sucursal_id_pc_id`). Por caja cambiada: bitácora `pos_caja`/`actualizar` (escrita con `EscritorDeBitacora`, empresa y sucursal explícitas, sin usuario; `solicitadaPor` y `ordenId` en los valores nuevos) y `pos.caja.actualizada` con la versión que avanzó. `actualizado_por` queda nulo: quien pidió es del portal. Misma caja: ejecutada sin cambios.
- Pruebas: `Pruebas/Integracion/Caja/ReasignarPcPorOrdenPruebas.cs` y `Sincronizacion/Central/CajasDePcsDelPortalPruebas.cs`.
- Tope de filas de eventos (IT-833b): `TablasDeCajaReplicadas.ValidarTope` lanza `EventoDeCajaExcedeElTopeException : ReglaDeDominioException` (`pos.evento.filas_excede_el_tope`); el middleware la responde 422 `regla-negocio`, no 500.
