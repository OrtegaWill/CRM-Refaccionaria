# COM (compras) — resumen (IT-046, partes 1 y 2; completado en IT-124)

SPEC-COM-001 §5.1 y sus precisiones (DEC-145). Servidor: `Compras.Api` (rutas), `Compras.Aplicacion` (casos de uso, SQL directo), `Compras.Dominio` (errores, validación, reglas), `Compras.Contratos` (permisos, eventos, parámetros, tipos de origen).

## Rutas (38, `/api/v1/com`)
- `productos-proveedor`: `GET`, `GET /{id}`, `POST`, `PUT /{id}` (`com.compra.registrar`). Un solo principal por concepto; se desactiva, no se borra.
- `compras`: `POST` (con `recepcionInmediata`), `GET`, `GET /{id}` (cualquiera de `com.compra.registrar` o `com.recepcion.registrar`; solo el detalle manda `danadosDestino`: `soloDiferencia`, también sin valor, o `noVendible`, de la sucursal de la sesión), `PUT /{id}`, `POST /{id}/cancelar`, `POST /{id}/cerrar`.
- Recepciones: `POST` y `GET /compras/{id}/recepciones`, `GET /recepciones/{id}` (`com.recepcion.registrar`). Sin `PUT`, `PATCH` ni `DELETE` (405).
- `POST /recepciones/{id}/corregir` (`com.recepcion.registrar` + autorización `com.recepcion.autorizar`, 428 si falta): recepción correctiva (`tipo: correccion`, `corrige_a_id`), cantidades en negativo, `recepcionLineaOrigenId` en cada línea. Solo hacia menos; no baja de lo ya devuelto (422 `BR-COM-003`). `version` es la de la compra. El 422 `BR-COM-003` lleva las cifras de lo que falló (vendible o dañado). Compensa en INV cada movimiento original (`salida_ajuste`, promedio vigente, sin cambiar el promedio); sin existencia, 422 `com.recepcion.correccion_sin_existencia` con `disponible`.
- La lista y el detalle de recepciones mandan `correcciones` y `devoluciones`. El importe de cada línea y el total de la compra deben caber en `DECIMAL(14,2)` (422 `core.datos_invalidos`). La bitácora `com_compra` / `actualizar` incluye `fechaDocumento` y `observaciones`.
- `POST|GET /devoluciones`, `GET /devoluciones/{id}` (`com.devolucion.registrar`): una sola llamada `RegistrarSalidas` (`salida_devolucion_proveedor`, al promedio vigente); `importeAFavor` = cantidad × costo de la recepción (informativo). Tope por línea y origen: recibido − corregido − devuelto (`BR-COM-003`, con `lineas` al nivel del error); sin existencia 422 `com.devolucion.sin_existencia` (nunca ofrece autorización de negativo). Lo dañado solo se devuelve si entró a un almacén (`danadosDestino = noVendible`).
- `GET /costos-historial` (`cat.costo.consultar`, comprobado en el caso de uso: 403 sin él): lo más reciente primero; una corrección marca `corregido`, nunca borra.
- `GET /sugerencia-compra?almacenId&categoriaId` (`com.compra.registrar`, solo lectura, FR-COM-009): `IResurtido` de INV menos lo pendiente de compras `registrada` o `parcial`, por almacén de la compra (nulo: el único vendible; si no es uno, `pendienteSinAlmacen`, sin descontar). `Compras.Aplicacion/Sugerencia.cs`. Pagina en memoria sobre la lista completa de INV.
- Escribir un costo exige `cat.costo.consultar`; sin él ningún costo sale (el campo se omite, no va en `null`).

