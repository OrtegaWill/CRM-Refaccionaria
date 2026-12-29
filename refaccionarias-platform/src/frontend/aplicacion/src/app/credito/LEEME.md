# Crédito y cobranza (pantallas de FIN)

SPEC-FIN-001 (§5.1 y §14). Servidor: `Modulos/Finanzas`. Carga diferida; nada va en el paquete inicial.

## Rutas y permisos

Ver `rutas.ts` y `permisos.ts`: por cobrar, estado de cuenta, abonos, saldos a favor, líneas de crédito y saldos iniciales
(`fin.saldo_inicial.cargar`).

## Contratos que usa

- `@nucleo/finanzas`: tipos, mensajes y `FinanzasServicio`. `OrigenDeCartera` (marca de saldo inicial) vive ahí.
- `comun-fin.ts`: utilidades y, todavía, los tipos y el servicio de las cargas de saldos iniciales (`/fin/saldos-iniciales`).
- El dinero entra y sale por caja: `/pos/cobros` y `/pos/reembolsos`, con el controlador de cobro de `../ventas`.

## Tablas y bloqueos

La interfaz no toca tablas. Saldos, disponible y vencido los calcula el servidor; aquí no se recalculan.

## Trampas

- `documentoVentaId` es nulo en un saldo inicial: ninguna pantalla puede suponer que hay una venta ni enlazarla.
- La marca se pide con `marcaDeSaldoInicial(x, folio)`; los documentos abiertos del estado de cuenta no traen `origen`.
- En la reversa de partida viaja la versión de la partida, no la de la carga.
- Un abono con respuesta perdida no se vuelve a cobrar: se repite el mismo envío o se consulta.
- Un solo abono sin respuesta por cliente en el navegador (IT-359, DEC-224; SPEC-FIN-001 §5.1): se comprueba al cobrar y otra vez en la salida del envío (`enviarAbono`, ya anotado: escribir y luego mirar). Repetir la misma clave no se comprueba. El diario de cobros no guarda el cliente: la nota es un diario aparte, `fin.abonos-por-cliente` (`abonoId` y resumen FNV del cliente); sin nota se bloquea cualquier abono. Solo el diario de cobros dice si sigue pendiente.
- «Consultar si quedó registrado» y la apertura recuperan al instante lo de una pestaña cerrada (Web Locks; sin ellos, al vencer el latido). No llamar a `controlador.recuperar` con el envío propio sin resolver ni con entradas ya apartadas (`sinConfirmar`): pisa el estado del controlador.
- El diario es por persona: otra persona u otro equipo no quedan cubiertos. Venta sigue solo con aviso.
- En las pruebas, dos personas necesitan `usuarioId` distinto: `respuestaDeInicio` da `u1` a todos.
- Reversa de abono (IT-283): pagos con `GET /pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono`; envío a `POST /pos/reembolsos` con `tipo: 'abono'`. En Abonos la columna de acciones lleva `peso: 2` (Reimprimir y Revertir); con 1, a 1280 px «Revertir» no recibía el clic.
- Plazo (DEC-214, IT-285): `cobrarAbono` y `revertirAbono` van con `httpConPlazo` (30 s); las lecturas de FIN, sin plazo. La sonda solo existe porque el adaptador lleva la ruta (`cobro` y `reembolso`): no quitarla.
- Reversa en el diario de cobros: la entrada es `entradaDeReversa(abonoId, usuario)` (`rev:<abonoId>:<resumen de la persona>`, ≤ 64), no la `operacionId`: al reabrir la reversa de ese abono se encuentra la anterior, se consulta y, con 404, se sondea `/pos/reembolsos`. Bloquea mientras no se sepa o la tenga otra pestaña viva. Las entradas de antes (por `operacionId`) no las encuentra la reversa de un abono: las resuelven Venta o el aviso de Abonos.
- Aviso de Abonos (IT-290): «Consultar si la reversa quedó registrada» hace la misma consulta y sonda sin abrir el panel (un abono ya «Revertido» no tiene botón). Solo se borra la entrada con respuesta definitiva; la de otra pestaña viva no se toca.
- `app-envio-sin-respuesta` en la reversa lleva `[reversa]="true"`: sin eso habla de «cobro». Los mensajes de `ControladorDeCobro` sobre un «cobro» se traducen en `reversa-abono.ts`.
- La reversa exige `version` del abono (IT-285): sin ella no sale. La lista de abonos avisa de abonos y reversas sin confirmar de quien atiende (`cobrosPendientesDe`).
- Pruebas: `datos-de-prueba.ts` (todo inventado); `ng test --include 'app/credito/**/*.spec.ts'`.

