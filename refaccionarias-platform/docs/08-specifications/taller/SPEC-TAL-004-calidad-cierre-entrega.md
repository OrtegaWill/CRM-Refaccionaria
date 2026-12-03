# SPEC-TAL-004 — Control de calidad, cierre técnico, documento comercial, entrega y garantía

| | |
|---|---|
| Módulo | TAL (usa VEN por contrato; escucha a POS) |
| Entrega | E2 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TAL-003, SPEC-VEN-001, SPEC-VEN-003 (anticipos y documentos de otro origen), SPEC-POS-001 |
| Decisiones | DEC-050, DEC-051 |

## 1. Objetivo

Entregar la unidad con el trabajo revisado, cobrar exactamente lo que corresponde, una sola vez, y sin que el cobro altere el inventario.

## 2. Alcance

Incluye: control de calidad con lista de verificación y pruebas; cierre técnico con condiciones obligatorias; clasificación de lo consumido y no cobrado; generación del documento comercial; aplicación de anticipos; entrega con lectura de salida, fotografías y aceptación; registro de garantías.

No incluye: reclamaciones de garantía y órdenes ligadas (V1); comisiones (V1); el cobro mismo (SPEC-POS-001) y la factura (SPEC-FIS-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-024, 039 a 043; FR-VEN-014, 015; FR-POS-011 |
| Reglas | BR-TAL-010 a 013, 015, 018, 019, 021; BR-VEN-011, 012 |
| Historias | US-TAL-018 a 021, 023, 030; US-VEN-012; US-POS-007 |
| Casos de uso | UC-TAL-08, 09, 10 |
| Criterios de aceptación | AC-TAL-10 a 14, 18, 20; AC-VEN-10; CP-TAL-60, 69, 70 |

## 4. Entidades y modelo de datos

`tal_control_calidad`, `tal_consumo_no_cobrado`, `tal_entrega`, `tal_garantia`. Modifica `tal_orden` (`documento_venta_id`, estados, momentos) y `tal_orden_linea.cantidad_cobrada`.

| Tabla | Columnas propias |
|---|---|
| `tal_control_calidad` | `orden_id`, `resultado`, `reviso_id`, `observaciones`, `momento`; las respuestas usan `tal_verificacion_respuesta` con una lista de momento "calidad" |
| `tal_consumo_no_cobrado` | `orden_linea_id`, `cantidad`, `clasificacion`, `motivo`, `autorizacion_id` |
| `tal_entrega` | `orden_id`, `lectura_uso_salida`, `recibio_nombre`, `aceptacion_archivo_id`, `autorizacion_saldo_id`, `entrego_id`, `momento` |
| `tal_garantia` | `orden_linea_id`, `tipo`, `vigente_hasta_fecha`, `vigente_hasta_uso`, `condiciones` |

## 5. Contratos

### 5.1 API

| Operación | Ruta | Permiso |
|---|---|---|
| Registrar control de calidad | `POST /tal/ordenes/{id}/calidad` | `tal.calidad.liberar` |
| Consultar condiciones de cierre | `GET /tal/ordenes/{id}/condiciones-cierre` | `tal.orden.consultar` |
| Cierre técnico | `POST /tal/ordenes/{id}/cerrar` | `tal.orden.cerrar` |
| Entregar | `POST /tal/ordenes/{id}/entregar` | `tal.orden.entregar` |
| Garantías | `GET /tal/garantias?unidadId=&activas=` | `tal.orden.consultar` |

Contrato del cierre en `catalogo-api.md` §6. `GET …/condiciones-cierre` se agrega al catálogo con esta especificación: devuelve la misma lista que el error de cierre, para mostrarla antes de intentarlo.

Cuerpo de `POST …/entregar`:

```json
{
  "lecturaUsoSalida": 182355,
  "recibioNombre": "Nombre de quien recibe",
  "aceptacionArchivoId": "…",
  "garantias": [
    { "lineaId": "…", "dias": 30, "uso": 5000, "condiciones": "No cubre mal uso" }
  ],
  "autorizacionSaldoId": null
}
```

### 5.2 Contrato interno que TAL usa de VEN

"Crear documento de venta por cuenta de otro módulo":

| Entrada | Descripción |
|---|---|
| Cliente | El de la orden |
| Origen | Tipo `tal.orden`, identificador de la orden, clase `principal` |
| Líneas | Concepto, descripción, cantidad, precio aplicado, descuento, `surtidaPorOrigen` (verdadero para refacciones), identificador de la línea de la orden |
| Anticipos a aplicar | Los ligados a la orden |
| Clave de idempotencia | Derivada de la orden y la clase |

Salida: identificador y folio del documento, total y saldo por pagar. VEN aplica sus propias reglas de impuestos y redondeo, valida que no exista otro documento principal con el mismo origen (BR-TAL-012) y **no** llama a INV para las líneas surtidas por origen (BR-VEN-011).

## 6. Flujos

### 6.1 Contrato detallado para construir

Precisa el alcance de §2. Usa el «Modelo común de la orden» de SPEC-TAL-001 (en adelante **MC**) y las reglas comunes de SPEC-TAL-003 §6.1, punto 1, sin repetirlas. **Donde difiera de §4, §5, §6.2 a §6.4, §7, §8 u §11, prevalece esta sección.** VEN declara `IDocumentosPorOrigen` e `IAnticipos` en `Correcciones.cs` pero **no los implementa, y las tablas de anticipos no existen**: se construyen antes (punto 13). Dudas al final: N de negocio, T técnica.

#### 1. Reglas comunes
- **El cierre crea el documento; nadie más.** Ni la autorización, ni la calidad, ni la caja, ni la entrega. Hay un documento `principal` vigente por orden (BR-TAL-012), y como máximo uno `complementario` (T3).
- **Ningún movimiento de inventario** en calidad, cierre, cobro, crédito ni entrega (BR-TAL-010). Toda refacción viaja a VEN con `SurtidaPorOrigen: true` y VEN no llama a INV por ella (BR-VEN-011). La única operación de aquí que mueve existencia es el reingreso físico después del cierre (punto 9).
- **TAL no habla con FIN ni con POS.** El crédito y el saldo los dice VEN. Se quita `Finanzas.Contratos.ICredito` de §11: `arquitectura-modular.md` §4 no tiene esa dependencia.
- **Identificadores de la terminal:** `controlId`, `cierreId`, `entregaId`, `reingresoId`. Repetido con otra clave: 409 `…ya_registrado` con el registro.
- **`version`** es la de la orden en todas las escrituras de esta especificación.
- **Importes:** solo a quien tiene `tal.importe.consultar`. El costo no viaja por HTTP.
- **Cobro sin aviso.** Nadie consume eventos dentro del servidor (MC §F): TAL **pregunta** a VEN el estado del documento al entregar, con el documento bloqueado, y no guarda una marca «pagada» que pueda quedar vieja. `tal_orden.pagada_en` se escribe al entregar, si estaba cubierto. Sustituye a `AlPagarseDocumento` y `MarcarPagada` de §11.

#### 2. Transiciones de la orden que hace esta especificación
Los números son las filas de MC §B.

| # | De → a | Operación | Quién | Condición exacta |
|---|---|---|---|---|
| 13 | `en_control_calidad` → `en_proceso` | `POST …/calidad` con `noPasa` | `tal.calidad.liberar` (jefe de taller, gerente) | Motivo y al menos un retrabajo |
| 14, 16 | `en_control_calidad` → `terminada` → `lista_entrega` | `POST …/cerrar` | `tal.orden.cerrar` (asesor, jefe, gerente) | Punto 5. Una transacción, dos renglones de bitácora |
| 15, 16 | `rechazada` → `terminada` → `lista_entrega` | `POST …/cerrar` | `tal.orden.cerrar` | Sin reservas ni consumos |
| 17, 16 | `lista_entrega` → `terminada` → `lista_entrega` | `POST …/cerrar` con el documento principal `cancelado` | `tal.orden.cerrar` | Antes de la entrega. VEN no avisa de la cancelación: la fila 17 la ejecuta el nuevo cierre, no la cancelación |
| 18 | `lista_entrega` → `entregada` | `POST …/entregar` | `tal.orden.entregar` (asesor, jefe, gerente) | Punto 8 |

Calidad con `pasa` **no** cambia el estado: deja la orden lista para cerrar. Fuera de su estado, cada operación es 409 `tal.orden.estado_no_admitido`.

#### 3. Tablas
Convenciones y columnas comunes de SPEC-TAL-003 §6.1, punto 3. Llaves foráneas entre tablas `tal_`; lo de otro módulo, sin ella.

| Tabla | Columnas propias | Llaves, índices y restricciones | Cuenta de operar |
|---|---|---|---|
| `tal_control_calidad` (solo inserción) | `orden_id`; `ronda INT`; `lista_id NULL`; `resultado VARCHAR(20)` (`pasa`, `no_pasa`); `motivo VARCHAR(300) NULL`; `observaciones TEXT NULL`; `reviso_id` (usuario); `revision_independiente TINYINT(1)` (valor del parámetro al revisar); `momento DATETIME(3)` | `uq (orden_id, ronda)`; `ck` `no_pasa` exige motivo | Leer, Insertar |
| `tal_control_calidad_prueba` (solo inserción) | `control_id`; `numero INT`; `descripcion VARCHAR(300)`; `resultado VARCHAR(20)` (`correcta`, `incorrecta`, `no_aplica`); `medicion VARCHAR(100) NULL`; `nota VARCHAR(500) NULL` | `uq (control_id, numero)` | Leer, Insertar |
| `tal_cierre` (modificable) | `orden_id`; `numero INT`; `clase VARCHAR(20)` (`principal`, `complementario`); `estado VARCHAR(20)` (`vigente`, `reemplazado`); `documento_id NULL` y `documento_folio VARCHAR(40) NULL` (nulos: nada que cobrar); `total DECIMAL(14,2)`; `autorizacion_id NULL`; `cerro_id`; `momento DATETIME(3)`; `vigente_clave BINARY(16)` generada: `orden_id` si `estado = 'vigente'`, si no nulo | `uq (vigente_clave, clase)`: **la barrera de TAL contra dos documentos**; `uq (orden_id, numero)`; `uq (documento_id)`; `ck total >= 0` | Leer, Insertar, Actualizar (solo `estado`) |
| `tal_cierre_linea` (solo inserción) | `cierre_id`; `orden_linea_id`; `documento_linea_id`; `cantidad DECIMAL(14,4)` | `uq (cierre_id, orden_linea_id)`; `uq (documento_linea_id)`; `ck cantidad > 0` | Leer, Insertar |
| `tal_consumo_no_cobrado` (solo inserción) | `orden_id`; `orden_linea_id`; `cierre_id NULL` (nulo: clasificado para cancelar); `cantidad DECIMAL(14,4)`; `clasificacion VARCHAR(20)` (`garantia`, `cortesia`, `cargo_interno`); `motivo VARCHAR(300)`; `autorizacion_id` | `ix (orden_linea_id)`, `ix (cierre_id)`; `ck cantidad > 0` | Leer, Insertar |
| `tal_entrega` (solo inserción) | `orden_id`; `lectura_uso_salida DECIMAL(14,4) NULL`; `recibio_nombre VARCHAR(200)`; `aceptacion_archivo_id NULL`; `sin_aceptacion_motivo VARCHAR(300) NULL`; `condicion_pago VARCHAR(20)` (`sin_cobro`, `pagado`, `credito`, `con_saldo`); `saldo_al_entregar DECIMAL(14,2) NOT NULL DEFAULT 0`; `autorizacion_saldo_id NULL`; `entrego_id`; `momento DATETIME(3)` | `uq (orden_id)`: una orden se entrega una vez; `ck` archivo o motivo, uno de los dos; `ck` `con_saldo` exige saldo y autorización, y las demás, saldo cero | Leer, Insertar |
| `tal_garantia` (solo inserción) | `orden_id`; `orden_linea_id`; `unidad_id`; `tipo VARCHAR(20)` (`mano_obra`, `refaccion`); `desde DATE`; `vigente_hasta_fecha DATE NULL`; `uso_inicial DECIMAL(14,4) NULL`; `vigente_hasta_uso DECIMAL(14,4) NULL`; `condiciones VARCHAR(1000) NULL` | `uq (orden_linea_id)`; `ix (empresa_id, unidad_id, vigente_hasta_fecha)`; `ck` al menos uno de los dos límites | Leer, Insertar |

- **Respuestas a la lista de calidad:** en `tal_verificacion_respuesta` (SPEC-TAL-001), con `momento = 'calidad'` y la `ronda` del control.
- **`tal_orden.documento_venta_id` y `documento_venta_folio`** apuntan al documento del cierre `principal` vigente; `cantidad_cobrada`, a la suma de los cierres vigentes. Los escribe solo el cierre.
- **Cantidades.** Por línea de refacción, en el cierre principal: `consumida = cobrada + Σ no cobrada`. En la mano de obra realizada y los conceptos, `cobrada = autorizada`. No se clasifica mano de obra como no cobrada: el descuento o la cortesía de mano de obra se pone en el presupuesto, antes de autorizar.

#### 4. Control de calidad — `POST /ordenes/{id}/calidad` (`tal.calidad.liberar`); `GET`, la misma ruta (`tal.orden.consultar`)
- **Cuerpo:** `{ controlId, resultado: "pasa"|"noPasa", listaId?, respuestas: [{ puntoId, respuesta, nota? }], pruebas: [{ descripcion, resultado, medicion?, nota? }], motivo?, observaciones?, retrabajos: [{ actividadId, lineaId?, descripcion, tecnicoId }], version }`. El control se guarda completo en un envío; no hay borrador en el servidor.
- **Responde 201** `{ controlId, ronda, resultado, estadoOrden, acciones, version }`.
- **Reglas:**
  - Con una lista de calidad vigente para el tipo de unidad, `listaId` y sus puntos obligatorios son exigidos (422 `BR-TAL-020` con un renglón por punto). Sin lista, bastan el resultado y una prueba u observación (422 `tal.calidad.sin_contenido`). La lista no se inventa ni se siembra (N1).
  - `pasa` con una prueba `incorrecta`: 422 `tal.calidad.prueba_incorrecta`. Un punto de lista con respuesta «no» o «mal» no lo impide, pero exige nota.
  - **Revisión independiente (BR-TAL-018):** parámetro `tal.calidad_revision_independiente` (lógico, sucursal, encendido). Encendido, quien revisa no puede tener tramos de trabajo en la orden, aunque ya no esté asignado: 422 `BR-TAL-018`. Tampoco hay autorización que lo salte: se apaga el parámetro, y la ronda guarda cómo estaba.
  - `noPasa`: motivo y un retrabajo como mínimo (422 `tal.calidad.retrabajo_requerido`). En la misma transacción crea las actividades `retrabajo` con `control_calidad_id`, y la orden vuelve a `en_proceso`.
- **El regreso a trabajo:** el retrabajo se mide y no se cobra; no cambia líneas, presupuesto ni precios, y la línea de mano de obra sigue `realizada`. Si hace falta una pieza más, es un complementario que el cliente autoriza aunque no vaya a pagarla (BR-TAL-003 y 005), y el cierre la clasifica. Al terminar, `terminar-trabajo` abre la ronda siguiente. No hay tope de rondas; el tablero muestra cuántas lleva.
- **Vale la última ronda.** Como en `en_control_calidad` no se inicia trabajo ni se entregan piezas, un `pasa` no puede quedar viejo, salvo por una devolución de sobrante, que no lo invalida. Con un `pasa` ya dado, otra ronda solo admite `noPasa`.
- Fotografías: `tal_orden_terminado` (carga `tal.calidad.liberar`, lectura `tal.orden.consultar`).

#### 5. Condiciones de cierre
**`GET /ordenes/{id}/condiciones-cierre`** (`tal.orden.consultar`; los importes, con `tal.importe.consultar`). Calcula con la misma función que el cierre (`VerificarCondicionesCierre`); no guarda nada.

```json
{
  "cumple": false,
  "condiciones": [
    { "condicion": "actividades-abiertas", "cumple": false, "actividades": ["…"] },
    { "condicion": "reservas-vivas", "cumple": true }
  ],
  "lineas": [
    { "lineaId": "…", "tipo": "refaccion", "autorizada": 2, "consumida": 1, "aCobrar": 1, "noCobrada": 0, "importe": 0 }
  ],
  "documento": { "subtotal": 0, "impuestos": 0, "total": 0 },
  "anticipos": [ { "anticipoId": "…", "folio": "…", "saldo": 0, "aAplicar": 0 } ],
  "porPagar": 0,
  "version": 14
}
```

| `condicion` | Falla si |
|---|---|
| `lineas-sin-resolver` | Una línea está `propuesta` o `autorizada`: todas deben estar `realizada`, `rechazada` o `cancelada`. Excepción: el cargo por diagnóstico de una orden `rechazada` está `autorizada` (SPEC-TAL-002) y el cierre lo pasa a `realizada` |
| `actividades-abiertas` | Una actividad está `pendiente`, `en_curso` o `pausada` |
| `reservas-vivas` | INV tiene una reserva `activa` de la orden. El cierre **no** la libera: se ajusta la línea (SPEC-TAL-003) |
| `calidad-sin-aprobar` | La última ronda no es `pasa`. No se exige en una orden `rechazada` |
| `complementario-pendiente` | `complementario_pendiente = 1` |
| `consumo-sin-clasificar` | Una línea que no entra al documento tiene consumo sin clasificar. MC §C lo impide; se revisa igual. Lo demás cuadra solo: la consulta supone que todo lo consumido se cobra, y el cierre cobra lo consumido menos lo que se clasifique |
| `concepto-no-vendible` | VEN rechazaría una línea (`ven.concepto.inactivo`) o al cliente (`ven.cliente.no_valido`, `ven.cliente.bloqueado`; N9) |

La respuesta de error del cierre es 422 `BR-TAL-011` con `detalle` de las que fallan, **todas juntas**, con la misma forma (AC-TAL-11).

#### 6. Cierre técnico — `POST /ordenes/{id}/cerrar` (`tal.orden.cerrar`)
- **Cuerpo:** `{ cierreId, consumosNoCobrados: [{ lineaId, cantidad, clasificacion, motivo }], totalEsperado, autorizacionId?, version }`. `totalEsperado` es el que la pantalla mostró; sin nada que cobrar, 0.
- **Responde 200** `{ cierreId, estado: "listaEntrega", documento: { id, folio, total, saldoPorPagar } | null, anticiposAplicados, version }`.
- **Qué entra al documento:** una línea por cada línea de la orden con cantidad a cobrar mayor que cero. `rechazada` y `cancelada` no entran. Un precio autorizado de cero sí entra, con importe cero.
- **Pasos, en una sola transacción:**
  1. Bloquea la orden; si ya existe `cierreId`, o si la orden está `lista_entrega` o `entregada` con su cierre vigente, **responde 200 con el cierre que existe** (AC-TAL-12) sin comparar versión ni cuerpo: no hay segundo documento que evitar, ya está.
  2. Verifica las condiciones y que cada `noCobrada` esté entre cero y lo consumido.
  3. Con algo no cobrado, `IAutorizaciones.ExigirAsync`: acción `tal.consumo_no_cobrado.autorizar` (permiso nuevo, T5), documento `tal.orden` y `ordenId`, valor la suma de `precio × cantidad` de lo no cobrado, unidad `Importe`, `limiteUsuario` 0, motivo requerido y detalles folio, pieza, cantidad y clasificación. Un solo 428 por cierre. Las tres clasificaciones lo piden (N4).
  4. `IAnticipos.ConsultarAsync(clienteId, OrigenDeDocumento("tal.orden", ordenId))`: los aplica del más antiguo al más reciente hasta cubrir el total. Lo que sobra queda como saldo del anticipo y se devuelve por caja (SPEC-VEN-003); TAL lo avisa en la respuesta.
  5. `IDocumentosPorOrigen.CrearAsync` con `Clase: Principal`, la `CopiaFirme` de cada línea (SPEC-TAL-002 §6.1, punto 3 y T4: de `tal_presupuesto_linea` y sus impuestos o, en una sustituta, de la propia línea y `tal_sustitucion_impuesto`), `SurtidaPorOrigen: true` en las refacciones, `OrigenLineaId` la línea de la orden, el costo (T2), `TotalEsperado` y `ClaveIdempotencia: "tal.orden:{ordenId}:principal:{numero}"`. `DocumentoId` y `LineaId` los genera el servidor.
  6. Inserta `tal_cierre`, `tal_cierre_linea` y `tal_consumo_no_cobrado`; escribe `cantidad_cobrada`, `documento_venta_id`, folio, `terminada_en` y `lista_entrega_en`; hace las dos transiciones; bitácora y `tal.orden.terminada`.
- **Sin nada que cobrar** (rechazo sin cargo, todo cancelado o todo clasificado): se salta 4 y 5, el cierre queda con documento nulo y la orden pasa a `lista_entrega`. Con un anticipo con saldo, el cierre procede y la respuesta avisa que hay que devolverlo.
- **No existe «documento a medias».** Si VEN falla, nada cambia: la orden sigue en `en_control_calidad` y se vuelve a intentar. Sustituye a RE1 de UC-TAL-09, que la dejaba en Terminada.
- **Errores:** 422 `BR-TAL-011`, 422 `BR-TAL-021` (clasificación faltante o cantidad que no cuadra), 422 `ven.calculo.desactualizado` (el total cambió: se vuelve a consultar; nunca se ajusta solo), los `ven.*` de `IDocumentosPorOrigen`, 428.
- **Barreras contra el segundo documento**, de fuera hacia dentro: la clave de idempotencia, el bloqueo de la orden, `uq (vigente_clave, clase)` de `tal_cierre` y la llave única de VEN (T1).

**Después del cierre**

| Situación | Operación |
|---|---|
| Faltó cobrar algo ya consumido y clasificado como no cobrado | `POST /ordenes/{id}/cobro-complementario` `{ cierreId, lineas: [{ lineaId, cantidad }], totalEsperado, autorizacionId?, version }` (`tal.orden.cerrar`, con 428 `tal.consumo_no_cobrado.autorizar`): documento de clase `complementario`, solo por cantidades no cobradas, antes o después de entregar. **No sirve para trabajo nuevo**, que es otra orden. Uno por orden (T3) |
| Se cobró de más | Devolución en VEN sobre el documento, con destino `noReingresa` (SPEC-VEN-003). TAL no cambia `cantidad_cobrada`: lo devuelto lo dice VEN. Si la pieza vuelve, punto 9 |
| El documento estaba mal y no se ha entregado | Se cancela en VEN (con su autorización y su plazo) y se vuelve a cerrar: el cierre anterior pasa a `reemplazado` y el nuevo genera otro documento con la clasificación que se indique. Los anticipos regresaron a su saldo al cancelar y se aplican otra vez |
| Cancelar el documento de una orden `entregada` | VEN lo rechaza con `ven.documento.cancelacion_bloqueada`: TAL implementa `IRestriccionesDeDocumento` y responde «La unidad ya se entregó; registra una devolución». Ahí corresponde una devolución |

#### 7. Cobro, crédito y saldo
- **Cobro:** el documento aparece solo en `GET /pos/pendientes-cobro` con `origenTipo: "tal.orden"` y se cobra por `POST /pos/cobros`, sin cambio alguno en POS. Admite pagos parciales.
- **Anticipo (FR-TAL-024):** lo recibe la caja (`POST /pos/cobros`, `documentoTipo: "ven.anticipo"`) con `origenTipo: "tal.orden"` y `origenId`; la orden muestra sus anticipos (`IAnticipos.ConsultarAsync`). Se puede recibir desde que se abre hasta que se cierra; que la caja no reciba uno de una orden cerrada o cancelada no se valida, porque VEN no conoce la orden: el anticipo se devuelve por caja.
- **A crédito — `POST /ordenes/{id}/pasar-a-credito`** `{ clase?, autorizacionId?, version }` (`tal.orden.entregar`), solo en `lista_entrega`: pasa a crédito **todo lo que falta por pagar**. TAL bloquea la orden y llama al contrato nuevo de VEN (T4), que valida con FIN y crea el documento por cobrar. 200 `{ documentoId, importeACredito, vence, saldoPorPagar: 0, version }`. Errores: `fin.credito.sin_linea`, `fin.credito.cancelada`, `ven.credito.cliente_no_identificado`, `ven.credito.modulo_no_disponible`, 422 `ven.documento.sin_saldo`; 428 `fin.credito.autorizar_excedente`. Hace falta una ruta de TAL porque la PC de Taller no admite `ven`.

#### 8. Entregar la unidad — `POST /ordenes/{id}/entregar` (`tal.orden.entregar`)
- **Cuerpo:** `{ entregaId, lecturaUsoSalida?, recibioNombre, aceptacionArchivoId?, sinAceptacionMotivo?, garantias: [{ lineaId, dias?, uso?, condiciones? }], autorizacionId?, version }`. `autorizacionSaldoId` de §5.1 se llama `autorizacionId`, como en todas las rutas.
- **Pasos:** 1) bloquea la orden; 2) pide a VEN, **con bloqueo**, el estado de los documentos vigentes de la orden (T4); 3) decide la condición de pago; 4) registra la lectura en TER; 5) inserta `tal_entrega` y `tal_garantia`; 6) transición 18, `entregada_en`, `pagada_en` si aplica, bitácora y eventos.