- `requisiciones` (IT-395, SPEC-COM-002 §5.1, `Requisiciones.cs`, `RutasDeRequisiciones.cs`): `POST` y `PUT /{id}` (versión; campo ausente no cambia; reemplaza líneas) y `POST /{id}/cancelar` con `com.requisicion.registrar`; `POST /{id}/rechazar` con `com.compra.registrar` (el comprador); `GET` y `GET /{id}` con cualquiera de los dos (`ConSesion` y lo comprueba el caso de uso; sin `LecturaHistorica`). Sin costos en ninguna respuesta. `motivoId` de tipo `cancelacionRequisicion` o `rechazoRequisicion` (ninguno se siembra, DN-07); se guarda su descripción en `motivo`. Estado derivado: `registrada`, `enAtencion`, `atendida` por lo que atienden las órdenes (C3), o `cancelada`/`rechazada` por acción. Cambiar, cancelar y rechazar solo en `registrada` (422 `com.requisicion.estado_no_valido` con `estado`); 422 `com.requisicion.sin_lineas`; 409 `com.requisicion.ya_registrada`. Folio: serie `com.requisicion` (letra `Q` en CORE).
- `cotizaciones-proveedor` (IT-400, SPEC-COM-002 §5.2, `Cotizaciones.cs`, `RutasDeCotizaciones.cs`): `POST` (alta), `GET`, `GET /{id}`, `GET /comparacion?requisicionId|conceptoId` y `POST /{id}/descartar` (`{version}`), todas con `com.compra.registrar`; `cat.costo.consultar` lo comprueba el caso de uso (403 en alta, lecturas y comparación); descartar solo pide el primero y no devuelve costos sin el segundo. Sin folio ni serie (se identifica por `cotizacionId`). No se edita. `moneda` siempre `MXN`. Comparación: `{ renglones, vencidas }`, un renglón por línea de cotización no descartada y vigente (`vigenteHasta` anterior a hoy local de la sucursal, por `IZonaDeLaSucursal`, es vencida y va aparte sin marcas), con `menorCosto` y `menorPlazo` (empates: todos; plazo nulo nunca); solo marca. Línea de requisición citada: debe ser de la `requisicionId` indicada y del mismo concepto. Errores: 409/`com.cotizacion_proveedor.ya_registrada` (con `id`), 422 `com.cotizacion_proveedor.estado_no_valido` (ya descartada, con `estado`). Eventos `com.cotizacion_proveedor.registrada` y `.descartada` (este último no está en la SPEC: regla dura 11). Tablas `com_cotizacion_proveedor` y `_linea` (com/0004; `requisicion_linea_id` sin llave foránea porque cambiar una requisición reemplaza sus líneas). Ninguna de estas 5 rutas es lectura histórica (DEC-212): con COM apagado se niegan.
- `ordenes` (IT-404, SPEC-COM-002 §5.3, `Ordenes.cs`, `RutasDeOrdenes.cs`, `ReglasDeOrden.cs`; com/0005: `com_orden`, `com_orden_linea`, `com_compra.orden_id`): `GET`, `GET /{id}`, `POST` (alta en `borrador`), `PUT /{id}` (campo ausente no cambia; reemplaza líneas; una `autorizada` que cambia vuelve a `borrador` y pierde la autorización, RP-COM-02), `POST /{id}/confirmar|enviar|cancelar|cerrar`, todas con `com.compra.registrar`; alta, cambio y confirmar piden además `cat.costo.consultar` (403 antes de leer el cuerpo: el 428 lleva el importe); las lecturas omiten costos sin él. Con COM apagado se niegan las 8. Folio: serie `com.orden` (letra `P` en CORE; la crea `primera-configuracion`, no se crea sola). **Confirmar:** importe total (sin impuestos) contra el límite del usuario en `com.compra.autorizar` (`<=`; sin el permiso, 0; permiso sin tope, nunca pide): cabe -> `autorizada` con el propio usuario como autorizador (`autorizacion.id` nulo); si no, 428 (`accion com.compra.autorizar`, `documentoTipo com.orden`, `documentoId` = id derivado de la huella de orden, versión, proveedor, líneas e importe, `unidad importe`, `motivoRequerido false`); se reenvía con `autorizacionId` (un solo uso, para esa huella; quien pide no se autoriza, BR-CORE-011). Semilla de `com.compra.autorizar`: Administrador sin tope y Gerente con límite 0; el límite de cada rol es dato del negocio (DN-02), no se inventa. **Enviar:** orden `autorizada` -> `enviada`, crea en la misma transacción la compra `registrada` (`orden_id`, `documento_proveedor` NULL, mismas líneas y costos, ids de línea nuevos, folio `com.compra`) y publica `com.orden.enviada` y `com.compra.registrada`; repetir da 422 `com.orden.estado_no_valido` con `compraId`. La orden no mueve inventario: la recepción es la de E1 contra esa compra. La compra de una orden no se cambia, cancela ni cierra por las rutas de compras (422 `com.compra.de_orden`). **Cancelar** (`motivoId` tipo `cancelacionOrden`): `borrador`, `autorizada` o `enviada` sin recepciones (cancela también su compra; con recepciones 422 `com.orden.con_recepciones`). **Cerrar** (`motivoId` tipo `cierreOrden`, tipo nuevo no listado en la SPEC): `enviada` con su compra `parcial`; cierra también la compra. `estadoRecepcion` (`sinRecibir|parcial|recibida`) se deriva de la compra; `recibida` y `pendiente` por línea, de las recepciones (la línea de la compra tiene el mismo número de orden que la de la orden). Eventos `com.orden.registrada|actualizada|autorizada|enviada|cancelada|cerrada`. Errores: `com.orden.sin_lineas|ya_registrada|estado_no_valido|con_recepciones|linea_no_valida`, `com.compra.de_orden`. Orden de bloqueos: la orden, luego su compra (nadie bloquea al revés).
- Una requisición se atiende por las órdenes (IT-404): `LoAtendidoAsync` suma las cantidades de `com_orden_linea` que citan su línea, de órdenes no `cancelada` (un borrador cuenta); el filtro `estado=registrada|enAtencion|atendida` y `pendientes` se calculan en SQL con el mismo criterio. Atender de más no se impide.

