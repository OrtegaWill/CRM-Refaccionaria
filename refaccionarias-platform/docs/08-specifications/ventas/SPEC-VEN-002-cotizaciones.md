# SPEC-VEN-002 — Cotizaciones

| | |
|---|---|
| **Aprobación DEC-207 (2026-12-04)** | **Aprobada** §14. Prevalece sobre las notas «pendiente de aprobación» de esas secciones |
| Módulo | VEN |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-133) |
| Depende de | SPEC-VEN-001 |
| Decisiones | DEC-047 |
| Enmienda | §14, contexto de la búsqueda (BR-AUT-008): **Propuesta, pendiente de aprobación** (D-13, DEC-204). No autoriza a programar (DEC-032) |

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

## 14. Propuesta, pendiente de aprobación: contexto de la búsqueda en la cotización (D-13)

**Estado:** Propuesta, pendiente de aprobación. La decisión de programar el flujo está tomada (D-13, DEC-204, SC-022); el texto de esta sección no autoriza a programar hasta aprobarse (DEC-032). La aprobación de §13 no la cubre. La parte de la extensión está en SPEC-AUT-001, sección con el mismo estado.

**Base:** BR-AUT-008; FR-VEN-001; FR-AUT-010; US-VEN-007; UC-VEN-02; CP-VEN-54; SC-014 («VEN guarda el identificador y el texto que le entrega la interfaz»); regla dura 2; §5.1, duda T9.

### 14.1 Comprobado en el código (2026-12-04, solo lectura)

- La cotización solo admite `unidadId` (opcional, unidad de TER, activa y del cliente) y el PDF imprime esa unidad.
- El vehículo en contexto vive en la pantalla de búsqueda y en la de partes por vehículo. La ficha dice «Cotizar» como texto; no se pasa la parte ni el vehículo a la venta. La búsqueda dentro de la venta no envía `configuracionId`.
- `unidadId` no basta: el vehículo buscado puede no ser una unidad registrada del cliente, y no se crean unidades para suplirlo.

### 14.2 Reglas

1. La cotización puede guardar un **contexto de búsqueda**: `{ tipo, id, texto }`. VEN no interpreta `tipo` ni `id`, no los verifica contra otro módulo y no llama a ninguno por ellos. No se crea la dependencia VEN → AUT ni una nueva AUT → VEN. Ningún nombre de VEN (código, columnas, pantallas de sus bibliotecas) menciona el giro.
2. `texto` es la **copia** que entrega la interfaz al guardar (como BR-VEN-007): un cambio posterior en el origen no la toca.
3. Hay **a lo sumo uno por cotización**, en el encabezado. No hay contexto por línea.
4. Es independiente de `unidadId`: ninguno exige ni rellena al otro, y VEN no los compara. Cambiar de cliente quita la unidad (como hoy) y conserva el contexto.
5. La obligación de BR-AUT-008 («cuando la búsqueda se hizo por vehículo») la cumple la interfaz con la extensión. El servidor no puede saber cómo se buscó: no exige el campo.
6. No cambia precios, descuentos, impuestos, autorizaciones, existencia ni estados. No dice que las líneas sean compatibles: la compatibilidad sigue saliendo solo de las aplicaciones (BR-AUT-001).
7. Se edita solo donde ya se edita la cotización (`abierta` y sin conversiones). Al convertir no se copia al documento de venta: BR-AUT-008 habla de la cotización.
8. Con la extensión deshabilitada, lo ya guardado se sigue leyendo e imprimiendo, y una edición que no envíe el campo lo conserva.

### 14.3 Contrato (sin rutas ni permisos nuevos)

