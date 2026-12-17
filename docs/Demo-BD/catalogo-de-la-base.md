# Catálogo de la base DEMO (SPEC-DEMO-001; IT-444)

Base `demo_*` generada por `GeneradorDemo generar`, con la semilla 1, 75 días y volumen «propuesta». Todo dato es ficticio. **IT-588 (DEC-270):** los nombres ya no llevan «DEMO» (refaccionaria de vehículo pesado inventada; listas en `GeneradorDemo/Datos/`); la base se reconoce por la marca `tipo=demo`. Las cifras de abajo son de la corrida del 2026-12-08 y se actualizan al regenerar. Las
cifras salen de `conteos.json` de la corrida completa del 2026-12-08 (`--fin 2026-12-07`). El historial va del 2026-09-24 al 2026-12-07.
Generar tardó 347 s; validar dio 0 violaciones en 120 reglas, con `verificar-datos` en PASA, y `volcar` produjo `demo.sql.gz` de 2.5 MB.
La versión que se va a entregar se vuelve a generar en D4.

## Datos maestros (D1)
| Módulo | Tablas | Contenido DEMO | Filas |
|---|---|---|---|
| CORE | `core_usuario`, `core_rol`, `core_asignacion_rol` | 9 usuarios: administrador, gerente, 2 cajeros, vendedor, almacenista, comprador, administrativo y un vendedor desactivado. Roles copiados de las semillas | 9 / 19 / 9 |
| CORE | `core_motivo`, `core_serie_folio` | Dos motivos por tipo declarado; series de la primera configuración | 36 / 19 |
| SYN | `syn_dispositivo` | `GENERADOR DEMO`, `DEMO Caja 1`, `DEMO Caja 2`, `DEMO Mostrador` y `DEMO PC Suspendida` (escenario) | 5 |
| CAT | `cat_concepto`, `cat_categoria`, `cat_marca`, `cat_lista_precio`, `cat_precio` | 600 productos (12 inactivos, agotados, bajo mínimo, alto valor); listas Mostrador y Mayoreo | 600 / 12 / 15 / 2 / 1200 |
| TER | `ter_tercero`, `ter_tercero_rol` | 40 clientes (8 con crédito, 3 inactivos), 8 proveedores y 20 prospectos del CRM | 69 / 69 |
| FIN | `fin_linea_credito` | Líneas de crédito de 8 clientes | 8 |
| INV | `inv_almacen`, `inv_saldo` | `DEMO Piso` (venta) y `DEMO Bodega` | 2 / 683 |
| POS | `pos_caja` | `C1` y `C2`, cada una ligada a su PC | 2 |
| CRM | `crm_etapa` | 6 etapas | 6 |
| AUT | tablas `aut_*` | Paquete de versión ficticio: 5 marcas, 15 modelos, 60 partes y 240 aplicaciones | — |

## Historial (D2)
| Módulo | Tablas | Qué hay | Filas |
|---|---|---|---|
| VEN | `ven_documento`, `ven_documento_linea` | Ventas de contado y a crédito (69) | 848 / 1,496 |
| VEN | `ven_devolucion`, `ven_cancelacion` | Devoluciones (parciales y totales) y cancelaciones, todas autorizadas por el gerente | 38 / 37 |
| POS | `pos_turno`, `pos_corte`, `pos_pago`, `pos_movimiento_caja` | 2 turnos por día; 150 cortes (5 con diferencia autorizada) y 75 arqueos; pagos y reembolsos; retiros | 150 / 225 / 1,132 / 15 |
| FIN | `fin_abono`, `fin_pago_proveedor` | Abonos por caja y pagos semanales a proveedores | 25 / 35 |
| COM | `com_compra`, `com_recepcion`, `com_documento_proveedor` | 38 compras, de las que 13 se recibieron en dos partes; facturas de proveedor | 38 / 51 / 38 |
| INV | `inv_movimiento`, `inv_ajuste`, `inv_traspaso`, `inv_conteo` | Solo inserciones; ajustes, mermas, 3 traspasos y 1 conteo cíclico | 2,384 / 22 / 3 / 1 |
| CRM | `crm_oportunidad`, `crm_tarea`, `crm_interaccion` | Oportunidades abiertas, ganadas y perdidas; tareas e interacciones | 15 / 75 / 37 |
| CORE | `core_autorizacion` | Autorizaciones de devoluciones, cancelaciones, diferencias de corte, ajustes, conteo y crédito excedido | 102 |
| FIS, TAL | `fis_comprobante`, `tal_orden` | Vacías a propósito: no hay CFDI (DEMO-D2) y el taller está apagado | 0 / 0 |

