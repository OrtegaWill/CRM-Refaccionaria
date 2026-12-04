# Anticipos (IT-101)

- Rutas: `/ventas/anticipos` (`ven.anticipo.recibir`, bandera `anticipos`, apagada). Piezas: `anticipos.ts` (lista y recibir), `anticipo-recibir.ts` (datos), `anticipo-detalle.ts` (saldo, movimientos, devolver, reimprimir).
- Usa: `GET /ven/anticipos[/{id}]`, `POST /ven/anticipos/{id}/devolver`, `POST /pos/cobros` (`documentoTipo: ven.anticipo`), `POST /pos/reembolsos` (`tipo: anticipo`), `GET /pos/reembolsos/pagos-reembolsables`, `GET /pos/pagos/{id}`, `GET /pos/comprobantes/{anticipoId}?copia&formato`.
- Recibir y devolver en caja piden además `pos.cobro.registrar`; imprimir y reimprimir también (permiso de la ruta de comprobantes).
- Corte: un anticipo sin confirmar lo bloquea (`turno-actual.ts`) y el aviso lleva a Anticipos.
- Respuesta perdida: recibir usa el diario de cobros (`ControladorDeCobro`, modo `anticipo`; completo solo si existen anticipo y pago); devolver usa `OperacionDeDinero` con `ven.diario-de-dinero`. Mientras haya uno sin resolver no sale otro.
- Comprobante: `comprobante.ts` con `clase` `anticipo` o `reembolso`; el texto en `impresion.ts`. `copia=false` solo la primera impresión tras registrar; lo demás es copia (bitácora). Los reembolsos se listan con el signo del servidor, sin sumar; también salen al reimprimir una venta cancelada o devuelta desde Ventas.
- Trampas: un 404 en el comprobante no dice la causa; el id de `origen` es opaco y no se muestra; `cajero` y `caja` del servidor son los del cobro, no los del reembolso, y así se rotulan; el comprobante de reembolso trae todos los reembolsos del anticipo, no solo el último.
- Pendiente: los paneles de cancelación y devolución no ofrecen imprimir el reembolso al terminar.
