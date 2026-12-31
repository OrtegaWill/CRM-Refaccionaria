# SPEC-VEN-001 — Precio, descuento y venta de mostrador

| | |
|---|---|
| Módulo | VEN (usa INV y FIN por contrato; POS la orquesta para el cobro) |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-CAT-001, SPEC-TER-001, SPEC-INV-001, SPEC-CORE-002. Opcional: SPEC-FIN-001 (crédito). SPEC-POS-001 depende de esta, no al revés |
| Decisiones | ADR-005, ADR-011; DEC-008 (descuentos, confirmada) |

## 1. Objetivo

Confirmar una venta correcta de una sola vez: precio de la lista del cliente, un solo descuento (el mayor), existencia validada, pago registrado e inventario actualizado, todo o nada.

## 2. Alcance

Incluye: cálculo de precio, descuento e impuestos; reglas de descuento por cliente y manual; captura; manejo de faltantes; excepciones de precio con autorización; confirmación atómica; venta a crédito; copia de datos en el documento.

No incluye: cotizaciones (SPEC-VEN-002); cancelación, devolución, anticipos y documentos de otro origen (SPEC-VEN-003); descuentos por producto, categoría, volumen y promoción (V1: la tabla y el algoritmo ya los admiten).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-004 a 008, 016, 019; FR-POS-002, 003 |
| Reglas | BR-VEN-003 a 008; BR-CAT-002, 006, 007; BR-INV-009; BR-POS-001; BR-FIN-002 |
| Historias | US-VEN-001 a 006 |
| Casos de uso | UC-VEN-01, UC-VEN-03 |
| Criterios de aceptación | AC-VEN-01 a 05, 07; AC-INV-04, 05; AC-FIN-01; CP-VEN-50; AC-VEN-T10 (§11.1) |

## 4. Entidades

`ven_documento`, `ven_documento_linea`, `ven_regla_descuento`, `pos_venta_espera`. Diccionario de datos §8 y §9.

`ven_regla_descuento`: `tipo` (producto, categoría, volumen, promoción), `concepto_id` o `categoria_id`, `cantidad_minima`, `porcentaje`, `vigente_desde`, `vigente_hasta`, `activa`. El descuento por cliente vive en `ter_condicion_cliente`.

## 5. Algoritmo de precio y descuento

Para cada línea, con el cliente y la fecha de la operación:

1. **Precio de lista**: el precio vigente del concepto en la lista del cliente; si el cliente no tiene lista, la lista por defecto de la empresa.
2. **Candidatos de descuento**: por cliente (si está vigente y bajo su tope), por producto, por categoría, por volumen (si la cantidad alcanza el mínimo), por promoción vigente y el manual capturado.
3. **Elección**: el de mayor porcentaje. En empate, gana el primero en este orden: promoción, volumen, producto, categoría, cliente, manual. Se guarda su tipo.
4. **Límite del manual**: si el manual es el elegido y supera el límite del rol, requiere autorización.
5. **Margen**: si el precio resultante deja un margen menor al mínimo del concepto o de su categoría, requiere autorización. Margen = (precio sin impuesto − costo promedio) ÷ precio sin impuesto.
6. **Impuestos y redondeo**: según la configuración de la empresa (precio con impuesto incluido o desglosado); sin redondear por línea (DEC-142): el documento suma los importes de las líneas tal cual y solo el total que se cobra se lleva a centavos, mitad hacia arriba.

El orden de desempate del paso 3 y la fórmula del margen quedan **confirmados** (DEC-204, SC-021); las fuentes no los definían. El tope del descuento por cliente se interpreta como porcentaje máximo; si el negocio lo entiende como monto acumulado, cambia el paso 2.

Este cálculo es un contrato (`ICalculoPrecios`) que también usan cotizaciones y el presupuesto del taller, para que el precio sea el mismo en todos los documentos.

## 6. API

| Operación | Ruta | Permiso |
|---|---|---|
| Calcular | `POST /ven/precios/calcular` | `ven.venta.crear` |
| Confirmar documento sin cobro inmediato (a crédito o pendiente de cobro) | `POST /ven/documentos` | `ven.venta.crear` |
| Confirmar venta de mostrador con cobro | `POST /pos/ventas` (ruta de POS; ver SPEC-POS-001) | `ven.venta.crear` y `pos.cobro.registrar` |
| Consultar | `GET /ven/documentos`, `/{id}` | Lista: `ven.venta.crear` (solo las propias) o `rep.ventas.consultar` (todas). Folio exacto: `ven.venta.crear`. Detalle de una venta ajena: `rep.ventas.consultar`, `pos.cobro.registrar`, `ven.devolucion.registrar` o `ven.venta.cancelar`. |
| Venta en espera | `POST`, `GET`, `DELETE /pos/ventas-espera` | `ven.venta.crear` |
| Reglas de descuento | `GET`, `POST`, `PUT /ven/reglas-descuento` | `cat.precio.administrar` |

Contrato de la confirmación en `04-architecture/catalogo-api.md` §5. **Dirección de la dependencia**: POS depende de VEN, nunca al revés (`04-architecture/arquitectura-modular.md` §3). Por eso la venta de mostrador con cobro la orquesta POS: abre la transacción, pide a VEN confirmar el documento por su contrato `IConfirmacionVentas`, registra los pagos en el turno y le informa a VEN el importe pagado por `IPagosDeDocumento`. VEN nunca llama a POS. La petición puede traer por línea la decisión de faltante: `"faltante": "vender_disponible" | "quitar" | "autorizar_negativo"`.