- Con COM apagado (DEC-212, IT-271) responden las 9 lecturas marcadas `.LecturaHistorica()` (productos por proveedor, compras, recepciones, devoluciones e historial de costos, lista y detalle) con su permiso de siempre; la sugerencia y las escrituras, 403 `core.modulo.deshabilitado`. El detalle de compra sigue mandando `danadosDestino`.

## Permisos (`DeclaracionCompras.cs`; depende de `ter` e `inv`)
| Permiso | Rutas | Roles semilla |
|---|---|---|
| `com.compra.registrar` | productos por proveedor; crear, cambiar, cancelar y cerrar compras | Administrador de empresa, Gerente de sucursal, Comprador |
| `com.recepcion.registrar` | recibir, consultar recepciones y corregir | los anteriores y Almacenista |
| `com.recepcion.autorizar` | autorización para recibir de más y corregir | Administrador de empresa, Gerente de sucursal |
| `com.devolucion.registrar` | devoluciones a proveedor | Administrador de empresa, Gerente de sucursal, Comprador |
| `com.requisicion.registrar` | requisiciones (alta, cambio, cancelar, consulta) | Administrador de empresa; los demás los fija S0 con DN-25 |
| `com.compra.autorizar` (con límite) | confirmar una orden hasta su límite; autorizar la de otra persona | Administrador de empresa (sin tope), Gerente de sucursal (límite 0) |

`GET /compras`, `GET /compras/{id}` y `GET /costos-historial` solo declaran sesión; el permiso lo comprueba el caso de uso.

## Eventos (`EventosDeCompras`; en la misma transacción del cambio)
`com.compra.registrada|actualizada|cancelada|cerrada`, `com.recepcion.registrada|corregida`, `com.devolucion.registrada`, `com.requisicion.registrada|actualizada|cancelada|rechazada`. Los productos por proveedor no publican evento.

## Movimientos de INV (`OrigenesDeCompras`, `TiposDeMovimientoCompra`)
`origen.tipo`: `com.recepcion_linea`, `com.recepcion_linea_danada`, `com.recepcion_correccion`, `com.recepcion_correccion_danada`, `com.devolucion_linea`. Tipos: `entrada_compra`, `salida_devolucion_proveedor`, `salida_ajuste`.
Tipos de motivo que declara COM: `devolucionProveedor`, `correccionRecepcion`, `cancelacionRequisicion`, `rechazoRequisicion`.