| Condición (BR-TAL-013) | Cuándo | `condicion_pago` |
|---|---|---|
| No hubo documento | El cierre no generó ninguno | `sin_cobro` |
| Sin saldo y sin parte a crédito | `saldoPorPagar = 0` y `aCredito = false` en todos | `pagado` |
| Sin saldo y con parte a crédito | `saldoPorPagar = 0` y `aCredito = true` en alguno | `credito` |
| Con saldo | `saldoPorPagar > 0`: 428 `tal.entrega.sin_pago.autorizar`, documento `tal.orden`, valor el saldo, `Importe`, `limiteUsuario` 0, motivo requerido | `con_saldo` |
| Documento `cancelado` | 422 `tal.entrega.documento_cancelado`: primero se vuelve a cerrar | — |

- **Entregar con saldo no es crédito:** no crea documento por cobrar en FIN, no vence y no aparece en cartera; el documento sigue en los pendientes de la caja hasta que se pague (N3).
- **Lectura de salida:** obligatoria si la recepción guardó una; no menor que la de ingreso (422 `tal.entrega.lectura_menor` con `lecturaIngreso`). Actualiza la unidad con `IUnidades.RegistrarLecturaAsync` (MC §F).
- **Aceptación:** archivo de `tal_orden_firma_entrega` de esta orden (carga `tal.orden.entregar`, lectura `tal.orden.consultar_todas`), en pantalla o en papel digitalizado, o el motivo de su falta: 422 `tal.entrega.aceptacion_requerida`. El texto que firma el cliente lo da el negocio (N6).
- **Responde 200** `{ entregaId, estado: "entregada", condicionPago, saldoAlEntregar, garantias, version }`. Segunda entrega: 409 `tal.entrega.ya_registrada` con la primera. **Comprobante:** `GET /ordenes/{id}/entrega/pdf` (`tal.orden.consultar`): folio, unidad, lecturas, trabajos y piezas sin costo, garantías otorgadas y quién recibió.
- **Factura:** se emite sobre el documento de venta, antes o después de entregar (FIS). La entrega no la espera (BR-FIS-001; N5).