| Punto | Cambio |
|---|---|
| Objeto `Cotizacion` | Campo nuevo `contextoDeBusqueda: { tipo, id, texto } \| null`; siempre presente en la respuesta |
| `POST /ven/cotizaciones` | `contextoDeBusqueda?` |
| `PUT /ven/cotizaciones/{id}` | `contextoDeBusqueda?`: ausente no cambia; `null` lo borra; un objeto lo reemplaza completo (igual que `unidadId`) |
| Validación | Los tres obligatorios si el objeto viene. `tipo`: 1 a 60, minúsculas, dígitos, punto y guion bajo, empieza con letra. `id`: UUID distinto de cero. `texto`: se recorta; 1 a 200, sin saltos de línea ni caracteres de control. Falla: 422 `core.datos_invalidos` con `detalle.campo` = `contextoDeBusqueda.tipo`, `.id` o `.texto`; no consume folio |
| Idempotencia | `Idempotency-Key` como hoy. La huella del alta incluye el contexto **solo cuando viene**, para que las huellas ya guardadas sigan valiendo; mismo `cotizacionId` con otro contexto responde 409 `ven.cotizacion.ya_creada` |
| Eventos | `ven.cotizacion.creada` y `.actualizada` agregan `contextoDeBusqueda` (campo opcional, en la misma transacción). `.convertida`, `.vencida` y `.perdida` no cambian |
| Bitácora | El resumen de alta y edición lo incluye (valor anterior y nuevo) |
| PDF | Con contexto, una línea con `texto` tal cual, sin rótulo añadido, bajo la del cliente (y la de la unidad si la hay). Sin contexto, el documento no cambia. Reimprimir da lo guardado |
| Lista, `convertir`, historial del cliente | Sin cambio |

`texto` no debe llevar datos personales: qué contiene lo fija quien lo compone (SPEC-AUT-001).

### 14.4 Datos y migración

- `ven_cotizacion` agrega `contexto_tipo` (texto 60), `contexto_id` (identificador) y `contexto_texto` (texto 200), las tres opcionales, con una restricción: las tres nulas o las tres con valor. Sin llave foránea, sin índice y sin tabla nueva.
- Migración nueva de `ven`, solo de agregar columnas; las cotizaciones existentes quedan sin contexto y no se rellenan. Número: el siguiente libre al abrir la iteración (`main` llega a 0011 y la rama de IT-173 ocupa 0012; previsto `ven/0013_contexto_de_busqueda_en_cotizaciones.sql`).

### 14.5 Interfaz de la venta (genérica)

- Entrada de ticket: un servicio en memoria de la biblioteca de ventas recibe de otra pantalla una lista de `{ conceptoId, codigo, nombre }` y un contexto opcional. No usa la dirección ni almacenamiento del navegador; se borra al salir la sesión o entrar otra persona, y el cierre de sesión pregunta si tiene algo.
- Al abrir `/venta` sin `cotizacion`, `editarCotizacion` ni `recuperar`, y con la entrada llena, se arma un ticket nuevo con esas líneas (cantidad 1; las repetidas se suman) y la entrada se vacía. Si no se puede cargar, la entrada se conserva.
- El ticket muestra el texto del contexto. Se envía al guardar la cotización; nunca en `calcular` ni al cobrar. Al corregir solo se manda si cambió.
- El contexto que llegó por la entrada se conserva mientras quede alguna de las líneas con las que llegó; al quitar la última se descarta (pregunta V1). El de una cotización cargada para corregir se conserva. «Traer con precios de hoy» lo conserva; cancelar o empezar otro ticket lo borra.
- Dejar en espera un ticket con contexto pide confirmación y avisa que el contexto no se guarda (pregunta V2).
- El detalle de la cotización muestra el texto guardado. Solo con la bandera `cotizaciones`; sin ella nada cambia.

### 14.6 Criterios de aceptación (pasa o falla)

| Nº | Criterio |
|---|---|
| 1 | CP-VEN-54: búsqueda por vehículo, parte encontrada, cotización guardada: `GET /ven/cotizaciones/{id}` devuelve el mismo `tipo`, `id` y `texto`, y el PDF contiene el texto |
| 2 | Sin contexto, crear, editar, convertir e imprimir se comportan como antes y la respuesta trae `contextoDeBusqueda: null` |
| 3 | `PUT` sin el campo lo conserva; con `null` lo borra; con otro objeto lo reemplaza |
| 4 | Cada validación de §14.3 responde 422 sin cotización, sin folio consumido y sin evento |
| 5 | Evento y bitácora lo llevan en la misma transacción; un fallo no deja ninguno |
| 6 | Convertir y confirmar la venta no cambia el contexto de la cotización ni agrega nada al documento |
| 7 | Pruebas de arquitectura y de palabras del giro en verde: VEN y sus bibliotecas sin referencia a AUT ni palabras del giro |
| 8 | Las cotizaciones anteriores a la migración se leen e imprimen, y repetir su alta con la misma clave o el mismo cuerpo sigue respondiendo igual |

