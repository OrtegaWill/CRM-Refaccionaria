# Pantallas de compras (app/compras)

Detrás de la bandera `com` (apagada: `/compras` sigue siendo la pantalla pendiente) y de que la PC admita el módulo. Rutas en `rutas.ts`, permisos en `permisos.ts`; las subsecciones del menú salen de `rutas.ts`.

| Ruta (`/compras/…`)    | Pantalla                                                                                                                           | Permiso                                                                                  |
| ---------------------- | ---------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------- |
| `directas`             | Compras (alta, detalle, recepción, corrección, devolución)                                                                         | `com.compra.registrar` o `com.recepcion.registrar`                                       |
| `sugerencia`           | Sugerencia de compra                                                                                                               | `com.compra.registrar`                                                                   |
| `requisiciones`        | Requisiciones: lista, alta, detalle, cancelar, rechazar                                                                            | `com.requisicion.registrar` o `com.compra.registrar`                                     |
| `cotizaciones`         | Cotizaciones de proveedor: lista, alta, detalle, descartar                                                                         | `com.compra.registrar` y `cat.costo.consultar`                                           |
| `comparacion`          | Comparar cotizaciones (por requisición o por producto)                                                                             | ambos, como la anterior                                                                  |
| `ordenes`              | Órdenes de compra: lista, alta (en blanco, desde requisición o cotización), detalle, confirmar, enviar, cancelar, cerrar, imprimir | `com.compra.registrar`; alta y confirmar piden además `cat.costo.consultar`              |
| `documentos-proveedor` | Documentos del proveedor (IT-470): lista con filtros de tipo y estado, alta de factura o nota de crédito, detalle y cancelar       | `com.documento_proveedor.registrar` (ver también con `fin.cxp.administrar`, ver trampas) |
| `productos-proveedor`  | Productos por proveedor                                                                                                            | `com.compra.registrar`                                                                   |
| `costos`               | Historial de costos                                                                                                                | `cat.costo.consultar`                                                                    |

## Reglas de las pantallas nuevas (IT-402, SPEC-COM-002 §5.1 y §5.2)

- Requisición: sin costos en ninguna respuesta ni pantalla. Cancelar lo hace quien la pidió y rechazar el comprador, ambos con motivo del catálogo (`cancelacionRequisicion`, `rechazoRequisicion`; el negocio los da de alta, no se siembran) y solo en estado `registrada`.
- Cotización: no se edita, se descarta y se registra otra. Sin `cat.costo.consultar` no se ofrece, no se abre y no se pide nada.
- Comparación: solo marca `menorCosto` y `menorPlazo` (con texto, no solo color; los empates se marcan todos). Las vencidas van aparte y sin marca. No elige proveedor ni crea órdenes.
- Servicios y tipos de estas pantallas viven en `requisicion.servicio.ts` y `cotizacion.servicio.ts` (no en `nucleo`).
- Escrituras: `EnvioCongelado` + `operacionEnDialogo`. Misma clave y mismo cuerpo al reintentar; un 409 `ya_registrada` en un alta es éxito (se lee por su identificador); un 409 de versión se vuelve a leer, nunca se reenvía.

## Órdenes de compra (IT-409, SPEC-COM-002 §5.3)

- Archivos: `orden.servicio.ts` (tipos, mensajes, cliente), `orden-comun.ts`, `ordenes.ts` (lista), `orden-formulario.ts` (alta), `orden-detalle.ts` (acciones), `orden-impresion.ts` (HTML imprimible en marco oculto; formato provisional, DN-06).
- Alta: origen en blanco, desde requisición (precarga lo `pendiente`, sin costo: se captura por línea) o desde cotización (proveedor, cantidades y costos; cita `cotizacionId`, `cotizacionLineaId` y `requisicionLineaId`). Costo editable por línea; el total usa la utilidad decimal (`importeDe`, `sumar`). Sin `cat.costo.consultar` no hay alta ni confirmar y el servidor omite los importes.
- Confirmar manda `{version}`; el 428 lo atiende el interceptor (reenvía con `autorizacionId` y la misma clave). Si queda pendiente, la orden sigue en borrador. Enviar crea la compra: se muestra su folio. Cancelar (`cancelacionOrden`) solo `borrador`, `autorizada` o `enviada` sin recibir; cerrar (`cierreOrden`) solo `enviada` con recepción parcial. Los motivos no se siembran (DN-07).
- Un 409 de versión o un 422 `com.orden.estado_no_valido` vuelve a leer y nunca reenvía solo. Sin pantalla de cambio (`PUT`).
- Pruebas: `ordenes.spec.ts` (lista, alta, detalle con el interceptor real del 428).

## Documento del proveedor (IT-470, SPEC-COM-002 §5.4)

- Archivos: `documento-proveedor.servicio.ts` (tipos, mensajes, cliente), `documento-proveedor-comun.ts`, `documentos-proveedor.ts` (lista), `documento-proveedor-formulario.ts` (alta), `documento-proveedor-detalle.ts` (detalle y cancelar).
- Alta: la factura liga recepciones (`GET /com/recepciones?proveedorId&sinDocumento=true`) y la nota de crédito liga devoluciones (`GET /com/devoluciones?proveedorId`; no hay lista «sin documento»: el servidor rechaza la ya documentada con 422 `origen_ya_documentado` y la pantalla ofrece abrir el existente). Subtotal e impuestos se capturan (punto decimal, dos decimales); el total es su suma exacta. `vence` solo en factura.
- Diferencia: se muestra solo con importes de referencia (el servidor los omite sin `cat.costo.consultar`). Si pasa de la tolerancia llega un 428 que atiende el interceptor (reenvía con `autorizacionId` y la misma clave). La tolerancia (DN-11), los roles (DN-25) y los motivos de cancelación (DN-07) son pendiente de dato: no hay valor ni siembra.
- Cancelar manda `{motivoId, version}`; 422 `con_pagos` y `fin_no_disponible` se explican; 409 de versión o 422 `estado_no_valido` relee y no reenvía.
- Sin `porPagarId` el documento se registró sin adeudo (FIN apagado) y se dice.
- Pruebas: `documentos-proveedor.spec.ts` (lista, alta con el interceptor real del 428, detalle y cancelación).

## Lo que no hay

- Sin pantalla de cambio de requisición (`PUT /com/requisiciones/{id}`).
- Sin cambio de una orden. Sin aviso al corregir una recepción ya documentada (T9, de `Correcciones.cs`).
- AC-V1B-02 (en atención o atendida por órdenes) espera a C3; la pantalla ya muestra atendida y pendiente por línea.

## Trampas

- La sección Compras exige algún permiso `com.`: quien solo tiene `fin.cxp.administrar` no entra por `/compras/documentos-proveedor` aunque la pantalla admita ese permiso (arreglarlo es del cascarón, fuera de esta reserva).
- `datos-de-prueba.ts` es de las pruebas de compras directas; las pruebas de requisiciones y cotizaciones llevan sus propios datos.
- Las pruebas de rutas de IT-402 están en `requisicion-rutas.spec.ts`.