#### 9. Piezas que se mueven fuera del camino normal
- **Cancelar una orden con piezas ya entregadas** (MC §B, filas 19 y 20). Antes de iniciar trabajo el almacén pudo haber entregado. Cada pieza tiene una de dos salidas, y sin ellas SPEC-TAL-001 responde 422 `BR-TAL-017`:
  1. **Se devuelve:** devolución normal de SPEC-TAL-003 con `reponer: false`.
  2. **No puede regresar:** `POST /ordenes/{id}/clasificar-consumo` `{ consumos: [{ lineaId, cantidad, clasificacion, motivo }], autorizacionId?, version }` (`tal.orden.cancelar`), en `autorizada` y `en_espera_refaccion`, con el mismo 428 del cierre. Inserta `tal_consumo_no_cobrado` con `cierre_id` nulo. No mueve inventario: la salida ya ocurrió. Si la orden al final no se cancela, el cierre cuenta esas filas como ya clasificadas y no pide autorizarlas otra vez.
- **Con trabajo empezado no se cancela** (UC-TAL-12, EX1): se cancelan las líneas sin hacer, se devuelven las piezas, se termina el trabajo y se cobra lo hecho.
- **Pieza que vuelve después del cierre — `POST /ordenes/{id}/reingresos`** `{ reingresoId, lineaId, entregaOriginalId, cantidad, condicion, motivo, nota?, almacenDestinoId?, version }` (`tal.refaccion.devolver`), en `lista_entrega` y `entregada`. Es la devolución de SPEC-TAL-003 (misma tabla, misma compensación, origen `tal.entrega_refaccion`), con `reponer: false` y un tope distinto: la cantidad no pasa de **lo no cobrado más lo que VEN ya devolvió de esa línea** (`LineaDeDocumento.CantidadDevuelta`, buscada por `documento_linea_id`) menos lo ya reingresado. Si excede: 422 `tal.reingreso.sin_devolucion` («Primero registra la devolución en ventas»). Baja `cantidad_consumida`; no cambia `cantidad_cobrada`, que es lo que se cobró.