## Liquidar con descuento (IT-1246; SPEC-FIN-001 §15, DEC-339)

- «Registrar abono» ofrece «Liquidar con descuento» solo con cliente y documentos abiertos. Se liquida el saldo completo: por antigüedad no van `aplicaciones` (el servidor liquida todos los abiertos; si la lista trae menos que `total`, se pide elegirlos); con «Elegir documentos» se marcan y cada `importe` es el saldo del documento. No hay importe parcial ni saldo a favor: `excedente: "cambio"` siempre, y el cobro (`parcial: false`) es por «A cobrar».
- `calcularLiquidacion` es solo la vista previa, en centavos enteros (`BigInt`): R-DL-3 sobre el total, mitad hacia arriba; R-DL-6 como `ReglasDeFinanzas.RepartirDescuento` del servidor (los centavos sobrantes al más antiguo que los admita; el texto de §15.2 dice «de un centavo en uno», el código y el caso sintético de §15.3 no). Con 422 `fin.abono.descuento_no_liquida` el resumen pasa a los `saldoTotal`, `descuento` y `aCobrar` del servidor hasta que algo cambie, y se releen los documentos; no se reenvía solo.
- El 428 `fin.abono.autorizar_descuento` lo atiende el interceptor (misma clave, `autorizacionId` al nivel del cobro); el motivo lo pide su diálogo (`motivoRequerido`). Sin autorizar, se cierra el cobro y la captura se conserva (el `abonoId` también: la huella de la autorización lo incluye).
- `GET /fin/abonos/{id}` trae una fila del libro por aplicación (`tipo` `abono` o `descuento`): `aplicacionesPorDocumento` las junta. «Cobrado» es `importe` (solo dinero) y «Descuento por liquidación», `descuento.importe`; nunca se suman.
- Falta (fuera de la reserva de IT-1246): el aviso de la reversa (`reversa-abono.ts`) de que también se revierte el descuento y solo se devuelve lo cobrado, y el renglón en el comprobante tamaño carta (`ventas/comprobante-carta.ts`).

## Por pagar (IT-405; SPEC-FIN-002 §5.2, US-FIN-011)

- Ruta `/credito/por-pagar` (`por-pagar.ts`), detrás de la bandera `fin`. Se ofrece con `fin.cxp.administrar` o `fin.cxp.consultar` (este último solo del administrador por ahora, DN-25); programar exige administrar.
- Servidor: `GET /fin/por-pagar`, `GET /fin/por-pagar/{id}` (con aplicaciones) y `PUT /fin/por-pagar/{id}/programacion` `{ fechaProgramada|null, version }`. Servicio, tipos y mensajes (`PorPagarServicio`) viven en `comun-fin.ts`.
- Detalle en panel (`por-pagar-detalle.ts`, doble clic o Enter en la fila): aplicaciones y programación con `operacionEnDialogo`.
- Trampas: saldo, vencido y días vencidos son del servidor, no se recalculan. Un 409 de versión se relee y conserva la fecha escrita; no se reenvía. Fechas AAAA-MM-DD reales: una inválida no se consulta ni se envía.
- Pagos a proveedores (F2): `/credito/pagos-proveedor` (`pago-proveedor.ts`, formulario y reversa en `pago-proveedor-formulario.ts` y `-reversa.ts`), solo con `fin.cxp.administrar`. `POST/GET /fin/pagos-proveedor`, `GET /{id}`, `POST /{id}/revertir` `{ operacionId, motivoId, version }` (total; 428 de otra persona lo atiende el interceptor). No mueve caja ni banco.
- `pagoId` y `operacionId` se fijan al abrir: un reintento o un 409 `ya_registrado`/`ya_revertido` son la misma operación. El reparto por documento es opcional y debe sumar el importe; sin él el servidor aplica a lo más antiguo.
- Forma de pago y motivo de reversa salen del catálogo `motivos` (tipos `formaPagoProveedor`, `reversaPagoProveedor`), sin semilla: vacío se dice y no deja guardar («pendiente de dato»).

