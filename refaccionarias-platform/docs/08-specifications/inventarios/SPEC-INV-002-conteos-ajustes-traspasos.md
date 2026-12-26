# SPEC-INV-002 — Conteos, ajustes, traspasos y resurtido

| | |
|---|---|
| Módulo | INV |
| Entrega | E1 (traspaso entre sucursales en V1) |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-127) |
| Depende de | SPEC-INV-001, SPEC-CORE-002 |
| Decisiones | ADR-006 |

## 1. Objetivo

Mantener el inventario del sistema igual al físico y mover mercancía con control.

## 2. Alcance

Incluye: Conteo físico ciego; ajustes y mermas con autorización; traspasos entre almacenes de la sucursal; mínimos, máximos y punto de reorden; alerta y sugerencia de resurtido; productos sin movimiento.

No incluye: Traspasos entre sucursales y existencia en red (V1); pronóstico por demanda (futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-INV-008 a 010, 013, 015; FR-COM-009 |
| Reglas | BR-INV-001, 005, 007 |
| Historias | US-INV-007 a 010 |
| Casos de uso | UC-INV-04, 05 |
| Criterios de aceptación | AC-INV-01, 07, 08, 10; CP-INV-53, 69 a 76 |

## 4. Entidades y modelo de datos

`inv_conteo`, `inv_conteo_linea`, `inv_ajuste`, `inv_ajuste_linea`, `inv_traspaso`, `inv_traspaso_linea`, `inv_producto_almacen`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Conteos | `POST /inv/conteos`; `POST /{id}/capturar`, `/cerrar`, `/autorizar`; `GET` | `inv.conteo.ejecutar`, `inv.ajuste.autorizar` |
| Ajustes y mermas | `POST /inv/ajustes`; `POST /{id}/autorizar`; `GET` | `inv.ajuste.solicitar`, `inv.ajuste.autorizar` |
| Traspasos | `POST /inv/traspasos`; `POST /{id}/autorizar`, `/enviar`, `/recibir`, `/cerrar`; `GET` | `inv.traspaso.solicitar`, `.autorizar`, `.recibir` |
| Mínimos y máximos | `GET`, `PUT /inv/productos-almacen` | `inv.movimiento.registrar` |
| Resurtido y rotación | `GET /inv/resurtido`; `GET /inv/sin-movimiento?dias=` | `inv.existencia.consultar` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. El diccionario de datos no detalla las tablas de conteo, ajuste ni traspaso (solo el estado del traspaso); sus objetos se proponen aquí a partir de FR-INV-008 a 010, 013 y 015 y se confirman al escribir el modelo físico. Las dudas están numeradas al final (T = técnica, N = de negocio). Este contrato usa el de SPEC-INV-001 §5.1: sus convenciones, su 405 sobre movimientos y el contrato en proceso.

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200.
- **`PUT`:** exige `version`. Las acciones (`/capturar`, `/cerrar`, `/autorizar`, `/rechazar`, `/enviar`, `/recibir`) también envían `version`. Versión vieja: 409 `core.version_obsoleta`. Una acción que no corresponde al estado: 409 `inv.<recurso>.transicion_invalida`.
- **Idempotencia (regla dura 11):** toda escritura que crea o cambia un documento acepta `Idempotency-Key` (1 a 64 caracteres), con las reglas de SPEC-CORE-002 §5.1: misma clave y mismo cuerpo, la respuesta guardada; otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. Aplica a las acciones. Un 428 no se guarda bajo la clave; el reenvío lleva `autorizacionId`. Los movimientos que generen siguen BR-INV-009 (una línea de origen, un movimiento por tipo).
- **Fechas y cantidades:** como en SPEC-INV-001 §5.1. Los enumerados viajan en camelCase.
- **Aislamiento (regla dura 4):** todo es de la empresa y la sucursal de la sesión; ninguna ruta ni cuerpo acepta `empresaId` ni `sucursalId`. Excepción: los campos `sucursalDestinoId` y `sucursalOrigenId` de los traspasos entre sucursales nombran el otro extremo del documento, no el alcance; la sucursal propia sale siempre de la sesión y el otro extremo se valida contra las sucursales activas de la misma empresa (422 `inv.traspaso.sucursal_no_valida`). Un almacén, concepto o documento de otra sucursal responde 404 `core.no_existe`. El traspaso entre sucursales no existe en E1 (V1): un almacén de otra sucursal es 404.
- **Folios:** los asigna `IFolios` dentro de la transacción de cada documento. Series propuestas: `inv.conteo`, `inv.ajuste`, `inv.traspaso` (duda T8). No hay ruta para pedir un folio.
- **Bitácora (BR-CORE-003):** quedan con usuario, valores y `autorizacionId`: apertura, captura, cierre, autorización y cancelación del conteo; solicitud, autorización y rechazo del ajuste; cada paso del traspaso; cambios de mínimos y máximos.
- **Eventos (misma transacción):** cada documento publica el suyo: `inv.conteo.cerrado`, `inv.conteo.autorizado`, `inv.ajuste.autorizado`, `inv.traspaso.enviado`, `inv.traspaso.recibido` y `inv.traspaso.cerrado`, además de `inv.movimiento.registrado` por cada movimiento que generen. Los nombres de estos eventos son propuesta (duda T9); `inv.saldo.bajo_minimo` ya está en SPEC-INV-001 §12.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`.
- **Sin borrado:** no existe `DELETE` de conteo, ajuste ni traspaso: responde 405. Un conteo abandonado se cancela; un ajuste o traspaso no autorizado se rechaza. Nada edita ni borra un movimiento (BR-INV-001); toda diferencia se aplica con un movimiento nuevo.
- **Núcleo sin giro e INV sin COM (reglas duras 2 y 3):** nada de este contrato es automotriz. INV no consulta a compras: el resurtido solo ofrece su lista (§ Resurtido) y COM la consume.
- **Costo:** como en SPEC-INV-001 §5.1: `costoUnitario`, `valor` y todo importe solo con `cat.costo.consultar`; sin él, el campo se omite.
- **428 por límite de autorización (§9, BR-CORE-004):** cuando quien autoriza un ajuste o las diferencias de un conteo supera su límite por rol, responde 428 `requiere-autorizacion` con `accion: "inv.ajuste.autorizar"`, `unidad: "cantidad"` o `"importe"` y `valorSolicitado` (la mayor diferencia por línea o el total, según se defina, duda N1). Un autorizador con límite suficiente la aprueba en la misma terminal (`POST /core/autorizaciones/{id}/aprobar` con `credenciales`) y la acción se reenvía con `autorizacionId`. Los límites reales son valor del negocio pendiente (duda N1). Si el autorizador es quien solicitó o quien contó: 422 como abajo, no 428. Autoautorización: sigue el parámetro de CORE (SPEC-CORE-002 §5.1).

**Conteos** (abrir, capturar, cerrar, cancelar: `inv.conteo.ejecutar`; autorizar: `inv.ajuste.autorizar`; leer: cualquiera de los dos)
- **Objeto:** `{ id, folio, almacenId, tipo: "completo"|"ciclico", alcance: { ubicacionId, conceptoIds }, estado: "abierto"|"cerrado"|"autorizado"|"cancelado", abiertoPor, abiertoEn, cerradoPor, cerradoEn, autorizadoPor, autorizadoEn, ajusteId, lineas?, version }`. El estado `cancelado` y la ruta `/cancelar` salen de §8 («se cancela sin efecto»); no están en §5 (duda T1).
- **Línea:** `{ id, conceptoId, codigo, nombre, ubicacionId, cantidadContada, noContado, existenciaFoto, movimientosDurante, diferencia, contadoPor: [usuarioId] }`. Mientras el conteo está `abierto`, **`existenciaFoto`, `movimientosDurante` y `diferencia` se omiten para todos** (conteo ciego, FR-INV-009); aparecen desde `cerrado`.
- **`POST /inv/conteos`** responde 201 con `Location`, folio y el conteo:
  - Cuerpo: `{ almacenId, tipo, ubicacionId?, conceptoIds? }`. `completo` toma todos los conceptos con saldo en el almacén (o en la ubicación, si viene); `ciclico` exige `conceptoIds` o `ubicacionId`.
  - **Efecto:** toma la foto de la existencia por concepto (§6.1) en el momento de abrir.
  - Errores: 404 `core.no_existe` (almacén); 422 `inv.conteo.alcance_vacio` (no alcanza ningún concepto); 422 `inv.conteo.producto_en_otro_conteo` (un concepto está en otro conteo abierto del mismo almacén; `detalle` trae el `id` del conteo); 422 `BR-CAT-005`.
- **`GET /inv/conteos?almacenId&estado&desde&hasta&pagina&tamano`** y **`GET /inv/conteos/{id}?pagina&tamano`** (las líneas se paginan).
- **`POST /inv/conteos/{id}/capturar`:** `{ lineas: [ { conceptoId, cantidad, ubicacionId? } ], version }`; 200 con el conteo.
  - Una captura nueva de un mismo concepto **reemplaza** la anterior y deja la anterior en bitácora (duda T3).
  - Cada captura fija el **corte** de las líneas que incluye: en la misma transacción, `movimientosDurante` queda como la suma con signo de los movimientos del concepto en el almacén registrados desde la apertura y confirmados antes de esa captura. Una recaptura mueve el corte. Las líneas que no van en la petición conservan el suyo. El corte es el momento en que el servidor guarda la captura, no el que declare la terminal. Mientras el conteo está `abierto`, el valor se sigue omitiendo (conteo ciego).
  - Un concepto que no está en la foto (se encontró algo no esperado) se agrega en su primera captura. Su `existenciaFoto` es la existencia que el sistema tenía de ese concepto en el almacén **al abrir el conteo** (la existencia al capturar menos la suma con signo de sus movimientos desde la apertura); es cero si no tenía. Desde ahí se trata como cualquier otra línea.
  - Errores: 409 `inv.conteo.transicion_invalida` (no está `abierto`); 422 `core.datos_invalidos` (cantidad negativa; se permite cero); 422 `BR-CAT-005`.
- **`POST /inv/conteos/{id}/cerrar`:** `{ version }`; 200. Calcula por línea `diferencia = cantidadContada − (existenciaFoto + movimientosDurante)`, donde `movimientosDurante` es la suma con signo de los movimientos del concepto en el almacén **entre la apertura y la captura vigente de esa línea** (§6.1, §8). Los movimientos posteriores a la captura no entran en la diferencia. Una línea sin captura queda `noContado: true`, sin `movimientosDurante` y **sin diferencia** (duda N2). Si alguna línea capturada no tiene corte (capturada antes de este cambio), responde 422 `inv.conteo.recaptura_requerida` con `lineas: [ { lineaId, conceptoId, codigo } ]` y no cierra: se vuelven a capturar esas líneas o se cancela el conteo.
  - Errores: 409 `inv.conteo.transicion_invalida`; 422 `inv.conteo.sin_capturas`; 422 `inv.conteo.recaptura_requerida`.
- **`POST /inv/conteos/{id}/autorizar`:** `{ lineaIds?, motivo?, autorizacionId?, version }`. Sin `lineaIds`, autoriza todas las líneas con diferencia distinta de cero; con ellos, solo esas, y las demás se descartan sin ajuste.
  - **Efecto (BR-INV-005, AC-INV-07):** genera **un ajuste** con folio y referencia al conteo (`ajusteId`), con una línea por diferencia, y por cada línea un movimiento `ajuste_conteo` (origen `inv.ajuste_linea`). El conteo pasa a `autorizado`.
  - Responde 200 con el conteo y `ajuste: { id, folio }`.
  - Errores: 422 `inv.conteo.autorizacion_del_contador` (quien autoriza capturó alguna línea del conteo, §7); 409 `inv.conteo.transicion_invalida` (no está `cerrado`); 428 `requiere-autorizacion` (límite del autorizador); 422 `core.autorizacion.no_valida`.
- **`POST /inv/conteos/{id}/cancelar`:** `{ motivo, version }`; 200 con el conteo `cancelado`; no genera movimientos. Errores: 422 `inv.conteo.motivo_requerido`; 409 `inv.conteo.transicion_invalida` (ya `autorizado` o `cancelado`).

**Ajustes y mermas** (`inv.ajuste.solicitar` para crear y leer los propios; `inv.ajuste.autorizar` para autorizar, rechazar y leer todos)
- **Objeto:** `{ id, folio, clase: "ajuste"|"merma", almacenId, motivoId, observaciones, estado: "solicitado"|"autorizado"|"rechazado", conteoId, traspasoId, solicitadoPor, solicitadoEn, autorizadoPor, autorizadoEn, autoautorizada, lineas: [ { id, conceptoId, codigo, sentido: 1|-1, cantidad, costoUnitario?, movimientoId } ], version }`. `conteoId` y `traspasoId` existen cuando el ajuste nació de uno (el ajuste de AC-INV-07; la diferencia de un traspaso, §8).
- **`POST /inv/ajustes`** responde 201 con folio, en `solicitado` (los ajustes de un conteo o un traspaso no se crean por aquí):
  - Cuerpo: `{ clase, almacenId, motivoId, observaciones?, lineas: [ { conceptoId, sentido, cantidad, costoUnitario? } ] }`.
  - `motivoId` es del catálogo `motivos` de CORE; sus valores son pendientes del negocio (duda N3). Una merma solo admite `sentido: -1`.
  - `costoUnitario` solo aplica a entradas; por omisión, el costo promedio vigente (duda T5).
  - Errores: 422 `BR-INV-003` (motivo faltante o fuera del catálogo); 422 `BR-CAT-005`; 422 `core.datos_invalidos`; 422 `inv.ajuste.sin_lineas`; 404 `core.no_existe` (almacén).
- **`GET /inv/ajustes?estado&clase&almacenId&conceptoId&desde&hasta&pagina&tamano`**, **`GET /inv/ajustes/{id}`.**
- **`POST /inv/ajustes/{id}/autorizar`:** `{ motivo?, autorizacionId?, version }`; 200 con el ajuste `autorizado`. **Efecto:** un movimiento por línea, con origen en la línea del ajuste, en la misma transacción. El tipo de movimiento de un ajuste positivo y de uno negativo que no es merma es duda T2 (SPEC-INV-001 §5.1).
  - Errores: 409 `inv.ajuste.transicion_invalida`; 428 `requiere-autorizacion` (límite por cantidad o valor, §9); 422 `inv.ajuste.autoautorizacion_no_permitida` (el solicitante autoriza y el parámetro no lo permite); 422 `BR-INV-006` (una salida deja la existencia bajo cero y el negativo no está autorizado; los ajustes no usan la excepción de negativo, duda T4).
- **`POST /inv/ajustes/{id}/rechazar`:** `{ motivo, version }`; 200, sin movimientos. La ruta no está en §5 (duda T1).

**Traspasos entre almacenes de la sucursal** (`inv.traspaso.solicitar`, `.autorizar`, `.recibir`; leer: cualquiera de los tres)
- **Objeto:** `{ id, folio, almacenOrigenId, almacenDestinoId, estado: "solicitado"|"autorizado"|"rechazado"|"enviado"|"recibidoParcial"|"recibido"|"cerrado", motivo, solicitadoPor, autorizadoPor, enviadoPor, enviadoEn, cerradoEn, ajusteId, lineas: [ { id, conceptoId, codigo, nombre, cantidadSolicitada, cantidadEnviada, cantidadRecibida, cantidadDanada, diferencia } ], version }`. Estados de `procesos-inventario.md` §4.
- **`POST /inv/traspasos`** responde 201 con folio, en `solicitado`: `{ almacenOrigenId, almacenDestinoId, motivo?, lineas: [ { conceptoId, cantidad } ] }`. Errores: 422 `inv.traspaso.origen_igual_destino`; 422 `BR-CAT-005`; 404 `core.no_existe` (almacén de otra sucursal, o inactivo); 422 `inv.traspaso.sin_lineas`; 422 `inv.traspaso.concepto_repetido`.
- **`GET /inv/traspasos?estado&almacenOrigenId&almacenDestinoId&desde&hasta&destino&pagina&tamano`** (`destino`: `almacen` o `sucursal`, 2026-12-23), **`GET /inv/traspasos/{id}`.**
- **`POST /inv/traspasos/{id}/autorizar`** (200, estado `autorizado`) y **`/rechazar`** (`{ motivo, version }`; estado `rechazado`; la ruta no está en §5, duda T1). Autorizar no mueve inventario ni reserva (duda T6). 409 `inv.traspaso.transicion_invalida`.
- **`POST /inv/traspasos/{id}/enviar`:** `{ lineas?: [ { lineaId, cantidad } ], version }`; sin `lineas`, envía lo solicitado. 200 con el traspaso `enviado`.
  - **Efecto:** por cada línea, una `salida_traspaso` en el origen (origen del movimiento `inv.traspaso_linea`) y suma a `en_transito` del destino, en una sola transacción.
  - Errores: 422 `inv.traspaso.cantidad_mayor_disponible` (§7; `detalle` trae el disponible; el traspaso no usa la excepción de negativo); 422 `inv.traspaso.cantidad_mayor_solicitada`; 409 `inv.traspaso.transicion_invalida` (no está `autorizado`).
- **`POST /inv/traspasos/{id}/recibir`:** `{ lineas: [ { lineaId, cantidadRecibida, cantidadDanada? } ], version }`; 200 con `recibidoParcial` o `recibido`. Se puede recibir varias veces.
  - **Efecto:** por cada línea, una `entrada_traspaso` en el destino por la cantidad recibida en buen estado, al costo con que salió del origen (duda T7), y resta de `en_transito`. Lo dañado se registra en `cantidadDanada` y queda como diferencia.
  - Errores: 422 `inv.traspaso.recibido_mayor_enviado` (§7: el acumulado de recibido más dañado no puede exceder lo enviado); 409 `inv.traspaso.transicion_invalida` (no está `enviado` ni `recibidoParcial`).
- **`POST /inv/traspasos/{id}/cerrar`:** `{ motivo?, version }`; 200 con el traspaso `cerrado`. Con todo recibido, cierra sin más. Con diferencia (faltante o daño), `motivo` es obligatorio, la diferencia queda en la línea y se crea un **ajuste `solicitado`** (`ajusteId`) que autoriza `inv.ajuste.autorizar`; el destino ya no espera ese tránsito. Qué movimiento genera ese ajuste es la duda T7.
  - Errores: 422 `inv.traspaso.motivo_requerido`; 409 `inv.traspaso.transicion_invalida` (no está `recibido` ni `recibidoParcial`).
- **Disponibilidad (BR-INV-007):** lo que está en tránsito no cuenta en `disponible` del destino hasta su recepción; `GET /inv/saldos` lo muestra aparte en `enTransito`.

**Mínimos y máximos** (`inv.movimiento.registrar`, §5; duda T10)
- **Objeto:** `{ conceptoId, almacenId, minimo, maximo, puntoReorden, ubicacionId, version }`. Un concepto sin registro devuelve los valores en `null`; los umbrales reales son valor del negocio y no se siembran.
- **`GET /inv/productos-almacen?conceptoId&almacenId&q&pagina&tamano`.**
- **`PUT /inv/productos-almacen`:** `{ conceptoId, almacenId, minimo?, maximo?, puntoReorden?, ubicacionId?, version? }`. Crea si no existe (sin `version`) y actualiza si existe (con `version`). No hay `DELETE`: se pone `null`.
  - Errores: 422 `inv.producto_almacen.rango_invalido` (se exige `minimo ≤ puntoReorden ≤ maximo` cuando vienen; propuesta, duda T10); 422 `core.datos_invalidos` (negativos); 422 `BR-CAT-005`; 409 `core.version_obsoleta`.

**Resurtido y rotación** (`inv.existencia.consultar`)
- **`GET /inv/resurtido?almacenId&categoriaId&pagina&tamano`:** conceptos con `disponible ≤ puntoReorden` y con `puntoReorden` definido.
  - **Elemento:** `{ conceptoId, codigo, nombre, almacenId, existencia, disponible, enTransito, minimo, maximo, puntoReorden, cantidadSugerida }`.
  - `cantidadSugerida = máximo − disponible − enTransito`, nunca menor que cero (§6.4). Sin `maximo`, `cantidadSugerida` es `null` y el elemento lleva `sinMaximo: true`.
  - **INV no consulta a compras:** la lista no descuenta lo pendiente de recibir; COM la toma y lo descuenta (FR-COM-009). El costo sugerido no se calcula aquí.
- **`GET /inv/sin-movimiento?dias&almacenId&categoriaId&pagina&tamano`:** `dias` es obligatorio y mayor que cero; su valor habitual lo decide el negocio (duda N5). Elemento: `{ conceptoId, codigo, nombre, almacenId, existencia, ultimoMovimientoEn, diasSinMovimiento, costoPromedio, valor }`. Solo conceptos con existencia mayor que cero. La «baja rotación» de FR-INV-015 no se define aquí (duda N6).
- **Contrato para COM (en proceso):** `Inventarios.Contratos.IResurtido.Sugerir(almacenId?, categoriaId?)` devuelve la misma lista sin paginar, para que COM la combine con lo pendiente de recibir. Es de solo lectura.

**Contrato en proceso que SPEC-INV-002 usa y ofrece**
- **Usa** el de SPEC-INV-001 §5.1 (registrar entradas y salidas, compensar) y `Core.Contratos.IAutorizaciones` e `IFolios`. Los conteos, ajustes y traspasos son de INV: ningún otro módulo los crea. VEN, COM y TAL no llaman a estas operaciones.
- **Ofrece** `IResurtido.Sugerir` (arriba). `inv.saldo.bajo_minimo` lo publica INV al cruzar el mínimo; COM y CRM lo consumen por evento, no por consulta.

**Permisos de INV** (los declara el módulo): `inv.conteo.ejecutar`, `inv.ajuste.solicitar`, `inv.ajuste.autorizar`, `inv.traspaso.solicitar`, `inv.traspaso.autorizar`, `inv.traspaso.recibir` (de `permisos.md`). El límite de autorización por rol es un campo del rol que declara CORE; su valor es pendiente (N1). Todos con alcance de sucursal.

**Pendientes del contrato**
- **T1.** Rutas que §5 no lista: `/cancelar` del conteo, `/rechazar` de ajustes y traspasos. Se agregan al catálogo de API.
- **T2.** Tipo de movimiento de un ajuste positivo o de uno que no es merma ni conteo (ver SPEC-INV-001 §5.1, T2).
- **T3.** Recaptura de un concepto: reemplaza y deja bitácora, en lugar de sumar.
- **T4.** Un ajuste o traspaso nunca deja negativo; si hay duda, se rechaza con `BR-INV-006`.
- **T5.** Costo de un ajuste de entrada: costo promedio vigente; si la existencia es cero o negativa, el último costo promedio conocido (misma regla que `procesos-inventario.md` §5).
- **T6.** Autorizar un traspaso no reserva la mercancía; entre la autorización y el envío puede venderse.
- **T7.** Diferencia de un traspaso: qué movimiento o documento la registra y a qué costo viaja lo enviado; costo promedio por almacén o por sucursal (BR-INV-008).
- **T8.** Series de folios y su alta en la migración.
- **T9.** Nombres de los eventos de conteo, ajuste y traspaso.
- **T10.** Permiso de mínimos y máximos y su regla de rango.
- **N1.** Límites de autorización de ajustes por rol y tolerancia de conteo (§12.1). **N2.** Qué se hace con lo no contado. **N3.** Motivos de ajuste y merma. **N5.** Días para «sin movimiento». **N6.** Qué es «baja rotación». **N4.** ¿Más de un almacén por sucursal? (§12.2).

## 6. Flujos

1. Conteo: al abrir se toma una foto de la existencia por producto; la captura es ciega; al cerrar se calcula la diferencia contra la foto ajustada, línea por línea, por los movimientos ocurridos entre la apertura y la captura de esa línea; la autorización genera los ajustes con folio.
2. Ajuste o merma: solicitud con motivo; autorización; movimiento con origen en el ajuste.
3. Traspaso: estados de `03-business-processes/procesos-inventario.md` §4. Enviar genera la salida en el origen y suma en tránsito en el destino; recibir genera la entrada y resta del tránsito.
4. Resurtido: para cada producto con disponible menor o igual al punto de reorden, cantidad sugerida = máximo − disponible − en tránsito. INV no consulta a compras (COM depende de INV, no al revés): cuando COM está habilitado, es COM quien toma esta lista, descuenta lo pendiente de recibir y presenta la sugerencia de compra (FR-COM-009).

## 7. Validaciones

- Quien cuenta no autoriza sus diferencias.
- Un producto no puede estar en dos conteos abiertos del mismo almacén.
- Ajuste con motivo del catálogo.
- Traspaso: origen y destino distintos; cantidad enviada no mayor al disponible; recibido acumulado no mayor al enviado.

## 8. Excepciones y recuperación

- Movimientos durante el conteo: los ocurridos entre la apertura y la captura de la línea se informan y se descuentan del cálculo; los posteriores a la captura no cambian la diferencia, porque el ajuste se aplica como delta sobre la existencia vigente.
- Recepción de traspaso con faltante o daño: la diferencia queda registrada; el traspaso se cierra con diferencia y genera un ajuste por autorizar.
- Conteo abandonado: se cancela sin efecto.

## 9. Seguridad

Autorizaciones de ajuste con límite por rol (cantidad o valor). Todo ajuste queda en bitácora con su autorización.

## 10. Pruebas

Integración: conteo con diferencia positiva y negativa; conteo con movimientos intermedios; segregación de funciones; traspaso completo, parcial y con diferencia; en tránsito no disponible; sugerencia de resurtido. Aceptación: AC-INV-01, 07, 08.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Conteo`, `ConteoLinea`, `Ajuste`, `AjusteLinea`, `Traspaso` (con máquina de estados), `TraspasoLinea`, `ProductoAlmacen` |
| Casos de uso | `AbrirConteo`, `CapturarConteo`, `CerrarConteo`, `AutorizarConteo`, `SolicitarAjuste`, `AutorizarAjuste`, `SolicitarTraspaso`, `AutorizarTraspaso`, `EnviarTraspaso`, `RecibirTraspaso`, `CerrarTraspaso`, `SugerirResurtido` |
| Contratos usados | Los de SPEC-INV-001 §5 y `Core.Contratos.IAutorizaciones` |
| Rutas (DEC-067) | grupo `Conteos`, grupo `Ajustes`, grupo `Traspasos`, grupo `Resurtido` |
| Migraciones | Las siete tablas; series de folios; permisos |
| Interfaz | Captura de conteo apta para tableta; comparación y autorización; solicitud de ajuste; seguimiento de traspasos; lista de resurtido |
| Orden | 1) ajustes; 2) conteo; 3) mínimos y máximos; 4) resurtido; 5) traspasos |

