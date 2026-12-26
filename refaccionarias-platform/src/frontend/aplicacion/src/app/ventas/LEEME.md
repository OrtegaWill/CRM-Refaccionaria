# Pantallas de venta y caja

Detalle por tema: `LEEME-anticipos.md`, `LEEME-correcciones.md` y `LEEME-cotizaciones.md`.

## Rutas

`/venta` (mostrador) y, bajo ventas y caja, `documentos`, `cotizaciones`, `anticipos`, `devoluciones`, `en-espera`, `reglas`, `facturas`, `turno`, `pendientes`, `turnos` y `cajas` (`rutas.ts`).

- **Devoluciones (IT-477):** `/ventas/devoluciones` (`devoluciones.ts`, `devolucion-detalle.ts`), solo lectura; con `ven.devolucion.registrar` o `rep.ventas.consultar` y la bandera `devoluciones`. Filtros: folio y fechas (sin futuras). El detalle muestra costo unitario solo con `cat.costo.consultar`, aunque el servidor lo mandara. Trampa: el servidor devuelve `autorizaciones` como lista de identificadores, no como objetos.

## Contratos que usa

Servicios de `bibliotecas/nucleo/`: `ventas`, `pos` y `finanzas` (línea de crédito, solo lectura).

## Venta a crédito (SPEC-VEN-001 §5.1 y §6.1, SPEC-FIN-001 §5.1, AC-FIN-01)

- `Alt+C` envía `POST /ven/documentos` con `aCredito: true`; quien decide el disponible es el servidor.
- El 428 `fin.credito.autorizar_excedente` abre el diálogo de autorización (interceptor). Si no se autoriza ahí, la pantalla ofrece pedirla otra vez o cobrar de contado (`F9`); sin permiso de cobrar, dejar el documento pendiente de cobro.
- El contado es el mismo documento con `aCredito: false` y otra clave de idempotencia.

## Trampas

- `carrito.aCredito` debe volver a falso tras un envío a crédito no registrado, o el cobro de contado saldría a crédito.
- `cobrar()` limpia el rechazo anterior del controlador: si no, el diálogo de cobro lo muestra.
- Al reintentar una respuesta perdida, el rechazo solo lo tiene `ControladorDeCobro`, no `errorDeAccion`.
- Pendientes comparte un `ControladorDeCobro` entre documentos: con un envío sin resolver no abre otro diálogo; lo resuelve la propia página.
- Sin servidor de sucursal (`ConexionServicio.puedeCobrar`) no se cobra: venta, pendientes y diálogo de cobro (diseño §8). Repetir o consultar un envío sin respuesta sigue disponible.
- Un campo de cantidad inválido bloquea todo envío del ticket: la línea conserva la última cantidad válida, no la que se ve.
- Tras cada acción el foco vuelve a la búsqueda con `volverABusqueda()` (espera al pintado); si la acción abre otro diálogo, no se llama.
- La marca de «ya impreso» vive mientras la pantalla esté abierta: no la conoce otra pantalla ni sobrevive a una recarga.
- H8 (IT-267): `ControladorDeCobro` sondea con la ruta de `rutaDeCobro(modo)` (venta `/pos/ventas`; pendiente y crédito `/ven/documentos`; lo demás `/pos/cobros`). Una `venta` sin pagos no se sondea (ruta dudosa). El adaptador de crédito solo sondea si recibe su ruta fija (abono `cobro`, reversa `reembolso`); sin ella, como antes.
- Movimientos de caja: la consulta lee todas las páginas de 200; si el total cambia a media lectura es «desconocido» y no se sondea.
- En pruebas, la sonda se reconoce con `expectOne((r) => r.url === RUTA && r.body === null)`.
- Las pruebas se filtran con `ng test --no-watch --include '**/ventas/*.spec.ts'`.
- IT-284: al recuperar en `/venta`, los textos salen de `TEXTOS_DE_RECUPERACION[claseDeEntrada(entrada)]` (`cobro.ts`). Un `documento` con ruta `reembolso` es la reversa de un abono; sin ruta, no se sabe qué fue. Solo la venta y el cobro de un documento ofrecen comprobante (el de un cobro, sin folio: la consulta del pago no lo trae). El abono no se recupera aquí. El aviso «anterior sin confirmar» (`envio-sin-respuesta.ts`) usa la misma clase.

## Distribución de la venta y del cobro (IT-515, DEC-262)

- La venta tiene alto propio (excepción a DEC-255, `diseno-interfaz.md` §4): `.ticket-cuerpo` se desplaza; `.ticket-pie` (total `--text-display`, Cobrar, secundarias) no. Estilos propios en `venta-mostrador.css`; lo compartido (cobro, tabla de resultados) en `estilos.css`, que tiene presupuesto de 4 kB. La etiqueta oculta de «Cantidad» vive en `styles.css`.
- Resultados en tabla; ↑↓ marcan fila y Enter agrega la marcada solo si el campo dice lo mismo que se buscó. Sin marca, Enter va a la cola de lectura (el lector no pulsa flechas). Con la búsqueda vacía (más vendidos) Enter no agrega nada (DEC-320 h); se agrega con doble clic o «Agregar».
- Atajos: F2, F3, F4, F8, F9, Alt+C, Alt+G, Alt+D (ajuste de la última línea), Alt+E (ventas en espera, ↑↓ en la lista).
- Cobro: el efectivo ya no se prellena; sin importes, Enter cobra el total en efectivo exacto y lo deja escrito. «Poner lo que falta» por forma; recuadro falta/completo/cambio/se-pasa. Mutaciones vigiladas en `cobro-dialogo.spec.ts`: no efectivo mayor que lo que falta, faltante en cobro no parcial, folio obligatorio.

## Unidad del cliente en la venta (IT-612, SPEC-VEN-004)

- `unidad-de-cotizacion.ts` sirve a cotización y venta; se ofrece con `ter.tercero.consultar` (sin exigir cotizar) y también al convertir, que toma la `unidadId` de la cotización (el servidor no la hereda, IT-598 D3).
- `carrito.peticionDeVenta()` manda `unidadId` solo si hay cliente y unidad: viaja en `POST /ven/documentos` y `POST /pos/ventas`. Cambiar de cliente la vacía; en espera no se guarda (D2).
- No se leen las condiciones antes de vender (D1): los 422 `ven.unidad.requerida`, `.no_es_del_cliente` e `.inactiva` cierran el cobro (`cancelarEnvio`), conservan el ticket y salen en el selector con el foco (`enfocarUnidad`). Sin `ter.tercero.consultar`, el aviso dice qué permiso falta (D3).
- Trampa: el rechazo vale mientras sigan el cliente y la unidad rechazados (`id: null` = sin unidad); el reenvío lleva otra clave porque `cancelarEnvio` la descarta.
- El detalle de documentos muestra `unidad` (identificador · descripción) si viene.

## Precio de sucursal en la venta y la cotización (IT-640, SPEC-CAT-002 §5 y §6, AC-V2-03 y 05)

- El servidor manda `origenPrecio` (`empresa`, `sucursal` o nulo) en la línea calculada, en el detalle de documento y en el de cotización. La pantalla solo lo lee.
- Se marca únicamente `sucursal`, con el texto «Precio de sucursal» (no solo color): en el ticket junto al precio unitario, en «Ver precio» (F4), en el detalle de documento y en el de cotización. `empresa` o nulo no muestran nada.
- En el ticket la marca depende de `!calculando()`: mientras recalcula no queda la del cálculo anterior.
- No va en el comprobante impreso ni en el PDF (fuera de IT-640).