#### 10. Garantía y reingreso
- **Nace al entregar** (BR-TAL-015), una por línea `realizada` de mano de obra o refacción con cantidad cobrada o clasificada. No hay garantía de lo no realizado ni de un complementario rechazado.
- **Valores propuestos:** parámetros de empresa `tal.garantia_mano_obra_dias`, `tal.garantia_mano_obra_uso`, `tal.garantia_refaccion_dias` y `tal.garantia_refaccion_uso`, **vacíos por omisión** (N2). Vacíos, la pantalla no propone nada y la línea queda sin garantía salvo que se capture. Cambiar lo propuesto pide además `tal.garantia.registrar`; sin él, 403 si el cuerpo difiere de los parámetros.
- **Vigencia:** `vigente_hasta_fecha` = fecha local de la entrega + `dias`; el día final cuenta (30 días desde el día 1: activa hasta el 31, AC-TAL-20). `vigente_hasta_uso` = lectura de salida + `uso`, y exige lectura. Con los dos límites, vence el que llegue primero (N2).
- **`GET /garantias?unidadId&clienteId&activas&pagina&tamano`** (`tal.orden.consultar_todas`): `{ id, ordenId, folio, unidadId, lineaId, tipo, descripcion, desde, vigenteHastaFecha, vigenteHastaUso, activa, motivoInactiva, condiciones }`. `activa` se calcula con la fecha local y la última lectura de la unidad; no hay tarea que la venza. Llena `garantias` del expediente de SPEC-TAL-001.
- **Reingreso en E2:** una unidad que regresa es **otra orden**, de tipo `cliente`. La recepción muestra las garantías activas, y el negocio decide qué cobra por los caminos que ya existen: presupuesto en cero autorizado por el cliente, con la pieza clasificada `garantia`. El tipo `garantia`, la liga con la orden original y la reclamación son V1 (FR-TAL-044); la API los rechaza.