## 12. Preguntas abiertas

1. Tolerancia de conteo y límites de autorización de ajustes.
2. ¿Hay más de un almacén por sucursal en el cliente de validación? Si no, el traspaso puede esperar a V1.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-127) |

**Precisiones del contrato:** al final de SPEC-INV-001 (DEC-129). Prevalecen sobre §5.1.

## Enmienda aprobada: conteos pendientes de autorizar (DEC-195, SC-019, 2026-12-04)

**Aprobada** por el dueño del producto. Prevalece sobre el texto anterior de esta especificación donde difiera.

### El hueco

La regla «un producto no puede estar en dos conteos **abiertos** del mismo almacén» (SPEC-INV-002 §7, `inv.conteo.producto_en_otro_conteo`) solo mira `abierto` (`Inventarios.Aplicacion/Conteos.cs`, al abrir y al agregar un producto no esperado en la captura). Secuencia: el conteo A se cierra con diferencia −3 y queda esperando autorización; se abre B del mismo producto (A ya no está abierto), su foto todavía no tiene el ajuste de A y también cierra en −3. Se autorizan los dos: −6 por una sola falta.

### Reglas

**R27-1 (al abrir y al agregar en la captura).** `inv.conteo.producto_en_otro_conteo` cuenta también los conteos `cerrado` (cerrados y sin autorizar ni cancelar) del mismo almacén y producto. El error trae `conteoId` y su `estado` al nivel del error, para que la pantalla diga «autorice o cancele el conteo F primero». Al agregar un producto en la captura se toma el mismo bloqueo del almacén que al abrir (`inv_almacen FOR UPDATE`), para que la regla no dependa de la suerte.