## Contratos
Usa: `IMovimientosPorDocumento`, `IExistencias`, `IResurtido` e `IAlmacenes` (INV, opcionales: sin INV, 422 `com.inventarios.modulo_no_disponible`), `ITerceros`, `IConceptos`, `IFolios`, `IAutorizaciones`, `IParametros`, `IUsuarios`, `IPermisos`, `IMotivos`. No ofrece ninguno.
`IAlmacenes` (nuevo, `Inventarios.Contratos/Almacenes.cs`): `ObtenerAsync(id)` → existe / activo / vendible (de la sucursal de la sesión) y `UnicoVendibleAsync()`. Sin almacén en la recepción ni en la compra, se usa el único vendible activo; si no es uno solo, 422 `com.almacen.no_definido`. Con `com.danados_destino = noVendible`, el destino de lo dañado es el de la línea, el de `com.almacen_danados` o el único almacén no vendible activo (`UnicoNoVendibleAsync`); sin ninguno, 422 `com.almacen.no_definido`. Debe ser un almacén activo no vendible (`com.almacen.no_valido`).

## Migraciones y tablas (`database/migrations/com`)
`0001_productos_compras_recepciones_devoluciones` (todas las tablas), `0002_parametros_de_referencia` y `0003_requisicion` (`com_requisicion`, `com_requisicion_linea`; sin costos; el estado no se guarda, solo `estado_accion`), `0004_cotizacion_proveedor` y `0005_orden_de_compra` (`com_orden`, `com_orden_linea`; `com_compra.orden_id` y `documento_proveedor` nulo solo con orden) (`com.almacen_danados` se elige por nombre entre almacenes no vendibles).
`com_producto_proveedor`, `com_compra`, `com_compra_linea`, `com_recepcion`, `com_recepcion_linea`, `com_devolucion`, `com_devolucion_linea`, `com_costo_historial`. `huella` (SHA-256 del contenido) en compra, recepción y devolución. Una corrección guarda la diferencia en negativo y `corrige_a_id`. Sin llaves foráneas a `inv_` (las prohíbe modelo-logico §8).
Parámetros sin valor del negocio: `com.tolerancia_recepcion` (0), `com.danados_destino` (`soloDiferencia`), `com.almacen_danados`.

## Orden de bloqueos
Corregir y devolver: la compra de la recepción (se lee sin bloqueo solo qué compra es; no cambia nunca), `FOR UPDATE`, y con ella bloqueada se leen lo corregido y lo devuelto, la autorización y INV (`Compensar` o `RegistrarSalidas`, por concepto en orden). Compra (`FOR UPDATE`), INV (costo y saldo por id, dentro de `RegistrarEntradas`), folio, inserciones. Lo recibido acumulado, el exceso y el estado se calculan con la compra bloqueada. Crear una compra: existencia por id, folio de compra, inserción, INV, folio de recepción. Toda operación va dentro de `Reintento` (repite ENTERA ante 1213 o 1205; nunca SAVEPOINT).

## Idempotencia
Mismo identificador y mismo contenido (huella) devuelve lo guardado; con otro contenido, 409 `com.*.ya_registrada` con `id`. La respuesta guardada por clave la maneja CORE. Recibir de más: una autorización por recepción (`autorizacionId` en la raíz), ligada al `recepcionId` y a la huella de las líneas excedidas; la consume COM.
Con `com.danados_destino = noVendible` (C-02, DEC-213) el exceso también cuenta lo dañado: `ReglasDeCompra.ExcesoConDanadosEnInventario` (buenas más dañadas contra lo pendiente; dañadas acumuladas contra lo comprado). Con `soloDiferencia` no hay tope de dañadas.
La huella de la autorización incluye el almacén de destino ya resuelto (`almacenId.Value`, DEC-217) y, con dañados a no vendible, el almacén de dañados. El título de la solicitud es «Recibir de más por mercancía dañada» si las buenas solas no pasan de lo pendiente; si no, «Recibir más de lo comprado» (IT-279).
`ultimoCosto` de productos por proveedor es el de la sucursal de la sesión (C-04): toda consulta con `Seleccion` necesita `@suc`. Salta las líneas sin cantidad recibida vigente (H-19, DEC-224); `corregido` solo no basta, porque también marca las correcciones parciales.