#### 11. Contratos, permisos, parámetros y eventos

| Módulo | Ya existe | Nuevo o cambio, del módulo dueño |
|---|---|---|
| VEN | `IDocumentosPorOrigen` e `IAnticipos` (declarados), `IRestriccionesDeDocumento`, `IConsultaDeDocumentos.ObtenerAsync` | Implementar los dos primeros, con `ven_anticipo` y `ven_anticipo_aplicacion` (SPEC-VEN-003 §5.1); **T1**, **T2** y **T4**; `ICalculoPorOrigen` en su forma firme (002-1), con las cantidades a cobrar, para el total de las condiciones de cierre |
| POS | Cobro de `ven.documento` | Recibir y devolver `ven.anticipo` (SPEC-VEN-003 §5.1) |
| INV | `CompensarAsync` (punto 9) | Reservas de un documento en una consulta (SPEC-TAL-003, T2) |
| TER, CORE | — | `RegistrarLecturaAsync`, `IArchivosVinculados` (MC §F) |

- **Orden de bloqueo:** el de SPEC-TAL-003 §6.1, punto 5. En el cierre: orden, líneas, autorización, anticipos, folio. Al entregar: orden, documento. TAL toma siempre la orden antes que el documento; VEN, al cancelar, bloquea el documento y pregunta a TAL, que **lee sin bloquear**. Con `READ COMMITTED` eso basta:
  - cancela primero: la entrega espera el documento, lo ve `cancelado` y se rechaza;
  - entrega primero: la cancelación espera el documento, al leer la orden la ve `entregada` y se rechaza;
  - no hay interbloqueo, porque VEN nunca espera a la orden.
- **Cobro contra entrega:** si el cobro va primero, la entrega espera y ve el saldo nuevo. Si va primero la entrega, pide autorización por un saldo que se estaba pagando: se reintenta.
- **Permisos nuevos:** `tal.consumo_no_cobrado.autorizar` (administrador de empresa y gerente). Los demás son los de §5.1, `tal.garantia.registrar` y `tal.entrega.sin_pago.autorizar`, de `permisos.md`. Quien pide no autoriza (BR-CORE-011).
- **`acciones` que agrega a `OrdenDetalle`:** `registrarCalidad`, `cerrar`, `cobroComplementario`, `pasarACredito`, `entregar`, `clasificarConsumo`, `reingresar`.
- **Eventos** (DEC-139: completos, en la transacción, ninguno en una repetición):

| Evento | Cuándo | Cuerpo |
|---|---|---|
| `tal.calidad.registrada` **(nuevo)** | Cada ronda | Control, pruebas, respuestas y retrabajos, con la orden. Si cambió el estado, también `tal.orden.actualizada` |
| `tal.orden.terminada` | Cierre, también el que reemplaza | `{ ordenId, folio, clienteId, unidadId, estado, cierre, lineas: [{ lineaId, tipo, presupuestada, autorizada, consumida, cobrada, estado }], consumosNoCobrados, documento: { id, folio, total } \| null, reemplazaA, version, terminadaEn }` |
| `tal.cobro_complementario.generado` **(nuevo)** | Punto 6 | El cierre, sus líneas y el documento |
| `tal.consumo.clasificado` **(nuevo)** | Punto 9, para cancelar | Las filas insertadas |
| `tal.orden.entregada` | Entrega | La entrega y la orden, con `condicionPago` y saldo |
| `tal.garantia.otorgada` | Una por garantía | La fila |

VEN publica además `ven.documento.confirmado`, `ven.anticipo.aplicado` y, si los anticipos lo cubren, `ven.documento.pagado`. El reingreso publica `tal.refaccion.devuelta`.

#### 12. Pantallas
Detrás de la bandera `taller`, con los estados comunes de SPEC-TAL-003 §6.1, punto 11. Tableta (768 px) y PC; calidad y entrega, también en teléfono de 390 px.