**R27-2 (al autorizar, red de seguridad).** Antes de generar el ajuste, por cada línea a autorizar: si existe un movimiento `ajuste_conteo` del mismo producto y almacén, **de otro conteo**, registrado después de la apertura de este, responde 422 `inv.conteo.ajuste_posterior` con `lineas: [ { lineaId, conceptoId, codigo, conteoId, folio } ]` y no autoriza nada. La persona puede autorizar las demás con `lineaIds` (las excluidas se descartan sin ajuste, como hoy) o cancelar y volver a contar. Autorizar toma el bloqueo del almacén, de modo que dos autorizaciones del mismo almacén no se cruzan. Esto cubre los conteos que ya estén así en la base antes del cambio.

**R27-3.** No se agrega la regla «no cerrar si hay otro cerrado» que proponía la pregunta 27: con R27-1 ese estado ya no puede nacer, y para los anteriores al cambio R27-2 detiene el daño en el único paso que mueve inventario, sin desperdiciar un conteo que ya se hizo.

**R27-4.** No cambia: lo no contado no se ajusta (DEC-127 punto 1); `diferencia = contado − (foto + movimientos durante)`; movimientos de venta o compra entre el cierre y la autorización no afectan la diferencia (es un delta). «Movimientos durante» son los ocurridos entre la apertura y la captura vigente de cada línea (enmienda H-46).