## Almacén, líneas y bitácora de la compra (IT-241)
- `almacenId` de la compra: al crear, y al cambiarlo, debe ser un almacén activo de la sucursal (`IAlmacenes`): 422 `com.almacen.no_valido`. Uno ya guardado que se desactivó después no impide editar lo demás; sin INV no se comprueba.
- `PUT` que cambia el proveedor sin `lineas`: se revalida el `productoProveedorId` de las conservadas (422 `core.datos_invalidos`, `lineas.productoProveedorId`).
- Identificador de línea ya usado (compra, recepción o devolución): 422 `core.datos_invalidos` en `lineas[i].…LineaId`; se revierte todo.
- Bitácora `com_compra` / `actualizar`: `importeTotalDeCompra` y `lineasCambiadas` (con `costoUnitarioDeCompra` e `importeDeCompra`). CORE oculta por nombre de campo en todas las entidades: un costo nuevo en la bitácora usa `CamposDeCostoEnBitacora`.

## Trampas
- `.ya_registrada` ya es 409 en `RespuestasApi`.
- La unidad sale de `IConceptos.ObtenerVariosAsync` (`UnidadClave` y `UnidadNombre`, una consulta por lote). El promedio de cada fila del historial y de cada línea de recepción es `ResultadoMovimiento.CostoPromedioResultante` de su entrada (INV lo guarda por movimiento; la repetición idempotente devuelve el mismo). Dos líneas del mismo producto: cada una su promedio.
- El tipo de movimiento de la compensación de una corrección (`salida_ajuste`) lo eligió COM: SPEC-INV-001 deja el tipo al llamador y no fija cuál.
- La ruta del historial no declara `cat.costo.consultar` (el arranque exige que el módulo declare los permisos de sus rutas): lo comprueba el caso de uso.
- Un `RecepcionDto.version` es la de la compra (cambia con cada recepción o corrección).
- Las carreras de las pruebas retienen el bloqueo de la compra con otra conexión.

## Pruebas
- `Pruebas/Integracion/Compras`: `OrdenesPruebas` (serie `com.orden` con prefijo `OR-`; usuarios con límite propio), `RequisicionesPruebas` (la serie `com.requisicion` va con prefijo propio `RQ-`: el ayudante `SerieAsync` derivaría `RE-`, el de recepción), `ComprasPruebas`, `CorreccionesYDevolucionesPruebas`, `SugerenciaDeCompraPruebas`, `DanadosYUltimoCostoPruebas`, `GerenteAutorizaRecepcionPruebas`, `DevolucionConNegativoPermitidoPruebas` (la salida va con `PermiteNegativo: false`), `ComprasVolumenPruebas` (escenario en `EscenarioCompras.cs`).
- `Pruebas/Unitarias/Modulos/IntegracionesOpcionalesPruebas.cs`: COM sin INV.

## Pantallas
Sugerencia de compra (`sugerencia.ts`, `/compras/sugerencia`): su servicio y su tipo viven en ese archivo, no en `nucleo` (fuera de la reserva de IT-146). El filtro y el nombre de almacén piden `inv.existencia.consultar`.
`src/frontend/aplicacion/src/app/compras` y `src/frontend/bibliotecas/nucleo/compras`.

## Pendientes (fuera de E1 o no declarado)
- FR-COM-005 a 008, 011 y 013 son V1 y FR-COM-012 es V2, sin especificación en la matriz de trazabilidad.
- `com.compra.autorizar` se declara en IT-404 (con límite, `AdmiteLimite`).
- Sin FIN para cuentas por pagar: en E1 la compra no genera adeudo (`IntegracionesOpcionalesDeCompras`).

## Verificacion de datos (IT-137)

`Compras.Aplicacion/VerificacionDeDatos.cs` es lo que revisa `verificar-datos`: solo lee tablas propias y cada comprobacion cita su regla en el codigo.