| Pantalla | Contenido y estados |
|---|---|
| **Control de calidad** | Lista con respuestas de un toque, pruebas y fotografías. Al final, dos botones separados: «Pasa» y «Regresar a trabajo», que abre motivo y retrabajos. Si la persona trabajó en la orden, se dice al entrar y no al guardar. Lo capturado se conserva en la pantalla si falla la red |
| **Cerrar la orden** | Condiciones con texto, icono y enlace a lo que falta («Ir a la actividad»). Tabla por línea con las cuatro cantidades y «No cobrar…», que pide cuánto, clasificación y motivo. Total, anticipos y por pagar. El botón dice «Cerrar y generar documento por $…» o «Cerrar sin cobro». Estados: con pendientes, lista, esperando autorización, cerrada con folio, total que cambió («Revisa el nuevo total») |
| **Entrega** | Estado del pago en grande: «Pagada», «A crédito», «Faltan $…», «Sin cobro». Con saldo: «Ya se cobró, revisar», «Pasar a crédito» y «Entregar con saldo», que pide autorización. Lectura, quién recibe, garantías por línea, fotografías, firma en pantalla completa o documento escaneado, o motivo. Después, el comprobante |
| **Garantías** | En el expediente y en la recepción: activas primero, con el límite que vence antes |
| **Caja** | Sin pantalla nueva: el documento se distingue con la insignia «Taller», por `origenTipo`. El anticipo busca la orden por folio (T6) |

#### 13. Pruebas de aceptación

**PI-TAL-01: los dieciocho pasos, sin duplicar inventario ni cobro.** Por HTTP y por la interfaz, con datos ficticios: refacción R con existencia 5 y costo 100.00; servicio S con precio 500.00. **Cada escritura se envía dos veces con la misma clave y una tercera con otra clave y el mismo identificador**, y las cuentas de la derecha no cambian. «Mov.» es el número de movimientos de R con origen en la orden; «Doc.», los documentos con ese origen; «Pagos», los de caja de ese documento.

| # | Paso | Se comprueba | Existencia / reservado | Mov. | Doc. | Pagos |
|---|---|---|---|---|---|---|
| 1 | Registrar cliente | Rol de cliente | 5 / 0 | 0 | 0 | 0 |
| 2 | Registrar vehículo | Propietario vigente | 5 / 0 | 0 | 0 | 0 |
| 3 | Cita y recepción | Cita cumplida al abrir | 5 / 0 | 0 | 0 | 0 |
| 4 | Generar la orden | Un folio; `recibida` | 5 / 0 | 0 | 0 | 0 |
| 5 | Asignar el diagnóstico y registrar hallazgos | `en_diagnostico` | 5 / 0 | 0 | 0 | 0 |
| 6 | Presupuesto 1 × S, 2 × R | `presupuestada`; total igual al de una venta con los mismos precios | 5 / 0 | 0 | 0 | 0 |
| 7 | Autorizar por teléfono | `autorizada`; evidencia | 5 / **2** | 0 | 0 | 0 |
| 8 | Asignar mecánico y bahía | Responsable único | 5 / 2 | 0 | 0 | 0 |
| 9 | Entregar 2 × R | Consumida 2 | **3 / 0** | **1** | 0 | 0 |
| 10 | Devolver 1 × R, sin reponer | Consumida 1, no requerida 1; la orden **no** cae en espera | **4 / 0** | **2** | 0 | 0 |
| 11 | Iniciar y terminar la actividad | `en_proceso`; minutos reales; S `realizada` | 4 / 0 | 2 | 0 | 0 |
| 12 | Terminar el trabajo | `en_control_calidad`; R `realizada` | 4 / 0 | 2 | 0 | 0 |
| 13 | Calidad por otra persona | Ronda 1, `pasa` | 4 / 0 | 2 | 0 | 0 |
| 14 | Cerrar | `lista_entrega`; 1 × S y 1 × R surtida por origen; cobrada 1 | 4 / 0 | 2 | **1** | 0 |
| 15 | Cobrar en caja | Saldo cero; un `ven.documento.pagado` | 4 / 0 | 2 | 1 | **1** |
| 16 | Entregar | `entregada`, `pagado`; garantía solo si se capturó | 4 / 0 | 2 | 1 | 1 |
| 17 | Historial y expediente | Trabajos, 1 × R y garantía | 4 / 0 | 2 | 1 | 1 |
| 18 | Trazabilidad | Movimiento → entrega → línea → autorización → orden; documento → orden; línea 2, 2, 1, 1 | 4 / 0 | 2 | 1 | 1 |

Al final: saldo de R igual a la suma de sus movimientos; costo de R en la línea del documento, 100.00; total cobrado igual al del documento; un evento por hecho en la bandeja.

**Además** (integración, por HTTP):
1. Cincuenta cierres a la vez de la misma orden, con claves distintas: un documento, un folio, las cincuenta respuestas con el mismo documento.
2. Falla inyectada en cada paso del cierre: la orden sigue `en_control_calidad`, sin folio consumido, sin anticipo aplicado.
3. Cada condición de cierre por separado, y dos juntas (AC-TAL-11).
4. Cortesía (PI-TAL-07): 428, quien pide no se autoriza, cobrada + no cobrada = consumida.
5. Anticipo menor, igual y mayor que el total; anticipo y crédito juntos (PI-TAL-08).
6. Entrega: sin pago (AC-TAL-14), a crédito, con saldo autorizado, sin documento. Cobro parcial más crédito del resto.
7. Cancelar el documento contra entregar, a la vez, en los dos órdenes: nunca queda `entregada` con documento cancelado.
8. Cancelar el documento y volver a cerrar: dos documentos en la historia, uno vigente, los anticipos aplicados una vez, cero movimientos nuevos.
9. Rechazo con y sin cargo (PI-TAL-05). Calidad que no pasa dos veces, y revisión de quien ejecutó (AC-TAL-18).
10. Orden autorizada con una pieza entregada: se cancela devolviéndola, y se cancela clasificándola (PI-TAL-06).
11. Reingreso después del cierre: sin devolución en VEN se rechaza; con ella entra una vez, y VEN no reingresa por su cuenta.
12. Garantía: último día, por uso, por el que llegue primero y con cambio de horario (AC-TAL-20).
13. Mano de obra libre y otra sucursal, 404; mecánico, sin importes en ninguna respuesta.

**Mutaciones que deben morir:** mandar una refacción con `SurtidaPorOrigen: false`; cobrar lo autorizado en lugar de lo consumido; quitar el bloqueo de la orden en el cierre **y** la llave única de `tal_cierre` (cada una sola puede sobrevivir); crear el documento antes de verificar las condiciones; no comparar el total esperado; aplicar un anticipo de otra orden; cerrar sin autorización con consumo no cobrado; no contar la última ronda sino cualquiera; comparar al revisor solo con los asignados vigentes; entregar sin bloquear el documento; tratar un documento cancelado como sin saldo; permitir la entrega con saldo sin 428; que la restricción de TAL siempre permita cancelar; sumar un día de más o de menos a la garantía; reingresar sin tope.

#### 14. Iteraciones, en orden