### Contrato afectado

- `POST /inv/conteos` y `POST /inv/conteos/{id}/capturar`: `inv.conteo.producto_en_otro_conteo` también por conteos `cerrado`; se agrega `estado` al error.
- `POST /inv/conteos/{id}/autorizar`: nuevo 422 `inv.conteo.ajuste_posterior`.
- Sin migración (los índices `ix_inv_conteo_almacen_id_estado` e `inv_movimiento` por origen bastan; confirmar con volumen). Sin evento nuevo.

### Casos de prueba

| # | Caso | Resultado esperado |
|---|---|---|
| 27-1 | A cerrado sin autorizar; abrir B con el mismo producto | 422 `producto_en_otro_conteo` con `conteoId` de A y `estado: "cerrado"` |
| 27-2 | A cerrado; capturar en B (abierto con otros productos) un producto no esperado que está en A | Mismo 422 |
| 27-3 | A autorizado o cancelado; abrir B | Pasa; la foto de B ya trae el ajuste de A |
| 27-4 | Datos previos: A y B cerrados del mismo producto (insertados por la prueba); autorizar A y luego B | A pasa; B 422 `ajuste_posterior` en esa línea; B con `lineaIds` sin ella pasa y solo ajusta las demás |
| 27-5 | Autorizar A y B a la vez (datos previos) | Uno pasa; el otro recibe `ajuste_posterior`; la existencia cambia una sola vez |
| 27-6 | Conteo con ventas entre el cierre y la autorización | Diferencia igual a la del cierre (regresión) |
| 27-7 | Dos almacenes distintos con el mismo producto | Independientes |