## Saldos a favor de proveedores (IT-631; SPEC-FIN-002 §5.2, US-FIN-011c)

- Ruta `/credito/saldos-favor-proveedor` (`saldos-favor-proveedor.ts`), con `fin.cxp.administrar` o `.consultar`. Detalle en panel (`-detalle.ts`); aplicar (`-aplicar.ts`) y revertir (`-reversa.ts`) en diálogos sobre el panel, solo con administrar. Al cerrar uno, el detalle se relee y llama `ref.releer()` (la lista).
- Servidor (`SaldosFavorProveedor.cs`): `GET /fin/saldos-favor-proveedor?proveedorId&conSaldo`, `GET /{id}` (con `aplicaciones`), `POST /aplicar` `{ operacionId, saldoFavorId, documentoPorPagarId, importe }` (201) y `POST /aplicaciones/{id}/revertir` `{ operacionId, motivoId }` (sin `version`; 428 lo atiende el interceptor). Métodos en `FinanzasServicio`; textos en `MENSAJES_FIN`.
- Documentos a elegir: `GET /fin/por-pagar?proveedorId&estado=abierto` y además se filtran por proveedor, abierto y saldo > 0 (`documentosAplicables`). El importe no se propone ni se topa aquí: lo decide el servidor (D1).
- Motivo de reversa: tipo `reversaPagoProveedor`, el mismo que la reversa de pago (D3); sin motivos se dice y no se envía.
- Trampas: `operacionId` se fija al abrir el diálogo. 422 `insuficiente` relee el saldo a favor; `fin.por_pagar.excede_saldo` relee los documentos; lo capturado se conserva. 409 `ya_registrado` trae `aplicacion` al nivel del error. Solo `tipo: aplicacion` con `estado: vigente` y sin `reversaId` se revierte (`esReversible`).

## Estado de cuenta de proveedores (IT-636; SPEC-FIN-002 §5.2, AC-V1B-17)

- Ruta `/credito/estado-cuenta-proveedor` (`estado-cuenta-proveedor.ts`), con `fin.cxp.administrar` o `.consultar`. Proveedor y periodo opcional; imprimible. Sin antigüedad por rangos ni exportación.
- Servidor: `GET /fin/por-pagar/estado-cuenta/{proveedorId}?desde&hasta` → `{ proveedor, moneda, saldoInicial, movimientos[{ fecha, tipo, documento{id,folio}, referencia, cargo, abono, saldo }], saldoFinal, documentosAbiertos[{ id, folioProveedor, fechaDocumento, importe, saldo, vence, diasVencido, fechaProgramada }], saldosFavor{saldo} }`. Método `estadoDeCuentaProveedor` en `FinanzasServicio`.
- Trampas: el servidor filtra `fecha >= desde` y `fecha < hasta` y lee una fecha sola como medianoche UTC. Por eso `periodoComoInstantes` manda el inicio del día del equipo para «desde» y el del día siguiente para «hasta», en UTC con `toISOString` (un «+hh:mm» en la consulta llegaría como espacio y el servidor respondería 400). El estado de cuenta de clientes manda la fecha sola (D2, ficha aparte).
- Saldo corrido, saldo final y días vencidos son del servidor. Un tipo de movimiento desconocido se enseña tal cual; la referencia `com.documento_proveedor` se dice «Documento del proveedor» y otra, tal cual (D3).
- Cambiar proveedor o fechas descarta lo pintado y la respuesta en camino (contador `numero`); lo impreso lleva el periodo consultado, no el escrito después.
