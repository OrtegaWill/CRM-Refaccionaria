# Anticipos (IT-101)

- Rutas: `/ventas/anticipos` (`ven.anticipo.recibir`, bandera `anticipos`, encendida en producción desde IT-171, DEC-204). Piezas: `anticipos.ts` (lista y recibir), `anticipo-recibir.ts` (datos), `anticipo-detalle.ts` (saldo, movimientos, devolver, reimprimir).
- Usa: `GET /ven/anticipos[/{id}]`, `POST /ven/anticipos/{id}/devolver`, `POST /pos/cobros` (`documentoTipo: ven.anticipo`), `POST /pos/reembolsos` (`tipo: anticipo`), `GET /pos/reembolsos/pagos-reembolsables`, `GET /pos/pagos/{id}`, `GET /pos/comprobantes/{anticipoId}?copia&formato`.
- Orden de taller (IT-569): con la bandera `taller` y `tal.orden.consultar`, «Recibir anticipo» busca por folio (`GET /tal/ordenes?q=&abiertas=true`), solo órdenes del cliente elegido, y manda `anticipo.origenTipo: tal.orden` y `origenId`. Un folio escrito sin elegir no deja continuar. `AnticipoRecibir` solo lo ofrece si quien abre pasa `conOrdenDeTaller`.
- Devolver exige que autorice otra persona con `ven.anticipo.autorizar`: de origen, administrador de empresa, gerente de sucursal y supervisor (DEC-204). Las copias de roles que ya tenga una empresa no lo reciben solas.
- Recibir y devolver en caja piden además `pos.cobro.registrar`; imprimir y reimprimir también (permiso de la ruta de comprobantes).
- Corte: un anticipo sin confirmar lo bloquea (`turno-actual.ts`) y el aviso lleva a Anticipos.
- Respuesta perdida: recibir usa el diario de cobros (`ControladorDeCobro`, modo `anticipo`; completo solo si existen anticipo y pago); devolver usa `OperacionDeDinero` con `ven.diario-de-dinero`. Mientras haya uno sin resolver no sale otro.
- Comprobante: `comprobante.ts` con `clase` `anticipo` o `reembolso`; el texto en `impresion.ts`. `copia=false` solo la primera impresión tras registrar; lo demás es copia (bitácora). Los reembolsos se listan con el signo del servidor, sin sumar; también salen al reimprimir una venta cancelada o devuelta desde Ventas.
- Trampas: un 404 en el comprobante no dice la causa; el id de `origen` es opaco y no se muestra; `cajero` y `caja` del servidor son los del cobro, no los del reembolso, y así se rotulan; el comprobante de reembolso trae todos los reembolsos del anticipo, no solo el último.

## Aplicar antes de cobrar (IT-102)

- `aplicar-anticipo-dialogo.ts`: en Pendientes, «Cobrar» ofrece primero los anticipos del cliente (`GET /ven/anticipos?clienteId&conSaldo`); en Venta, «Cobrar con anticipo» confirma pendiente, aplica (`POST /ven/anticipos/{id}/aplicar`, `version` del anticipo) y cobra el resto. Cerrar o fallar deja el documento pendiente. Pide `ven.anticipo.recibir` y la bandera `anticipos`.
- Origen: no se ofrece un anticipo cuyo `origen` difiera del `origen` del documento; si todos traen origen, `ofrecerAnticipos` lee el documento antes de abrir.
- El resultado del panel no sobrevive a cerrarlo; después solo se reimprime desde Ventas, como copia. La marca de copia es por comprobante del documento: la primera impresión de una segunda devolución incluye los reembolsos anteriores sin marcarlos (distinguirlos pide cambio de contrato).
- Respuesta perdida: diario `ven.diario-de-aplicaciones` (solo identificadores); está aplicada si `aplicacionId` aparece en `GET /ven/anticipos/{id}`. Mientras no se sepa no se aplica ni se cobra.
- Cancelar y devolver muestran lo regresado a anticipos y, con dinero de caja, ofrecen imprimir el reembolso. Si la respuesta se confirmó por consulta al cancelar, se reimprime desde Ventas.
- El corte se bloquea con una devolución de anticipo sin confirmar.
- Lo nuevo del diario se importa por ruta directa (`@nucleo/ventas/diario-de-dinero`): `index.ts` no estaba reservado.
- Pruebas: `aplicar-anticipo-recuperacion.spec.ts` (no se aplica dos veces tras recargar), `anticipos-en-cobro.spec.ts` (Pendientes y mostrador: solo se cobra el resto; a medias queda pendiente) `turno-actual.spec.ts` (corte bloqueado), `anticipos-en-paneles.spec.ts` (cancelar y devolver) y `terceros/tercero-ficha.spec.ts` (historial con dos secciones).
- `reembolsos-por-ver.ts` (IT-123): un reembolso confirmado por consulta deja anotado el documento en memoria de la sesión (servicio `ReembolsosPorVer`, solo identificadores; no usa el almacenamiento del navegador, IT-012) y su detalle ofrece «Ver comprobante de reembolso» aunque se cierre sin imprimir, mientras no se recargue; tras recargar se reimprime desde Ventas, como copia. Solo hace `GET`. La primera apertura no es copia.

## IT-185: envíos de dinero al cambiar la sesión (Pendientes, Anticipos, abono y reversa)

- Al salir la sesión o entrar otra persona, y al destruirse, `pendientes.ts`, `anticipos.ts`, `credito/abono-formulario.ts` y `credito/reversa-abono.ts` llaman a `descartar()`: nadie ve ni reintenta el envío de otro y no quedan latidos. La entrada del diario sigue a nombre de quien envió.
- Cada una lleva un contador `vigencia`: tras cada `await` propio se compara antes de seguir (recuperar al abrir, anticipos por aplicar, leer el abono, diálogo de cobro). `descartar()` solo protege lo que pasa dentro de `ControladorDeCobro`.
- Abono: al cambiar la sesión se genera otro `abonoId` y se limpia la captura completa. Reversa: la respuesta descartada no se guarda.