**Mutaciones que deben morir:** quitar `cerrado` de la consulta de R27-1; comparar el `ajuste_conteo` posterior sin excluir el del propio conteo; omitir el bloqueo del almacén al autorizar.

Los códigos faltan en `catalogo-api.md`. Los ajustes manuales entre el cierre y la autorización (P3 del borrador) no quedan decididos: esta enmienda no los cambia.

## Precisión: ajuste manual posterior al cierre de un conteo (DEC-196, 2026-12-04)

Un ajuste manual (merma o ajuste) posterior al cierre de un conteo **no bloquea** su autorización.

## Precisión: envíos sin respuesta de ajustes y traspasos (H2, DEC-205, IT-167, 2026-12-04)

Aprobada por el dueño del producto. Completa §5.1; no cambia reglas de negocio, estados ni permisos.

- `POST /inv/ajustes` acepta `ajusteId` y `POST /inv/traspasos` acepta `traspasoId`, opcionales: UUID v7 generado por la terminal, que es el identificador del documento. Sin él, todo igual que antes.
- Identificador ya existente en la empresa y sucursal de la sesión, con otra clave de idempotencia o sin ella: 409 `inv.ajuste.ya_registrado` o `inv.traspaso.ya_registrado`, sin crear nada, sin gastar folio, sin movimientos, bitácora ni evento. Con la misma clave y cuerpo, la repetición idempotente. Dos envíos a la vez: uno se crea y el otro recibe el 409.
- Identificador tomado en otra empresa o sucursal (o vacío): 422 `core.datos_invalidos` en ese campo, sin revelar nada del documento.
- La terminal consulta con `GET /inv/ajustes/{id}` o `GET /inv/traspasos/{id}`: 200 si quedó; 404 `core.no_existe` si no, o si es de otra empresa o sucursal.
- Sin migración: basta la llave primaria.