### 6.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §5 a §10. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. El diccionario de datos solo detalla `ven_documento` y `ven_documento_linea`; el resto de los objetos (reglas de descuento, respuestas de cálculo, contratos en proceso) se propone aquí a partir de FR-VEN-004 a 008, 016 y 019 y de FR-POS-002 y 003, y se confirma al escribir el modelo físico. Las dudas están numeradas al final de esta sección (T = técnica, N = de negocio). La venta en espera (`/pos/ventas-espera`) se define en SPEC-POS-001 §5.1, porque su tabla es de POS. La numeración es 6.1 y no 5.1 porque en esta especificación la API es la sección 6.

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200.
- **`PUT`:** solo las reglas de descuento lo tienen y exige `version` (409 `core.version_obsoleta` si es vieja). Un documento confirmado no se edita ni se borra (BR-CORE-005): `PUT`, `PATCH` y `DELETE` sobre `/ven/documentos` responden 405 `core.ruta.metodo_no_permitido`. Se corrige con cancelación o devolución (SPEC-VEN-003).
- **Idempotencia (regla dura 11):** toda escritura acepta `Idempotency-Key` (1 a 64 caracteres), con las reglas de SPEC-CORE-002 §5.1: misma clave y mismo cuerpo, la respuesta guardada con el mismo código y cuerpo; misma clave con otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. Un 428 no se guarda; sí se guarda el primer 2xx o 4xx definitivo (un 422 también). **Consecuencia para la terminal: una clave nueva por cada intento con cuerpo distinto; la misma clave solo para repetir exactamente el mismo cuerpo o para reenviar tras un 428.** Además de la clave, la base impide el duplicado por documento (ver «Identificadores de la terminal»).
- **Fechas, importes y cantidades:** fechas ISO 8601 con zona; las fija el servidor (`IReloj`), una sola `fechaOperacion` por petición para todas las líneas. Los **importes** de línea llevan hasta seis decimales y los totales del documento, dos (BR-CAT-006, DEC-142); los **precios unitarios**, el costo y las **cantidades**, cuatro (`modelo-fisico.md` §2); los porcentajes, hasta cuatro. La moneda va en campo aparte (`moneda`; en E1 solo MXN, DEC-116). Los enumerados viajan en camelCase: la decisión de faltante es `venderDisponible`, `quitar` o `autorizarNegativo` (el texto de §6 las escribe con guion bajo; prevalece la convención).
- **Aislamiento (regla dura 4):** documentos de una empresa y una sucursal que salen de la sesión; las reglas de descuento son de la empresa. Ninguna ruta ni cuerpo acepta `empresaId`, `sucursalId`, `vendedorId`, `turnoId` ni `usuarioId`: el vendedor es el usuario de la sesión y el turno lo resuelve POS. Un recurso de otra sucursal o empresa responde 404 `core.no_existe`.
- **Bitácora (BR-CORE-003):** confirmación de documento, toda excepción autorizada (con `autorizacionId`) y el alta y cambio de reglas de descuento, con valor anterior y nuevo, sin secretos.
- **Eventos (en la misma transacción):** `ven.documento.confirmado`, `ven.documento.saldo_actualizado` y `ven.documento.pagado` (cuerpo abajo; DEC-139). No hay evento de reglas de descuento ni de venta en espera.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 409 `core.version_obsoleta`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`. Los errores de regla llevan como `codigo` el de la regla (`BR-…`) cuando existe y `ven.…` en los demás casos. Los datos extra de un error (`lineas`, `calculo`) van al nivel del error, no dentro de `detalle` (DEC-129 punto 8).
- **Costo (§10):** `costoUnitario` y `margen` de una línea solo se devuelven con `cat.costo.consultar`; sin él se omiten (no vienen en `null`). La respuesta de cálculo nunca trae el costo.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz, de taller ni fiscal. El origen de un documento viaja como texto opaco `modulo.entidad`.
- **Dependencias (regla dura 3):** VEN nunca llama a POS. El `turnoId` que VEN guarda en el documento es un dato opaco que le entrega POS, sin llave foránea.

**Identificadores de la terminal (T1)**
- La terminal genera, por cada intento de venta, un `documentoId` y un `lineaId` por línea (UUID versión 7, ADR-004) y los conserva en su diario local antes de enviar. El servidor los usa como `id` del documento y de las líneas. Sirven para tres cosas: ligar autorizaciones a algo que aún no existe, impedir duplicados aunque cambie la clave de idempotencia y recuperar el resultado si se perdió la respuesta.
- Un `documentoId` que ya existe con el mismo contenido devuelve lo guardado, sea cual sea la clave; con otro contenido responde 409 `ven.documento.ya_confirmado` con `{ documentoId, folio }` al nivel del error. Un `lineaId` repetido dentro de la petición, o ya usado por otro documento, es 422 `core.datos_invalidos`.

**Cantidad capturada en el mostrador (IT-367; DEC-219 H-31 B).** Regla de la pantalla; no cambia el contrato ni las reglas del servidor, y no limita precios ni importes.
- Un entero escrito con 8 dígitos o más en «Cantidad» (los ceros por delante cuentan) no se acepta: es un código leído. Siete dígitos o menos, y un número con punto decimal, no entran en esta regla.
- La pantalla avisa en el campo. La línea conserva la cantidad que tenía antes de empezar a escribir: no se queda con los primeros dígitos del código. Lo que otra lectura haya sumado entretanto se conserva.
- Con el Enter (el fin de lectura del lector) el foco se queda en el campo y lo escrito queda seleccionado, para sobrescribirlo con el teclado. Mientras el aviso esté, nada sale del ticket (cobrar, dejar pendiente, en espera o cotizar).

**Calcular** (`POST /ven/precios/calcular`; `ven.venta.crear` o `ven.cotizacion.crear`, porque el asesor de servicio cotiza sin vender). Es de solo lectura: no escribe nada, no pide idempotencia, no crea solicitudes de autorización y nunca responde 428.
- **Cuerpo (`CalcularPreciosPeticion`):** `{ clienteId?, cotizacionId?, lineas: [ { lineaId?, conceptoId, cantidad, almacenId?, precioManual?, descuentoManual?, cotizacionLineaId? } ], incluirExistencia? }`. Sin `clienteId` se usa el cliente «público en general» de la empresa (BR-TER-005). `incluirExistencia` es verdadero por omisión si INV está habilitado.
- **Responde 200 (`CalculoDePrecios`):** `{ fechaOperacion, moneda, preciosConImpuesto, lineas: [ LineaCalculada ], totales: { subtotal, descuentoTotal, impuestos, total } }`.
- **`LineaCalculada`:** `{ lineaId, conceptoId, tipo, codigo, nombre, unidad: { clave, nombre }, cantidad, listaPrecioId, precioLista, descuentos: [ { tipo, porcentaje, aplicado, motivoNoAplicado? } ], descuento: { tipo, porcentaje, monto }, precioAplicado, importeBruto, base, impuestos: [ { clave, nombre, tasa, monto } ], importe, existencia?: { almacenId, disponible }, faltante?: { cantidad }, requiereAutorizacion: [ { accion, valorSolicitado, unidad, limiteUsuario } ], advertencias: [ { codigo, mensaje } ] }`.
  - `descuentos` lista los candidatos del paso 2 de §5 con el que ganó marcado `aplicado: true`; `motivoNoAplicado` es `noEsElMayor`, `fueraDeVigencia` o `sobreTope`. `descuento` es el elegido (`tipo: "ninguno"` si no hay).
  - `requiereAutorizacion` le dice a la terminal qué excepciones pedirá la confirmación, para avisar antes. No revela el costo (ver la tabla de autorizaciones).
  - `advertencias`: `ven.precio.cambio_de_lista` cuando la cotización o la venta en espera de origen traía otro precio.
- **Errores:** 404 `core.no_existe` (cliente, concepto o cotización de otra empresa); 422 `ven.concepto.no_valido`, `ven.concepto.inactivo`, `ven.precio.sin_precio` (el concepto no tiene precio vigente en la lista del cliente ni en la de la empresa; `detalle` nombra la línea); 422 `BR-VEN-004` (la línea trae `precioManual` y `descuentoManual` a la vez); 403 `core.permiso.denegado` (descuento manual sin `ven.descuento.manual`, precio manual sin `ven.precio.modificar`).
- **Reglas del cálculo (precisan §5):**
  - La lista es la del cliente (`CondicionesDeCliente.ListaPrecioId`) y, si no tiene, la lista por defecto de la empresa; el precio sale de `IPrecios.CopiaParaLaLineaAsync` con la `fechaOperacion`.
  - **Un solo descuento por línea, el mayor** (regla dura 7): candidatos por cliente, producto, categoría, volumen, promoción y manual; gana el de mayor porcentaje; no se suman. El manual solo gana si es **estrictamente mayor** que los demás. En empate gana el primero del orden confirmado (DEC-204): promoción, volumen, producto, categoría, cliente, manual.
  - **Cliente:** el descuento del cliente es candidato solo si `fechaOperacion` está en `[DescuentoDesde, DescuentoHasta]` y su porcentaje no supera `DescuentoTope`; sobre el tope **no se aplica** (BR-VEN-005; no se recorta al tope, duda N14).
  - **Precio manual:** `precioManual` sustituye al precio de lista de esa línea (tipo de precio `manual`) y **excluye todo descuento** en ella, automático o manual (duda N6). Trae el precio unitario con el impuesto en la misma forma que la lista.
  - **Descuento manual:** porcentaje mayor que 0 y hasta 100. Si resulta el elegido y supera el límite del usuario en `ven.descuento.manual` (`PermisoConcedido.Limite`), la línea necesita `ven.descuento.autorizar`. Un permiso sin límite es sin tope: la semilla de roles lleva límite 0 hasta que el negocio dé los valores (duda N1).
  - **Margen:** se evalúa solo en productos con costo promedio mayor que cero y con margen mínimo definido para el concepto o su categoría; margen = (precio unitario sin impuesto − costo promedio) ÷ precio unitario sin impuesto, con el precio ya descontado. Menor que el mínimo exige `ven.margen.autorizar` (DEC-148). La fórmula está confirmada (DEC-204).
  - **Faltante:** con INV habilitado y `manejaExistencias`, `faltante.cantidad = cantidad − disponible` si es positivo. Servicios y conceptos no manejan existencias (BR-CAT-005): nunca hay faltante ni movimiento.

**Impuestos y redondeo** (BR-CAT-006, BR-CAT-007; DEC-142). Nada se lleva a centavos por línea: `redondear6` deja un importe de línea con los seis decimales con que se guarda y `redondear2` lleva a centavos los totales del documento. Ambos a la mitad hacia arriba, lejos del cero (`AwayFromZero`); la validación del contador de FIS sobre el método queda como duda T3. Así está programado (`Ventas.Dominio/CalculadoraDePrecios.cs`; casos `DEC_142_…` en `Pruebas/Unitarias/Ventas/CalculadoraDePreciosPruebas.cs`).
- `importeBruto = redondear6(cantidad × precio)`, donde `precio` es el de lista o, si la línea lo trae, el manual.
- `importe` de la línea (lo que paga el cliente por ella) `= redondear6(cantidad × precio × (1 − descuento ÷ 100))` y `descuento.monto = importeBruto − importe`. Con el precio de lista con impuesto, `importe` ya lo incluye.
- **Precio con impuesto incluido** (`preciosConImpuesto: true`): `base = redondear6(importe × 100 ÷ (100 + Σ tasas))`; cada impuesto a partir del segundo es `redondear6(importe × tasa ÷ (100 + Σ tasas))` y el primero es `importe − base − Σ de los demás`, de modo que **`base + Σ impuestos = importe` siempre**. `total de línea = importe`. **Desglosado:** `base = importe`, cada impuesto es `redondear6(base × tasa ÷ 100)` y `total de línea = base + Σ impuestos`.
- **Documento:** `total = redondear2(Σ total de línea)`, `impuestos = redondear2(Σ monto de impuestos de las líneas)`, `descuentoTotal = redondear2(Σ descuento.monto)` y `subtotal = total − impuestos`, para que `total = subtotal + impuestos` siempre. Se suman los importes de las líneas tal cual y se redondea una sola vez; nunca se suman centavos ya redondeados por línea. FIS no recalcula el total de la venta (el cuadre en centavos del comprobante está en DEC-166 y SPEC-FIS-001 §6.1).
- `precioAplicado` (4 decimales) es informativo: `redondear4(importe ÷ cantidad)`. El importe es lo que manda.
- `preciosConImpuesto` es el de la lista usada (DEC-116 punto 1; duda T4); el documento guarda esa copia.
- **Tabla de casos obligatoria de las pruebas unitarias:**

| Caso | Entrada | Resultado |
|---|---|---|
| Desglosado | lista 100.0000, cantidad 3, promoción 12 %, IVA 16 % | línea: bruto 300, importe 264, descuento 36, base 264, impuesto 42.24, total 306.24; documento: subtotal 264.00, descuento 36.00, impuestos 42.24, total 306.24 |
| Incluido | lista 19.9900, cantidad 3, cliente 8 %, IVA 16 % | línea: bruto 59.97, importe 55.1724, descuento 4.7976, base 47.562414, impuesto 7.609986; documento: subtotal 47.56, descuento 4.80, impuestos 7.61, total 55.17 |
| Conciliación | 10 líneas de 0.10 con IVA incluido | cada línea: base 0.086207 e impuesto 0.013793; documento: subtotal 0.86, impuestos 0.14, total 1.00 (redondear por línea daría 0.90 y 0.10: prohibido) |
| Suma exacta | 3 líneas de 0.335 sin impuestos; y 7 líneas de 1.03 desglosadas con IVA 16 % | total 1.01 (no 1.02); y subtotal 7.21, impuestos 1.15, total 8.36 |
| Empate | cliente 8 %, producto 8 %, manual 8 % | gana producto; manual no gana nunca un empate |

**Confirmar** (`POST /pos/ventas` con cobro; `POST /ven/documentos` sin cobro inmediato). La misma ruta de VEN y la de POS comparten cuerpo; la de POS agrega `pagos` (SPEC-POS-001 §5.1).
- **Cuerpo (`ConfirmarVentaPeticion`):** `{ documentoId, clienteId?, cotizacionId?, lineas: [ { lineaId, conceptoId, cantidad, almacenId?, precioManual?, descuentoManual?, faltante?, cotizacionLineaId?, autorizacionIds?: [id] } ], totalEsperado, aCredito, autorizacionCreditoId?, observaciones? }`. `aCredito` es falso por omisión. Cambia respecto del ejemplo de `catalogo-api.md` §5: la terminal ya no envía `precioUnitario` ni `descuento` calculados (el servidor recalcula siempre, §10) sino `totalEsperado`, el total que el cliente vio; y una línea puede traer hasta tres autorizaciones (descuento, precio y margen).
- **Modos:** `POST /ven/documentos` con `aCredito: false` deja el documento **pendiente de cobro** (saldo igual al total; la salida de inventario ocurre al confirmar, duda N8); con `aCredito: true` y sin pagos, todo el total queda a crédito. Con pagos (por POS), `aCredito: true` significa que lo no pagado queda a crédito.
- **Orden de evaluación (el primer fallo responde; los 422 van antes que los 428 para no pedir una autorización que luego no sirva):**
  1. Permiso `ven.venta.crear` (y los de POS); módulo habilitado.
  2. Idempotencia; `documentoId` ya existente (409).
  3. Turno y forma de los pagos (los valida POS, antes de llamar a VEN).
  4. Cliente: inexistente, inactivo o sin rol de cliente, 422 `ven.cliente.no_valido`; con `bloqueadoVentas`, 422 `ven.cliente.bloqueado` (§8 cita BR-TER-002 y BR-CAT-004, que no dicen eso; son códigos propios). Conceptos activos: 422 `ven.concepto.inactivo`. `lineas` vacío: 422 `ven.documento.sin_lineas`. Almacén de salida: el de la línea o el parámetro `ven.almacen_venta`; sin ninguno, 422 `ven.almacen.no_definido` (duda N5).
  5. Cálculo (reglas de «Calcular»). Si `totalEsperado` no es igual al total calculado, 422 `ven.calculo.desactualizado` con `calculo` (el mismo objeto de «Calcular») al nivel del error: la terminal muestra la diferencia y pide confirmar con otra clave (§9, cambio de lista entre la captura y la confirmación). Con `cotizacionId`, los precios son los de la cotización mientras esté vigente (SPEC-VEN-002 §5.1).
  6. Pagos contra total: sin crédito, lo pagado debe cubrir el total y cualquier excedente debe salir del efectivo recibido (si no, 422 `ven.documento.pagos_distintos_del_total` o `ven.documento.cambio_mayor_al_efectivo`); con crédito, lo pagado debe ser menor que el total.
  7. Faltantes: línea con `faltante.cantidad` y sin decisión, 422 `BR-VEN-003` con `lineas: [ { lineaId, conceptoId, solicitada, disponible, almacenId } ]` y `negativoPermitido` (booleano): solo dice si la terminal puede ofrecer `autorizarNegativo`; con `false` o sin el campo no la ofrece (AC-INV-06), y no revela nada más del parámetro. Por origen (SPEC-VEN-003) es siempre `false`. `venderDisponible` vende `min(cantidad, disponible)`; `quitar` excluye la línea del documento; `autorizarNegativo` con el parámetro `inv.negativo_permitido` apagado es 422 `BR-INV-006` (no se ofrece autorización, AC-INV-06). Cualquier otro valor: 422 `core.datos_invalidos` (traspaso y anticipo llegan con sus módulos, FR-VEN-006). Si una decisión cambia el total, vale lo del paso 5 sobre `totalEsperado`: la terminal ya conoce el disponible por el 422 anterior o por `calcular`.
  8. Autorizaciones, **un 428 por vez**, en el orden de las líneas recibidas y, dentro de la línea, descuento, precio y margen; al final, crédito. Cada una se consume con `IAutorizaciones.ExigirAsync`; la de existencia negativa la pide INV al registrar la salida y revierte toda la operación.
  9. Efectos (abajo).
- **Responde 201 (`VentaConfirmadaRespuesta`)** con `Location: /api/v1/ven/documentos/{id}`: `{ id, folio, estado: "confirmado", moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total, aCredito, importeACredito, importePagado, cambio, saldoPorPagar, lineas: [ { lineaId, cantidad, importe } ], version }`. `lineas` trae la cantidad efectivamente vendida (puede ser menor que la pedida con `venderDisponible`). En `/pos/ventas` agrega `pagos` y `turnoId`. Los ejemplos del catálogo (`folio: "A-000123"`, `cambio: 185.76`) se conservan.
- **Errores propios:** 409 `ven.documento.ya_confirmado`; 422 `ven.calculo.desactualizado`; 422 `BR-VEN-003`; 422 `BR-INV-006`; 422 `BR-VEN-004`; 422 `core.autorizacion.no_valida`; 422 `ven.credito.cliente_no_identificado` (a crédito al público en general); 422 `ven.credito.modulo_no_disponible` (FIN deshabilitado); 428 de las autorizaciones; 422 de cotización (SPEC-VEN-002 §5.1); 422 `BR-POS-001` y `BR-POS-002` los emite POS.

**A qué queda ligada cada autorización (BR-CORE-004, DEC-125)**. Una autorización sirve una vez, para su valor exacto, su unidad y su documento. Si el cajero cambia el valor (otro porcentaje, otra cantidad), pide una nueva. Se consume dentro de la transacción de la venta: si la venta falla y se revierte, la autorización sigue sin usarse (duda T7).

| Excepción | `accion` | Documento (`documentoTipo` / `documentoId`) | `valorSolicitado` y `unidad` | `limiteUsuario` |
|---|---|---|---|---|
| Descuento manual sobre el límite del rol | `ven.descuento.autorizar` | `ven.documento_linea` / `lineaId` | el porcentaje manual, `porcentaje` | el límite del usuario en `ven.descuento.manual` |
| Precio manual distinto de la lista | `ven.precio.autorizar` | `ven.documento_linea` / `lineaId` | la diferencia contra la lista en valor absoluto, `porcentaje` | el límite del usuario en `ven.precio.modificar` |
| Precio bajo el margen mínimo | `ven.margen.autorizar` (DEC-148) | `ven.documento_linea` / `lineaId` | el precio unitario sin impuesto, `importe` | 0 (no se da el mínimo: revelaría el costo, duda T9) |
| Crédito: sin disponible o con saldo vencido | `fin.credito.autorizar_excedente` | `ven.documento` / huella de `documentoId` y del cliente (DEC-219) | el importe a crédito, `importe` | el crédito disponible (0 si hay vencido) |
| Salida sin existencia | `inv.negativo.autorizar` | `ven.documento_linea` / `lineaId` | la cantidad faltante, `cantidad` | 0 |

En cotizaciones, el documento de las tres primeras filas es `ven.cotizacion_linea` (SPEC-VEN-002 §5.1). Todos los 428 llevan `motivoRequerido: true`. Quien solicita no se autoriza a sí mismo salvo el parámetro de CORE (BR-CORE-011). Cada autorización se guarda en la línea con su autorizador (BR-VEN-007).

**Efectos de la confirmación, bloqueos y atomicidad (BR-VEN-008, regla dura 11)**
- **Una sola transacción abierta por quien recibe la petición** (VEN en `/ven/documentos`; POS en `/pos/ventas`). `IConfirmacionVentas` nunca abre ni cierra una transacción propia: participa de la que está en curso (ADR-005). Todo lo siguiente se confirma junto o no existe nada: el registro de idempotencia, la reserva consumida y la salida de inventario, el documento por cobrar, el folio, el documento y sus líneas, los pagos de POS, la bitácora y los eventos de la bandeja de salida. Fuera de la transacción solo quedan las solicitudes de autorización (que nacen en la suya propia, CORE) y la impresión.
- **Orden de los efectos, que es también el orden de bloqueo** (el mismo en las tres especificaciones, para evitar interbloqueos): 1) la cotización de origen, si hay (`FOR UPDATE`); 2) INV: `RegistrarSalidas` de todas las líneas con existencias en una sola llamada, `tipo: salida_venta`, `origen: { tipo: "ven.documento_linea", documentoId, lineaId }`, con la `autorizacionId` de negativo de la línea si la hay; lo bloquea en el orden de INV (primero `inv_costo`, luego `inv_saldo`, por identificador); 3) FIN: validar crédito y crear el documento por cobrar, si hay parte a crédito; 4) el folio; 5) se inserta el documento y las líneas (necesita el folio y el `costoUnitario` que devolvió INV); 6) bitácora y eventos; 7) en POS, los pagos y `IPagosDeDocumento`. **El folio se asigna casi al final** para sostener el bloqueo de la serie el menor tiempo posible; el diagrama de §7 lo pone antes de las salidas, y el resultado observable es el mismo.
- **Líneas surtidas por origen** (`surtidaPorOrigen`, BR-VEN-011) y servicios no llaman a INV.
- **Sin INV o sin FIN** (§9): no se validan existencias ni crédito y no hay movimientos; `aCredito: true` es 422 `ven.credito.modulo_no_disponible`.
- **Folio:** `IFolios.SiguienteAsync(sucursalId, "ven.documento")` (DEC-158); la serie se da de alta en CORE y su prefijo y longitud son del negocio (duda N13). La confirmación fallida no consume folio (BR-CORE-006). Dos terminales confirmando a la vez se serializan en la fila de la serie.
- **Última pieza:** dos confirmaciones sobre el mismo saldo se serializan en INV; la segunda recalcula el disponible, recibe 422 `BR-VEN-003` con **solo esa línea** en `lineas` y **no se guarda ninguna de las demás**: todo o nada. La terminal ofrece las opciones de faltante y reenvía con otra clave.
- **Documento a medias:** no existe. Una falla en cualquier paso (INV, FIN, folio, pago, evento) revierte todo; AC-VEN-04 se prueba inyectando la falla entre el pago y la última salida. Un documento pendiente de cobro es un documento completo con saldo, no una venta a medias.

**Si se pierde la respuesta**
1. La terminal reintenta con la **misma** clave y el mismo cuerpo: recibe el mismo 201, con el mismo folio y cambio, sin duplicar nada (UC-VEN-01 RE1).
2. Si reinició y perdió la clave: consulta `GET /ven/documentos/{documentoId}` con el id de su diario local. 200 es que se confirmó (imprime el comprobante); 404 es que no, y puede reenviar.
3. Si reenvía con clave nueva un `documentoId` ya confirmado con el mismo contenido, devuelve la venta guardada; con otro contenido, 409 `ven.documento.ya_confirmado`.
4. La respuesta guardada por la clave dura lo que fije CORE (24 horas de prueba); el 409 por `documentoId` no caduca (duda T8).

**Consultar** (`ven.venta.crear` o `rep.ventas.consultar`)
- **`GET /ven/documentos?folio&clienteId&estado&desde&hasta&pendienteDeCobro&aCredito&pagina&tamano&orden`;** por omisión de lo más reciente a lo más antiguo. Elemento: `{ id, folio, estado, cliente: { id, nombre }, vendedor: { id, nombre }, total, saldoPorPagar, aCredito, creadoEn }`. Sin `rep.ventas.consultar` la lista trae solo los documentos del usuario; la búsqueda por `folio` exacto está permitida a quien tiene `ven.venta.crear` (devoluciones por folio). **`GET /ven/documentos/{id}`** de un documento cuyo vendedor no es el usuario exige `rep.ventas.consultar`, `pos.cobro.registrar` (cobro de pendientes en caja), `ven.devolucion.registrar` o `ven.venta.cancelar` (devolución o cancelación por folio); sin ninguno, 403 con el permiso `rep.ventas.consultar` en la forma de error de siempre. Un documento que no existe o es de otra sucursal o empresa responde 404, antes de mirar el vendedor (BR-CORE-001). DEC-351 (2).
- **`GET /ven/documentos/{id}` (`DocumentoVentaDetalle`):** `{ id, folio, estado, clase, origen: { tipo, id }, cliente: { id, nombre }, vendedor: { id, nombre }, turnoId, moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total, aCredito, importeACredito, saldoPorPagar, lineas: [ { id, conceptoId, tipo, codigo, descripcion, unidad: { clave, nombre }, cantidad, listaPrecioId, precioLista, descuento: { tipo, porcentaje, monto }, precioAplicado, base, impuestos: [ { clave, nombre, tasa, monto } ], importe, costoUnitario*, margen*, almacenId, surtidaPorOrigen, cantidadDevuelta, autorizaciones: [ { accion, autorizacionId, autorizador: { id, nombre }, heredada } ] } ], version, creadoEn }`. El asterisco es costo (§10). Los pagos no viajan aquí: son de POS y se ven en el comprobante.
- **Copia de lo vendido (BR-VEN-007):** al confirmar se guardan en la línea el código, la descripción, la unidad (clave y nombre), el tipo, el precio de lista y su lista, el tipo, porcentaje y monto del descuento, cada impuesto con clave, nombre, tasa y monto, el autorizador de cada excepción y el costo; en el documento, el nombre del cliente y `preciosConImpuesto`. Cambiar después el concepto, su precio, sus impuestos o el cliente no toca el documento ni su reimpresión (AC-VEN-05). El nombre de la copia es el de `CopiaDeLoVendido`; si el contrato no trae la unidad ni la categoría, se amplía (duda T2).
- **Estados:** `confirmado` y `cancelado`. «Pendiente de cobro» y «pagado» se derivan del saldo; no son estados.

**Reglas de descuento** (`cat.precio.administrar`; alcance de empresa)
- **Objeto:** `{ id, tipo: "producto"|"categoria"|"volumen"|"promocion", nombre, conceptoId?, categoriaId?, cantidadMinima?, porcentaje, vigenteDesde, vigenteHasta?, activa, version }`.
- **Rutas:** `GET /ven/reglas-descuento?tipo&activa&conceptoId&categoriaId&vigenteEn&pagina&tamano`, `GET /{id}`, `POST` (201) y `PUT /{id}` con `version`. Se desactiva con `activa: false`; no se borra, y una regla no se edita hacia atrás en vigencia si ya se usó en un documento: lo vendido tiene su copia.
- **Vigencia capturada por día (precisión, DEC-218):** `vigenteDesde` y `vigenteHasta` son instantes con zona. Cuando se capturan como día D, `vigenteDesde` es D 00:00:00.000 y `vigenteHasta` es D 23:59:59.999 con el desfase del equipo: «hasta D» incluye todo D. La pantalla carga y compara por el día del equipo.
- **Errores:** 422 `core.datos_invalidos` (porcentaje fuera de 0 a 100, `vigenteHasta` anterior a `vigenteDesde`, `cantidadMinima` en un tipo que no es volumen, producto o categoría ausente según el tipo); 422 `ven.regla.referencia_no_valida` (concepto o categoría inexistente o inactivo).
- **Alcance de E1:** FR-VEN-019 dice que en E1 solo hay descuento de cliente y manual, y AC-VEN-01, reescrito para E1, prueba cliente contra manual (DEC-204, SC-021). El contrato construye la tabla, el algoritmo y estas rutas completos; qué tipos se usan en la operación lo decide el negocio (duda N12).

**Contratos en proceso** (`Ventas.Contratos`; no son HTTP; los llaman POS, TAL, FIS y TER dentro de la transacción de quien los llama, y VEN nunca llama a POS)

| Contrato | Firma (entrada → salida) | Efecto y reglas |
|---|---|---|
| `ICalculoPrecios` | `CalcularAsync(CalcularPreciosPeticion)` → `CalculoDePrecios` | El de «Calcular». Lo usan cotizaciones y el presupuesto del taller para que el precio sea el mismo en todos los documentos. Solo lectura |
| `IConfirmacionVentas` | `ConfirmarAsync(ConfirmarVentaComando)` → `Resultado<VentaConfirmada>` | El comando es el cuerpo de la petición más `importePagado` y `importeEnEfectivo` (sumas que POS ya validó forma por forma; VEN no conoce las formas de pago) y `turnoId` opaco. Hace los pasos 4 a 9 de «Confirmar» y devuelve el resultado con `cambio = importePagado − total` cuando no hay crédito. Las excepciones de regla llevan el mismo `codigo` que en HTTP y `AutorizacionRequerida` la traduce el canal a 428 |
| `IPagosDeDocumento` | `AplicarAsync(documentoId, pagoId, importe)` → `{ saldoPorPagar, pagado }` | Bloquea el documento (`FOR UPDATE`), exige estado `confirmado` y `importe ≤ saldo`; resta del saldo y sube `version`. Con saldo en cero publica `ven.documento.pagado`. Idempotente por `pagoId` (lo trae del pago de POS; no guarda tabla propia). Errores: 404 `core.no_existe`; 422 `ven.documento.cancelado`; 422 `ven.documento.sin_saldo` (con `saldoPorPagar` al nivel del error); 422 `ven.documento.pago_excede_saldo` |
| `IConsultaDeDocumentos` | `ObtenerAsync(documentoId)` → `DocumentoVentaDetalle?`; `PendientesDeCobroAsync(filtros, pagina, tamano)` → página de `{ documentoId, folio, cliente, total, saldoPorPagar, creadoEn, vendedor, origenTipo }` | Lectura para POS (comprobante y lista de pendientes de cobro). Un pendiente es un documento `confirmado`, sin crédito, con saldo mayor que cero |
| `ISeccionHistorialTercero` (de `Terceros.Contratos`) | Implementación de VEN, módulo `ven`, permiso `ven.venta.crear` | Aporta documentos y cotizaciones a la vista única del cliente. El plan técnico de §12 la llama `IDocumentosDeTercero`; el nombre real es el del contrato ya construido |

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139)

**Campos de saldo del documento** (`SaldosDeDocumento`): `importeACredito, importePagado, importeAnticipos, importeSaldoFavor, importeDevuelto, saldoPorPagar`. Son las columnas de `ven_documento` y viajan al primer nivel, no anidadas. Van en todo evento que cambia el documento, junto con su `estado` y su `version` nuevos.

- **`ven.documento.confirmado`.** Lo publica `IConfirmacionVentas.ConfirmarAsync` (y, en E2, `IDocumentosPorOrigen.CrearAsync`) al guardar el documento, sus líneas, impuestos y autorizaciones: después de las salidas de INV, del documento por cobrar de FIN y del folio, y **antes** de que POS aplique los pagos. Por eso, en una venta de mostrador lleva `importePagado: 0.00` y el saldo completo; los pagos llegan en los eventos siguientes de la misma operación.
  - `{ documentoId, folio, folioSerie, folioNumero, estado: "confirmado", clase: "principal"|"complementario", clienteId, clienteNombre, vendedorId, turnoId, origen: { tipo, id } | null, moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total, aCredito, …SaldosDeDocumento, version, creadoEn, fechaLocal, lineas: [ LineaDeEvento ] }`.
  - `LineaDeEvento`: `{ lineaId, conceptoId, tipo: "producto"|"servicio"|"concepto", codigo, descripcion, unidad: { clave, nombre }, categoriaNombre, marcaNombre, cantidad, listaPrecioId, precioLista, precioAplicado, descuento: { tipo, porcentaje, monto }, base, impuestos: [ { clave, nombre, tasa, monto } ], importe, costoUnitario, almacenId, surtidaPorOrigen, origenLineaId, autorizaciones: [ { accion, autorizacionId, autorizadorId, heredada } ] }`. Van todas las líneas guardadas, con la cantidad vendida.
  - Con una autorización para varias líneas (DEC-137), la misma `autorizacionId` se repite en cada línea que amparó.
- **`ven.documento.saldo_actualizado`.** Un cambio de saldo que **no** lo deja en cero: lo publica `IPagosDeDocumento.AplicarAsync` en cada pago parcial (dos formas de pago son dos llamadas; la última publica `pagado`), y la aplicación parcial de un anticipo o de un saldo a favor (SPEC-VEN-003).
  - `{ documentoId, folio, estado, causa: { tipo: "pago"|"anticipo"|"saldoFavor"|"reembolso", id, importe }, …SaldosDeDocumento, version }`. `causa.id` es el `pagoId`, el `aplicacionId` o, en `reembolso`, el pago negativo; `importe` es lo aplicado al documento (en un pago, sin el cambio).
- **`ven.documento.pagado`:** `{ documentoId, folio, clienteId, total, cubiertoConCredito, estado, causa | null, …SaldosDeDocumento, version }`. Sustituye a `saldo_actualizado` en el cambio que deja el saldo en cero; nunca van los dos por el mismo cambio. `causa` tiene la misma forma y es `null` si el documento nació sin saldo (todo a crédito): entonces va inmediatamente después de `confirmado`, con su misma `version`, porque no hubo otro cambio de la fila. Se publica cuando `saldoPorPagar` llega a cero, también en la venta de mostrador pagada en el acto (en la misma transacción que `confirmado`) y, según SPEC-VEN-003 §6.5, cuando lo no pagado queda a crédito; `cubiertoConCredito` distingue ese caso (duda T6).

**Orden en una venta de mostrador:** los de INV, los de FIN si hay crédito, `ven.documento.confirmado`, y por cada pago `pos.pago.registrado` seguido de `saldo_actualizado` o `pagado`. Con cotización de origen, `ven.cotizacion.convertida` va después de `confirmado`.

**Fecha local, categoría y marca** (DEC-143 (2); SPEC-SYN-002 §13.2; IT-529): `fechaLocal` (`AAAA-MM-DD`) es la misma que se guarda en `ven_documento.fecha_local`; `categoriaNombre` y `marcaNombre` son la copia guardada en la línea (BR-VEN-007). Son campos agregados sin subir la versión del tipo (SPEC-SYN-002 §9.2). Los dos nombres van en `null` solo si el concepto no tiene el dato. En una línea con copia firme (cotización o documento por origen) y en una con precio convenido se toman del concepto al crear el documento (DEC-267): gana el de la copia de la lista y el concepto cubre lo que falte; el precio, el descuento y los impuestos siguen siendo los de la copia firme.

**No viaja en este evento:** la autorización de crédito del documento. Se guarda en `ven_documento.autorizacion_credito_id` (DEC-143 (2)) y viaja en `core.autorizacion.resuelta`, ligada a `ven.documento`.

**Permisos y parámetros.** Permisos de VEN (los declara el módulo, como en IT-018): `ven.cotizacion.crear`, `ven.venta.crear`, `ven.descuento.manual` (con límite), `ven.descuento.autorizar`, `ven.precio.modificar` (con límite), `ven.precio.autorizar` (de `permisos.md`), más `cat.precio.administrar`, `cat.costo.consultar` y `rep.ventas.consultar` ya existentes. Parámetros propuestos (los códigos no están en el expediente, duda T5): `ven.almacen_venta` (almacén por omisión de la venta de mostrador, a nivel de sucursal) e `inv.negativo_permitido` (de INV).

**Pendientes del contrato**
- **T1.** Identificadores generados por la terminal. Recomendación: sí; es lo que permite ligar una autorización a una línea que aún no existe y recuperar una respuesta perdida.
- **T2.** `CopiaDeLoVendido` (`Catalogo.Contratos`) no trae la clave y el nombre de la unidad, ni `ConceptoResumen` la categoría; tampoco hay contrato para el margen mínimo por concepto o categoría (FR-CAT-011). Recomendación: ampliar ambos contratos de CAT (archivos que hoy son de otra iteración) y agregar `IMargenesMinimos`.
- **T3.** El método de redondeo (mitad hacia arriba) y el reparto de la diferencia de centavos entre varios impuestos lo debe validar el contador de FIS (BR-FIS-005); no son datos del negocio sino técnicos, y se construyen así hasta nueva indicación.
- **T4.** Con precio incluido por lista (DEC-116 punto 1) y no uno solo por empresa (BR-CAT-007; diccionario §8 «copia de la configuración de la empresa»), el documento copia el de su lista. Recomendación: es consistente porque un documento usa una sola lista.
- **T5.** Códigos de parámetros y del tipo de folio (`ven.documento`, DEC-158; `ven.cotizacion`).
- **T6.** `ven.documento.pagado` por crédito: con `saldo_por_pagar` definido como «total menos pagos y anticipos» (diccionario §8) una venta a crédito no llegaría a cero. Recomendación: agregar `importe_a_credito` a `ven_documento` y definir `saldoPorPagar = total − pagos − anticipos − importeACredito`; los pendientes de cobro de la caja excluyen lo que quedó a crédito.
- **T7.** Verificar que `IAutorizaciones.ExigirAsync` consume la autorización dentro de la transacción en curso y no en otra; si no, una venta revertida quemaría la autorización.
- **T8.** CORE-002 §5.1 dice 24 horas para la clave y `modelo-fisico.md` §8 dice purga a los 7 días. Recomendación: 24 horas de vigencia para devolver la respuesta guardada; el 409 por `documentoId` cubre el resto.
- **T9.** El 428 del margen no puede revelar el costo: por eso va el precio unitario como valor y 0 como límite. Recomendación: aceptar.
- **T10.** Resuelta por DEC-351 (2) y la precisión de Ortega del 2026-12-30 (IT-1362): ver “Consultar”.
- **T11.** Tablas: el diccionario §9 tiene un solo `impuesto_tasa` y un solo `autorizacion_id` por línea, pero un concepto puede tener varios impuestos (`impuestoIds` de CAT) y una línea hasta tres excepciones. Recomendación: tablas hijas `ven_documento_linea_impuesto` y `ven_documento_linea_autorizacion`; agregar a `ven_documento` `importe_a_credito`.
- **T12.** `pos_venta_espera` se lista aquí en §4 y en `catalogo-tablas.md` como de POS. Recomendación: es de POS.
- **N1.** Hasta qué porcentaje de descuento a mano puede dar cada rol y hasta cuánto puede cambiar un precio sin pedir permiso al jefe (DP-26). Recomendación: mientras no se den los números, el límite es cero y todo pasa por autorización.
- **N2.** Margen mínimo por producto o por categoría (DP-26). Recomendación: sin dato no se revisa el margen.
- **N3.** (cerrada por DEC-204) Orden de desempate entre descuentos iguales (§5, paso 3): promoción, volumen, producto, categoría, cliente y manual.
- **N4.** (cerrada por DEC-116 punto 11) El tope del descuento del cliente es porcentaje.
- **N5.** De qué almacén sale la venta de mostrador cuando hay más de uno (DEC-127 punto 3 prevé almacén no vendible). Recomendación: parámetro `ven.almacen_venta`; con un solo almacén vendible se usa ese.
- **N6.** Si el vendedor cambia el precio a mano, ¿además se le aplica el descuento del cliente? Recomendación: no; precio a mano y descuento no se mezclan.
- **N7.** ¿Vendedor y cajero separados? (DP-08, §13.4). El contrato admite ambos flujos.
- **N8.** En un documento pendiente de cobro, ¿la mercancía sale del almacén al dejarlo o al cobrarlo? Recomendación: al dejarlo (así lo dice la confirmación atómica), y si el cliente no paga se cancela con autorización; el corte avisa de los pendientes del cajero.
- **N9.** ¿Se puede vender un producto «descontinuado» o «sustituido»? Recomendación: descontinuado sí mientras haya existencia; sustituido sí, con aviso del sustituto.
- **N10.** Cuántas líneas máximo por documento: sin dato; la meta de rendimiento es de 10 líneas.
- **N11.** Qué hacer con un precio de lista en cero. Recomendación: no se vende; es 422 `ven.precio.sin_precio`.
- **N12.** ¿Se capturan desde el inicio descuentos por producto, categoría, volumen y promoción? Recomendación: sí, ya están construidos; se usan cuando el negocio dé los porcentajes.
- **N13.** Prefijo y longitud de la serie de folios de venta y si crédito y mostrador comparten serie. Recomendación: una serie; el prefijo lo da el negocio.
- **N14.** Si el descuento del cliente supera su tope, ¿no se da nada (BR-VEN-005) o se da el tope? Recomendación: lo que dice la regla, no se aplica, y TER no deja guardar un porcentaje mayor que su tope.


## 7. Flujo de la confirmación

```mermaid
sequenceDiagram
    participant C as Terminal
    participant P as POS (orquesta)
    participant V as VEN
    participant F as FIN (opcional)
    participant I as INV (opcional)
    C->>P: Confirmar venta con pagos (clave de idempotencia)
    P->>P: Valida turno abierto
    P->>V: Confirmar documento (contrato IConfirmacionVentas)
    V->>V: Recalcula precios y descuentos; compara con lo enviado
    alt Excepción sin autorización
        V-->>C: 428 requiere autorización
    end
    V->>F: ¿Crédito disponible? (si hay parte a crédito)
    V->>V: Asigna folio (bloquea la serie)
    loop Por cada línea de producto
        V->>I: Registrar salida (origen: línea de venta)
    end
    V->>F: Crear documento por cobrar (si hay parte a crédito)
    V->>V: Guarda documento y líneas con copia de datos; bitácora; evento
    V-->>P: Documento confirmado y saldo por pagar
    P->>P: Registra pagos en el turno
    P->>V: Informar pago aplicado (contrato IPagosDeDocumento)
    V->>V: Actualiza saldo por pagar; si llega a cero, evento de documento pagado
    P-->>C: 201 con folio, totales y cambio
    Note over C,I: Una sola transacción de base de datos, abierta por POS