### 14.7 Casos de prueba

Servidor (integración .NET; iteración **compleja**, DEC-104; literales propios y datos ficticios, con `tipo` de prueba ajeno a la extensión): alta y consulta; alta sin contexto; `PUT` ausente, `null` y reemplazo; tabla de validaciones, incluidos 60/61 y 200/201 caracteres y texto de solo espacios; alta repetida igual (responde como hoy) y con otro contexto (409); cuerpo de los dos eventos; bitácora; PDF con y sin contexto, con y sin unidad; conversión parcial y total; otra sucursal u otra empresa (404, sin fuga del texto); `PUT` fuera de `abierta` o con conversiones (409, sin cambio); migración sobre una base con cotizaciones.

Interfaz: entrada de ticket con ticket nuevo; borrado al cambiar de persona; envío en alta; `PUT` sin el campo cuando no cambió; no viaja en `calcular` ni en la venta; quitar la última línea de la entrada lo descarta; aviso al dejar en espera; bandera apagada.

### 14.8 Mutaciones que deben morir (DEC-110; contratos)

1. `PUT` sin el campo borra el contexto guardado.
2. `PUT` con `null` lo conserva.
3. El alta no guarda alguno de los tres valores.
4. La huella ignora el contexto, o lo incluye aun cuando no viene.
5. Se acepta el objeto con `texto` vacío o `id` en ceros.
6. El evento `.actualizada` sale sin el contexto.
7. El PDF omite el texto.
8. La interfaz envía el contexto en la confirmación de la venta, o lo omite al guardar.

### 14.9 Archivos a reservar para programarlo

Dos partes, con §14.3 como contrato.

- **Servidor:** la migración de §14.4; `Modulos/Ventas/Ventas.Aplicacion/AdministrarCotizaciones.cs`, `CotizacionDeOrigen.cs`, `ConsultarCotizaciones.cs`, `ImprimirCotizacion.cs`; `Pruebas/Integracion/Ventas/CotizacionContextoPruebas.cs` (nuevo), `CotizacionesPruebas.cs` (lista de claves del objeto); `Pruebas/Arquitectura/Cuentas/CuentasDeVentas.cs`; `docs/05-data-model/diccionario-datos.md`, `docs/04-architecture/catalogo-api.md`, `docs/09-testing/casos-prueba.md`. Choca con IT-173 en `database/migrations/ven/` y en las cuentas de migraciones: se abre después de integrarla o con la reserva coordinada.
- **Interfaz** (junto con los archivos de SPEC-AUT-001): `bibliotecas/nucleo/ventas/entrada-de-ticket.ts` y su prueba (nuevos), `cotizaciones.tipos.ts`, `index.ts`; `aplicacion/src/app/ventas/carrito.ts` y `carrito.spec.ts`, `venta-mostrador.ts`, `cotizaciones.ts`, `contexto-de-busqueda.spec.ts` (nuevo), `LEEME-cotizaciones.md`.

Las rutas de código son relativas a `src/backend`, `src/frontend` y `refaccionarias-platform`.

### 14.10 Preguntas para el dueño del producto

| Nº | Pregunta | Recomendación |
|---|---|---|
| V1 | ¿El vendedor puede quitar a mano el contexto dejando las líneas? | No; se va al quitar las líneas con las que llegó, o se reemplaza con otra búsqueda. BR-AUT-008 dice que se registra |
| V2 | La venta en espera no guarda el contexto. ¿Basta el aviso o se amplía `pos_venta_espera`? | Aviso en esta iteración; ampliar la espera sería otra enmienda (SPEC-POS-001) |
| V3 | El PDF mostrará el vehículo junto a líneas que pueden estar «verificar» o sin aplicación. ¿Se agrega alguna leyenda? | La redacta el negocio; mientras no exista, no se inventa |
| V4 | ¿El documento de venta nacido de la cotización debe mostrar el vehículo? | No en E1 |