| # | Caso | Resultado esperado |
|---|---|---|
| H2-1 | Reenvío con el mismo identificador y otra clave | 409 `ya_registrado`; nada cambia |
| H2-2 | Consulta tras un envío sin respuesta | 200 si quedó; 404 si no, y se reenvía con el mismo identificador |
| H2-3 | Dos envíos a la vez | Un 201 y un 409; un solo documento y un solo evento |
| H2-4 | Identificador de otra empresa o sucursal | Consulta 404; envío 422 sin datos del documento |
| H2-5 | Sin sesión o sin permiso | 401 o 403 |

## Precisión: resurtido y procesos abiertos (DEC-212, N-08 y N-10, IT-247, 2026-12-04)

Aprobada por el dueño del producto. Completa §5.1 y §6; prevalece donde difiera.

- **Resurtido:** `GET /inv/resurtido` e `IResurtido.Sugerir` no incluyen almacenes inactivos, tampoco al pedirlos por `almacenId` (lista vacía). Los mínimos y máximos se conservan y vuelven a contar al reactivar el almacén.
- **Procesos abiertos (impiden deshabilitar INV; SPEC-CORE-002 §6):** traspasos sin llegar a `rechazado` o `cerrado` (un `recibido` sin cerrar cuenta), conteos `abierto` o `cerrado`, reservas `activa`, ajustes `solicitado` (incluido el de un traspaso cerrado con diferencia) y existencias negativas pendientes de regularizar. De todas las sucursales de la empresa.

