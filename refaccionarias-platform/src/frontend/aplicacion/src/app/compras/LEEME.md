# Pantallas de compras (app/compras)

Detrás de la bandera `com` (apagada: `/compras` sigue siendo la pantalla pendiente) y de que la PC admita el módulo. Rutas en `rutas.ts`, permisos en `permisos.ts`; las subsecciones del menú salen de `rutas.ts`.

| Ruta (`/compras/…`)   | Pantalla                                                   | Permiso                                              |
| --------------------- | ---------------------------------------------------------- | ---------------------------------------------------- |
| `directas`            | Compras (alta, detalle, recepción, corrección, devolución) | `com.compra.registrar` o `com.recepcion.registrar`   |
| `sugerencia`          | Sugerencia de compra                                       | `com.compra.registrar`                               |
| `requisiciones`       | Requisiciones: lista, alta, detalle, cancelar, rechazar    | `com.requisicion.registrar` o `com.compra.registrar` |
| `cotizaciones`        | Cotizaciones de proveedor: lista, alta, detalle, descartar | `com.compra.registrar` y `cat.costo.consultar`       |
| `comparacion`         | Comparar cotizaciones (por requisición o por producto)     | ambos, como la anterior                              |
| `productos-proveedor` | Productos por proveedor                                    | `com.compra.registrar`                               |
| `costos`              | Historial de costos                                        | `cat.costo.consultar`                                |

## Reglas de las pantallas nuevas (IT-402, SPEC-COM-002 §5.1 y §5.2)

- Requisición: sin costos en ninguna respuesta ni pantalla. Cancelar lo hace quien la pidió y rechazar el comprador, ambos con motivo del catálogo (`cancelacionRequisicion`, `rechazoRequisicion`; el negocio los da de alta, no se siembran) y solo en estado `registrada`.
- Cotización: no se edita, se descarta y se registra otra. Sin `cat.costo.consultar` no se ofrece, no se abre y no se pide nada.
- Comparación: solo marca `menorCosto` y `menorPlazo` (con texto, no solo color; los empates se marcan todos). Las vencidas van aparte y sin marca. No elige proveedor ni crea órdenes.
- Servicios y tipos de estas pantallas viven en `requisicion.servicio.ts` y `cotizacion.servicio.ts` (no en `nucleo`).
- Escrituras: `EnvioCongelado` + `operacionEnDialogo`. Misma clave y mismo cuerpo al reintentar; un 409 `ya_registrada` en un alta es éxito (se lee por su identificador); un 409 de versión se vuelve a leer, nunca se reenvía.

## Lo que no hay

- Sin pantalla de cambio de requisición (`PUT /com/requisiciones/{id}`).
- Sin órdenes de compra ni documento del proveedor (C3 y siguientes).
- AC-V1B-02 (en atención o atendida por órdenes) espera a C3; la pantalla ya muestra atendida y pendiente por línea.

## Trampas

- `datos-de-prueba.ts` es de las pruebas de compras directas; las pruebas de requisiciones y cotizaciones llevan sus propios datos.
- Las pruebas de rutas de IT-402 están en `requisicion-rutas.spec.ts`.
