# SPEC-VEN-002 — Cotizaciones

| | |
|---|---|
| Módulo | VEN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-VEN-001 |
| Decisiones | DEC-047 |

## 1. Objetivo

Dar al cliente un precio firme por un plazo y convertirlo en venta sin recapturar.

## 2. Alcance

Incluye: Cotización con folio y vigencia; impresión y envío; estados; vencimiento automático; conversión total o parcial a venta; cierre como perdida con motivo.

No incluye: Conversión a pedido y cotización por mensajería (V1 y futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-001 a 003 |
| Reglas | BR-VEN-001, 002; BR-CAT-002; BR-AUT-008; BR-INV-010 |
| Historias | US-VEN-007, 008 |
| Casos de uso | UC-VEN-02 |
| Criterios de aceptación | AC-VEN-06; AC-CAT-01; CP-VEN-51 |

## 4. Entidades y modelo de datos

`ven_cotizacion`, `ven_cotizacion_linea` (mismas columnas de precio y descuento que la línea de venta, más `cantidad_convertida`). Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Cotizaciones | `POST`, `GET`, `PUT /ven/cotizaciones` | `ven.cotizacion.crear` |
| Convertir | `POST /ven/cotizaciones/{id}/convertir` (líneas y cantidades) | `ven.venta.crear` |
| Perder | `POST /ven/cotizaciones/{id}/perder` (motivo) | `ven.cotizacion.crear` |
| Imprimir | `GET /ven/cotizaciones/{id}/pdf` | `ven.cotizacion.crear` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. Reutiliza sin repetir el contrato de SPEC-VEN-001 §6.1: cálculo de precios, impuestos y redondeo, un solo descuento por línea, autorizaciones, identificadores de la terminal, idempotencia y errores comunes. El diccionario de datos no detalla las tablas de cotización; sus columnas se proponen aquí y se confirman al escribir el modelo físico. Las dudas están numeradas al final (T = técnica, N = de negocio).

**Convenciones comunes** (las de SPEC-VEN-001 §6.1 y las siguientes)
- **Listas, `PUT`, idempotencia, fechas e importes, enumerados en camelCase:** como en VEN-001. Los importes de línea y documento, dos decimales; precios unitarios y cantidades, cuatro.
- **Aislamiento (regla dura 4):** la cotización es de una empresa y una sucursal que salen de la sesión (folios y documentos a nivel sucursal, DEC-052); ninguna ruta ni cuerpo acepta `empresaId` ni `sucursalId`. Una cotización de otra sucursal o empresa responde 404 `core.no_existe`. La sucursal no puede convertir la cotización de otra.
- **Sin borrado:** una cotización no se borra ni se edita una vez `convertida`, `vencida` o `perdida`: `DELETE` responde 405 `core.ruta.metodo_no_permitido`; `PUT` fuera de `abierta`, 409 `ven.cotizacion.transicion_invalida`.
- **Estados** (diccionario §1): `abierta`, `convertida`, `vencida`, `perdida`. Transiciones válidas: `abierta` → `convertida`, `vencida` o `perdida`; `vencida` → `perdida`. Cualquier otra, 409 `ven.cotizacion.transicion_invalida`.
- **Bitácora (BR-CORE-003):** alta, edición (valor anterior y nuevo de líneas y precios), pérdida, vencimiento y cada autorización usada, sin secretos.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz. El vehículo de BR-AUT-008 viaja como `unidadId`, la unidad genérica de TER (DEC-054); que sea obligatorio cuando la búsqueda fue por vehículo lo exige la interfaz con la extensión automotriz, no VEN (duda T9).
- **Costo:** ninguna respuesta de cotización trae costo ni margen.
- **Dependencias (regla dura 3):** VEN usa TER y CAT por contrato; no conoce a POS. CRM se entera por eventos (FR-CRM-005), no consulta VEN.

**Objeto cotización (`Cotizacion`)**: `{ id, folio, estado, cliente: { id, nombre }, unidadId, vigenteHasta, moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total, lineas: [ LineaCotizacion ], conversiones: [ { documentoId, folio, convertidaEn } ], perdida: { motivo: { id, descripcion }, comentario } | null, observaciones, creadaPor: { id, nombre }, creadaEn, version }`.
- **`LineaCotizacion`:** las columnas de la línea de venta (VEN-001 §6.1, «Copia de lo vendido») más `cantidadConvertida` y `pendiente` (`cantidad − cantidadConvertida`): `{ id, conceptoId, tipo, codigo, descripcion, unidad: { clave, nombre }, cantidad, cantidadConvertida, pendiente, listaPrecioId, precioLista, descuento: { tipo, porcentaje, monto }, precioAplicado, base, impuestos: [ { clave, nombre, tasa, monto } ], importe, autorizaciones: [ { accion, autorizacionId, autorizador: { id, nombre } } ] }`.
- `cliente.nombre` y todos los datos de la línea son **copia al crear** (BR-VEN-001, BR-CAT-002): un cambio posterior de precio, nombre o impuesto no toca la cotización mientras esté vigente.

**Crear** (`POST /ven/cotizaciones`; `ven.cotizacion.crear`) responde 201 con `Location`.
- **Cuerpo:** `{ cotizacionId, clienteId, unidadId?, lineas: [ { lineaId, conceptoId, cantidad, precioManual?, descuentoManual?, autorizacionIds?: [id] } ], totalEsperado, observaciones? }`. `cotizacionId` y `lineaId` los genera la terminal (VEN-001 §6.1, T1); un `cotizacionId` ya existente responde 409 `ven.cotizacion.ya_creada` con `{ cotizacionId, folio }`.
- **Efecto, en una sola transacción:** calcula con `ICalculoPrecios` (el mismo algoritmo y la misma tabla de casos que la venta); compara `totalEsperado` (422 `ven.calculo.desactualizado` con `calculo`); exige las autorizaciones del paso 8 de VEN-001 con documento `ven.cotizacion_linea`; asigna el folio con `IFolios` (`ven.cotizacion`), al final y dentro de la transacción; calcula `vigenteHasta = fecha local de hoy + parámetro ven.cotizacion_vigencia_dias` (último día vigente, inclusive); guarda la copia; bitácora; evento. Un fallo en cualquier paso no deja cotización ni consume folio.
- **No reserva ni valida existencia** (§6.4): no hay faltantes, ni `faltante`, ni 422 `BR-VEN-003` al cotizar. `calcular` puede mostrar la existencia como dato informativo.
- **Validaciones:**
  - cliente: inexistente, inactivo o de otra empresa, 422 `ven.cliente.no_valido`; con rol `cliente` o `prospecto` (TER; una cotización a prospecto es válida); `bloqueadoVentas` no impide cotizar;
  - el cliente «público en general» solo con el parámetro `ven.cotizacion_publico_general` encendido; apagado, 422 `ven.cotizacion.publico_general_no_permitido`;
  - `unidadId` existente, activa y propiedad del cliente (`IUnidades.PropietarioEnAsync`), si no 422 `ven.cotizacion.unidad_no_valida` (duda T9);
  - conceptos activos y con precio vigente (422 `ven.concepto.inactivo`, `ven.precio.sin_precio`); al menos una línea (422 `ven.documento.sin_lineas`);
  - parámetro de vigencia sin configurar, 422 `ven.cotizacion.vigencia_no_configurada` (no se inventa una vigencia, duda N1).
- **Errores de excepciones de precio:** 428 con las acciones de VEN-001 (`ven.descuento.autorizar`, `ven.precio.autorizar`, `ven.margen.autorizar`); 403 `core.permiso.denegado` si usa descuento o precio manual sin `ven.descuento.manual` o `ven.precio.modificar`.
- **Evento:** `ven.cotizacion.creada` (cuerpo en «Eventos publicados»).

**Consultar** (`ven.cotizacion.crear`; alcance en «Visibilidad»)
- **`GET /ven/cotizaciones?folio&clienteId&estado&porVencer&desde&hasta&creadaPor&pagina&tamano&orden`;** por omisión de lo más reciente a lo más antiguo. `porVencer=true` trae las abiertas cuya `vigenteHasta` es hoy o mañana. Elemento: `{ id, folio, estado, cliente: { id, nombre }, total, vigenteHasta, creadaPor, creadaEn }`.
- **`GET /ven/cotizaciones/{id}`:** el objeto completo.
- **Visibilidad (§9):** quien tiene solo `ven.cotizacion.crear` ve las que creó; quien además tiene `ven.cotizacion.consultar_todas` ve todas las de la sucursal. Las ajenas responden 404 `core.no_existe` (duda T4).

**Editar** (`PUT /ven/cotizaciones/{id}`; `ven.cotizacion.crear`)
- **Cuerpo:** `{ clienteId?, unidadId?, lineas, totalEsperado, observaciones?, version }`. `lineas` **reemplaza** el conjunto completo.
- **Efecto:** solo en estado `abierta` y sin conversiones. **Recalcula todo a los precios vigentes**, renueva `vigenteHasta` desde hoy y deja el valor anterior en bitácora; el folio no cambia (duda N3). Con conversiones, 409 `ven.cotizacion.con_conversiones`.
- **Errores:** los de crear; 409 `core.version_obsoleta`; 409 `ven.cotizacion.transicion_invalida`.
- **Evento:** `ven.cotizacion.actualizada` (cuerpo en «Eventos publicados»; DEC-139).

**Convertir** (`POST /ven/cotizaciones/{id}/convertir`; `ven.venta.crear`) es una **preparación sin efecto**: no cambia la cotización ni crea documento, y no pide idempotencia. La cotización cambia de estado solo cuando la venta se confirma (abajo). Así una venta que falla, o que se queda en espera, no deja una cotización «convertida».
- **Cuerpo:** `{ lineas: [ { cotizacionLineaId, cantidad } ] }`; sin `lineas` convierte todo lo pendiente.
- **Responde 200:** `{ cotizacionId, folio, vigenteHasta, venta: { clienteId, cotizacionId, lineas: [ { conceptoId, cantidad, cotizacionLineaId } ] }, calculo: CalculoDePrecios, advertencias }`. La terminal completa `documentoId`, los `lineaId` y `totalEsperado` (el `total` de `calculo`), agrega pagos o crédito y confirma por `POST /pos/ventas` o `POST /ven/documentos`. `calculo` trae los precios firmes y, si INV está habilitado, la existencia informativa para que la terminal muestre los faltantes (BR-VEN-003) antes de cobrar.
- **Errores:** 422 `ven.cotizacion.vencida` (estado `vencida`, o `abierta` con `vigenteHasta` anterior a hoy aunque la tarea aún no la haya marcado); 409 `ven.cotizacion.transicion_invalida` (`convertida` o `perdida`); 422 `ven.cotizacion.linea_no_existe`; 422 `ven.cotizacion.cantidad_excede` (con `lineas: [ { cotizacionLineaId, pendiente } ]` al nivel del error); 422 `ven.cliente.no_valido` si el cliente es prospecto sin rol de cliente (duda T3).

**Qué hace la confirmación con una cotización de origen** (parte de SPEC-VEN-001 §6.1, «Confirmar», paso 1 de los efectos)
- La petición trae `cotizacionId` y, en cada línea que viene de ella, `cotizacionLineaId`. Una línea sin `cotizacionLineaId` es una línea nueva con el precio vigente de hoy. El `clienteId` debe ser el de la cotización o venir omitido: otro, 422 `ven.cotizacion.cliente_distinto`.
- **Bloquea la fila de la cotización (`FOR UPDATE`) antes que cualquier otro bloqueo.** Dos terminales convirtiendo la misma cotización se serializan: la segunda ve la `cantidadConvertida` ya sumada y, si no alcanza, recibe 422 `ven.cotizacion.cantidad_excede`; si la primera ya la convirtió toda, 409 `ven.cotizacion.transicion_invalida`.
- **Precio firme (BR-VEN-001, BR-VEN-002):** mientras la cotización esté vigente (`hoy ≤ vigenteHasta` en la zona de la empresa) el precio de lista, la lista, el descuento (tipo y porcentaje) y las tasas de impuesto son los **copiados en la cotización**, aunque el precio haya cambiado en el catálogo o el descuento del cliente haya vencido. Con esos datos, el servidor vuelve a calcular el importe de la cantidad que se convierte con el algoritmo de VEN-001 (no prorratea el importe anterior), de modo que 3 de 10 piezas dan lo mismo que una cotización de 3. En esas líneas no se aceptan `precioManual` ni `descuentoManual` (422 `ven.cotizacion.linea_con_precio_propio`).
- **Autorizaciones:** la excepción que se autorizó al cotizar no se pide otra vez mientras el precio y el descuento sean los de la cotización. La línea de la venta guarda la referencia con `heredada: true`; no consume una autorización nueva, porque una autorización sirve una sola vez (SPEC-CORE-002 §6.1; duda T2). Cambiar la cantidad convertida no cambia el porcentaje ni el precio unitario, así que sigue cubierta; cambiar cualquiera de los dos obliga a tratarla como línea nueva.
- **Estado:** suma `cantidadConvertida` por línea; con todas las líneas completas pasa a `convertida` y guarda la referencia al documento; con una parte, sigue `abierta` y su `vigenteHasta` no se renueva (duda N4). Publica `ven.cotizacion.convertida` en la misma transacción (cuerpo en «Eventos publicados»). Si la venta se revierte por cualquier motivo, la cotización queda como estaba.
- **Sin existencia al convertir:** rige el manejo de faltantes de la venta (UC-VEN-02 EX2).

**Perder** (`POST /ven/cotizaciones/{id}/perder`; `ven.cotizacion.crear`)
- **Cuerpo:** `{ motivoId, comentario?, version }`. `motivoId` es del catálogo `motivos` de CORE con `tipo: "perdidaCotizacion"` (el texto de `tipo` es libre hasta que se enumere, SPEC-CORE-002 §5.1 precisión 5); sus valores son pendientes del negocio (duda N5). `comentario` hasta 300 caracteres.
- **Efecto:** `abierta` o `vencida` pasa a `perdida`; responde 200 con la cotización. Bitácora y evento `ven.cotizacion.perdida` (cuerpo en «Eventos publicados»).
- **Errores:** 422 `ven.cotizacion.motivo_requerido` (falta, o no es del catálogo); 409 `ven.cotizacion.transicion_invalida`; 409 `core.version_obsoleta`.

**Vencimiento** (tarea diaria `VencerCotizaciones`, por `ITareasProgramadas`)
- Pasa a `vencida` toda cotización `abierta` con `vigenteHasta` anterior a la fecha local de hoy, en la zona de la empresa, y publica `ven.cotizacion.vencida` (cuerpo en «Eventos publicados») por cada una, cada una en su propia transacción, en lotes. Repetir la tarea no cambia nada. La hora de ejecución es parámetro de CORE (duda T5).
- **La vigencia se evalúa por fecha al convertir; la tarea no es la que decide.** Si la tarea no corrió, una cotización vencida igual se rechaza al convertir (422 `ven.cotizacion.vencida`).
- «Cotización vencida: se duplica como nueva con precios actuales» (§8) lo hace la interfaz: lee la cotización y crea una nueva con `POST`. No hay ruta de duplicar (duda T8).

**Imprimir** (`GET /ven/cotizaciones/{id}/pdf`; `ven.cotizacion.crear`, con la visibilidad de arriba)
- Responde 200 `application/pdf` con `Content-Disposition: inline; filename="cotizacion-{folio}.pdf"`. Se genera del objeto guardado, no de precios actuales; reimprimir da el mismo documento. Trae empresa, sucursal, folio, fecha, vigencia, cliente, unidad, líneas con sus copias, descuento por línea, impuestos, total y si los precios incluyen impuesto. No trae costo ni margen.
- Las leyendas, condiciones y datos de contacto del pie son valor del negocio pendiente (duda N6); mientras no existan, el pie queda vacío. La cotización no es comprobante fiscal.
- **Errores:** 404 `core.no_existe`; si la generación falla, 500 `ERR-INTERNO` y la cotización no cambia.

**Contrato en proceso.** VEN-002 no ofrece un contrato nuevo a otros módulos: `ICalculoPrecios` e `IConfirmacionVentas` son los de VEN-001 §6.1. Aporta cotizaciones a la vista única del cliente por `ISeccionHistorialTercero` (la misma implementación de VEN).

**Eventos publicados** (sobre y reglas comunes en `catalogo-api.md` §7; completados por DEC-139)

| Evento | Cuándo y en qué transacción | Cuerpo |
|---|---|---|
| `ven.cotizacion.creada` | `POST`, en su transacción, después del folio y de guardar la copia | `{ cotizacionId, folio, folioSerie, folioNumero, estado: "abierta", clienteId, clienteNombre, unidadId, vigenteHasta, moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total, observaciones, creadaPor, version, creadoEn, lineas: [ LineaDeCotizacion ] }` |
| `ven.cotizacion.actualizada` | `PUT`, en su transacción, con la copia recalculada | El mismo cuerpo, con el conjunto **completo** de líneas: sustituye al anterior. `folio` y `creadoEn` no cambian |
| `ven.cotizacion.convertida` | En la transacción de la venta que la usa (VEN-001, «Confirmar»), después de `ven.documento.confirmado`. Una vez por venta, también si la conversión es parcial | `{ cotizacionId, folio, documentoId, documentoFolio, completa, estado: "abierta"\|"convertida", version, lineas: [ { cotizacionLineaId, cantidadConvertida } ] }`. Van las líneas que cambiaron, con el **acumulado** convertido |
| `ven.cotizacion.vencida` | La tarea diaria, en la transacción de cada cotización. Sin usuario ni PC en el sobre | `{ cotizacionId, folio, clienteId, vigenteHasta, estado: "vencida", version }` |
| `ven.cotizacion.perdida` | `POST …/perder`, en su transacción | `{ cotizacionId, folio, clienteId, motivoId, comentario, estado: "perdida", version }` |

`LineaDeCotizacion` es la `LineaDeEvento` de VEN-001 **sin** `costoUnitario`, `almacenId`, `surtidaPorOrigen` ni `origenLineaId`, y con `cantidadConvertida`. Su `lineaId` es el de la fila de `ven_cotizacion_linea`. `convertir` no publica nada: es una preparación sin efecto.

**Permisos y parámetros.** Permisos: `ven.cotizacion.crear` (de `permisos.md`), `ven.venta.crear` para convertir y el permiso nuevo `ven.cotizacion.consultar_todas` (propuesto, duda T4). Parámetros propuestos (códigos pendientes de confirmar, duda T5): `ven.cotizacion_vigencia_dias` (entero mayor que cero, sin valor sembrado), `ven.cotizacion_publico_general` (lógico, apagado) y la hora de la tarea de vencimiento.

**Pendientes del contrato**
- **T1.** `convertir` como preparación sin efecto, y que el estado cambie al confirmar la venta. Recomendación: sí; la tabla de §5 no dice qué hace la ruta y `catalogo-api.md` §5 ya pone `cotizacionId` en el cuerpo de la venta.
- **T2.** SPEC-VEN-002 §8 dice que la autorización «viaja a la venta» y SPEC-CORE-002 dice que una autorización sirve una vez. Recomendación: la venta hereda la referencia (`heredada: true`) sin consumir otra.
- **T3.** Un prospecto no es cliente: no puede comprar. Recomendación: al convertir, el vendedor le agrega el rol de cliente en TER antes de confirmar; la interfaz lo ofrece en el mismo paso.
- **T4.** «Un vendedor ve las suyas; el supervisor, todas» no tiene permiso en `permisos.md`. Recomendación: `ven.cotizacion.consultar_todas` para supervisor, gerente y administrador.
- **T5.** Códigos de parámetros y hora de la tarea.
- **T6.** (cerrada por DEC-139) Editar publica `ven.cotizacion.actualizada`: sin él, el central se quedaría con la primera versión.
- **T7.** Biblioteca para generar el PDF: debe correr en Windows y Linux (NFR-COM-02) y su licencia se revisa antes de adoptarla.
- **T8.** Duplicar una cotización vencida no tiene ruta. Recomendación: la hace la interfaz; no se agrega ruta.
- **T9.** BR-AUT-008 pide el vehículo en la cotización cuando la búsqueda fue por vehículo, pero AUT no depende de VEN y VEN no conoce AUT. Recomendación: `unidadId` genérico; la obligación vive en la interfaz y en la búsqueda de AUT; verificar propiedad del cliente.
- **T10.** Las tasas de impuesto de la copia son las de la cotización; un cambio de tasa por ley durante la vigencia es un caso que FIS debe validar (BR-FIS-005).
- **N1.** Días de vigencia de una cotización (DP-25). Sin dato no se puede cotizar: el sistema pide configurarlo. Recomendación: que el negocio dé el número antes de la primera prueba.
- **N2.** ¿Se cotiza al público en general (sin nombre)? Recomendación: no; si el cliente no quiere dar datos, se crea un prospecto con el nombre.
- **N3.** ¿Se puede corregir una cotización ya entregada? Recomendación: sí mientras esté abierta y sin ventas; se recalcula a precios de hoy y la vigencia corre desde la corrección.
- **N4.** Si se convierte solo una parte, ¿la cotización sigue abierta con lo que falta? Recomendación: sí, con la misma vigencia; si vence con una parte vendida, queda vencida.
- **N5.** Motivos para cerrar una cotización como perdida (precio, competencia, ya no lo necesita…): los da el negocio; el sistema no inventa la lista.
- **N6.** Texto del pie de la cotización: condiciones, aviso de que no es comprobante fiscal, datos de contacto y logotipo.
- **N7.** Si la cotización es indispensable para aceptar E1 (M) o útil (S) (§12.2): DEC-047 la incluye en E1; solo queda su prioridad.

## 6. Flujos

1. Crear: usa el mismo cálculo de precios que la venta; asigna folio; vigencia = fecha + parámetro; guarda copia de precios.
2. Convertir: prepara una venta con las líneas y los precios de la cotización, marcada con origen en la cotización; la confirmación sigue SPEC-VEN-001, con la diferencia de que el precio no se recalcula mientras la cotización esté vigente.
3. Vencimiento: tarea diaria que pasa a vencida las abiertas fuera de vigencia y publica el evento.
4. La cotización no reserva existencia.

## 7. Validaciones

- Cliente identificado o prospecto; no se cotiza al público en general salvo parámetro.
- Vigente para convertir.
- Cantidad a convertir no mayor a la cotizada menos la ya convertida.
- Con vehículo en contexto, la cotización lo registra.

## 8. Excepciones y recuperación

- Sin existencia al convertir: manejo de faltantes de la venta.
- Excepción de precio en la cotización: se autoriza al cotizar y la autorización viaja a la venta.
- Cotización vencida: se duplica como nueva con precios actuales.

## 9. Seguridad

Un vendedor ve sus cotizaciones; el supervisor, todas las de la sucursal.

## 10. Pruebas

Integración: conversión total y parcial; precio firme tras cambio de lista; vencimiento; pérdida con motivo obligatorio. Aceptación: AC-VEN-06, AC-CAT-01.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Cotizacion`, `CotizacionLinea` |
| Casos de uso | `CrearCotizacion`, `EditarCotizacion`, `ConvertirCotizacion`, `PerderCotizacion`, `VencerCotizaciones` |
| Rutas (DEC-067) | grupo `Cotizaciones` |
| Eventos | `ven.cotizacion.creada`, `.actualizada`, `.convertida`, `.vencida`, `.perdida` |
| Migraciones | Dos tablas; serie; parámetro de vigencia; motivos de pérdida |
| Interfaz | Reutiliza la pantalla de venta en modo cotización; lista de cotizaciones; impresión |
| Orden | 1) cotización sobre la calculadora; 2) impresión; 3) conversión; 4) vencimiento; 5) pérdida |

## 12. Preguntas abiertas

1. Vigencia por defecto.
2. ¿La cotización es M o S en E1? (`07-backlog/prioridades.md` §6).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-133) |

**Dudas para la aprobación:** al final de SPEC-VEN-001. Las técnicas están resueltas en DEC-131 y SC-015.

**Aprobada (DEC-133, Ortega, 2026-12-02),** con las recomendaciones de negocio. Los datos del cliente siguen pendientes y van como parámetros.