| # | Contenido | Módulo | Clase | Necesita |
|---|---|---|---|---|
| C1 | `IAnticipos` con sus tablas, rutas de VEN y recepción y devolución en POS | VEN, POS | Compleja (dinero) | Nada de TAL: puede ir antes |
| C2 | `IDocumentosPorOrigen` con la copia firme, T1, T2 y T4 | VEN | Compleja (dinero) | C1 y 002-1 |
| C3 | Control de calidad y regreso a trabajo | TAL | Compleja | R5 de SPEC-TAL-003 |
| C4 | Condiciones, cierre, clasificación, cierre de nuevo, complementario y restricción de cancelación | TAL | Compleja (dinero e inventario) | C2, C3, R3 |
| C5 | Crédito, entrega, garantías, comprobante y reingreso | TAL | Compleja (dinero e inventario) | C4 |
| C6 | Pantallas de calidad, cierre, entrega y garantías; insignia y anticipo en caja | Interfaz | Compleja | Este contrato; en paralelo con C3 a C5 |
| C7 | PI-TAL-01 a 11 por la interfaz y demo de E2 | Pruebas | Compleja | Todas |

#### 15. Dudas
**De negocio. Solo las puede contestar el cliente:**
- **N1. ¿Quién revisa antes de entregar, y con qué lista?** (a) Otra persona que no hizo el trabajo (**recomendada**, BR-TAL-018). (b) El mismo mecánico: sirve a un taller de una persona, sin segunda mirada; se apaga el parámetro. La lista la entrega el negocio; sin ella se revisa con pruebas y observaciones.
- **N2. Garantía en mano de obra y en refacciones: cuánto tiempo, cuánto uso, qué excluye y qué vence primero.** El sistema nace sin ningún valor. **Recomendación:** que dé días y kilómetros u horas para cada una, y que venza lo que llegue primero. Si no responde, cada entrega se captura a mano y puede quedar sin garantía escrita; las condiciones las revisa su asesor legal.
- **N3. ¿Se entregan unidades con saldo? ¿Quién lo autoriza?** (a) Solo pagadas o a crédito (la más segura: no se da el permiso a nadie). (b) También con saldo, con autorización del gerente (**recomendada**, es lo que dice `permisos.md`). La consecuencia de (b): ese saldo no vence ni aparece en cartera, y el taller pierde la unidad como respaldo. Para cobrar después con fecha conviene el crédito.
- **N5. ¿La factura se emite siempre al entregar o cuando la piden?** **Recomendación:** cuando la piden; lo demás va a la factura global (BR-FIS-001). Emitirla siempre exige datos fiscales en recepción. Lo valida el contador.
- **N6. Qué texto firma el cliente al recibir** (conformidad, plazo para recoger, piezas cambiadas). **Recomendación:** que lo dé el negocio con su asesor legal. Mientras tanto el comprobante lleva solo los datos, y protege menos.
- **N7. ¿Se regresan al cliente las piezas usadas que se quitaron?** **Recomendación:** preguntarlo; hoy no se registra nada. Si quiere constancia, es un dato más del comprobante.

**De negocio. Las puede decidir el dueño del producto:**
- **N4. ¿Clasificar una pieza como `garantia` también pide autorización?** §7 solo la exige para cortesía y cargo interno. (a) Sí, las tres (**recomendada**): sin reclamaciones en E2 nada comprueba que haya garantía, y sería la puerta para no cobrar. (b) Solo las dos: más rápido, con ese hueco.
- **N8. ¿Quién puede cerrar?** `permisos.md` deja al asesor, al jefe y al gerente. **Recomendación:** así. Solo el jefe: más control técnico, y la unidad espera a que esté.
- **N9. Un cliente que quedó bloqueado para ventas mientras su unidad estaba en el taller.** VEN rechazaría el documento. (a) Se desbloquea, se cierra y se vuelve a bloquear (**recomendada** para E2: sin código nuevo, queda en bitácora). (b) VEN admite documentos por origen de clientes bloqueados: el trabajo ya hecho se cobra sin trámite, pero el bloqueo deja de ser parejo.

**Técnicas:**
- **T1. VEN no tiene la llave única que dice `modelo-fisico.md` §4.** `ven/0001` solo creó el índice `ix_ven_documento_origen`. **Recomendación:** columna generada `origen_vigente`, con valor solo si `origen_tipo` no es nulo ni `ven_cotizacion` y `estado = 'confirmado'`, y `uq (empresa_id, sucursal_id, origen_tipo, origen_vigente, clase)`. Debe excluir los cancelados para poder cerrar de nuevo.
- **T2. `LineaPorOrigen` no lleva costo:** la línea nacería con `costo_unitario` nulo y el reporte de márgenes dejaría fuera las refacciones del taller. **Recomendación:** agregar `decimal? CostoUnitario`, solo con `SurtidaPorOrigen`. TAL manda el promedio ponderado de las entregas netas de la línea. Se suma a la `CopiaFirme` de SPEC-TAL-002 T4; las dos se agregan antes de implementar el contrato.
- **T3. Un solo documento complementario por orden,** por la misma llave. **Recomendación:** aceptarlo en E2; lo que aparezca después es otra orden o una venta de mostrador.
- **T4. Contrato nuevo de VEN, `ISaldoDeDocumentos`:** `BloquearAsync(documentoId)` → `{ estado, total, aCredito, saldoPorPagar, version }`, con `FOR UPDATE`; `ConsultarVariosAsync(documentoIds)`, sin bloqueo, para el tablero; y `PasarSaldoACreditoAsync(documentoId, autorizacionCreditoId?)`, que bloquea el documento, llama a `ICredito.ValidarYCrearDocumentoAsync` por el saldo y a `FijarFolioAsync`, deja `a_credito = 1`, `importe_a_credito` y saldo cero, y publica `ven.documento.pagado`. Hoy el crédito solo se decide al confirmar (`ConfirmarVentaComando.ACredito`) y `CrearDocumentoPorOrigenComando` no lo lleva. **Recomendación:** esto y no un campo más al crear, porque al cerrar todavía no se sabe cómo pagará el cliente.
- **T5.** Agregar `tal.consumo_no_cobrado.autorizar` a `permisos.md`. No sirve `tal.entrega.sin_pago.autorizar`: son decisiones distintas.
- **T6. La caja no puede buscar una orden por folio:** la PC de Caja no admite `tal` y POS no puede depender de TAL. **Recomendación:** que SYN agregue `tal` a Caja y la pantalla busque con `GET /tal/ordenes?q=` antes de enviar el origen a POS; el cajero ya tiene `tal.orden.consultar`.
- **T7. Documentos del expediente por poner al día al aprobar:** `catalogo-api.md` §6 y §7 (rutas y eventos nuevos), `catalogo-tablas.md` y `modelo-fisico.md` §4 (`tal_cierre`, `tal_cierre_linea`, `tal_control_calidad_prueba`), UC-TAL-09 RE1, `arquitectura-modular.md` §5 («TAL lo escucha»), y SPEC-VEN-003 §5.1 por T1, T2 y T4.

### 6.2 Condiciones de cierre (BR-TAL-011)