## Pantallas con datos (IT-719, DEC-270)
Además de lo anterior, el generador llena (por rutas reales; el cómo está en `inventario-funcional.md` §5): `cat_impuesto` (3), `ter_tipo_unidad` (4), `cat_equivalencia`, `cat_margen_minimo`,
`cat_conversion_unidad`, `inv_ubicacion` (8), `crm_segmento` (3), `com_producto_proveedor`, `core_modulo_habilitado` (12: los módulos opcionales), una carga de saldos iniciales con 5 partidas y una
revertida (`fin_saldo_inicial_*`, con tres clientes «del sistema anterior» importados por `POST /ter/importaciones`), `fin_devolucion_de_abono` y `fin_saldo_favor`, `com_devolucion` con su nota de
crédito y un saldo a favor de proveedor aplicado (`fin_saldo_favor_proveedor*`), `pos_venta_espera`, `inv_negativo_pendiente` (con su autorización), `core_aviso`/`_lectura` y un conteo cíclico cada diez días.
Cifras de la corrida de 75 días (semilla 7, volumen «propuesta», 7:38 min, RC-01 a RC-20 en 0 y verificar-datos PASA): `cat_impuesto` 3, `ter_tipo_unidad` 4, `inv_conteo` 9, `inv_ubicacion` 8, `crm_segmento` 3, `pos_venta_espera` 11, `core_modulo_habilitado` 12, `inv_negativo_pendiente` 5, `fin_devolucion_de_abono` 11, `fin_saldo_favor` 17, `fin_saldo_inicial_partida` 5, `com_devolucion` 5, `core_aviso` 41, `tal_lista_verificacion` 2, `tal_verificacion_respuesta` 611, `tal_control_calidad_prueba` 118, `tal_linea_surtido` 64 y `tal_sustitucion` 1. `fin_saldo_favor_aplicacion` y `tal_control_calidad_prueba` están en `sinDatos` (historiales de menos de 8 días; la aplicación, además, apagada por RC-04). Siguen sin datos, con su motivo en `pantallas.json`: `tal_cita`, `core_licencia`, `core_licencia_tiempo`, `inv_traspaso_entrante` y `_linea`.

## Lo que no está y por qué (IT-588: lista viva en `GeneradorDemo/Datos/pantallas.json`, «sinDatos»)
- **REP:** los reportes se calculan de los demás módulos; las exportaciones las pide el usuario.
- **VEN cotizaciones y COM requisiciones/órdenes:** el generador aún no las recorre (ficha siguiente).
- **SYN enlace:** una sucursal sola.
- **CFDI:** no hay proveedor de timbrado en Release (R9, inventario-funcional §3.12).
- **Taller:** solo existe la apertura de la orden; la bandera está apagada.
- **Turno de un día anterior:** no se genera (ver `escenarios.md`).
- **Bitácora de CORE y SYN:** algunas filas llevan la fecha real (limitación de SPEC-DEMO-001 §11).

## Archivos que acompañan la base
`conteos.json`, `historial.json`, `rechazos-esperados.json`, `validacion.json`/`.md`, `demo.sql.gz` y `manifiesto-demo.json` (§6.2). El
manifiesto lleva la versión, el commit, `huellaMigraciones`, los usuarios sin contraseñas y `sha256Volcado`.