| # | Caso | Resultado esperado |
|---|---|---|
| N08-1 | Ajuste `solicitado` | No se deshabilita; autorizado o rechazado, ya no cuenta |
| N08-2 | Negativo pendiente, aun regularizado en parte | No se deshabilita; regularizado por completo, ya no cuenta |
| N10-1 | Almacén inactivo con producto bajo el punto de reorden | Fuera de la lista, del total y del contrato; vuelve al reactivarlo |

## Enmienda aprobada: corte de movimientos en la captura de cada línea (H-46, DEC-226, SC-027, 2026-12-05)

**Aprobada** por el dueño del producto. Ya está aplicada en §5.1, §6, §8 y R27-4. Sin migración, sin rutas, permisos ni eventos nuevos. Los conteos `cerrado`, `autorizado` o `cancelado` no se recalculan.

**Conducta provisional de operación** (DEC-226): cada producto se cuenta y se guarda de una vez (dudas C1 y C2); los conteos cerrados sin autorizar se cancelan y se vuelven a contar (C4). El sistema no cancela nada por sí solo. Las demás dudas quedan abiertas.

| # | Preparación y acción | Pasa si |
|---|---|---|
| CP-INV-69 | Foto 10; capturar 10; salida de 2; cerrar | `movimientosDurante` 0, diferencia 0, existencia 8 |
| CP-INV-70 | Foto 10; capturar 10; entrada de 5; cerrar | Diferencia 0 (sin faltante falso), existencia 15 |
| CP-INV-71 | Foto 10; salida de 2; capturar 7; cerrar; autorizar | `movimientosDurante` −2, diferencia −1, existencia 7 |
| CP-INV-72 | Capturar 10; salida de 2; recapturar 8; cerrar | `movimientosDurante` −2, diferencia 0; la captura anterior queda en bitácora |
| CP-INV-73 | Dos líneas capturadas antes y después de una salida de cada producto; capturar la segunda no reenvía la primera | Cada línea usa su propio corte |
| CP-INV-74 | Producto fuera del alcance, con 6 al abrir; salida de 1; capturar 5; salida de 2; cerrar. Y otro sin existencia, capturado con 3 | El primero: foto 6, movimientos −1, diferencia 0. El segundo: foto 0, diferencia +3 |
| CP-INV-75 | Salida y captura del mismo producto a la vez, repetido | La salida queda toda antes o toda después del corte; en ambos órdenes la diferencia es coherente con `movimientosDurante`; sin error 500 |
| CP-INV-76 | Línea con captura y sin corte (insertada por la prueba); cerrar; recapturar; cerrar | Primero 422 `recaptura_requerida` y el conteo sigue `abierto`; después cierra |

**Mutaciones que deben morir:** calcular el corte al cerrar; no actualizar el corte al recapturar; mover el corte de líneas que no van en la petición; dejar en cero la foto del producto agregado; leer el saldo sin bloqueo en la captura.