| Condición | Cómo se verifica |
|---|---|
| Líneas autorizadas realizadas o canceladas con motivo | Estado de cada línea |
| Actividades terminadas o canceladas | `tal_actividad` |
| Sin reservas vivas | Consulta a INV por origen; las no surtidas se liberan en el cierre solo si su línea está cancelada |
| Consumo conciliado | Para cada refacción: consumida = cobrada + no cobrada clasificada |
| Control de calidad aprobado | Último registro con resultado "pasa", por persona distinta del ejecutor si el parámetro lo exige |
| Sin complementario pendiente | Indicador de la orden |

### 6.3 Cierre técnico y documento

```mermaid
sequenceDiagram
    participant J as Jefe de taller o asesor
    participant T as TAL
    participant V as VEN
    J->>T: Cerrar (con clasificación de consumos no cobrados)
    T->>T: Verifica condiciones
    alt Falta alguna
        T-->>J: 422 con la lista de pendientes
    else Cumple
        T->>T: Orden → Terminada; fija cantidad cobrada por línea
        T->>V: Crear documento (origen: orden; refacciones como surtidas por origen; anticipos)
        V-->>T: Documento y saldo por pagar
        T->>T: Guarda referencia; Orden → Lista para entrega
        T-->>J: Documento generado
    end
    Note over J,V: Una sola transacción. Sin movimientos de inventario.
```

Qué entra al documento:

| Línea de la orden | Cantidad cobrada |
|---|---|
| Mano de obra realizada | La autorizada y realizada |
| Refacción | Consumida neta menos lo clasificado como no cobrado |
| Concepto (cargo por diagnóstico) | La autorizada |
| Línea rechazada o cancelada | Cero; no entra |

Si no hay nada que cobrar (rechazo sin cargo, garantía total), no se crea documento y la orden pasa directamente a Lista para entrega.

### 6.4 Pago y entrega

VEN o POS publican `ven.documento.pagado`. TAL lo escucha y marca la orden como pagada. La entrega procede si: el documento no tiene saldo; o el saldo está a crédito en FIN; o existe una autorización de entrega con saldo (`tal.entrega.sin_pago.autorizar`); o no hubo documento. Al entregar se crean las garantías, la orden pasa a Entregada y se publica `tal.orden.entregada`.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Orden En control de calidad para registrar la revisión | BR-TAL-002 | 409 |
| Quien revisa no ejecutó, si el parámetro lo exige | BR-TAL-018 | 422 `BR-TAL-018` |
| Condiciones de cierre | BR-TAL-011 | 422 `BR-TAL-011` con detalle |
| Clasificación obligatoria de todo consumo no cobrado; cortesía y cargo interno con autorización | BR-TAL-021 | 422 o 428 |
| Documento principal único por orden | BR-TAL-012 | Se devuelve el existente |
| Condición de pago para entregar | BR-TAL-013 | 422 `BR-TAL-013` o 428 |
| Lectura de salida no menor que la de ingreso | — | 422 |
| Aceptación del cliente en la entrega, salvo motivo registrado | — | 422 |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Cierre solicitado dos veces | Idempotente: devuelve el documento existente |
| Tras el cierre se descubre un trabajo o pieza sin cobrar | Documento **complementario** con el mismo origen y clase `complementario`, con autorización; nunca se edita el principal |
| Tras el cierre se descubre algo cobrado de más | Devolución sobre el documento de venta (SPEC-VEN-003). Para refacciones surtidas por origen, la devolución comercial no reingresa inventario; el reingreso físico, si existe, es una devolución de taller |
| El cliente paga y no recoge | La orden sigue en Lista para entrega, con alerta en el tablero |
| Cancelación del documento de venta de una orden | Solo antes de la entrega y con autorización; la orden regresa a Terminada y puede generar un documento nuevo, porque el anterior ya no está vigente |
| Calidad no pasa | La orden vuelve a En proceso; se crea una actividad de retrabajo |

## 9. Seguridad

Los permisos de la sección 5.1. La autorización de entrega con saldo y la clasificación como cortesía exigen un autorizador distinto del solicitante (BR-CORE-011). Todo queda en la bitácora de la orden y en la general.

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Cada condición de cierre por separado; cálculo de cantidad cobrada; decisión de generar o no documento; vigencia de garantías |
| Integración | Cierre con documento y anticipo aplicado; cierre repetido; ningún movimiento de inventario en cierre ni en cobro; entrega bloqueada sin pago; entrega a crédito; documento complementario; cancelación del documento y regeneración |
| Aceptación | AC-TAL-10, 11, 12, 13, 14, 18, 20; AC-VEN-10 |
| De extremo a extremo | Los dieciocho pasos de D-15 §8 (`09-testing/pruebas-integracion.md`, PI-TAL-01) |

## 11. Plan técnico

| Elemento | A crear |
|---|---|
| Entidades | `ControlCalidad`, `ConsumoNoCobrado`, `EntregaUnidad`, `Garantia`; métodos de `Orden`: `VerificarCondicionesCierre`, `CerrarTecnicamente`, `MarcarPagada`, `Entregar` |
| Contratos de entrada y salida | `ControlCalidadPeticion`, `CondicionesCierreRespuesta`, `CerrarOrdenPeticion`, `CerrarOrdenRespuesta`, `EntregarOrdenPeticion`, `GarantiaElemento` |
| Casos de uso | `RegistrarControlCalidad`, `ConsultarCondicionesCierre`, `CerrarOrden`, `EntregarOrden`, `AlPagarseDocumento` (manejador de evento) |
| Contratos usados | `Ventas.Contratos.IDocumentosPorOrigen`, `IAnticipos`; `Inventarios.Contratos.IReservas`; `Finanzas.Contratos.ICredito` (opcional) |
| Modifica en VEN | Operación de creación por origen, líneas surtidas por origen, clase de documento, evento `ven.documento.pagado` (SPEC-VEN-003) |
| Rutas (DEC-067) | grupo `Calidad`; acciones `cerrar` y `entregar` en grupo `Ordenes`; grupo `Garantias` |
| Eventos | `tal.orden.terminada`, `tal.orden.entregada`, `tal.garantia.otorgada` |
| Migraciones | Las cuatro tablas; lista de verificación de calidad semilla; parámetros (revisión independiente, garantías por defecto) |
| Interfaz | Pantalla de control de calidad; panel "listo para cerrar" con condiciones en verde o rojo; clasificación de consumos no cobrados; pantalla de entrega con firma; sección de garantías en el expediente; en caja, las órdenes aparecen en pendientes de cobro |
| Pruebas | Las de la sección 10 |

Orden de implementación: 1) control de calidad; 2) condiciones de cierre; 3) contrato con VEN (requiere SPEC-VEN-003); 4) cierre con documento; 5) evento de pago; 6) entrega; 7) garantías; 8) complementario y casos de corrección; 9) prueba de extremo a extremo.

## 12. Preguntas abiertas

Cada una está desarrollada, con recomendación y consecuencias, en las dudas N de §6.1; las de esta lista se conservan como origen.

1. ¿Quién revisa antes de entregar? (pregunta 10 al negocio).
2. Garantías por defecto en mano de obra y refacciones (pregunta 7).
3. ¿Se entregan unidades con saldo? ¿Quién lo autoriza?
4. ¿La factura se emite siempre al entregar o a solicitud?

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