## 15. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni el estado de la especificación. Describe lo que se halló leyendo la rama `iter/IT-307-spec-ven-estado` en `d177306e`; no se compiló, no se corrieron pruebas ni se consultó la CI. Las líneas «Estado» de las fichas `docs/iteraciones/` no se usan como evidencia de integración. Rutas de código relativas a `src/backend` y `src/frontend`.

**Construido** (matriz: IT-047 en servidor, PR 48; IT-042 e IT-052 en interfaz)
- Rutas (`Modulos/Ventas/Ventas.Api/RutasDeCotizaciones.cs`): `POST`, `GET` y `PUT /ven/cotizaciones`, `GET /{id}`, `GET /{id}/pdf`, `POST /{id}/convertir` y `POST /{id}/perder`.
- Eventos declarados en `DeclaracionVentas.cs`: `ven.cotizacion.creada`, `.actualizada`, `.convertida`, `.vencida` y `.perdida`. Vencimiento: `Ventas.Api/TareaDeVencimientoDeCotizaciones.cs`.
- Tablas: `ven_cotizacion`, `ven_cotizacion_linea`, `ven_cotizacion_linea_impuesto`, `ven_cotizacion_linea_autorizacion` (`database/migrations/ven/0002`). Parámetros `ven.cotizacion_vigencia_dias` y `ven.cotizacion_publico_general` (`Modulos/Ventas/LEEME.md`).
- Interfaz: `aplicacion/src/app/ventas/cotizaciones.ts` y `cotizacion-flujo.ts`; bandera `cotizaciones` encendida en `entorno.ts`.

**§14, contexto de la búsqueda:** aprobada por DEC-207 (cabecera de este documento) y construida. Los rótulos «Propuesta, pendiente de aprobación» de la fila «Enmienda» y del título y estado de §14 quedaron desfasados.
- Servidor: IT-201, PR 126. `contextoDeBusqueda` en alta y corrección; migración `ven/0013_contexto_de_busqueda_en_cotizaciones.sql`; pruebas en `Pruebas/Integracion/Ventas/CotizacionContextoPruebas.cs` (`CP-VEN-54`).
- Interfaz: IT-208, PR 135. `bibliotecas/nucleo/ventas/entrada-de-ticket.ts`; pruebas `aplicacion/src/app/ventas/contexto-de-busqueda.spec.ts` y `aplicacion/src/app/automotriz/pase-a-cotizacion.spec.ts`.
- §14.10: según DEC-207, V1 no, V2 solo aviso, V4 no en E1; V3 (leyenda del PDF) pendiente.

**Pruebas halladas:** `CotizacionesPruebas.cs` (varias `AC_VEN_06_…`), `CotizacionDeCuatroLineasPruebas.cs` (`CP_VEN_06_AC_VEN_06_…`); CP-VEN-51 según la matriz, sección «Verificación de CAT, TER y VEN».

**Pendiente o no verificado**
- §2 «envío» de la cotización: no se halló ruta ni acción de envío (búsqueda en `Modulos/Ventas` y `app/ventas`); sí el PDF.
- Encabezado del negocio en el PDF: `Modulos/Ventas/LEEME.md` lo anota como pendiente de conectar a CORE, pero la clase `EncabezadoSinConfigurar` (`Ventas.Aplicacion/EncabezadoDelNegocio.cs`) ya recibe `IDatosDelComprobante`; no se comprobó el PDF resultante.
- §12: vigencia por defecto (dato del negocio) y prioridad M o S.
- No se verificaron los cuerpos de §5.1 campo por campo, el recorrido contra servidor real del contexto ni la revisión visual que IT-208 dejó anotada.