```

Si cualquier paso falla, nada se guarda y el folio no se consume.

## 8. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Turno abierto del usuario en la caja de la terminal, cuando hay pagos (lo valida POS antes de llamar a VEN) | BR-POS-001 | 422 `BR-POS-001` |
| Cliente activo y no bloqueado | BR-TER-002 | 422 |
| Conceptos activos | BR-CAT-004 | 422 |
| El precio y el descuento enviados coinciden con el cálculo, o hay autorización válida para esa línea | BR-VEN-004 a 006 | 428 |
| Un solo descuento por línea | BR-VEN-004 | 422 |
| Existencia por línea, o decisión de faltante | BR-VEN-003 | 422 `BR-VEN-003` con las líneas |
| Pagos = total, salvo la parte a crédito | — | 422 |
| Crédito disponible y sin saldo vencido | BR-FIN-002 | 428 |
| Pago electrónico con referencia (lo valida POS) | BR-POS-002 | 422 `BR-POS-002` |

## 9. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Reintento por corte de red | Misma clave: se devuelve la venta registrada |
| Otra terminal tomó la última pieza | 422 `BR-VEN-003` solo para esa línea; la terminal ofrece las opciones de faltante |
| Cambió el precio de lista entre la captura y la confirmación | Rige el precio vigente al confirmar; la terminal muestra la diferencia y pide confirmar |
| Impresora sin responder | La venta está confirmada; se reimprime |
| INV o FIN deshabilitados | No se validan existencias ni crédito; no hay movimientos; solo ventas de contado |

## 10. Seguridad

El servidor recalcula siempre; nunca confía en el precio que envía la terminal. Cada línea con excepción guarda el identificador de su autorización. El costo unitario se guarda en la línea y solo se muestra con `cat.costo.consultar`.

## 11. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Algoritmo de precio: cada tipo de descuento, empates, vigencias, tope, margen, redondeo con impuesto incluido y desglosado (tabla de casos) |
| Integración | Confirmación completa; falla inyectada en cada paso sin dejar rastro; idempotencia; concurrencia por la última pieza; folios consecutivos; a crédito; con INV deshabilitado |
| Aceptación | AC-VEN-01 a 05, 07; AC-INV-04, 05; AC-FIN-01; AC-VEN-T10 |
| Rendimiento | Confirmación de 10 líneas en 2 segundos o menos (NFR-REN-03) |
| Interfaz | Venta de tres líneas sin ratón (NFR-USA-01) |

### 11.1 AC-VEN-T10: quién ve qué ventas (DEC-351 (2); IT-1362)

Escenario: una sucursal, vendedor A y vendedor B, una venta confirmada de cada uno y una venta pendiente de cobro de B. «Solo X» es un rol con `ven.venta.crear` más X y nada más de `rep.ventas.consultar`, `pos.cobro.registrar`, `ven.devolucion.registrar` y `ven.venta.cancelar`.

| # | Quién (permisos) | Petición | Esperado |
|---|---|---|---|
| 1 | A, solo `ven.venta.crear` | `GET /ven/documentos` | solo la de A |
| 2 | A, solo `ven.venta.crear` | `GET /ven/documentos?folio=<folio de B>` | la de B (folio exacto) |
| 3 | A, solo `ven.venta.crear` | `GET /ven/documentos/{id de A}` | 200 |
| 4 | A, solo `ven.venta.crear` | `GET /ven/documentos/{id de B}` | 403, permiso `rep.ventas.consultar` |
| 5 | C, `rep.ventas.consultar` | lista y `{id de B}` | las de A y B; 200 |
| 6 | A, solo `ven.venta.crear` | `{id}` inexistente o de otra sucursal o empresa | 404 (no 403) |
| 7 | cajero, solo `pos.cobro.registrar` | `{id de la pendiente de B}` y `POST /pos/cobros` sobre ella | 200 y cobro aplicado |
| 8 | vendedor A, solo `ven.devolucion.registrar` | folio de B, `{id de B}` y `POST /ven/devoluciones` | 200 y devolución registrada (201) |
| 9 | vendedor A, solo `ven.venta.cancelar` | folio de B y `{id de B}` | 200 |
| 10 | roles de origen Cajero y Vendedor (`permisos.md` §3.3) | Cajero: abrir y cobrar la pendiente de B, y devolver por folio la de B; Vendedor: abrir por folio la de B y solicitar su cancelación | el cajero cobra y devuelve; el vendedor abre y la cancelación queda solicitada (428) |

## 12. Plan técnico

Rutas relativas a `src/backend/Modulos/Ventas/` y `src/frontend/bibliotecas/ventas/`.

| Elemento | A crear |
|---|---|
| Entidades | `DocumentoVenta`, `LineaVenta`, `ReglaDescuento`; servicio de dominio `CalculadoraPrecios` |
| Contratos | `Ventas.Contratos.ICalculoPrecios`, `IConfirmacionVentas`, `IPagosDeDocumento`, `IDocumentosDeTercero` (para la vista única) |
| Contratos de entrada y salida | `CalcularPreciosPeticion`, `LineaCalculada`, `ConfirmarVentaPeticion`, `VentaConfirmadaRespuesta`, `DocumentoVentaDetalle` |
| Casos de uso | `CalcularPrecios`, `ConfirmarVenta`, `ConsultarDocumento`, `GuardarVentaEnEspera`, `RecuperarVentaEnEspera` |
| Contratos usados | `Inventarios.Contratos.IMovimientosPorDocumento`, `IExistencias`; `Finanzas.Contratos.ICredito` (opcional); `Core.Contratos.IFolios`, `IAutorizaciones` |
| Rutas (DEC-067) | grupo `Precios`, grupo `DocumentosVenta`, grupo `ReglasDescuento` |
| Eventos | `ven.documento.confirmado`, `.saldo_actualizado`, `.pagado` |
| Migraciones | `ven_documento`, `ven_documento_linea`, `ven_regla_descuento`; serie de folios de venta; permisos; parámetros de límites |
| Interfaz | Pantalla de venta de mostrador con búsqueda integrada, atajos, panel de cliente, diálogo de faltantes, diálogo de autorización, paso a cobro |
| Pruebas | Las de la sección 11 |

Orden: 1) calculadora de precios con su tabla de casos; 2) documento y líneas; 3) confirmación con INV; 4) contratos de confirmación y de pago para POS; 5) idempotencia y concurrencia; 6) excepciones y autorización; 7) crédito; 8) interfaz y atajos; 9) venta en espera.

## 13. Preguntas abiertas

1. ~~Porcentajes de descuento por tipo de cliente~~ **Resuelta (DEC-285):** no es dato que dé el cliente al construir: se configura por cada cliente del negocio (descuento y tope por cliente, §5 paso 2). Siguen pendientes el límite por rol y el margen mínimo (DP-26).
2. ~~Orden de desempate entre descuentos iguales.~~ **Resuelta (DEC-204):** el de §5, paso 3.
3. ¿El tope del descuento por cliente es porcentaje o monto acumulado?
4. ¿Vendedor y cajero separados? (DP-08).

## 14. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-133) |

## Dudas para la aprobación (2026-12-02): ventas, cotizaciones y caja

**Técnicas,** de VEN-001, VEN-002 y POS-001: resueltas por el coordinador en DEC-131 y SC-015.

**De negocio, para Ortega,** con la recomendación del coordinador:
1. El corte se cuenta a ciegas, también en los arqueos, y sin desglose de billetes y monedas en E1.
2. Un documento que el vendedor deja pendiente de cobro saca la mercancía al dejarlo. Si no se paga, se cancela con autorización y la mercancía regresa.
3. Un precio cambiado a mano no recibe además el descuento del cliente.
4. Si el descuento del cliente supera su tope, no se aplica (BR-VEN-005).
5. No se cotiza al público en general: se registra un prospecto con nombre.
6. Un turno por cajero. Puede cruzar la medianoche. Solo se reabre el último turno de la caja, por el gerente o el administrador, con motivo.
7. La venta de mostrador sale de un almacén configurado por sucursal.
8. Mientras el negocio no dé el dato: todo descuento o cambio de precio a mano pide autorización, toda diferencia del corte pide supervisor y no se revisa margen mínimo.
9. **Datos del cliente, que no se inventan:** topes de descuento por puesto, tolerancia del corte, formas de pago y cuáles piden referencia, días de vigencia de la cotización, motivos, tope de retiro, leyendas del ticket y serie de folios.

**Aprobada (DEC-133, Ortega, 2026-12-02),** con las recomendaciones de negocio. Los datos del cliente siguen pendientes y van como parámetros.

## Precisiones del contrato de venta y caja (DEC-137, 2026-12-02)

Salen de construir las pantallas (IT-033). **Prevalecen** sobre los contratos detallados de VEN-001 y POS-001.

1. **Una autorización por tipo de excepción, no por línea.**
   - Los descuentos a mano de una venta piden **una** autorización; los precios a mano, otra; el margen, otra. Así, cinco productos con descuento no abren cinco diálogos.
   - Se liga a la **huella de todas las excepciones de ese tipo**: `documentoId`, y de cada línea su `lineaId`, producto, cantidad, precio y descuento. Si cambia cualquiera, ya no sirve.
   - El valor es el mayor de las líneas, y se compara con el límite de quien autoriza.
   - Viaja como `autorizacionId` en la raíz. Las ya aprobadas del mismo documento se usan solas al repetir (DEC-125). `lineas[].autorizacionIds` se retira.
   - Cada línea guarda qué autorización la amparó.
2. **`BR-VEN-003`:** «vender lo disponible» y «quitar» cambian la cantidad o la línea en la pantalla. Solo `autorizarNegativo` viaja como `faltante`.
3. **Documento ya cobrado:** el 422 trae `cobradoPor: { id, nombre }`, `caja` y `cobradoEn` al nivel del error.
4. **`formaPagoId`** es la clave de la forma de pago. El catálogo trae `tipo` y `requiereReferencia`.
5. **Turno abierto:** `esperado` no viaja para nadie, tampoco para el supervisor, hasta cerrar.
6. **Respuesta perdida:** se puede consultar por `documentoId` en la venta y por `pagoId` en el cobro. 404 significa que no se guardó.
7. **Importes:** el servidor manda el total cobrado con 2 decimales. Los demás decimales, según DEC-142.

## 15. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni el estado de la especificación. Describe lo que se halló leyendo la rama `iter/IT-307-spec-ven-estado` en `d177306e`; no se compiló, no se corrieron pruebas ni se consultó la CI. Las líneas «Estado» de las fichas `docs/iteraciones/` no se usan como evidencia de integración. Rutas de código relativas a `src/backend` y `src/frontend`.

**Construido** (matriz de trazabilidad, `docs/09-testing/matriz-trazabilidad.md`: IT-040 e IT-051 en servidor; IT-033 e IT-049 en interfaz)
- Rutas de VEN (`Modulos/Ventas/Ventas.Api/RutasDeVentas.cs`): `POST /ven/precios/calcular`, `POST /ven/documentos`, `GET /ven/documentos` y `/{id}`, y reglas de descuento (`GET`, `POST`, `PUT /ven/reglas-descuento`, con el permiso `PermisosDeCatalogo.PrecioAdministrar` comprobado en la ruta). `calcular` y las consultas de documentos se declaran con `ConSesion()`; no se revisó aquí su comprobación de permiso por dentro.
- Rutas de caja (`Modulos/Caja/Caja.Api/`): `POST /pos/ventas` (`RutasDeCobros.cs`) y `/pos/ventas-espera` (`RutasDeVentasEnEspera.cs`).
- Contratos en `Ventas.Contratos`: `ICalculoPrecios`, `IConfirmacionVentas`, `IPagosDeDocumento`, `IConsultaDeDocumentos`. Cálculo en `Ventas.Dominio/CalculadoraDePrecios.cs`.
- Eventos declarados en `Ventas.Contratos/DeclaracionVentas.cs`: `ven.documento.confirmado`, `.saldo_actualizado` y `.pagado`.
- Tablas: `ven_documento`, `ven_documento_linea`, `ven_documento_linea_impuesto`, `ven_documento_linea_autorizacion`, `ven_documento_pago_aplicado`, `ven_regla_descuento` (`database/migrations/ven/`) y `pos_venta_espera` (`database/migrations/pos/`).
- Interfaz: `aplicacion/src/app/ventas/` (`venta-mostrador.ts`, `en-espera.ts`, `documentos.ts`, `reglas.ts`); bandera `venPos` encendida en `aplicacion/src/app/entorno.ts`.

**Pruebas halladas** (por nombre y matriz, sección «Verificación de CAT, TER y VEN»)
- `Pruebas/Integracion/Ventas/EjemplosLiteralesDeVentaPruebas.cs` (IT-235, PR 151): `CP_VEN_01_AC_VEN_01_…` y `CP_VEN_04_AC_VEN_04_…` (venta de tres líneas). La matriz todavía anota esos dos ejemplos como no probados.
- AC-VEN-02, 03, 05 y 07, AC-INV-04 y 05, y CP-VEN-50: la matriz cita la prueba de cada uno.
- NFR-REN-03: `ContratoYVolumenDeVentasPruebas.cs`, `NFR_REN_03_…`; la carga de volumen solo corre aparte y aquí no se midió.

**Diferencias y pendiente**
- §12 `IDocumentosDeTercero`: no se halló en el código. El historial del cliente lo aporta `Ventas.Aplicacion/HistorialDeDocumentos.cs` (`ISeccionHistorialTercero`).
- §12 nombra la biblioteca `src/frontend/bibliotecas/ventas/`: no existe; las pantallas están en `aplicacion/src/app/ventas/`.
- Descuentos por producto, categoría, volumen y promoción: §2 los deja para V1; no se verificó aquí su alcance en el código.
- §13: la pregunta 2 está resuelta (DEC-204). No se verificó que las preguntas 1, 3 y 4 tengan respuesta.

**No se verificó:** los cuerpos de §6.1 campo por campo; NFR-USA-01 (venta sin ratón); impresión con equipo real.

## Nota DEC-359 (2026-12-30; borrador)

Pregunta 33 del cuestionario: no se admite fecha anterior. Al capturar una venta anotada en papel durante una caída, el cajero puede indicar la referencia y la fecha de la nota (dato informativo que no cambia la fecha de la venta); si esa fecha es de un mes anterior al de la captura, la pantalla avisa: «Esta venta se registra en el mes de hoy.» El aviso no bloquea y no cambia la fecha. El modo emergencia sigue esperando ADR-015 (DEC-093). Ficha IT-1365.
