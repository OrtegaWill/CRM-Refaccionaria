# SPEC-FIS-001 — Facturación CFDI 4.0

| | |
|---|---|
| Módulo | FIS |
| Entrega | E1 (factura de orden de servicio en E2) |
| Estado | **Aprobada para construir sin PAC** el 2026-12-03 por el dueño del producto (DEC-167): iteraciones A a G y P1 a P3 de §6.1, contra el simulador. No se enciende con un cliente hasta la iteración H, los valores del contador y la certificación |
| Depende de | SPEC-VEN-001, SPEC-VEN-003, SPEC-TER-001, SPEC-CAT-001 |
| Decisiones | ADR-013. DEC-167: la construcción ya no espera el PAC (DP-15); el encendido, sí. DEC-204 (D-07): rechazo por fecha después de un envío incierto, pendiente de construir |
| Enmienda SC-1348-FIS (2026-12-30; **Aprobada** (DEC-349, 2026-12-30); ficha IT-1348) | Contrato C7 (FIS implementa el puerto `IFacturacionDeVentas` de `Finanzas.Contratos`; sustituye al C6 propuesto), factura por `Total − D` de una venta sin facturar con descuento por liquidación, reparto entre conceptos y revalidación antes de timbrar. Puntos 9, 10 y 11 de §6.1, contratos y `revisar`. Sin cambio de BR-FIS-002 ni FR-FIS-004 y sin facturación parcial |
| Enmienda DEC-353 (2026-12-30; criterio **Aprobado** por Ortega; **no se programa** hasta que Ortega apruebe el resumen y estén aprobadas las especificaciones de DEC-353 punto 13) | Venta a crédito con emisor que tributa por flujo de efectivo (régimen confirmado: Persona Física con Actividades Empresariales y Profesionales). Nominativa a crédito: `I` `PPD` `99` más complementos de pago. Público en general a crédito: la global lleva solo lo cobrado (regla 2.7.1.21, criterio confirmado por el contador). BR-FIS-001 acotada y BR-FIS-002 enmendada (unicidad de la venta y de la aplicación fiscal de cada abono). C7 ampliado con el evento fiscal por abono. Descuento de IT-1348 solo sobre lo pendiente de facturación. Toca §6.1 puntos 5, 7, 9, 11 y 12 y las dudas F3, F7 y F9. Mientras no se construya, el comportamiento de hoy no cambia |
| Enmienda DEC-354 (2026-12-30; **Borrador: requiere validación del contador antes del timbrado productivo** y revisión de Ortega; ficha IT-1358, no lanzar) | Formas de pago: claves `01`, `04`, `28`, `03` y las demás del catálogo vigente; sin claves propias para saldo a favor ni anticipo (el anticipo conserva su forma real; el saldo a favor deja la global «pendiente del contador»). Forma de la global = la del comprobante de mayor importe incluido (en crédito de público en general, por lo cobrado en el periodo), sin desempate silencioso: empate → «pendiente de elegir forma», elige el responsable (permiso `fis.global.elegir_forma_pago`, bitácora). Sin global en cero ni con `99` (`fis.global.sin_cobros`). La `tarjeta` histórica no se convierte. Códigos `fis.forma_pago.empate_sin_seleccion` y `fis.forma_pago.seleccion_no_valida`. Toca §6.1 puntos 5, 6, 11, 12, los errores y F10. **Sustituye**, solo en la global, el desempate implícito por orden del periodo. Mientras no se programe, el comportamiento de hoy no cambia |
| Enmienda DEC-355 (2026-12-30; **Borrador: requiere validación del contador antes del timbrado productivo** y aprobación de Ortega; ficha IT-1359, no lanzar) | Regularización fiscal de una venta incluida en una global que después pide factura: CP-FIS-52 se conserva (sin nominativo directo), pero la solicitud abre un procedimiento controlado (cancelación 04 y reexpedición de la global, nominativo y relaciones), con propuesta y **registro manual** en la primera versión, agrupación por periodo, permiso `fis.regularizacion.autorizar` (propuesto), plazos del SAT mostrados y no fijados, y estado «regularización incompleta». El egreso pasa a alternativa con autorización de Ortega y del contador. Devoluciones A, B y C. Toca §6.1 puntos 1, 9 y 13, F6, F7 y la sección «Enmienda DEC-355». Mientras no se programe, el comportamiento de hoy no cambia |
| Enmienda DEC-356 (2026-12-30; decisión de Ortega; **Borrador: requiere validación del contador antes del timbrado productivo**) | Permisos `fis.regularizacion.preparar` y `fis.regularizacion.autorizar` aprobados y separados (quien prepara no autoriza) y estado «en regularización» por importe aprobado; las ventas «retenidas» siguen como propuesta. La nominativa facturada completa no admite descuento por liquidación en la primera versión (aviso antes de cobrar). Sección «Enmienda DEC-356» |
| Enmienda DEC-357 (2026-12-30; decisión de Ortega con cinco precisiones aprobadas; **Borrador: requiere validación del contador antes del timbrado productivo**; ficha IT-1364, no lanzar) | Devoluciones de ventas de público en general y la global. **Sustituye a F6 para la global:** antes de generarla, la global lleva el importe neto y no hay egreso; después, egreso relacionado con la global solo por lo incorporado; varias globales con reparto proporcional (propuesta); lo no incorporado se ajusta en cuentas por cobrar o saldo a favor; egreso ≠ reembolso. La nominativa sigue con BR-FIS-003. Sección «Enmienda DEC-357» |
| Enmienda DEC-358 (2026-12-30; propuesta cerrada por Ortega con siete ajustes; **Borrador: requiere validación del contador antes del timbrado productivo**; extensión de IT-1364, no lanzar) | Relaciones fiscales y efectos de los egresos (pregunta 41): trazabilidad completa sin modificar comprobantes; el egreso va al comprobante vigente donde quedó la operación (reexpedida o nominativa), nunca a un UUID cancelado; egresos previos contra una global que se regulariza se listan y se agrupan como pasos con autorización; relaciones 01, 03 y 04 por validar; FIN solo expone datos, sin libro contable. Matriz de cumplimiento, doce escenarios y CP-FIS-506 a 521. Sección «Enmienda DEC-358» |
| Enmienda DEC-360 (2026-12-30; **Aprobada** por Ortega sobre las respuestas del contador del mismo día; fichas IT-1359, IT-1364 e IT-1365, siguen «No lanzar»; sin timbrado productivo, DEC-295) | Cierra las preguntas 37, 38, 39, 41, 40A, 40B, 9, 6, 22 y 31. Global con un concepto por (venta o aplicación, `ObjetoImp`, impuesto/factor/tasa), ninguna venta omitida, perfil IVA 16 % de instalación y `fis.global.producto_sin_tratamiento`; grupo de regularización por periodo; plazo del 04 calculado y bloqueo total si vence; sin egreso como alternativa al 04; reexpedida sin relación 04; relación del egreso por regla (03/01); nominativa `PPD` con complementos de pagos anteriores o `PUE` si ya está pagada; saldo a favor con clave 17. Sección «Enmienda DEC-360». Lo vigente de las enmiendas anteriores no se reescribe: se marca «precisado» o «sustituido por DEC-360» |

## 1. Objetivo

Emitir comprobantes fiscales válidos a partir de documentos de venta, sin detener nunca la venta.

## 2. Alcance

Incluye: Emisor y sus secretos; datos fiscales del receptor; claves fiscales por concepto; factura individual; cola de timbrado; factura global; nota de crédito por devolución; cancelación con motivo; bitácora fiscal.

No incluye: Autofacturación y complemento de pago (V1); factura consolidada de flotilla (V2). Todo lo que dependa del proveedor concreto de timbrado queda como interfaz hasta elegirlo.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIS-001 a 008, 011, 013 |
| Reglas | BR-FIS-001 a 005; BR-CAT-006 |
| Historias | US-FIS-001 a 006 |
| Casos de uso | UC-FIS-01, 02, 03 |
| Criterios de aceptación | AC-FIS-01, 02, 03; CP-FIS-50 a 54 |

## 4. Entidades y modelo de datos

Diecinueve tablas, detalladas en §6.1, punto 5. Ocho ya estaban en el catálogo: `fis_emisor`, `fis_receptor`, `fis_clave_concepto`, `fis_comprobante`, `fis_comprobante_documento`, `fis_comprobante_relacion`, `fis_cola`, `fis_bitacora`. Once son nuevas: `fis_sucursal`, `fis_certificado`, `fis_credencial`, `fis_unidad`, `fis_impuesto`, `fis_forma_pago`, `fis_catalogo_version`, `fis_catalogo_valor`, `fis_comprobante_concepto`, `fis_comprobante_impuesto`, `fis_comprobante_xml`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1. Rutas, cuerpos, permisos y errores completos en §6.1; donde difieran de esta tabla, prevalece §6.1.

| Operación | Ruta | Permiso |
|---|---|---|
| Emisor | `GET`, `PUT /fis/emisor`; `POST /fis/emisor/certificados` | `core.parametro.editar` |
| Receptor | `GET`, `PUT /fis/receptores/{terceroId}` | `fis.factura.emitir` |
| Claves | `GET`, `PUT /fis/claves-concepto` | `cat.producto.administrar` |
| Facturar | `POST /fis/comprobantes` (documento de venta, uso) | `fis.factura.emitir` |
| Consultar y descargar | `GET /fis/comprobantes`, `/{id}/pdf`, `/{id}/xml` | `fis.factura.emitir` |
| Cancelar | `POST /fis/comprobantes/{id}/cancelar` (motivo, sustituto) | `fis.factura.cancelar` |
| Global | `POST /fis/globales` (periodo); `GET` | `fis.global.emitir` |
| Cola | `GET /fis/cola` | `fis.factura.emitir` |

## 6. Flujos

1. Facturar: valida que el documento no tenga comprobante vigente; valida datos del receptor y claves de los conceptos; crea el comprobante en estado pendiente y una entrada en la cola; responde de inmediato.
2. Procesador de la cola: en orden, arma y sella (o delega en el proveedor, según el PAC), llama al adaptador con una referencia propia, guarda el XML timbrado y pasa a timbrado; ante falla de conexión, reintenta con espera creciente; ante rechazo por datos, pasa a rechazado con el motivo.
3. Antes de reintentar un envío sin respuesta, consulta al proveedor si la referencia ya quedó timbrada.
4. Global: reúne los documentos confirmados del periodo sin comprobante individual ni global; genera un comprobante al público en general.
5. Nota de crédito: al registrarse la devolución de un documento facturado, crea el comprobante de egreso relacionado y lo encola.

### 6.1 Contrato detallado para construir (contrato primero)

Fija lo que falta para programar FIS **sin elegir PAC**. No cambia el estado de esta especificación ni las reglas BR-FIS. **Donde difiera de §4, §5, §6, §7 o §11, prevalece esta sección.** Todo nombre de contrato, evento, tabla o permiso ajeno a FIS existe en el código (`src/backend/Modulos/*/*.Contratos`, `database/migrations`), salvo los marcados **nuevo**. Las dudas van al final: F = fiscal o de negocio, T = técnica. Una regla fiscal solo aparece con su fuente (punto 2); lo que no se pudo confirmar es duda y **no se programa por omisión** (DEC-098: lo fiscal espera respuesta expresa).

**Marcas:** [PAC] depende del PAC · [CERT] se comprueba en la corrida de certificación con sus casos CP-FIS; no es pregunta ni tarea del contador (antes [CERT]; DEC-360) · sin marca: se puede programar ya.

#### 1. Alcance de E1

| Entra en E1 | Queda fuera |
|---|---|
| Emisor, certificado de sello digital, catálogos del SAT, claves por concepto, unidades, impuestos y formas de pago | Autofacturación (FR-FIS-009, V1) |
| Datos fiscales del receptor | Factura consolidada de flotilla (FR-FIS-012, V2) |
| Factura de **un** documento de venta, completa, con su cola sin internet | Factura de una parte de un documento, o de varios juntos |
| Factura global por periodo y por sucursal | Factura individual de una venta ya incluida en una global (F7; CP-FIS-52 la impide). **DEC-355 (borrador):** el nominativo directo sigue impedido; la regularización controlada es funcionalidad aparte (sección «Enmienda DEC-355», IT-1359) |
| Nota de crédito (egreso) por devolución de un documento amparado | Nota de crédito por descuento o bonificación posterior; anticipos (E2, SPEC-VEN-003) |
| Cancelación con motivo y sustitución | Retenciones, impuestos locales, comercio exterior, carta porte, otra moneda (solo MXN) |
| Representación impresa en PDF y descarga del XML | Envío por correo: CORE no tiene servicio de correo (C4, F17) |
| Simulador del PAC para desarrollo y pruebas | Adaptador real [PAC] |
| Complemento de pago: **duda F3** (FR-FIS-010 lo pone en V1, pero la venta a crédito ya existe en E1) | Contabilidad, pólizas, descarga de facturas recibidas |

La factura de una orden (FR-FIS-011, E2) no necesita nada más: es un `ven_documento` con `Origen`, y FIS no distingue el origen.

#### 2. Fuentes fiscales leídas

Consultadas el 2026-12-03. El programador las vuelve a abrir al construir: el SAT las reemplaza sin cambiar de nombre. **El contador valida su aplicación al caso; esta tabla no sustituye su criterio.**

| Clave | Fuente | Qué se tomó |
|---|---|---|
| S1 | Anexo 20 versión 4.0, DOF 13-01-2022: `http://omawww.sat.gob.mx/tramitesyservicios/Paginas/documentos/Anexo20_2022.pdf` | Sello (SHA-256 y RSA sobre la cadena original), límites de `Importe`, código QR |
| S2 | Esquema `http://www.sat.gob.mx/sitio_internet/cfd/4/cfdv40.xsd`, tipos `…/cfd/tipoDatos/tdCFDI/tdCFDI.xsd`, cadena original `…/cfd/4/cadenaoriginal_4_0/cadenaoriginal_4_0.xslt`, timbre `…/cfd/TimbreFiscalDigital/TimbreFiscalDigitalv11.xsd` | Estructura, longitudes y formato del RFC |
| S3 | Guía de llenado del CFDI: `http://omawww.sat.gob.mx/tramitesyservicios/Paginas/documentos/Anexo_20_Guia_de_llenado_CFDI.pdf` | Forma y método de pago, egresos, decimales (preguntas 37 a 41), sustitución (pregunta 42) |
| S4 | Guía de llenado del CFDI global: `…/documentos/Guia_llenado_CFDI_global.pdf` | Valores fijos y casos de uso de la global |
| S5 | Matriz de errores `…/documentos/MatrizDeErrores_CFDI_v40_20260325.xls` y catálogos `…/documentos/catCFDI_V_4_20261120.xls`, enlazados desde `http://omawww.sat.gob.mx/tramitesyservicios/Paginas/anexo_20.htm` | Que los catálogos se publican con fecha en el nombre; mensajes de validación |
| S6 | Código Fiscal de la Federación, última reforma 09-04-2026: `https://www.diputados.gob.mx/LeyesBiblio/pdf/CFF.pdf` | Arts. 29, 29-A y 30 (conservar 5 años) |
| S7 | Reglamento del CFF, art. 39: `https://www.diputados.gob.mx/LeyesBiblio/regley/Reg_CFF.pdf` | Remitir a certificar dentro de las 24 horas siguientes a la operación |
| S8 | Resolución Miscelánea Fiscal 2026, DOF 28-12-2025: `https://www.sat.gob.mx/minisitio/NormatividadRMFyRGCE/documentos2026/rmf/rmf/RMF_2026-DOF-28122025.pdf`. Se revisaron sus cuatro modificaciones publicadas en `…/normatividad_rmf_rgce2026.html`: no cambian las reglas citadas | Reglas 2.7.1.7, .21, .23, .29, .32 a .35, .39 y 2.7.2.9 |
| S9 | Esquema y preguntas de cancelación 2026: `https://www.sat.gob.mx/minisitio/Factura/documentos/EsquemaCancelacionCFDI.pdf` y `…/PreguntasFrecuentes_CancelacionFactura25082026.pdf` | Motivos 01 a 04, orden de la sustitución, plazos del receptor |

**Reglas que cambian el diseño**

1. **72 horas** (S8, 2.7.2.9): el PAC rechaza un comprobante cuya fecha de generación tenga más de 72 horas o sea futura, según el huso del código postal de expedición. Una cola detenida más tiempo obliga a fechar y sellar de nuevo; es el único caso en que cambia el XML y, por eso, el más peligroso para duplicar (punto 8).
2. **24 horas** para remitir la factura individual (S7), y 24 horas desde el cierre del periodo para la global (S8, 2.7.1.21). La cola avisa antes.
3. El PAC comprueba que el documento **no haya sido certificado antes por él mismo** (S8, 2.7.2.9, II). Reenviar los mismos bytes **al mismo PAC** no debe producir otro folio fiscal; a otro PAC, sí podría.
4. **La sustitución va al revés de lo intuitivo:** primero se timbra el sustituto con relación 04, después se cancela el original con motivo 01 y el folio del sustituto (S3, pregunta 42; S9). Durante ese lapso hay dos vigentes.
5. Un comprobante con relacionados vigentes es «no cancelable»: los relacionados se cancelan antes (S8, 2.7.1.34; S9).
6. Cancelar necesita el certificado del emisor (S8, 2.7.2.9) y, fuera de los supuestos de 2.7.1.35, la aceptación del receptor, que tiene tres días; si no contesta la primera solicitud, se da por aceptada (S8, S9).
7. Los conceptos admiten hasta seis decimales y los totales se redondean una sola vez al final (S3, preguntas 37 y 39). **Coincide con DEC-142.**

#### 3. Reglas comunes del contrato

- **Convenciones:** las de `catalogo-api.md` §1 y SPEC-VEN-001 §6.1. `Idempotency-Key` en toda escritura; además, la terminal genera `comprobanteId`, `cancelacionId` y `globalId` (UUID versión 7), que la base impide repetir. Listas `{ datos, pagina, tamano, total }`, máximo 200. Importes con dos decimales; los de concepto, los del punto 10. Fechas del servidor (`IReloj`).
- **Aislamiento:** empresa y sucursal de `IContextoOperacion`. Lo ajeno es 404 `core.no_existe`. Emisor, certificados, receptores, claves y correspondencias son **de la empresa**; comprobantes, cola y bitácora fiscal, **de la sucursal**.
- **La venta no se entera.** Ninguna operación de FIS escribe en tablas de otro módulo, cambia un documento de venta, mueve inventario, caja o crédito. Una falla de FIS o del PAC nunca detiene una venta (BR-FIS-001, ADR-013). FIS se puede deshabilitar y VEN, POS y FIN siguen igual.
- **Nada externo dentro de una transacción.** La llamada al PAC ocurre siempre sin transacción abierta ni bloqueos tomados.
- **Un comprobante no se edita** (BR-CORE-005). `PUT`, `PATCH` y `DELETE` sobre comprobantes responden 405 `core.ruta.metodo_no_permitido`. Se corrige con otro comprobante.
- **Copia completa:** al solicitar se copian emisor, receptor, conceptos, claves, impuestos y forma de pago. Un cambio posterior en clientes, claves o emisor no toca lo ya solicitado.
- **Declaración:** `DeclaracionFiscal.Codigo = "fis"`, nombre `Fiscal` y dependencia `["ven"]`, como ya están en `TablaDeModulos` y en la semilla de `core_modulo` (`core/0005`). CORE, TER y CAT se alcanzan por esa vía.
- **Deshabilitar FIS:** implementa `IProcesosAbiertos`; con comprobantes `pendiente`, `porConfirmar` o `cancelacionEnProceso` no se deshabilita. Las consultas y descargas siguen disponibles.
- **Datos ficticios:** pruebas, semillas y ejemplos usan RFC, nombres y certificados inventados, generados por la propia prueba. Ningún archivo `.cer`, `.key`, XML real ni credencial entra al repositorio (DEC-126).

#### 4. Estados del comprobante

| Estado | Qué significa | ¿Ampara la venta? | Pasa a |
|---|---|---|---|
| `pendiente` | Armado y sellado, en cola. **Consta que no se ha timbrado** | Sí: reserva el documento | `porConfirmar`, `timbrado`, `rechazado`, `descartado` |
| `porConfirmar` | Se envió y no se sabe si timbró | Sí | `timbrado`, `pendiente` (si se confirma que no), `rechazado` |
| `timbrado` | Tiene folio fiscal y XML guardado | Sí | `cancelacionEnProceso`, `cancelado` |
| `rechazado` | El PAC lo rechazó por sus datos. Final | No: libera el documento | — |
| `descartado` | Lo retiró una persona antes de timbrarse. Final | No: libera | — |
| `cancelacionEnProceso` | Se pidió cancelar y falta respuesta o aceptación | Sí: sigue vigente ante el SAT | `cancelado`, `timbrado` (si el receptor rechaza o no procede) |
| `cancelado` | Cancelado con acuse. Final | No: libera | — |

- **`porConfirmar` nunca se descarta, ni libera el documento, ni se vuelve a armar por decisión automática** salvo con la prueba del punto 8. Si no se resuelve, lleva `requiereAtencion: true` con su motivo y lo atiende una persona.
- Cada cambio se hace con `UPDATE … WHERE id = @id AND estado = @esperado` y una fila en `fis_bitacora`, en la misma transacción. Cero filas afectadas significa que otro proceso ya lo movió: se relee y no se insiste.
- `uuid` se escribe una vez: `UPDATE … WHERE uuid IS NULL`. Intentar poner otro es un error interno con alerta, nunca una sobrescritura.

#### 5. Tablas

Migración `fis/0001`. Convenciones de `modelo-fisico.md`: `id BINARY(16)`, columnas de creación y cambio (`creado_en`, `creado_por`, `dispositivo_id`, `actualizado_en`, `actualizado_por`, `version`) en las editables; solo las de creación en las de inserción. Toda tabla lleva `empresa_id` con llave a `core_empresa`; las marcadas **S**, además `sucursal_id` con llave a `core_sucursal`. Índice por cada llave foránea. Claves del SAT: `VARCHAR(20) COLLATE utf8mb4_bin`. La columna «Privilegios» es la de la cuenta de operar, que declara `Fiscal.Contratos.TablasFiscales` (`DeclaracionDeTablas`, IT-055): L leer, I insertar, A actualizar. **Ninguna tabla de FIS admite borrar.**

| Tabla | Columnas propias | Llaves únicas, índices y verificaciones | Privilegios |
|---|---|---|---|
| `fis_emisor` | `rfc VARCHAR(13)`, `nombre VARCHAR(300)`, `regimen_fiscal`, `ambiente VARCHAR(12)`, `proveedor VARCHAR(40) NULL`, `cola_detenida TINYINT(1)`, `cola_motivo VARCHAR(300) NULL` | Única `empresa_id`; `ambiente IN ('simulado','pruebas','produccion')` | L I A |
| `fis_sucursal` **nueva** | `codigo_postal CHAR(5)` (lugar de expedición), `zona_horaria VARCHAR(64)` | **S**; única `sucursal_id` | L I A |
| `fis_certificado` **nueva** | `numero CHAR(20)`, `rfc`, `nombre`, `vigente_desde DATETIME(3)`, `vigente_hasta DATETIME(3)`, `certificado BLOB`, `llave_cifrada BLOB NULL`, `nonce BINARY(12) NULL`, `etiqueta BINARY(16) NULL`, `version_llave INT`, `estado` | Única `empresa_id, numero`; un solo `activo` por empresa (columna generada); `estado IN ('activo','retirado')`; al retirar, `llave_cifrada`, `nonce` y `etiqueta` pasan a nulo | L I A |
| `fis_credencial` **nueva** [PAC] | `proveedor VARCHAR(40)`, `ambiente`, `contenido_cifrado BLOB`, `nonce`, `etiqueta`, `version_llave` | Única `empresa_id, proveedor, ambiente` | L I A |
| `fis_receptor` | `tercero_id` (llave a `ter_tercero`), `rfc VARCHAR(13)`, `nombre VARCHAR(300)`, `regimen_fiscal`, `codigo_postal CHAR(5)`, `uso_habitual NULL`, `correo VARCHAR(200) NULL` | Única `empresa_id, tercero_id`; índice `empresa_id, rfc` (no única: T6) | L I A |
| `fis_clave_concepto` | `alcance`, `concepto_id NULL`, `categoria_id NULL`, `clave_producto`, `clave_unidad NULL`, `objeto_impuesto NULL`, `validada_por NULL`, `validada_en NULL` | Exactamente uno de los dos (verificación según `alcance IN ('concepto','categoria')`); única `empresa_id, concepto_id`; única `empresa_id, categoria_id` | L I A |
| `fis_unidad` **nueva** | `unidad_clave VARCHAR(20)` (la de CAT copiada en la línea), `clave_unidad` | Única `empresa_id, unidad_clave` | L I A |
| `fis_impuesto` **nueva** | `impuesto_clave VARCHAR(20)` y `tasa DECIMAL(7,4)` (las de la línea), `impuesto_sat`, `tipo_factor`, `tasa_o_cuota DECIMAL(8,6) NULL` | Única `empresa_id, impuesto_clave, tasa`; sin tasa si el factor es exento | L I A |
| `fis_forma_pago` **nueva** | `origen VARCHAR(20)` (`forma`, `saldoFavor`, `anticipo`), `forma_clave VARCHAR(20)` (la de `core_forma_pago`, vacía en las otras dos), `clave_sat`; **DEC-354 (borrador):** sin columnas nuevas; `clave_sat` debe existir en `c_FormaPago` de la versión vigente; la fila (`forma`, `tarjeta`) histórica se conserva tal cual. *Propuesta del coordinador:* el origen `anticipo` deja de llevar clave propia (el anticipo conserva la forma real con que se recibió) y `saldoFavor` no da forma automática; sus claves son preguntas al contador | Única `empresa_id, origen, forma_clave` | L I A |
| `fis_catalogo_version` **nueva** | `nombre_archivo`, `sha256 BINARY(32)`, `publicado_en DATE`, `cargado_en`, `estado`, `filas INT` | Sin `empresa_id`: son del producto. Única `sha256`; una sola `vigente` (columna generada); `estado IN ('cargando','vigente','reemplazada','fallida')` | L I A |
| `fis_catalogo_valor` **nueva** | `version_id`, `catalogo VARCHAR(40)`, `clave VARCHAR(20)`, `descripcion VARCHAR(500)`, `vigente_desde DATE NULL`, `vigente_hasta DATE NULL`, `atributos JSON NULL` | Única `version_id, catalogo, clave`; texto completo en `descripcion` para buscar claves | L I |
| `fis_comprobante` | Ver abajo | Ver abajo | L I A |
| `fis_comprobante_concepto` **nueva** | `comprobante_id`, `numero INT`, `documento_linea_id NULL`, `documento_id NULL`, `clave_producto`, `no_identificacion VARCHAR(100)`, `cantidad DECIMAL(18,6)`, `clave_unidad`, `unidad VARCHAR(20) NULL`, `descripcion VARCHAR(1000)`, `valor_unitario`, `importe`, `descuento`, `base` (las cuatro `DECIMAL(18,6)`), `objeto_impuesto`, `ajuste DECIMAL(18,6)` (punto 10) | **S**; única `comprobante_id, numero`; `importe = base + descuento` | L I |
| `fis_comprobante_impuesto` **nueva** | `concepto_id` (de `fis_comprobante_concepto`), `numero`, `base DECIMAL(18,6)`, `impuesto_sat`, `tipo_factor`, `tasa_o_cuota DECIMAL(8,6) NULL`, `importe DECIMAL(18,6) NULL` | **S**; única `concepto_id, numero` | L I |
| `fis_comprobante_documento` | `comprobante_id`, `documento_venta_id` (llave a `ven_documento`), `papel`, `devolucion_id NULL` (llave a `ven_devolucion`), `total DECIMAL(14,2)`, `activo TINYINT(1)` | **S**; `papel IN ('ampara','sustituye','corrige')`; generada `ampara_activo = IF(activo = 1 AND papel = 'ampara', documento_venta_id, NULL)` **única** (BR-FIS-002); generada `devolucion_activa = IF(activo = 1 AND papel = 'corrige', devolucion_id, NULL)` **única** (BR-FIS-003); única `comprobante_id, documento_venta_id` | L I A |
| `fis_comprobante_relacion` | `comprobante_id`, `relacionado_id`, `uuid_relacionado CHAR(36)`, `tipo_relacion` | **S**; única `comprobante_id, relacionado_id` | L I |
| `fis_comprobante_xml` **nueva** | `comprobante_id`, `tipo`, `numero INT`, `contenido MEDIUMBLOB`, `sha256 BINARY(32)` | **S**; `tipo IN ('sellado','timbrado','acuse','noReconocido')`; única `comprobante_id, tipo, numero`; un solo `timbrado` (columna generada) | L I |
| `fis_cola` | `secuencia BIGINT AUTO_INCREMENT`, `operacion`, `comprobante_id`, `estado`, `intentos INT`, `proximo_en DATETIME(3)`, `enviado_en NULL`, `ultima_falla VARCHAR(40) NULL`, `no_existe_veces INT`, `no_existe_desde NULL` | **S**; única `secuencia`; `operacion IN ('timbrar','cancelar')`; `estado IN ('pendiente','enviando','porConfirmar','terminada')`; una sola entrada no terminada por comprobante y operación (generada, única); índice `sucursal_id, estado, proximo_en, secuencia` | L I A |
| `fis_bitacora` | `comprobante_id NULL`, `operacion`, `resultado`, `codigo VARCHAR(40) NULL`, `mensaje VARCHAR(500) NULL`, `duracion_ms INT NULL`, `referencia CHAR(32) NULL`, `xml_sha256 NULL` | **S**; índice `comprobante_id, creado_en`; **solo inserción** (`modelo-fisico.md` §6) | L I |

**`fis_comprobante` (S):** `tipo VARCHAR(10)` (`ingreso`, `global`, `egreso`); `estado VARCHAR(24)`; `requiere_atencion TINYINT(1)`, `atencion_motivo VARCHAR(300) NULL`; `ambiente`; `proveedor VARCHAR(40)` (a quién se envió; nunca cambia); `serie VARCHAR(25)`, `folio VARCHAR(40)`; `fecha DATETIME` local de expedición, sin milésimas; `zona_horaria`; `emisor_rfc`, `emisor_nombre`, `emisor_regimen`, `lugar_expedicion`; `receptor_tercero_id NULL`, `receptor_rfc`, `receptor_nombre`, `receptor_regimen`, `receptor_codigo_postal`, `uso_cfdi`; `forma_pago NULL`, `metodo_pago NULL`; `moneda CHAR(3)`; `subtotal`, `descuento`, `impuestos`, `total` (`DECIMAL(14,2)`); `ajuste_total DECIMAL(14,2)`; `certificado_id`, `certificado_numero`; `catalogo_version_id`; `armado_numero INT` (1, y sube al volver a fechar); `periodo_desde DATE NULL`, `periodo_hasta DATE NULL`, `periodicidad NULL`; `sustituye_a_id NULL`; `uuid CHAR(36) NULL`, `timbrado_en NULL`, `certificado_sat CHAR(20) NULL`; `rechazo_codigo NULL`, `rechazo_mensaje VARCHAR(500) NULL`; `cancelacion_motivo NULL`, `cancelacion_sustituto_uuid NULL`, `cancelacion_solicitada_en NULL`, `cancelado_en NULL`.

- Únicas: `uuid`; `sucursal_id, serie, folio`; sustituto vivo único por original (generada `IF(estado IN ('rechazado','descartado','cancelado'), NULL, sustituye_a_id)`); global viva única por tramo (generada con sucursal, `periodo_desde`, `periodo_hasta` y número de parte).
- Índices: `empresa_id, sucursal_id, creado_en, id`; `empresa_id, sucursal_id, estado, creado_en`; `empresa_id, receptor_rfc`; `empresa_id, receptor_tercero_id, creado_en`.
- Verificaciones: `total = subtotal - descuento + impuestos`; `timbrado`, `cancelacionEnProceso` y `cancelado` exigen `uuid`; `pendiente`, `rechazado` y `descartado` exigen `uuid IS NULL`.
- `fis_comprobante_documento.activo` pasa a 0 en la misma transacción en que el comprobante llega a `rechazado`, `descartado` o `cancelado`. Por esa columna, y no por el estado de otra tabla, la base sostiene BR-FIS-002. La llave es más estricta que la de `modelo-fisico.md` §4: cubre juntas la individual y la global.
- Conservación: sin purga. La ley pide al menos cinco años (S6, art. 30).
- FIS usa `IFolios` de CORE con los tipos `fis.ingreso`, `fis.global` y `fis.egreso`: `Serie` es `FolioAsignado.Prefijo` y `Folio`, el número con su longitud. El folio interno es independiente del folio fiscal y un hueco por rechazo o descarte es válido para FIS (T4).

**Parámetros** (`core_parametro_definicion`; módulo `fis`):

| Código | Nivel | Por omisión | Nota |
|---|---|---|---|
| `fis.global_periodicidad` | empresa | vacío: **no se emite global** | `diaria`, `semanal` o `mensual` [CERT] (F5) |
| `fis.global_automatica` | empresa | `false` | Emite sola al cerrar el periodo (F5) |
| `fis.global_maximo_documentos` | empresa | 1000 | Parte la global (T8) |
| `fis.facturar_credito` | empresa | `false` | [CERT] (F3). **DEC-353 (propuesta del coordinador):** sigue siendo el habilitador por empresa, apagado por omisión, hasta que estén aprobadas las especificaciones de DEC-353 punto 13 y la certificación. Encendido, distingue: nominativa a crédito → CFDI `I` al vender, `PPD`, `99`, más complementos; público en general a crédito → comprobante de operación y global por lo cobrado. **No** elige el criterio de flujo: este se deriva del régimen del emisor (`fis_emisor`). Con un régimen distinto del confirmado, la venta a crédito responde `fis.documento.credito_no_habilitado` aunque el parámetro esté encendido |
| `fis.ajuste_centavos_maximo` | empresa | vacío: no ajusta y no timbra lo que no cuadre | [CERT] (F8; recomendado 0.02). Limita la diferencia del total y también lo que se mueve la línea (punto 10) |
| `fis.alerta_cola_horas` | sucursal | 12 | Técnico: la mitad de las 24 horas |
| `fis.certificado_alerta_dias` | empresa | 60 | Técnico |

#### 6. Rutas

Base `/api/v1/fis`. Permisos propios: los tres de `permisos.md` §3.3 y tres **nuevos** (T5): `fis.emisor.administrar` (alcance de empresa), `fis.clave.administrar` y `fis.comprobante.consultar`. `fis.factura.cancelar` admite límite por importe del comprobante.

| Operación | Ruta | Permiso |
|---|---|---|
| Emisor | `GET`, `PUT /emisor`; `GET`, `PUT /sucursal` | `fis.emisor.administrar` |
| Certificados | `GET`, `POST /emisor/certificados`; `POST /emisor/certificados/{id}/retirar` | `fis.emisor.administrar` |
| Credenciales del PAC [PAC] | `PUT /emisor/proveedor`; `POST /emisor/proveedor/probar` | `fis.emisor.administrar` |
| Cola detenida | `POST /cola/reanudar` | `fis.emisor.administrar` |
| ¿Se puede facturar? | `GET /preparacion` | cualquiera de FIS |
| Catálogos del SAT | `GET /catalogos`; `GET /catalogos/{catalogo}?q&vigenteEn&pagina&tamano` | cualquiera de FIS |
| Claves y correspondencias | `GET`, `PUT /claves-concepto`; `GET`, `PUT /unidades`, `/impuestos`, `/formas-pago`; `GET /claves-concepto/faltantes` | `fis.clave.administrar` |
| Receptor | `GET`, `PUT /receptores/{terceroId}` | `fis.factura.emitir` |
| Revisar antes de facturar | `POST /comprobantes/revisar` (solo lectura) | `fis.factura.emitir` |
| Facturar | `POST /comprobantes` | `fis.factura.emitir` |
| Consultar | `GET /comprobantes`, `GET /comprobantes/{id}`, `GET /documentos/{documentoId}` | `fis.comprobante.consultar` |
| Descargar | `GET /comprobantes/{id}/xml`, `/pdf`, `/acuse` | `fis.comprobante.consultar` |
| Retirar de la cola | `POST /comprobantes/{id}/descartar` | `fis.factura.emitir` |
| Corregir con sustitución | `POST /comprobantes/{id}/sustituir` | `fis.factura.cancelar` |
| Cancelar | `POST /comprobantes/{id}/cancelar` | `fis.factura.cancelar` |
| Atender uno incierto | `POST /comprobantes/{id}/verificar`; `POST /comprobantes/{id}/resolver` | `fis.factura.cancelar` |
| Global | `GET /globales/propuesta`; `POST`, `GET /globales` | `fis.global.emitir`; **DEC-354 (borrador):** además `fis.global.elegir_forma_pago` (propuesto) para mandar `formasElegidas` en un empate |
| Ventas sin comprobante | `GET /documentos-sin-comprobante?desde&hasta` | `fis.global.emitir` |
| Cola | `GET /cola` | `fis.comprobante.consultar` |

**Cuerpos y respuestas**

- **`GET /preparacion`** → `{ lista, faltantes: [ { codigo, mensaje } ], ambiente, proveedor, certificadoVence, cola: { detenida, motivo?, pendientes, porConfirmar, masAntiguaEn? } }`. `codigo`: `emisor`, `lugarExpedicion`, `certificado`, `proveedor`, `catalogos`, `formasPago`, `impuestos`. La pantalla lo usa para explicar por qué no se puede facturar; nunca trae secretos.
- **`avisos` en `GET /preparacion`** (plazo de la global, punto 12; IT-092): `avisos: [ { codigo, mensaje, desde, hasta, limite, vencido, documentos, total } ]`, de la sucursal de la sesión; no impiden facturar. `limite` son las 24 horas desde el cierre del periodo (la medianoche que sigue a `hasta` en la zona de la sucursal); `documentos` y `total` cuentan las ventas pendientes: las que entran a la global y las excluidas solo por falta de claves.
  - `fis.global.plazo_por_vencer` (`vencido: false`): desde que pasan `fis.alerta_cola_horas` horas del cierre; si el parámetro no da un entero menor que 24, desde las 12.
  - En E1 este aviso comparte a propósito el parámetro de la alerta de la cola (`fis.alerta_cola_horas`): cambiarlo mueve los dos. Se separa cuando el contador fije el plazo (confirmado, DEC-204, SC-023); la separación está pendiente de construir.
  - `fis.global.plazo_vencido` (`vencido: true`): desde que pasan las 24 horas.
  - Se revisan los últimos 7 días (periodicidad `diaria`) o el mes anterior (`mensual`), y solo se avisa de periodos con ventas pendientes y sin global viva. Sin periodicidad válida o sin lugar de expedición de la sucursal, la lista va vacía.
  - Cada hora la tarea `fis.avisoDeGlobal` hace la misma revisión de las sucursales y la deja en la bitácora de tareas.
- **`avisos` de la cola y del certificado en `GET /preparacion`** (IT-112, punto 8 y 14): van en el mismo arreglo `avisos` que los de la global, así que sus objetos tienen otra forma. Ninguno impide facturar.
  - `fis.cola.atrasada`: `{ codigo, mensaje, comprobantes, masAntiguaEn }`. Cuenta las entradas de la cola de la sucursal con `operacion = timbrar` y no terminadas, cuya `creado_en` tiene más de `fis.alerta_cola_horas` horas (semilla 12; si el valor no es entero, 12). `comprobantes` es el número de atrasadas y `masAntiguaEn` la más antigua. Mensaje: «N comprobante(s) llevan más de H horas sin timbrar.»
  - `fis.cola.requiere_atencion`: `{ codigo, mensaje, comprobantes }`. `comprobantes` son los de la sucursal con `requiere_atencion = 1`.
  - `fis.cola.detenida`: `{ codigo, mensaje, comprobantes }`. Sale si el emisor de la empresa tiene `cola_detenida = 1`. El mensaje repite `cola_motivo` (o «sin motivo registrado») y pide corregir la causa y reanudar. `comprobantes` suma los pendientes (`pendiente`, `enviando`) y los `porConfirmar` de la sucursal.
  - `fis.certificado.por_vencer`: `{ codigo, mensaje, vigenteHasta, dias }`, uno por cada certificado `activo` de la empresa que sigue vigente y vence dentro del umbral. `dias` son los días completos que faltan. El umbral es `fis.certificado_alerta_dias`, nunca menor que 30 (si el valor no es entero, 30). **El aviso es continuo:** desde que el certificado entra en el umbral sale en cada revisión hasta que se renueva o vence; no hay cortes en 30, 15 y 7 días. Ya vencido no es aviso de por vencer: pasa al faltante `certificado` de `/preparacion`.
  - La tarea `fis.avisoDeCola` (mismo revisor que `fis.avisoDeGlobal`) revisa todas las sucursales con lugar de expedición y deja en la bitácora de tareas un resumen con el código y `comprobantes` o `dias` por aviso, o «sin avisos».
- **`PUT /receptores/{terceroId}`**: `{ rfc, nombre, regimenFiscal, codigoPostal, usoHabitual?, correo?, version? }` → 200 con lo guardado y `version`. Valida el formato del RFC con el patrón de `tdCFDI.xsd` (S2), su longitud según el tipo de persona, que régimen, código postal y uso existan y estén vigentes en el catálogo, y que el uso admita ese régimen y tipo de persona según las columnas del catálogo. El nombre se guarda como viene en la constancia, recortado y en mayúsculas: **no se le agrega ni se le quita el régimen de capital**. El RFC genérico se rechaza aquí. Que el nombre y el código postal coincidan con el SAT solo lo sabe el timbrado.
- **`POST /comprobantes/revisar`**: `{ documentoId, receptorTerceroId?, usoCfdi?, formaPago? }` → `{ puedeFacturar, impedimentos: [ { codigo, mensaje, lineas? } ], receptor, usoCfdi, formaPago, metodoPago, conceptos: [ … ], subtotal, descuento, impuestos, total, totalDocumento, ajuste, version }`. No guarda nada. *SC-1348-FIS:* agrega `descuentoPorLiquidacion` (el `D` vigente) e `importeAFacturar` (`Total − D`, calculado por FIS, no editable); `total` y `totalDocumento` no cambian de significado.
- **`POST /comprobantes`**: `{ comprobanteId, documentoId, receptorTerceroId?, usoCfdi, formaPago?, versionDocumento, versionReceptor }`. `receptorTerceroId` solo se admite si el cliente del documento es el «público en general» (F15). `formaPago` solo si FIS no la puede deducir o hay empate (punto 11).
  - **201** con `Location` y el comprobante en `pendiente`. **No espera al PAC.**
  - **200** `{ yaExistia: true, comprobante }` si el documento ya está amparado y el receptor es el mismo, con cualquier clave o `comprobanteId` (AC-FIS-01).
  - **409** `BR-FIS-002` con `comprobante` al nivel del error si ya está amparado por otro receptor o por una global.
- **Comprobante:** `{ id, tipo, estado, requiereAtencion, atencionMotivo?, ambiente, serie, folio, fecha, uuid?, timbradoEn?, emisor, receptor, usoCfdi, formaPago, metodoPago, moneda, subtotal, descuento, impuestos, total, documentos: [ { documentoId, folio, total } ], relacionados: [ { id, uuid, tipoRelacion } ], rechazo?: { codigo, mensaje, queHacer }, cancelacion?: { motivo, estado, solicitadaEn, canceladoEn? }, acciones: [ … ], version, creadoEn }`. `acciones` dice qué puede hacer este usuario ahora (`descartar`, `sustituir`, `cancelar`, `verificar`): la pantalla no repite las reglas.
- **`GET /comprobantes`** filtra por `q` (folio, folio de venta, RFC, nombre o folio fiscal), `tipo`, `estado`, `requiereAtencion`, `desde`, `hasta`, `documentoId` y `terceroId`; orden `-creadoEn`.
- **`POST /{id}/descartar`**: `{ motivo, version }`. Solo en `pendiente` y sin entrada `enviando`; si no, 409 `fis.comprobante.ya_enviado`.
- **`POST /{id}/sustituir`**: `{ comprobanteId, receptorTerceroId?, usoCfdi, formaPago?, observaciones, autorizacionId?, version }` (`autorizacionId` y el límite del rol también en «sustituir»: confirmado, DEC-204, SC-023). **`POST /{id}/cancelar`**: `{ cancelacionId, motivo, observaciones, autorizacionId?, version }`. Los dos, en el punto 13.
- **`POST /{id}/verificar`**: `{ version }`, obligatoria; una versión distinta de la vigente se rechaza como obsoleta (confirmado, DEC-194, SC-018). Solo para un comprobante que se está confirmando con el proveedor; fuerza la consulta al PAC, nunca envía, y responde con el estado que quede. **`POST /{id}/resolver`**: punto 8.
- **`GET /globales/propuesta?desde&hasta`** → `{ periodicidad, desde, hasta, cerrado, documentos, total, partes, formaPago, excluidos: [ { documentoId, folio, motivo } ] }`. **`POST /globales`**: `{ globalId, desde, hasta, totalEsperado, documentosEsperados }` → 201 con sus partes. Un total o conteo distinto del propuesto es 409 `fis.global.propuesta_desactualizada` con la propuesta nueva.
  - **DEC-354 (borrador, propuesta del coordinador):** cada parte de la propuesta agrega `formaPago` (nulo si hay empate o pendiente del contador), `formaPagoPendiente` (booleano), `pendienteDelContador` (booleano: el mayor depende de saldo a favor o de un anticipo sin forma real) y `opcionesFormaPago: [ { clave, comprobantes: [ { documentoId?, aplicacionId?, folio, importe } ] } ]` con los comprobantes de mayor importe empatados. `POST /globales` acepta `formasElegidas: [ { parte, formaPago } ]`, solo con `fis.global.elegir_forma_pago`; se guarda en `fis_comprobante` (`forma_pago_origen` `regla` o `elegida`, `forma_pago_elegida_por`, `forma_pago_elegida_en`) y en la bitácora (`fis.global.forma_elegida`, con opciones, elegida y usuario; BR-CORE-003). Una parte con empate sin elección válida no se emite; las demás partes y globales sí; con la elección, se emite sin intervención de desarrollo.

**Errores propios** (además de los comunes de SPEC-VEN-003 §5.1)

| HTTP | `codigo` | Cuándo |
|---|---|---|
| 409 | `BR-FIS-002` | El documento ya está amparado |
| 409 | `fis.comprobante.ya_registrado`, `fis.comprobante.transicion_no_valida`, `fis.comprobante.ya_enviado` | Identificador repetido con otros datos; el estado no admite la acción |
| 422 | `fis.emisor.incompleto`, `fis.certificado.no_disponible`, `fis.proveedor.no_configurado`, `fis.catalogo.no_cargado` | Falta preparación. Trae `faltantes` |
| 422 | `BR-FIS-001` | Receptor sin datos fiscales válidos. El mensaje dice que la venta irá a la global |
| 422 | `fis.receptor.no_es_el_cliente` | El receptor no es el cliente del documento (F15) |
| 422 | `BR-FIS-005` | Conceptos, unidades, impuestos o formas sin clave validada. Trae `lineas` con lo que falta |
| 422 | `fis.documento.cancelado`, `fis.documento.devuelto_por_completo`, `fis.documento.pendiente_de_cobro`, `fis.documento.credito_no_habilitado`, `fis.documento.linea_en_cero`, `fis.documento.moneda_no_admitida` | El documento no se puede facturar |
| 422 | `fis.forma_pago.requerida` | Empate o sin pagos conocidos. Trae `opciones`. **DEC-354 (borrador, propuesto):** queda solo para «sin pagos conocidos» del CFDI individual; los empates pasan a `fis.forma_pago.empate_sin_seleccion` |
| 422 | `fis.forma_pago.empate_sin_seleccion` | **DEC-354 (borrador, propuesto):** hay empate (formas de una operación, o comprobantes de mayor importe de una global) y no llegó elección. Trae `opciones` = solo las empatadas efectivamente usadas, nunca `99` |
| 422 | `fis.forma_pago.seleccion_no_valida` | **DEC-354 (borrador, propuesto):** la forma elegida no está entre las empatadas, o se mandó elección sin empate. Sustituye al antes propuesto `fis.forma_pago.no_empatada` |
| 422 | `BR-CAT-006` | El comprobante no cuadra con la venta. Trae `totalDocumento` y `totalComprobante` |
| 422 | `fis.cancelacion.motivo_no_valido`, `fis.comprobante.con_relacionados`, `fis.comprobante.sustitucion_en_curso` | Punto 13 |
| 422 | `fis.global.sin_periodicidad`, `fis.global.periodo_abierto`, `fis.global.periodo_no_valido`, `fis.global.sin_documentos` | Punto 12. **DEC-354 (borrador, propuesto):** se agrega `fis.global.sin_cobros`, **solo** cuando el periodo no tuvo ningún cobro; si hubo cobros pero todos quedaron excluidos, se conserva `fis.global.sin_documentos` (`SeleccionDeGlobal.cs:217`, «revise las excluidas y su motivo»). En ninguno se emite en cero ni con `99`. La pantalla muestra su texto en `fiscal.mensajes.ts` |
| 422 | `fis.global.periodo_ya_emitido` | `POST /globales` de un periodo que ya tiene global viva en la sucursal y todavía tiene ventas que entrarían (llegaron después). No se agregan solas; cómo ampararlas sigue en F5 |
| 422 | `fis.certificado.no_corresponde`, `fis.certificado.contrasena_incorrecta`, `fis.certificado.vencido`, `fis.certificado.de_otro_rfc`, `fis.certificado.no_es_de_sello` | Punto 14 |
| 428 | `requiere-autorizacion` | Cancelar o sustituir sobre el límite del rol: `accion: "fis.factura.cancelar"`, valor el total, unidad importe. En «sustituir», confirmado (DEC-204, SC-023) |

#### 7. Eventos y contratos neutros

**Publica FIS** (`EventosFiscales`, con `IEventos`, en la transacción del cambio; versión 1): `fis.comprobante.registrado`, `.timbrado`, `.rechazado`, `.descartado`, `.cancelacion_solicitada`, `.cancelacion_rechazada` y `.cancelado`. `registrado` lleva el encabezado, los conceptos con impuestos, los documentos y las relaciones; los demás, `comprobanteId`, `estado`, `uuid`, los campos que cambiaron y `version`. **Ningún evento lleva certificado, llave, credencial ni XML** (T9). El emisor, los receptores y las claves son datos de empresa y viajan como versión (SPEC-SYN-002 §5), sin evento.

**Lo que FIS consume de VEN.** El hecho es el de `ven.documento.confirmado`, `ven.documento.cancelado` y `ven.devolucion.registrada`, pero **hoy ningún módulo recibe eventos de otro en la misma sucursal** (SPEC-SYN-002, T4: «no existe el mecanismo»). FIS no inventa ese mecanismo: consulta un contrato de lectura y es idempotente por sus llaves únicas. Si después se construye la entrega local, el evento solo adelanta la misma revisión (T1).

**Contratos neutros que faltan.** Ninguno nombra lo fiscal; todos son aditivos y los puede usar cualquier otro módulo.

| # | Dónde | Contrato | Por qué |
|---|---|---|---|
| C1 | `Ventas.Contratos` | `IDocumentosParaIntegracion` **nuevo**, abajo | `IConsultaDeDocumentos` exige sesión y no trae los importes pagados con saldo a favor o anticipos; `IConsultasVentas` solo da agregados; `IDevolucionDeVentas` no lee una devolución guardada |
| C2 | `Ventas.Contratos`, lo implementa Caja | `IPagosRecibidosDeDocumento` **nuevo**, abajo | La forma de pago la conoce POS. FIS no depende de POS ni VEN lo llama: VEN publica el puerto, POS (que ya depende de VEN) lo implementa y FIS lo consulta. Sin implementación, la forma se captura |
| C3 | Instalador y configuración | Archivo `secretos/datos-protegidos.clave` (32 bytes al azar) y la clave de configuración `Plataforma:Secretos:ArchivoDeLlave` | Llave maestra fuera de la base (punto 14). Entra en el respaldo cifrado, como los demás secretos |
| C4 | CORE | Servicio de correo saliente configurable por empresa | Solo para el envío de facturas (F17). No bloquea nada |
| C5 | `Finanzas.Contratos` | Lectura de abonos aplicados a un documento de venta, con fecha, forma e importe | **Solo si F3 decide el complemento de pago.** Agrega FIS → FIN opcional en `arquitectura-modular.md` §4. **DEC-353 (propuesta del coordinador):** no se construye aparte; lo cubre la operación 3 de C7 (abajo) |
| C6 | — | **Sustituido por C7** (DEC-349). Era una lectura `IDescuentosDeLiquidacion` de FIN que FIS consultaba al facturar (propuesta de IT-1348, nunca aprobada ni programada) | Historial en `docs/iteraciones/IT-1348.md` |
| C7 | `Finanzas.Contratos`, lo implementa FIS (SC-1348-FIS) | `IFacturacionDeVentas` **nuevo**: (1) consultar por venta `estado` (`sin_facturar`, `pendiente`, `facturada`, `cancelada_concluida`, `sustituida`), referencia opaca al comprobante, UUID cuando exista, inclusión en global timbrada, estado de cancelación, sustituto vigente, `admiteDescuento`, `motivo` y conceptos y cantidades cuando estén disponibles; (2) registrar y revertir el descuento por liquidación en una tabla de FIS, en la transacción de FIN | FIN consulta a FIS sin leer sus tablas ni conocer términos fiscales. El puerto lo declara el consumidor (FIN) y lo implementa el proveedor (FIS): excepción acotada a puertos neutros, sin ciclo (`arquitectura-modular.md` §4; distinto de C2, que declara VEN). Arista FIS → FIN opcional. Sin implementación (FIS nunca instalado), FIN trata toda venta como sin facturar; FIS deshabilitado o estado desconocido niega el descuento. Detalle: IT-1348 §5. **Ampliado por DEC-353** (operación 3, abajo) |

**C7 ampliado: evento fiscal por abono (DEC-353 punto 10).** Se conserva todo lo anterior de C7 (consultar; registrar y revertir el descuento).
- **Qué.** Cada abono confirmado en FIN, y cada reversa, genera en FIS un **evento fiscal trazable e idempotente**.
- **Contenido mínimo:**
  - identificador del abono y de la venta;
  - fecha e importe del pago;
  - tipo de operación fiscal (`nominativa`, `publico_general` o `pendiente_informacion`, según la solicitud de facturación del comprador, DEC-353 punto 1);
  - distribución por conceptos e impuestos;
  - estado del procesamiento fiscal (`pendiente_de_incorporar`, `incorporado`, `revertido`; nombres propuestos);
  - relación con el CFDI que lo incorporó: el complemento de pago en la nominativa, la global en la de público en general.
- **Unicidad (BR-FIS-002 enmendada).** Un importe cobrado tiene una sola aplicación fiscal vigente por (abono, documento de venta), y un reintento devuelve la misma.
- **Destino.** En una venta nominativa, el evento alimenta los complementos de pago, que pueden agrupar pagos del mismo receptor. En una de público en general, alimenta la acumulación de lo cobrado que falta incorporar a la global.
- **Propuesta del coordinador** (Ortega todavía no la aprueba):
  - El puerto recibe solo hechos: `RegistrarAbonoAsync(empresaId, sucursalId, abonoId, fecha, formaPago, aplicaciones: [ { documentoVentaId, importe } ], compensaAAbonoId?)`. Un abono se aplica a varios documentos (R-DL-6), así que la unidad es la **aplicación** (abono + documento de venta). FIS **calcula** la distribución por concepto e impuesto, porque conoce claves y tasas, con el criterio de la especificación de distribución (DEC-245 ampliada por DEC-353). FIN no conoce términos fiscales.
  - Como no existe la entrega local de eventos entre módulos (párrafo «Lo que FIS consume de VEN»), el evento se guarda en una tabla propia de FIS **en la misma transacción del abono o de su reversa**, idempotente por **(`abonoId`, `documentoVentaId`)**. El evento `fin.abono.registrado` no cambia.
  - Arista de compilación: FIS → FIN opcional, sin ciclo. Orden de bloqueos: `ven_documento` → FIS → FIN (DEC-349 punto 4).
  - Sin FIS (no instalado o deshabilitado), el abono **no** se bloquea y FIN no guarda ningún estado fiscal. El abono y sus aplicaciones ya son datos de FIN. Cuando se habilita FIS, este **recupera por una consulta idempotente** (por abono + documento) los abonos desde su fecha de habilitación. Esa consulta es una lectura neutra de `Finanzas.Contratos` que implementa FIN, de modo que **C5 queda absorbido por C7**. Los abonos anteriores a la fecha de habilitación no se incorporan solos: su tratamiento queda **pendiente de validación del contador**.
- **Pendiente de validación del contador antes del timbrado productivo:** qué hacer con la reversa de un abono ya incorporado a un complemento o a una global timbrada.
- **No se programa** hasta que estén aprobadas sus especificaciones (DEC-353 punto 13).

```csharp
// C1 · Ventas.Contratos. Solo lectura, sin sesión (empresa y sucursal son datos, como en AlcanceDeReporte).
public sealed record DocumentoParaIntegracion(
    DocumentoVentaDetalle Documento, DateOnly FechaLocal, decimal ImporteSaldoFavor, decimal ImporteAnticipos);
public sealed record LineaDevueltaDeDocumento(
    Guid LineaId, decimal Cantidad, decimal Importe, decimal Base, IReadOnlyList<ImpuestoCalculado> Impuestos);
public sealed record DevolucionDeDocumento(
    Guid Id, string Folio, Guid DocumentoId, decimal Importe, decimal Reembolsado, decimal ASaldoFavor, decimal ACredito,
    decimal ASaldoPendiente, IReadOnlyList<LineaDevueltaDeDocumento> Lineas, DateTimeOffset CreadoEn);
public interface IDocumentosParaIntegracion
{
    Task<DocumentoParaIntegracion?> ObtenerAsync(Guid empresaId, Guid sucursalId, Guid documentoId, CancellationToken c);
    // Orden (FechaLocal, Id) para paginar sin saltos. Incluye los cancelados con su estado.
    Task<IReadOnlyList<DocumentoParaIntegracion>> PorFechaLocalAsync(
        Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, Guid? despuesDe, int tomar, CancellationToken c);
    Task<IReadOnlyList<DevolucionDeDocumento>> DevolucionesAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken c);
    Task<IReadOnlyList<DevolucionDeDocumento>> DevolucionesDesdeAsync(
        Guid empresaId, Guid sucursalId, DateTimeOffset desde, Guid? despuesDe, int tomar, CancellationToken c);
}

// C2 · Ventas.Contratos; implementación en Caja.Aplicacion sobre pos_pago.
public sealed record PagoRecibidoDeDocumento(Guid DocumentoId, string FormaPagoId, decimal ImporteNeto); // importe - cambio
public interface IPagosRecibidosDeDocumento
{
    Task<IReadOnlyList<PagoRecibidoDeDocumento>> PorDocumentosAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken c);
}
```

En los dos, los importes son los guardados: los seis decimales de `ven_documento_linea` y `ven_documento_linea_impuesto`, y los centavos de `ven_devolucion_linea` y `ven_devolucion_linea_impuesto`.

**Contratos existentes que FIS implementa**

| Contrato | Qué hace FIS |
|---|---|
| `Ventas.Contratos.IRestriccionesDeDocumento` | `PuedeCancelarAsync` responde que no si el documento tiene una fila `activo = 1`. Motivo legible: «La venta está en la factura S1F-000012. Cancele antes la factura o registre una devolución». Solo lectura |
| `Terceros.Contratos.IIdentificadoresGenericos` | `EsGenerico` es verdadero para `XAXX010101000` y `XEXX010101000` (S8, regla 2.7.1.23). Con esto TER deja de tratarlos como duplicados |
| `Terceros.Contratos.ISeccionHistorialTercero` | Sección «Facturas» con `fis.comprobante.consultar` |
| `Core.Contratos.IProcesosAbiertos` | Punto 3 |

**Implementa (SC-1348-FIS):** C7, `Finanzas.Contratos.IFacturacionDeVentas`. `admiteDescuento` es el estado fiscal más la validez comercial en VEN (venta no cancelada, por C1); lo comercial de FIN lo comprueba FIN. El registro del descuento toma `ven_documento` `FOR UPDATE` (lo mismo que la solicitud de factura; orden `ven_documento` → fila de FIS o de la cola → FIN) y **rechaza** la venta ya amparada (409 `BR-FIS-002`), en global timbrada (`fis.documento.en_factura_global`), con solicitud pendiente o incierta (`fis.documento.solicitud_pendiente`), sustituida (`fis.documento.sustituido`), con cancelación en proceso (`fis.documento.cancelacion_en_proceso`) o cancelada en VEN (`fis.documento.cancelado`), y el descuento ≥ importe elegible (`fis.descuento.excede_total`, 422 propio). La reversa responde `bloqueado_por_solicitud` mientras haya una solicitud pendiente o incierta. Los códigos nuevos son propuestos (IT-1348 P-5). Una cancelación solo devuelve la elegibilidad cuando está concluida, sin sustituto vigente y con la venta comercialmente válida; la notificación no basta. **Precisado por DEC-353:** la elegibilidad deja de ser por venta completa. El descuento se admite sobre el importe **pendiente de facturación** (lo no incorporado a un CFDI, a una global timbrada ni a una solicitud pendiente), y la consulta agrega `importePendienteDeFacturar` (propuesto; ficha IT-1348, en actualización). La clasificación de la operación se queda en FIS y no viaja a FIN.

**Ofrece:** `Fiscal.Contratos.IEstadoFiscal.ObtenerAsync(empresaId, documentoIds)` → por documento, `{ amparado, comprobanteId, tipo, estado, uuid? }`. VEN y POS **no** lo consumen: la pantalla pide `GET /fis/documentos/{id}` si FIS está habilitado.

**Carrera entre facturar y cancelar la venta.** Insertar en `fis_comprobante_documento` toma un bloqueo compartido de la fila de `ven_documento` por su llave foránea, y «Cancelar» y «Devolver» de VEN la toman `FOR UPDATE`: uno espera al otro sin contratos nuevos. Por eso FIS, **después de insertar y antes de confirmar**, vuelve a leer el documento (lectura confirmada) y, si ya está cancelado o cambió su versión, revierte todo con `fis.documento.cancelado` o `core.version_obsoleta`. En el otro orden, VEN ve la fila de FIS ya confirmada y no cancela. El folio de CORE se pide al final.

#### 8. Puerto del PAC, cola y recuperación

```csharp
// Fiscal.Aplicacion. Un adaptador por proveedor. Ningún tipo del proveedor sale del adaptador.
public interface IProveedorTimbrado
{
    string Clave { get; }                    // "simulado", …; se guarda en fis_comprobante.proveedor
    bool EsDeDesarrollo { get; }
    CapacidadesDeProveedor Capacidades { get; } // SellaElEmisor, ConsultaPorReferencia, TamanoMaximoXml, ConsultaReceptor
    Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c);
    Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c);          // por referencia propia
    Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c);
    Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c);     // por folio fiscal
    Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c); // XML o acuse
    Task<ResultadoDePrueba> ProbarAsync(CancellationToken c);                                 // credenciales, sin timbrar
}
```

`SolicitudDeTimbrado` lleva `Referencia` (el `id` del comprobante en 32 hexadecimales), los **bytes** del XML sellado, su SHA-256 y el ambiente. El adaptador recibe las credenciales ya descifradas y no las guarda ni las registra.

| `ResultadoDeTimbrado` | Cuándo | Qué hace la cola |
|---|---|---|
| `Timbrado(xml)` | Respuesta completa | Verifica (abajo), guarda el XML y el folio fiscal, `timbrado` |
| `YaTimbrado(uuid?, xml?)` | El PAC dice que ese documento ya se certificó | Con XML, igual que arriba; sin él, `porConfirmar` y `BuscarAsync` o `DescargarAsync` hasta obtenerlo |
| `Rechazado(codigo, mensaje, categoria)` | Rechazo definitivo. `categoria`: `receptor`, `concepto`, `importe`, `fecha`, `certificado`, `otra` | `rechazado` y libera el documento, salvo `fecha` (se vuelve a fechar una sola vez; para el rechazo siguiente rige la enmienda D-07, abajo, pendiente de construir) y `certificado` (detiene la cola) |
| `NoEnviado(motivo)` | **Consta** que la petición no salió: sin red, nombre no resuelto, conexión rechazada antes de enviar el cuerpo | Sigue `pendiente`; espera |
| `NoDisponible(motivo)` | El PAC contestó que no procesó la petición | Sigue `pendiente`; espera |
| `NoSeSabe(motivo)` | Tiempo agotado, conexión cortada tras empezar a enviar, respuesta ilegible o código desconocido | `porConfirmar`. **Todo lo que el adaptador no reconozca cae aquí, nunca en `NoEnviado`** |
| `CuentaDetenida(motivo)` | Credenciales no válidas, cuenta sin timbres o suspendida | Detiene la cola completa con aviso; el comprobante sigue `pendiente` y no gasta intentos |

| Operación | Resultados |
|---|---|
| `BuscarAsync` | `Encontrado(xml)`, `NoExiste`, `NoSeSabe`, `NoAdmitido` (el PAC no busca por referencia) |
| `CancelarAsync` | `Cancelado(acuse)`, `EnProceso`, `NoCancelable(relacionados)`, `Rechazada(codigo, mensaje)`, `NoEnviado`, `NoDisponible`, `NoSeSabe`, `CuentaDetenida` |
| `ConsultarEstadoAsync` | `Vigente`, `CancelacionEnProceso`, `CancelacionRechazada`, `Cancelado(fecha)`, `NoEncontrado`, `NoSeSabe` |
| `DescargarAsync` | `Archivo(bytes)`, `NoDisponibleAun`, `NoExiste`, `NoSeSabe` |

**Verificación de lo recibido.** Antes de guardar un XML como timbrado: es XML sin DTD ni entidades externas, cumple el esquema, trae un solo timbre con folio fiscal válido, y su `SelloCFD` es **nuestro** sello (o, si sella el proveedor, coinciden emisor, receptor, fecha, total y referencia). Si no coincide, se guarda como `noReconocido`, el comprobante queda `porConfirmar` con `requiereAtencion` y no se reintenta solo.

**Solicitud.** En **una** transacción: valida, copia, pide folio, arma, **sella**, guarda el XML `sellado` número 1, inserta documentos, cola, bitácora y eventos. Se sella aquí y no al enviar para que el comprobante exista siempre con sus bytes definitivos: un corte o una restauración posterior reenvía lo mismo. No necesita internet.

**Procesador de la cola** (`BackgroundService` en `Fiscal.Api`, como `ProcesadorDeImportaciones`; cada 5 segundos si hay trabajo; `Plataforma:Fiscal:TareasProgramadas = false` lo apaga). Sin sesión: llena `ContextoDeAuditoria` con empresa y sucursal. Por sucursal, de una en una y por `secuencia`:

1. **Tomar.** Transacción corta: `UPDATE fis_cola SET estado = 'enviando', enviado_en = …, intentos = intentos + 1 WHERE id = … AND estado = 'pendiente'`; inserta en `fis_bitacora` el envío, con el SHA-256. Confirma. **Primero consta que se va a enviar y después se envía.**
2. **Enviar** el último XML `sellado`, sin transacción. Tiempo máximo del adaptador: 30 segundos.
3. **Anotar** el resultado en otra transacción corta.

**Reintentos.** `NoEnviado` y `NoDisponible`: 30 s, 1, 2, 5, 15 y 30 minutos, y después cada 30, con ±20 % al azar; **sin límite de intentos**, porque estar sin internet no es un error del comprobante. Después de `NoEnviado` no se intenta el siguiente: no hay red y se respeta el orden. Al volver la red, una petición lograda adelanta las demás.

**Orden.** Se envía por orden de solicitud. Un rechazado o uno `porConfirmar` no detiene a los que siguen, porque no dependen de él. Las dependencias reales no las resuelve el orden, sino que el dependiente no se crea hasta que su base está `timbrado` (puntos 12 y 13).

**Después de un corte.** Una entrada `enviando` con más de dos veces el tiempo máximo pasa a `porConfirmar`: el proceso murió entre el paso 1 y el 3. Además, al arrancar, toda entrada `pendiente` anterior al arranque se busca por referencia antes de enviarse, si el PAC lo admite: cubre una base restaurada de un respaldo en el que aún no constaba el timbre.

**Resolver `porConfirmar` sin timbrar dos veces**

1. `BuscarAsync`. `Encontrado` → `timbrado`.
2. `NoExiste` o `NoAdmitido` → **se reenvían los mismos bytes al mismo PAC**. Si ya estaba, contesta `YaTimbrado` (punto 2, regla 3); si no, timbra. Nunca se arma otro XML para esto, ni se manda a otro proveedor: el adaptador se elige por `fis_comprobante.proveedor`, no por la configuración de hoy.
3. Si ya pasaron 70 horas desde `fecha`, los mismos bytes ya no servirían. Se **vuelve a armar** (`armado_numero + 1`, fecha nueva, sello nuevo, XML `sellado` siguiente, mismo folio interno) **solo si consta que no se timbró**: o todos los envíos fueron `NoEnviado` o `NoDisponible`, o `BuscarAsync` contestó `NoExiste` dos veces, con 10 minutos o más entre una y otra y después del último envío. Un solo `NoSeSabe` posterior reinicia la cuenta.
4. Sin esa prueba, `requiereAtencion` y se detiene ese comprobante, no la cola.

**Enmienda D-07: rechazo por fecha después de un envío incierto (DEC-204; SPEC-FIS-002 §6.8 y T-H4; precisión PD5). Pendiente de construir:** el código todavía pasa a `rechazado` y libera la venta en el segundo rechazo por fecha. Al construirse, un `Rechazado` de categoría `fecha` que ya no admite otro armado pasa a `rechazado` y libera el documento **solo si** se cumplen las dos:

1. el adaptador declara `RechazoDefinitivo = true` (capacidad nueva: el proveedor documenta por escrito que una solicitud rechazada nunca se timbra después), **y**
2. el historial del comprobante no tiene un envío con resultado `NoSeSabe`, `porConfirmar` o `yaTimbrado` sin XML, de cualquier armado, sin resolver por la prueba de no timbrado.

Si no, queda `porConfirmar` con `requiereAtencion` y motivo «Rechazo por fecha después de un envío incierto: confirme en el portal del proveedor o del SAT». No se reintenta solo; se resuelve con `POST /comprobantes/{id}/resolver`. Mientras tanto la venta sigue amparada: no entra a la global ni se factura de nuevo. Casos: CP-FIS-106 y CP-FIS-107 (SPEC-FIS-002).

**`POST /comprobantes/{id}/resolver`** (para 4 y para la enmienda D-07): `{ resultado, uuid?, observaciones, version }`. `resultado: "timbrado"` exige el `uuid`, descarga el XML y lo verifica como arriba; `resultado: "noTimbrado"` declara que una persona comprobó en el portal del PAC o del SAT que no existe, y vuelve a `pendiente` para armarse de nuevo. Exige `fis.factura.cancelar`, observaciones y bitácora. Es la única puerta manual.

**Avisos:** la más antigua sin timbrar pasa de `fis.alerta_cola_horas`; hay `requiereAtencion`; cola detenida; certificado por vencer. Salen en `GET /preparacion` y en la bitácora de tareas (`ITareasProgramadas`). `Reanudar` quita la detención, después de corregir la causa.

**Simulador** (`ProveedorSimulado`, clave `simulado`, `EsDeDesarrollo = true`). Cuatro candados, cada uno suficiente:

1. Vive en un proyecto aparte, `Fiscal.Simulador`, que **no entra en el paquete del instalador**: el anfitrión lo referencia solo en compilación `Debug` y en los proyectos de prueba. Una prueba revisa que el publicado en `Release` no contenga el ensamblado.
2. El arranque falla con `ArranqueInvalidoException` si hay un `IProveedorTimbrado` con `EsDeDesarrollo` fuera de `Development` o `Pruebas`, con el patrón de `VerificadorDeDispositivoAlArrancar`.
3. Todo lo que timbra lleva `ambiente = 'simulado'`; un servidor en otro entorno **no arranca** si la base tiene un comprobante así.
4. No es elegible en pantalla ni por parámetro: `PUT /emisor` no acepta `ambiente: "simulado"`.

Sin adaptador real en producción el servidor **sí arranca** y todo lo demás funciona; facturar responde `fis.proveedor.no_configurado`. El simulador valida contra el esquema y las reglas del punto 10, guarda lo recibido y permite programar por referencia cada resultado de las tablas: «timbra y corta antes de contestar», «contesta tarde», «timbra y devuelve basura», «cuenta sin timbres», «cancelación con aceptación, rechazo o silencio». Cuenta cuántas veces timbró cada documento: es el instrumento de las pruebas de no duplicar.

#### 9. De la venta al comprobante

| Dato del CFDI | De dónde sale |
|---|---|
| Emisor, régimen | `fis_emisor` |
| `LugarExpedicion` | `fis_sucursal.codigo_postal`: el de la sucursal que vende, no el de la matriz (S3, pregunta 17) |
| `Fecha` | El momento de armar, en `fis_sucursal.zona_horaria` |
| Receptor | `fis_receptor`, copiado |
| `UsoCFDI` | El de la petición; la pantalla propone `uso_habitual` |
| Concepto | Uno por línea de `DocumentoVentaDetalle.Lineas`, en el orden del documento |
| `NoIdentificacion`, `Descripcion`, `Cantidad`, `Unidad` | `Codigo`, `Descripcion`, `Cantidad` y `Unidad.Nombre` copiados en la línea |
| `ClaveProdServ` | `fis_clave_concepto` del concepto; si no tiene, la de su categoría actual (`IConceptos.ObtenerVariosAsync` → `CategoriaId`). **Sin clave genérica de respaldo** (BR-FIS-005) [CERT] |
| `ClaveUnidad` | La de `fis_clave_concepto` si la trae; si no, `fis_unidad` por `Unidad.Clave` [CERT] |
| `ObjetoImp`, impuestos | Línea con impuestos: cada uno por `fis_impuesto` según clave y tasa. Sin impuestos: `objeto_impuesto` del concepto o su categoría; si no está definido, `BR-FIS-005` [CERT] |
| Forma y método de pago | Punto 11 |

Los textos se limpian según el esquema (espacios y caracteres no admitidos) y **un valor que excede el máximo es un error, no un recorte silencioso**. Se quitan «|», los controles y todo lo que XML 1.0 no admite, y se juntan los espacios, en **todo** texto libre (nombres, serie, folio, descripción, identificación y unidad); si queda vacío o excede el máximo, `fis.texto.no_valido`. Las claves y los códigos no se corrigen: si la limpieza los cambiaría, es el mismo error (en la global, la venta se excluye con su motivo). Solo entran claves vigentes en la fecha del comprobante.

**Documento con devoluciones antes de facturarse (F6):** se factura completo y se emite un egreso por cada devolución ya registrada, igual que si hubiera ocurrido después. Si está devuelto por completo, `fis.documento.devuelto_por_completo`.

- **DEC-355 (borrador: requiere validación del contador antes del timbrado productivo).** Este párrafo es la factura **individual**. Para la global, una devolución registrada **antes** de generarla se **ajusta en la operación antes de generar la global** (caso A de DEC-355 punto 4), en lugar de «siempre el importe completo y un egreso» de F6; queda pendiente de la pregunta 21 del cuestionario y, mientras no se valide, el código sigue como hoy. Las devoluciones después de la global (casos B y C) siguen el punto 13.
- **DEC-357 (decisión de Ortega; borrador: requiere validación del contador antes del timbrado productivo).** Para la **global** (solo público en general), F6 queda **sustituida**: la global incorpora el importe que resulta después de la devolución y **no** se emite egreso por lo que nunca entró a un CFDI. Para la factura **individual** nominativa este párrafo **no cambia** (BR-FIS-003). Detalle: «Enmienda DEC-357»; validación: pregunta 40A del cuestionario.

**Venta con descuento por liquidación antes de facturarse (SC-1348-FIS; DEC-347 y DEC-349):** se factura por `importeAFacturar = Total − D`, con `D` el descuento vigente registrado en FIS por C7 (importe con impuesto). Reparto, **ratificado por el contador el 2026-12-30**: `D` se reparte proporcional al total con impuesto de cada línea (`D_k` truncado a centavos; sobrante a la línea de mayor total y, en empate, a la de menor identificador; `Σ D_k = D`); base nueva `(t_k − D_k)/(1 + tasa_k)` a seis decimales e impuestos recalculados; exentos y no objeto conservan su clasificación; una línea con impuesto por cuota sin regla validada bloquea con `fis.impuesto.cuota_sin_regla` (el contador confirmó el 2026-12-30 que el negocio no vende productos con cuota fija: la guardia se mantiene y, si se incorporan, su tratamiento se configura antes de facturarlos). Ejemplo: 11,600.00 con `D` = 1,160.00 sale por 10,440.00 (no 10,254.40). `fis_comprobante_documento.total` guarda lo facturado. **Revalidación:** la solicitud y la cola vuelven a leer, bajo el mismo bloqueo, la elegibilidad y la vigencia del descuento inmediatamente antes de timbrar; una consulta previa no autoriza. Una venta ya facturada no cambia; la sustitución de un CFDI no incorpora descuentos posteriores. La facturación sigue siendo por documento (BR-FIS-002): esto **no** introduce facturación parcial. Detalle y casos: IT-1348. **Precisado por DEC-353:** el descuento se aplica solo sobre los conceptos o cantidades **pendientes de facturación**, y el reparto anterior se hace sobre el total con impuesto **pendiente** de cada línea. Queda registrado por decisión de Ortega y **pendiente de validación del contador antes del timbrado productivo**. Lo ya facturado queda fuera y ningún CFDI timbrado se modifica. Una venta nominativa facturada completa desde el origen no tiene descuento.

#### 10. Impuestos, redondeo y cuadre

**FIS no recalcula la venta**, **salvo** el reparto del descuento por liquidación del punto 9 (SC-1348-FIS): baja la base de cada línea, recalcula sus impuestos y sube su descuento. Fuera de eso, toma `Base`, `Impuestos[].Monto` y `Descuento.Monto` guardados por VEN a seis decimales, y los totales a centavos del documento.

**Devoluciones (DEC-179):** el reparto del centavo es el de SPEC-VEN-003 §5.1, y una línea devuelta puede valer 0.00. Si una nota de crédito en 0.00 es válida queda pendiente del contador; hasta entonces no se da por supuesto.

**Qué regla de redondeo rige: DEC-142.** Nada se lleva a centavos por línea; solo el total, mitad hacia arriba. El «redondeo por línea» de BR-CAT-006 se lee así: las líneas conservan seis decimales y el total cuadra con el comprobante. El contador valida el método **antes de encender la facturación**, no antes de construir: DEC-142 es posterior a DEC-136 y a DEC-131, punto 5.

**Decimales que se escriben en el XML.** Los límites del Anexo 20 dependen de cuántos decimales lleva escrito cada campo, así que son parte del contrato:

| Comprobante | `ValorUnitario` | `Importe`, `Descuento`, `Base` e importe del impuesto, por concepto | Totales y resumen de impuestos |
|---|---|---|---|
| Individual y egreso | 6, siempre | **6, siempre**, con sus ceros (S3, pregunta 38) | 2 |
| Global | 2 | **2, siempre**: con seis, el importe del impuesto sale de sus límites en casi toda venta con tasa | 2 |

La cantidad, con seis. Omitir ceros en unos campos y en otros no puede dejar `Descuento` con más decimales que `Importe`, y eso se rechaza (S1).

**Concepto de una factura individual**, con `T = Σ tasas de la línea`:

- `base` = `LineaDeDocumento.Base`; importe de cada impuesto = `ImpuestoCalculado.Monto`.
- `descuento` sin impuesto = `Descuento.Monto` si el documento no lleva precios con impuesto; si los lleva, `redondear6(Monto × 100 ÷ (100 + T))`, porque VEN guarda el descuento con el impuesto dentro.
- `importe = base + descuento`; `valor_unitario = redondear6(importe ÷ cantidad)`.

**Totales, como los exige el estándar (S1; S3, preguntas 37 y 39):** `subtotal = redondear2(Σ importe)`; `descuento = redondear2(Σ descuento)`; por cada combinación de impuesto, factor y tasa, `redondear2(Σ importe del impuesto)` y `redondear2(Σ base)`; `impuestos = Σ` de esos grupos; `total = subtotal − descuento + impuestos`. Mitad hacia arriba (DEC-142).

**El problema.** VEN redondea **una** vez el total; el CFDI redondea por separado subtotal, descuento y cada tasa. La suma puede diferir del ticket. Simulado con las fórmulas de `CalculadoraDePrecios` (336,000 ventas de 1 a 30 partidas, cantidades enteras y con decimales, con y sin impuesto incluido):

| Venta | Difieren del ticket antes del ajuste |
|---|---|
| Una tasa, sin descuentos, piezas enteras y precios a centavos | 0 % (200,000 ventas aparte) |
| Una tasa (16 % u 8 %), sin descuentos, con cantidades fraccionarias | 24 % |
| Una tasa, con descuentos | 33 % |
| Solo tasa 0 % o exento, con descuentos | 24 % |
| Dos tasas o más, con exentos, sin y con descuentos | 31 % a 39 % |
| Dos impuestos en la misma línea | hasta 43 % |

En total difirió el 27 %: casi siempre un centavo, y dos en 614 ventas. **No es un caso raro y hay que resolverlo.** Con una, dos o tres tasas gravadas la diferencia no puede pasar de dos centavos (cada redondeo aporta medio como máximo); con cuatro o más podrían ser tres.

**El ajuste (F8).** El total del CFDI es siempre el de la venta (BR-CAT-006; §7). Todo se calcula en millonésimas de peso con enteros, sin punto flotante.

Sean `V` el total de la venta; `A = Σ importe`; `B = Σ descuento`; `G` la suma de cada grupo de impuesto; y `c(x) = redondear2(x)`. Para cualquier suma `X`:

- `sube(X)` = lo menos que hay que sumarle para que `c(X)` suba un centavo: `(0.005 − X) mod 0.01`, y `0.01` si da cero.
- `baja(X)` = lo menos que hay que restarle para que `c(X)` baje un centavo: `(X − 0.005) mod 0.01 + 0.000001`.

(`mod` siempre da un resultado entre 0 y menos de 0.01, también con negativos.)

0. `e = V − (c(A) − c(B) + Σ c(G))`. Si `e = 0`, no se toca nada. Si `fis.ajuste_centavos_maximo` está vacío o `|e|` lo excede: 422 `BR-CAT-006`.
1. **Si hay líneas con descuento: se mueve lo mismo en el importe y en el descuento de una línea.** Su base y sus impuestos no cambian. Sirve porque `A` y `B` cruzan el medio centavo en puntos distintos: al moverlas juntas, una cambia de centavo y la otra no. Candidatos `x`: `sube(A)`, `sube(B)`, `−baja(A)` y `−baja(B)`, de menor a mayor valor absoluto; en empate, el positivo. Se toma el primero con `c(A + x) − c(B + x) + Σ c(G) = V`. Se aplica a la línea con descuento de mayor base (en empate, la primera) cuyo descuento no quede negativo; si ninguna sirve, sigue el candidato siguiente. En la simulación `x` no pasó de medio centavo. Con una sola tasa gravada este paso siempre tiene solución.
2. **Si no hay descuentos o el paso 1 no encontró: se mueve la base de una línea.** Líneas de mayor a menor base (en empate, la primera). Para cada una, con base `b`, los candidatos `x` son:
   - `sube(A)`, `sube(A) + 0.01`, `−baja(A)`, `−baja(A) − 0.01`, `+0.000001` y `−0.000001`;
   - por cada impuesto de la línea con tasa `t` mayor que cero, importe `m` y grupo `G`: la menor base `b′` con `redondear6(b′ × t) ≥ m + sube(G)` y la mayor con `redondear6(b′ × t) ≤ m − baja(G)`; `x = b′ − b`.

   De menor a mayor valor absoluto (en empate, el positivo), sin pasar del tope y con `b + x > 0`: se suma `x` a la base y al importe, **se recalcula cada impuesto de esa línea** con `redondear6((b + x) × t)`, el descuento no cambia, y se toma el primero con el que el total da `V`.
3. Se recalcula `valor_unitario = redondear6(importe ÷ cantidad)` de la línea movida y se pasa el comprobante completo por el validador de abajo. Sin candidato, o si el validador falla, 422 `BR-CAT-006`: no se timbra, la venta queda en «ventas sin comprobante» con ese motivo y no entra a medias en nada. **Nunca se cambia el total ni se ajusta a mano.**

`x` se guarda en `fis_comprobante_concepto.ajuste`, y `e` en `fis_comprobante.ajuste_total`. Solo se mueve una línea, y el resultado es siempre el mismo para la misma venta. El subtotal, el descuento y los impuestos del CFDI pueden diferir en centavos de los del ticket; el total, nunca.

**Resultado de la simulación:** las 336,000 ventas, y otras 1,008,000 de 1 a 3 partidas (donde hay menos de dónde mover), cuadraron al centavo y pasaron el validador partida por partida y en los totales. **Ningún caso sin solución.** De las 336,000, 243,899 no necesitaron ajuste, 52,252 se resolvieron en el paso 1 y 39,849 en el 2. Lo más que se movió una línea fue 0.0169 pesos: el tope de 0.02 alcanza.

**Tres ejemplos que sirven de prueba** (los importes se escriben a mano en la prueba, L4)

*Ejemplo 1: dos descuentos, precios sin impuesto, 16 %. Paso 1.* Venta: 1 × 12.35 con 5 % y 1 × 21.30 con 10 %. VEN cobra `30.902500 + 4.944400 = 35.846900` → **35.85**.

| | Valor unitario | Importe | Descuento | Base | Impuesto |
|---|---|---|---|---|---|
| Línea 1 | 12.350000 | 12.350000 | 0.617500 | 11.732500 | 1.877200 |
| Línea 2, antes | 21.300000 | 21.300000 | 2.130000 | 19.170000 | 3.067200 |
| Línea 2, después | **21.297499** | **21.297499** | **2.127499** | 19.170000 | 3.067200 |

Antes: `33.65 − 2.75 + 4.94 = 35.84`; `e = +0.01`. `A = 33.650000`, `B = 2.747500`; candidatos en orden: `−0.002501` (baja `B`), `+0.005000`, `−0.005001` y `+0.007500`. Con el primero, `A = 33.647499` sigue en 33.65 y `B = 2.744999` baja a 2.74. **Comprobante: 33.65 − 2.74 + 4.94 = 35.85.**

*Ejemplo 2: sin descuentos, precios con impuesto incluido, cantidades fraccionarias, 16 %. Paso 2.* Venta: 2.375 × 91.70 y 0.125 × 249.59. VEN cobra `217.787500 + 31.198750 = 248.986250` → **248.99**.

| | Valor unitario | Importe y base | Impuesto |
|---|---|---|---|
| Línea 1, antes | 79.051724 | 187.747845 | 30.039655 |
| Línea 1, después | **79.052432** | **187.749526** | **30.039924** |
| Línea 2 | 215.163792 | 26.895474 | 4.303276 |

Antes: `214.64 + 34.34 = 248.98`; `e = +0.01`. `A = 214.643319`; `sube(A) = 0.001681`. Después, `A = 214.645000` → 214.65 y el impuesto suma 34.343200 → 34.34. **Comprobante: 214.65 + 34.34 = 248.99.**

*Ejemplo 3: dos tasas, exento y un descuento, precios sin impuesto. El paso 1 no alcanza y resuelve el 2.* Venta: 2 × 129.99 con 10 % (tasa 16 %), 3.25 × 199.56 (tasa 8 %) y 1 × 78.91 exenta. VEN cobra `961.462000 + 89.322720 = 1050.784720` → **1050.78**.

| | Valor unitario | Importe | Descuento | Base | Impuesto |
|---|---|---|---|---|---|
| Línea 1 (16 %) | 129.990000 | 259.980000 | 25.998000 | 233.982000 | 37.437120 |
| Línea 2 (8 %), antes | 199.560000 | 648.570000 | — | 648.570000 | 51.885600 |
| Línea 2 (8 %), después | **199.558461** | **648.564999** | — | **648.564999** | **51.885200** |
| Línea 3 (exenta) | 78.910000 | 78.910000 | — | 78.910000 | — |

Antes: `987.46 − 26.00 + 37.44 + 51.89 = 1050.79`; `e = −0.01`. Los impuestos suman 89.33, así que subtotal menos descuento tendría que dar 961.45, y el paso 1 solo puede dar 961.46 o 961.47. Paso 2, línea de mayor base: `−baja(A) = −0.005001`. Después, `A = 987.454999` → 987.45. **Comprobante: 987.45 − 26.00 + 37.44 + 51.89 = 1050.78.**

**Validador propio** (`ValidadorDeComprobante`, función pura; corre antes de sellar y en el simulador). Con `dc`, `dv` y `db` los decimales **escritos** en cantidad, valor unitario y base; `truncar` y `redondearArriba` usan los decimales escritos en el importe que se valida (S1, validaciones de `Concepto` y `Traslado`; S3, pregunta 41):

- `truncar((cantidad − 10^−dc/2) × (valorUnitario − 10^−dv/2)) ≤ importe ≤ redondearArriba((cantidad + 10^−dc/2 − 10^−12) × (valorUnitario + 10^−dv/2 − 10^−12))`.
- `truncar((base − 10^−db/2) × tasa) ≤ impuesto ≤ redondearArriba((base + 10^−db/2 − 10^−12) × tasa)`.
- `0 ≤ descuento ≤ importe`, con no más decimales que el importe; valor unitario y base de un traslado mayores que cero; `base = importe − descuento` (regla nuestra, más estricta que el estándar); `descuento` total no mayor que el subtotal; totales iguales a los redondeos de arriba y `total = V`; y el XML contra el esquema.

El esquema se comprueba con los `.xsd` oficiales incrustados en el ensamblado, sin red y con el conjunto compilado una sola vez; antes de sellar se valida el XML con los datos del certificado y, si no cumple, no se firma ni se entrega (`fis.xml.no_cumple_esquema`). Los armadores comprueban textos y cuentas; el esquema lo comprueban el sellador y el validador completo (simulador).

**Línea con importe cero** (descuento de 100 %, o cantidad y precio tan pequeños que la base queda en cero): el estándar exige base mayor que cero en el traslado. Hasta que el contador diga cómo se presenta, `fis.documento.linea_en_cero` (F19).

**Egreso por devolución:** un concepto por línea devuelta, sin descuento, armado **desde su importe a centavos** (`ven_devolucion_linea.importe`) y no desde la base y los impuestos a centavos que guarda VEN:

- Con `T = Σ tasas`: `base = redondear6(importe devuelto × 100 ÷ (100 + T))`; cada impuesto desde el segundo, `redondear6(importe devuelto × su tasa ÷ (100 + T))`; el primero toma el resto. `importe = base`; `valor_unitario = redondear6(base ÷ cantidad)`.
- El total debe ser `ven_devolucion.importe`. Si no da, el mismo ajuste de arriba (paso 2, porque no hay descuentos), con el mismo tope.
- Una línea devuelta de importe 0.00 no lleva concepto; no cambia el total.

*Por qué no los centavos de VEN:* la última devolución de una línea toma el resto exacto, y la última del documento, además, el centavo del total (DEC-132, punto 2; DEC-142). Ese resto cae en el impuesto y lo saca de sus límites. Ejemplo: 10 piezas de 1.03 con 16 % incluido, devueltas de una en una. Las nueve primeras son 0.89 + 0.14; la décima queda en 0.87 + 0.16, y el máximo para una base de 0.87 es 0.14. Con la regla nueva las diez son `0.887931 + 0.142069`, es decir, 0.89 + 0.14 = 1.03. En 731,160 devoluciones simuladas sobre 210,000 ventas, el 11 % se habría rechazado con los centavos de VEN (9 % con ventas normales de mostrador); con esta regla pasaron todas las que VEN admite guardar.

**Global:** un concepto por venta, **con los importes a centavos del documento y escritos con dos decimales**: base total = `Subtotal`, impuestos = `Impuestos`. Si hay varias tasas, los centavos de la base y los del impuesto se reparten entre ellas por el mayor residuo de sus sumas a seis decimales, y en empate, la tasa menor primero. Así `Σ conceptos = Σ totales de las ventas` sin ajustar nada. En 180,000 ventas simuladas con un impuesto por línea, todas quedaron dentro de los límites salvo 36 de unos centavos, en las que el total o la base de alguna tasa queda en 0.00: esas se listan como excluidas con su motivo, igual que cualquiera que no pase el validador. Con seis decimales, el 97 % de las que llevan 16 % u 8 % se habría rechazado. Una venta sin impuestos toma `ObjetoImp` de sus datos, como en el punto 9; si no está definido, se excluye con `BR-FIS-005` [CERT].

*Técnica, a qué suman las bases de cada impuesto:* si la suma a seis decimales de las bases de un impuesto, llevada a centavos, queda a un centavo o menos del `Subtotal` del documento, se entiende que ese impuesto cubre toda la venta y sus bases suman el `Subtotal`; si no, suman lo suyo (un IEPS sobre parte de la venta). Razón: el `Subtotal` de VEN no se obtiene redondeando esa suma y puede diferir en un centavo, y el concepto debe cuadrar con el documento. Si un impuesto sobre una parte deja fuera un centavo o menos, la venta puede no pasar el validador y entonces se excluye con su motivo.

*Validación en la certificación (CP-FIS) [CERT]:* los centavos de `Impuestos` se reparten entre todos los traslados con tasa a la vez, sean IVA o IEPS. En un empate de residuos entre los dos, el centavo va al de la tasa menor (por ejemplo, a un IEPS de 8 % antes que a un IVA de 16 %). Falta que confirme que así debe declararse.

**DEC-360 (2026-12-30; respuestas 6 y 31 del contador):** en la global, un concepto por (venta, `ObjetoImp`, impuesto/factor/tasa) y no un concepto por venta con varios traslados; los centavos de la venta se reparten entre sus conceptos con el mismo mayor residuo de este punto. `ObjetoImp` `01` nunca por omisión: `02` con desglose (incluye tasa 0 % y exento), `03` solo con fundamento, `04` cuando corresponda. Perfil predeterminado IVA `002`/`Tasa`/`0.160000`/`02`; un tratamiento distinto exige `fundamento` por producto, sin heredar de la familia. Detalle: «Enmienda DEC-360» §1.

#### 11. Contado, crédito y forma de pago

| Situación del documento al facturar | Método y forma | Fuente |
|---|---|---|
| Pagado por completo (`SaldoPorPagar = 0`, sin crédito) | `PUE` y la forma con que se pagó la mayor parte | S3, `FormaPago` y `MetodoPago` |
| Dos formas con el mismo importe mayor | La elige la persona entre las empatadas. **DEC-354:** una de las efectivamente usadas, nunca otra ni `99` | S3 («a su consideración»); DEC-354 (2) |
| A crédito con saldo | `PPD` y `99`; después, un comprobante con complemento por cada pago, a más tardar el día 5 del mes siguiente. **DEC-353:** solo en la venta **nominativa**; el complemento puede ser individual o agrupar pagos del mismo receptor, conforme a las disposiciones aplicables (no se supone un `P` por abono); el plazo es a más tardar el 5.º día natural del mes siguiente al que se recibió el pago; que se avise y no se bloquee es **propuesta del coordinador**. La de **público en general** a crédito no lleva `PPD` ni complementos: entra a la global solo por lo cobrado (2.7.1.21, criterio confirmado por el contador) | S3; S6, art. 29-A, VII b; S8, 2.7.1.29 y 2.7.1.32; DEC-353 |
| Se espera cobrar completo en el mes | Puede ser `PUE`, con obligación de cancelar y sustituir si no se cobra | S8, 2.7.1.39. **No se usa en E1** |
| De contado, sin cobrar o a medias | `fis.documento.pendiente_de_cobro`: primero se cobra (F4) | Decisión pendiente |

- La mayor parte se mide sumando por forma los pagos de C2 más `ImporteSaldoFavor` y `ImporteAnticipos` de C1, cada uno con su correspondencia en `fis_forma_pago` [CERT] (F10).
- **DEC-354 (borrador: requiere validación del contador antes del timbrado productivo).** Vale para **cada comprobante**: la suma es la de las formas de esa venta, agrupadas por clave SAT (propuesta del coordinador). Para la **global** ya no se usa ninguna suma de formas del periodo (punto 12). Claves: efectivo `01`, crédito `04`, débito `28`, transferencia `03`; las demás, del catálogo vigente. Empate: `fis.forma_pago.empate_sin_seleccion` con `opciones`; elección fuera del empate: `fis.forma_pago.seleccion_no_valida`; sin desempate silencioso. **Tarjeta histórica: no se convierte; elección humana si es necesario** (decisión de Ortega): se usa la clave ya configurada para (`forma`, `tarjeta`) en esa empresa; si no hay una clave inequívoca, es empate entre `04` y `28` (propuesta del coordinador). **Anticipo:** conserva la forma real con que se recibió; **saldo a favor:** sin forma automática (preguntas al contador en DEC-354, 4 bis).
- **Venta a crédito:** con `fis.facturar_credito = false` responde `fis.documento.credito_no_habilitado`. No entra sola a la global: aparece en «ventas sin comprobante» (F3, F9). **No se habilita `PPD` sin tener resuelto quién emite los complementos**, porque cada abono crearía una obligación que el sistema no cumple. DEC-349 lo mantiene: PPD sigue deshabilitado hasta P-11 y una venta a crédito liquidada con descuento no se factura mientras el parámetro esté apagado (riesgo anotado). La global sigue excluyendo las ventas a crédito (`SeleccionDeGlobal.cs:134-136`); aun así, una venta amparada por una global timbrada no admite descuento (C7). *Precisada por DEC-353: el descuento solo recae sobre lo pendiente de facturación; un abono ya incluido en una global no lo impide y una venta nominativa facturada completa no tiene descuento.*
- El modelo ya admite el complemento: otro `tipo` de comprobante, sus relaciones y C5. Se especifica aparte si F3 lo confirma.
- **DEC-353 (venta a crédito con emisor por flujo de efectivo).** El criterio de flujo se deriva del régimen configurado del emisor (confirmado: Persona Física con Actividades Empresariales y Profesionales). Fundamentos: LISR 102, LIVA 1-B, CFF 29 y 29-A y RMF 2026 reglas 2.7.1.21 y, cuando corresponda, 2.7.1.32. Los cita la decisión de Ortega del 2026-12-30, con criterio confirmado por el contador; aquí no se parafrasea el texto legal. No hay un interruptor aparte. Con otro régimen, la venta a crédito no se factura.
  - **Nominativa a crédito:** `I` por el total al vender y entregar (`PPD`, `99`), y complementos de pago por los abonos (C7 ampliado).
  - **Público en general a crédito:** comprobante de operación al vender, sin incorporar el total a la global; cada abono cobrado entra a la global de su periodo (punto 12).
  - El sistema **no** calcula declaraciones ni impuestos a pagar; solo lo necesario para emitir los CFDI (DEC-353 punto 5).
  - Se especifica aparte: complemento de pago, global por cobros, distribución de abonos y pendientes fiscales (DEC-353 punto 13). Hasta entonces, lo de arriba no cambia.

#### 12. Factura global

- **Periodicidad:** `fis.global_periodicidad`: `diaria`, `semanal` o `mensual` (S8, 2.7.1.21). La bimestral solo se prevé para un régimen específico y no se ofrece. Sin valor, no hay global. Las claves de periodicidad, mes y año salen del catálogo. Una semana que cruza de mes no tiene tratamiento confirmado: mientras `semanal` no esté validada por el contador, no se puede elegir (F5).
- **Qué entra:** documentos de la **sucursal** con `FechaLocal` en el periodo, `confirmado`, de contado, sin saldo por pagar y total mayor que cero, sin fila `activo = 1`. Es decir: lo que no tiene factura individual viva, incluidas las ventas de clientes sin datos fiscales (BR-FIS-001) y aquellas cuya factura fue rechazada, descartada o cancelada.
- **DEC-353 (por especificar; hoy no cambia):** cuando estén aprobadas la especificación de la global por cobros y `fis.facturar_credito`, una venta a crédito de **público en general** entra a la global **solo por los abonos cobrados en el periodo**. La selección es por fecha del cobro, cada abono queda relacionado con la venta original y ningún importe se repite entre periodos ni entre globales (BR-FIS-002 enmendada). Una venta **pendiente de información fiscal** (el comprador pidió factura y faltan datos) **no** entra a la global: se lista con su motivo (BR-FIS-001 acotada).
- **Qué no entra, y se lista con su motivo:** cancelado, devuelto por completo, pendiente de cobro, a crédito, en cola individual, sin impuestos correspondidos, o de unos centavos que no pasan el validador (punto 10). **Ninguna venta desaparece en silencio:** `documentos` + `excluidos` = documentos del periodo.
- **Cuándo:** solo con el periodo cerrado (`hasta` anterior a hoy en la zona de la sucursal); si no, `fis.global.periodo_abierto`. Avisa al acercarse a 24 horas del cierre.
- **Valores fijos (S4):** receptor `XAXX010101000`, nombre `PUBLICO EN GENERAL`, código postal igual al de expedición, régimen `616`, uso `S01`; tipo de ingreso, método `PUE`, exportación `01`. Por venta: clave `01010101`, unidad `ACT`, descripción `Venta`, cantidad 1 y `NoIdentificacion` = folio de la venta. Viven en **una sola clase**, `ValoresDeLaGlobal`, con la dirección de la guía, y se comprueban contra el catálogo cargado.
- **Forma de pago:** la de la venta de mayor importe (S4).
  - **DEC-354 (borrador: requiere validación del contador antes del timbrado productivo; sustituye, solo aquí, el desempate implícito «la primera en el orden del periodo» de `SeleccionDeGlobal.MayorImporte`, `SeleccionDeGlobal.cs:101-115`, documentado como defecto, sin borrar la regla S4):** la forma es la del **comprobante de operaciones con público en general de mayor importe** entre los incluidos en esa global (por parte, si se parte); en la venta a crédito de público en general, el comprobante participa por **lo cobrado en el periodo**, no por su total (SPEC-FIS-004 §6.4). Si ese comprobante tiene formas empatadas, aplica el punto 11. No se usa la suma de formas del periodo. Si empatan comprobantes de igual importe y formas distintas, la parte queda «pendiente de elegir forma» (aviso `fis.global.forma_pago_pendiente`) y el responsable elige una de las empatadas (`fis.global.elegir_forma_pago`, bitácora); mientras tanto `FacturaGlobal` no emite **esa** parte, y las demás, las ventas y la caja siguen. Si el mayor depende de un saldo a favor (o de un anticipo sin forma real), la parte queda «pendiente del contador» y no se timbra. Sin ningún cobro en el periodo, 422 `fis.global.sin_cobros`; con cobros pero todos excluidos, 422 `fis.global.sin_documentos` (se conserva): nunca un CFDI en cero ni con `99`. La emisión automática aún no existe (`fis.global_automatica` sin uso): la misma regla se programa con ella. Las operaciones pendientes de cobro no entran (siguen en «Qué no entra»).
- **Partes:** más de `fis.global_maximo_documentos` ventas se parten por `FechaLocal` y folio (T8) [PAC] [CERT].
- **Emitir:** una transacción por parte, igual que una individual. Si otra persona factura una de esas ventas en ese momento, la llave única la detiene y la global responde 409 con la propuesta nueva.
- **Tardías:** una venta que queda sin amparar después de emitida la global de su periodo aparece en `GET /documentos-sin-comprobante` y no se mete sola en el periodo siguiente (F5).
- **DEC-360 (2026-12-30; respuesta 31):** una venta **nunca** se omite por tener objetos de impuesto distintos o no causar IVA (sustituye, en la global, «sin impuestos correspondidos» de «Qué no entra» y la exclusión de `SeleccionDeGlobal.cs:178-180`). Si alguna venta del periodo tiene un producto sin tratamiento fiscal, esa global no se emite (422 `fis.global.producto_sin_tratamiento`, con la lista); las ventas y la caja siguen. Saldo a favor: clave 17 (se retira «pendiente del contador»). Detalle: «Enmienda DEC-360» §1 y §5.

#### 13. Nota de crédito, cancelación y sustitución

**Nota de crédito (BR-FIS-003).** Una tarea, cada minuto y después de cada timbrado, busca devoluciones (`DevolucionesDesdeAsync`, con relectura de las últimas 24 horas) de documentos amparados por un comprobante `timbrado` y sin egreso vivo, y crea un `egreso` por devolución. Una revisión diaria completa compara `Devuelto.Importe` de cada documento amparado con la suma de sus egresos y deja las diferencias en la bitácora de la tarea.

- La llave única por `devolucion_id` impide dos egresos aunque la tarea corra dos veces. **La devolución de VEN no espera a FIS** ni falla por él.
- Si la factura sigue `pendiente` o `porConfirmar`, el egreso espera a que se timbre. Si se rechaza, la siguiente factura arrastra las devoluciones. Con una cancelación o sustitución en curso, espera el resultado.
- Receptor: el de la factura. Relación con su folio fiscal. Método `PUE` (S3, apéndice 5). Tipo de relación, uso y forma de pago del egreso: F13 [CERT].
- Devolución de una venta en la global: egreso al público en general relacionado con la global (S4, apéndice 2, caso I), mismo camino (F6).
  - **DEC-355 (borrador: requiere validación del contador antes del timbrado productivo):** es el camino de los casos **B** (parcial después de la global: se conserva la venta, egreso por el importe devuelto relacionado con la global, trazabilidad con la venta y sus conceptos) y **C** (total después de la global: se conservan la venta y su historial, egreso relacionado con la global, y sus movimientos de inventario y de Finanzas). **No** se cancela la venta comercial para simular una devolución. Una devolución **no** es una regularización: no cancela ni reexpide la global.
  - **DEC-357 (borrador):** el egreso cubre solo los conceptos e importes devueltos **que estaban incluidos** en la global; en una venta incorporada por cobros no excede lo incorporado y, si toca varias globales, se reparte entre ellas (propuesta). Detalle: «Enmienda DEC-357»; validación: pregunta 40B.
- El egreso nace solo, pero se ve: aparece en la cola y en el detalle de la venta.

**Cancelar.** Motivos (S9): `01` con errores y sustituto, `02` con errores sin relación, `03` no se llevó a cabo, `04` nominativa relacionada en una global.

| Motivo | Cómo se ofrece en E1 |
|---|---|
| 01 | No se elige en «Cancelar»: es «Corregir y sustituir» |
| 02 | Ingreso, egreso o global emitido por error. El documento queda libre |
| 03 | Solo ingreso de **una** venta. Después se cancela la venta en VEN, si aún está en plazo |
| 04 | No disponible hasta F7: 422 `fis.cancelacion.motivo_no_valido`. **DEC-355 (borrador):** sigue sin elegirse en «Cancelar»; solo existirá dentro de una regularización autorizada (sección «Enmienda DEC-355»), registrada a mano en la primera versión |

- Orden: valida estado `timbrado`, motivo, permiso con su límite (428 si lo excede; sin límite en el rol no hay tope, que es lo que CORE guarda para «S»), y que no haya relacionados vivos: si hay egresos, 422 `fis.comprobante.con_relacionados` con su lista (punto 2, regla 5). Pasa a `cancelacionEnProceso` y entra a la cola. Antes de enviar, y siempre tras `NoSeSabe`, se consulta el estado por folio fiscal: si ya está cancelado, se toma como hecho. Pedir dos veces no cancela dos veces.
- **El comprobante sigue vigente hasta el acuse.** `EnProceso` se consulta cada hora las primeras 24 y después cada 6. Si el receptor rechaza o el PAC dice que no procede, vuelve a `timbrado` con el motivo visible y se puede pedir otra vez.
- Cancelar una factura no cancela la venta, ni al revés.
- El plazo legal (S6, art. 29-A: el mes de la declaración anual) **avisa y no bloquea**: depende del tipo de contribuyente. Lo resuelve el PAC [CERT]. **DEC-360 (respuesta 22):** fuera de una regularización sigue avisando sin bloquear; dentro de una regularización con motivo 04 la fecha límite se calcula y, vencida, bloquea («Enmienda DEC-360» §3). Tipo de relación de un egreso: por regla (§4 de esa enmienda), no por parámetro.

**Corregir y sustituir (01).** Si el total pasa el límite de cancelación del rol, sustituir pide autorización, igual que cancelar (DEC-204). `POST /{id}/sustituir` crea otro `ingreso` de la misma venta con `papel = 'sustituye'`, `sustituye_a_id` y relación 04. **El original no se toca hasta que el sustituto está `timbrado`**; en ese momento, y en la misma transacción, se encola la cancelación del original con motivo 01 y el folio del sustituto. Al llegar el acuse, también en una transacción: original `cancelado` y `activo = 0`; sustituto, de `sustituye` a `ampara`.

- Si el sustituto se rechaza, el original queda como estaba.
- Si la cancelación del original no procede, hay **dos vigentes por la misma venta**: `requiereAtencion` en ambos. Salidas, según S9, pregunta 3: volver a pedirla, o cancelar el sustituto con motivo 02 y conservar el original.
- Una sustitución a la vez por comprobante. Con egresos vivos no se sustituye hasta cancelarlos (F14). Una global no se sustituye en E1 (F7).
- **DEC-355 (borrador):** la reexpedición de una global sin la operación regularizada **no** es una sustitución 01: es parte de la regularización (cancelación 04 y global nueva), con sus relaciones registradas, y no se hace con `POST /{id}/sustituir`.

#### 14. Certificado de sello digital y credenciales

- **Quién y cómo.** Con `fis.emisor.administrar`, desde una PC de Administración y por HTTPS: archivo `.cer`, archivo `.key` y su contraseña, en un solo `multipart`, 64 KB como máximo por archivo. Se procesa en memoria: no toca el disco ni el servicio de archivos de CORE.
- **Validaciones:** la llave abre con la contraseña y corresponde al certificado; el RFC del certificado es el del emisor; está vigente; es de sello digital y no una e.firma (S6, art. 29, II reserva el certificado de sello a expedir comprobantes). Cómo se distinguen en el archivo se confirma al construir con la documentación del SAT (T10); si no se puede confirmar, se pide una declaración expresa en pantalla.
- **Guardado.** La contraseña se descarta: no se guarda. La llave se cifra con AES-256-GCM, *nonce* de 12 bytes al azar por cifrado y, como dato autenticado, empresa, número de certificado y tipo de secreto, para que una fila copiada a otra empresa no abra. La llave maestra es el archivo de C3, legible solo por el servicio (DPAPI en Windows, modo 600 en Linux). Sin él, FIS responde `fis.certificado.no_disponible` y el resto del servidor funciona. Las credenciales del PAC se guardan igual.
- **Nunca sale:** ninguna ruta, evento, bitácora, registro técnico, mensaje de error ni sincronización lo lleva (SPEC-SYN-002: no suben al central). `GET` devuelve solo número, RFC, nombre, vigencia y estado. En memoria se descifra para cada sello y se limpia después.
- **Vigencia.** Aviso continuo desde el umbral `fis.certificado_alerta_dias` (nunca menor que 30), sin cortes por fecha (DEC-194, SC-018). Vencido, no se sella: el PAC exige que estuviera vigente en la fecha del comprobante (S8, 2.7.2.9, III). Lo sellado antes de vencer se envía.
- **Cambio.** Activar uno retira el anterior y borra su llave cifrada; el certificado público se conserva. Los comprobantes en cola conservan su sello. Alta, activación y retiro, en la bitácora de CORE con número y vigencia.
- **Respaldo:** la base lleva la llave cifrada; la maestra viaja aparte, dentro del respaldo ya cifrado. Un volcado suelto de la base no sirve para sellar (CP-FIS-50).
- **Sellado local** (recomendado, T2): cadena original con la XSLT oficial guardada en el paquete, sin descargar nada al ejecutar, y SHA-256 con RSA (S1). Si el PAC obliga a sellar él, `Capacidades.SellaElEmisor` es falso, el XML va sin sello, `fis_certificado` no guarda llave y la verificación usa los datos en lugar del sello [PAC].

#### 15. Catálogos del SAT

- **No se escribe ninguna clave a mano** en código ni en migraciones, salvo los valores de puntos 11 a 13, citados de su guía y comprobados contra el catálogo cargado.
- **Origen:** el archivo publicado por el SAT (S5). Mide unos 49 MB y está en formato `.xls` antiguo. `herramientas-ci/catalogos-sat` **nueva** lo convierte, fuera del servidor, a un ZIP con un CSV por catálogo y un manifiesto con nombre original, SHA-256, fecha de publicación y filas. El ZIP se entrega con cada versión del producto; no se descarga desde la sucursal.
- **Catálogos que se usan:** `c_FormaPago`, `c_MetodoPago`, `c_TipoDeComprobante`, `c_Exportacion`, `c_RegimenFiscal`, `c_UsoCFDI`, `c_ClaveProdServ`, `c_ClaveUnidad`, `c_ObjetoImp`, `c_Impuesto`, `c_TipoFactor`, `c_TasaOCuota`, `c_TipoRelacion`, `c_Periodicidad`, `c_Meses`, `c_Moneda` y `c_CodigoPostal`.
- **Carga:** comando del servidor `cargar-catalogos-fiscales <zip>`, que el instalador corre al instalar y al actualizar. Crea una versión `cargando`, inserta por lotes, compara filas y SHA-256, y en una sola transacción la vuelve `vigente` y la anterior `reemplazada`. Repetir el mismo archivo no hace nada. Un fallo deja la anterior vigente.
- **Uso:** cada comprobante guarda `catalogo_version_id`; una clave vale si está en la versión vigente y la fecha cae en su vigencia. Al cambiar de versión, `GET /claves-concepto/faltantes` muestra las claves propias que dejaron de existir o vencieron.
- **Aviso:** `GET /catalogos` trae la fecha de la versión. Quién vigila las publicaciones del SAT: T7.

#### 16. Representación impresa y entrega

- **PDF** con MigraDoc (DEC-154), tamaño carta, generado **desde el XML timbrado** al pedirlo; no se guarda. Contenido mínimo (S8, regla 2.7.1.7; S6, art. 29-A): datos del emisor, del receptor y de los conceptos; folio fiscal; números de certificado del emisor y del SAT; fecha y hora de emisión y de certificación; cadena original del timbre; y la leyenda «Este documento es una representación impresa de un CFDI». Lleva además sellos, forma, método, uso, relación y el folio de la venta.
- **Código QR** según S1, apartado I.D, con lado de 2.75 cm como mínimo. La regla admite el código **o** el folio fiscal impreso; se recomienda llevar los dos. Requiere una biblioteca con licencia libre (T3).
- Si no está timbrado: 409 `fis.comprobante.sin_timbrar`. **Nunca se entrega un PDF que parezca factura sin folio fiscal;** el cliente se lleva su comprobante de venta. Cancelado: marca «CANCELADO». Ambiente distinto de producción: «SIN VALIDEZ FISCAL», en cada página.
- **XML:** los bytes exactos que devolvió el PAC, comprobando su SHA-256; `Content-Disposition: attachment`, `nosniff` y `no-store`. Nombre: el folio fiscal.
- **Entrega en E1:** descargar o imprimir en la PC. La regla 2.7.1.33 admite correo, dispositivo portátil o página de descarga, previo acuerdo con el cliente; la impresión se da cuando la pida. Correo: F17 y C4. **Decidido (DEC-194, SC-017):** en E1 se descarga e imprime; el correo queda para después.

#### 17. Pantallas

Carpeta `app/fiscal` y biblioteca `nucleo/fiscal`, detrás de la bandera `fis`. Componentes y teclado de `diseno-interfaz.md`. El módulo `fis` se abre en los tipos de PC Mostrador, Caja y Administración (migración de `syn_tipo_dispositivo_modulo`, como `syn/0006`; T5).

| Pantalla | Qué hace | Estados que debe mostrar |
|---|---|---|
| **Facturar** (diálogo desde el cobro terminado, el detalle de la venta y pendientes) | Cliente y datos fiscales en el mismo diálogo; uso; forma; vista previa de `revisar`; un botón | Cargando; falta preparación, con quién la resuelve; faltan datos del cliente (capturarlos o «irá a la global»); faltan claves (lista); empate de forma; listo; **en cola**: «Se timbrará sola; puede seguir vendiendo»; timbrada: imprimir y descargar; rechazada: motivo en palabras y «Corregir datos»; ya facturada: abre la existente |
| **Facturas** (lista con panel) | Filtros por estado, tipo, fecha y búsqueda; documentos, relacionados, historia e imprimir | Vacía; sin resultados; error; insignia por cada estado del punto 4, siempre con texto; «Requiere atención» arriba |
| **Cancelar o corregir** (diálogo) | Dos caminos: «Corregir y sustituir» y «Cancelar». Explica la consecuencia antes de confirmar | Sin permiso; requiere autorización; con notas de crédito vivas; en proceso con su fecha; rechazada por el receptor; cancelada, con acuse |
| **Factura global** | Periodo propuesto, ventas, total, excluidas con motivo; confirmar | Sin periodicidad definida; periodo abierto; nada que facturar; la propuesta cambió; en cola; timbrada; partida en varias |
| **Cola y pendientes** | En orden: qué espera, desde cuándo y por qué; ventas sin comprobante | Al día; sin internet; detenida, con su causa y «Reanudar»; por confirmar; requiere atención |
| **Configuración fiscal** (Administración) | Emisor, lugar de expedición, certificado, proveedor, claves por categoría y concepto, unidades, impuestos, formas | Lista de preparación con pendientes; certificado por vencer o vencido; claves sin validar; ambiente de pruebas siempre visible |

- El diálogo se puede cerrar en cuanto entra a la cola. Una respuesta perdida se recupera con `GET /comprobantes/{comprobanteId}`.
- Estado con actualización cada 5 segundos solo mientras el diálogo está abierto y cada 60 en las listas.
- Cada código de rechazo del PAC se traduce a «qué pasó» y «qué hacer»; el original queda en un detalle plegado [PAC].
- Cuando FIS está habilitado, la venta muestra «Facturada», «En la global», «En cola» o «Sin comprobante».

#### 18. Pruebas y mutaciones

**Unitarias:** armado contra casos fijos; XML contra el esquema; cadena original y sello verificados con un certificado generado en la prueba; los tres ejemplos del punto 10 y la devolución de 10 piezas de 1.03, al millonésimo; cuadre con 10,000 ventas al azar por combinación de impuesto incluido, descuento, tasas y cantidades fraccionarias, con sus devoluciones parciales y su global: total igual al de VEN, ajuste dentro del tope y validador en verde; `NoSeSabe` para cualquier respuesta que el adaptador no reconozca. Los importes esperados se escriben a mano (L4), no con la misma función.

**Integración con el simulador** (continúan `CP-FIS-01` a `03` y `50` a `54`)

| Caso | Se comprueba |
|---|---|
| CP-FIS-60 | Diez peticiones simultáneas de la misma venta, con claves y `comprobanteId` distintos: un comprobante, un timbre |
| CP-FIS-61 | El PAC timbra y la respuesta se pierde: se recupera el mismo folio fiscal; el simulador cuenta **un** timbre |
| CP-FIS-62 | El proceso muere tras enviar y antes de anotar: al volver, un timbre. Igual si muere antes de enviar |
| CP-FIS-63 | Base restaurada a un momento anterior al timbre: al arrancar no se timbra otra vez |
| CP-FIS-64 | 80 horas sin red y ningún envío: se vuelve a fechar y timbra una vez. Con un envío incierto y sin prueba: no se vuelve a armar y pide atención |
| CP-FIS-65 | Sin red, 20 facturas: al volver salen en orden; una rechazada en medio no detiene a las demás |
| CP-FIS-66 | Cuenta sin timbres: la cola se detiene, ninguna pasa a `rechazado`; al reanudar, siguen |
| CP-FIS-67 | El XML devuelto trae otro sello: no se acepta como timbrado |
| CP-FIS-68 | Facturar y cancelar la venta a la vez, 50 veces: nunca una venta cancelada con factura viva |
| CP-FIS-69 | Global y factura individual a la vez sobre la misma venta: solo una la ampara |
| CP-FIS-70 | Global: incluidas + excluidas = ventas del periodo; su total = Σ de los tickets; los días son los de la zona de la sucursal, también en el cambio de horario |
| CP-FIS-71 | Tres devoluciones parciales hasta agotar la venta: tres egresos cuya suma es el total, al centavo; la tarea dos veces no duplica |
| CP-FIS-72 | Sustitución: el original no se pide cancelar antes de timbrar el sustituto. Sustituto rechazado: el original sigue vigente. Cancelación rechazada: los dos visibles con atención |
| CP-FIS-73 | Cancelación con aceptación, rechazo y silencio; respuesta perdida al cancelar: una solicitud efectiva |
| CP-FIS-74 | `IRestriccionesDeDocumento` impide cancelar una venta amparada y lo permite tras cancelar la factura |
| CP-FIS-75 | La llave, su contraseña y las credenciales no aparecen en respuestas, bitácoras, eventos, registro técnico, `core_idempotencia` ni volcado de la base |
| CP-FIS-76 | Una llave cifrada copiada a otra empresa no abre; sin archivo maestro, vender funciona y facturar no |
| CP-FIS-77 | Servidor en `Production` con el simulador registrado, o con un comprobante `simulado`, no arranca; el paquete `Release` no contiene el ensamblado |
| CP-FIS-78 | Catálogo: carga repetida, interrumpida y con clave vencida |
| CP-FIS-79 | Aislamiento: otra empresa y otra sucursal reciben 404 en cada ruta y descarga |
| CP-FIS-80 | Con FIS deshabilitado, o con el PAC caído, vender, cobrar, devolver y cortar funcionan igual |
| CP-FIS-81 | Global de 1,000 ventas armada y sellada en 10 segundos o menos; solicitar una factura, en un segundo o menos con la cola llena |

**Aceptación:** AC-FIS-01 a 03. **Certificación** [PAC] [CERT]: los casos del contador en el ambiente de pruebas del PAC (`checklist-liberacion.md` §7).

**Mutaciones que deben morir** (DEC-110)

1. Quitar la unicidad de `ampara_activo` o la de `devolucion_activa`.
2. Enviar sin confirmar antes el estado `enviando`.
3. Tratar `NoSeSabe` o un código desconocido como `NoEnviado`.
4. Volver a armar con un solo `NoExiste`, o sin esperar los 10 minutos.
5. Reenviar con el proveedor configurado hoy y no con el del comprobante.
6. Aceptar el XML sin comparar el sello.
7. Pasar a `rechazado` por `CuentaDetenida`.
8. No releer el documento después de insertar (carrera con la cancelación de la venta).
9. Encolar la cancelación 01 antes de que el sustituto esté `timbrado`, o liberar la venta al pedirla y no al acuse.
10. Omitir el ajuste, aplicarlo sobre el tope o cambiar el total en lugar del concepto.
11. Tomar el descuento con impuesto incluido sin quitárselo; armar el egreso con la base y el impuesto a centavos de VEN; escribir la global con seis decimales.
12. Incluir en la global una venta con factura en cola, cancelada o de otra sucursal; o usar el día UTC.
13. Aceptar una clave vencida, o usar la de la categoría cuando el concepto tiene la propia.
14. Cifrar con *nonce* fijo o sin el dato autenticado de empresa.
15. Quitar cada uno de los cuatro candados del simulador, uno por uno.
16. Quitar el permiso o el límite al cancelar.

#### 19. Historias y orden de construcción

Todas son **complejas** (DEC-104: CFDI). Un renglón es una iteración con archivos propios.

| # | Iteración | Historias | Depende de | ¿Ya? |
|---|---|---|---|---|
| A | **Contratos neutros**: C1 en Ventas y C2 en Ventas y Caja, con sus pruebas. Nada fiscal | — | — | **Sí** |
| B | **Armado puro**: modelo del comprobante, cuadre, validador, XML, cadena original y sello. Sin base de datos ni rutas | US-FIS-002 (parte) | — | **Sí** |
| C | **Configuración**: módulo, `fis/0001`, `TablasFiscales`, emisor, sucursal, certificado con C3, herramienta y carga de catálogos, claves, correspondencias y receptor | US-FIS-001 | — | **Sí**; los valores [CERT] |
| D | **Solicitud y cola**: puerto, simulador con sus candados, procesador, recuperación, consultas, XML | US-FIS-002, 003 | A, B, C | **Sí** |
| E | **Representación impresa** | US-FIS-002 (parte) | B, D | **Sí** (T3) |
| F | **Nota de crédito, cancelación y sustitución**; restricción a VEN | US-FIS-005 | D | **Sí** con el simulador; valores de F13 [CERT] |
| G | **Global** y ventas sin comprobante | US-FIS-004 | D | **Sí** con el simulador; periodicidad [CERT] |
| P1 | Pantallas de configuración fiscal | US-FIS-001 | Contrato de C | **Sí** |
| P2 | Facturar, facturas y estado en la venta | US-FIS-002, 003 | Contrato de D | **Sí** |
| P3 | Global, cola y pendientes, cancelar y corregir | US-FIS-004, 005 | Contrato de F y G | **Sí** |
| H | **Adaptador real**, credenciales, traducción de rechazos y certificación | US-FIS-002, 003, 005 | D a G, F2 | No [PAC] [CERT] |
| I | Correo (C4) | US-FIS-002 (parte) | F17 | Tras decidir |
| J | Complemento de pago (C5), con especificación propia | US-FIS-011 | F3, H | Tras decidir [CERT] |

- **En paralelo desde el primer día:** A, B, C y P1 no comparten archivos. Después D con P2; luego E, F y G. F y G tocan el mismo proyecto `Fiscal.Aplicacion`: van en carpetas separadas, y `TablasFiscales`, el registro del módulo y las migraciones los tiene una a la vez (regla de exclusividad 6).
- **Archivos compartidos:** `ModulosDeSucursal.cs`, `Plataforma.sln` y `Directory.Packages.props` en C; las rutas de Angular en P1.
- **Sin PAC ni contador se puede terminar A a G y P1 a P3 contra el simulador.** Lo que no se puede es **encenderlo**: la bandera `fis` sigue apagada y el módulo sin habilitar en el cliente hasta H, los valores [CERT] y la certificación. Empezar así necesita F1.
- **Riesgo aceptado al adelantar:** si el PAC no deja sellar al emisor o no busca por referencia, cambian el adaptador y la capacidad correspondiente, no el modelo ni la cola. Si exige otros datos, es una migración aditiva.

#### 20. Dudas

**Fiscales y de negocio.** Todas esperan respuesta expresa (DEC-098). «Mientras» es lo que hace el sistema sin respuesta: siempre lo que no emite nada incorrecto.

| # | Pregunta | Recomendación y consecuencias | Responde | Mientras |
|---|---|---|---|---|
| F1 | DP-15, la Definition of Ready y la cabecera de esta especificación impiden empezar sin PAC. ¿Se aprueban y construyen las iteraciones A a G y P1 a P3 antes de elegirlo? | **Sí.** Adelanta casi todo y deja el PAC en una iteración. Esperar no ahorra nada y alarga E1. Riesgo: ajustes menores si el PAC tiene límites | Dueño | No se programa |
| F2 | ¿Qué PAC? | Elegir uno que **busque un timbrado por referencia propia**, reciba el XML ya sellado, tenga ambiente de pruebas, cancele con motivo y sustituto, y devuelva acuses. Sin la búsqueda por referencia, un corte de más de 72 horas puede exigir revisión a mano | Dueño, con el contador; contrata el cliente | Sin facturar en producción |
| F3 | ¿El complemento de pago entra en E1? La venta a crédito y los abonos ya existen, y facturar a crédito obliga a emitirlo por cada pago (S8, 2.7.1.32) | **Sí, como iteración J, si el cliente factura ventas a crédito.** Si entra en V1: o esas ventas se facturan y complementan en otro sistema, con doble captura y riesgo de olvido, o no se venden a crédito con factura | Cliente dice cuánto vende así; contador valida; dueño decide el alcance | No factura ventas a crédito y las lista |
| F4 | ¿Se factura una venta de contado sin cobrar? | **No: primero se cobra.** Facturarla sería `PPD` y trae los complementos de F3 | Contador | Se impide |
| F5 | Global: ¿periodicidad, automática o a mano, y qué pasa con una venta que queda sin amparar después de emitida? | **Mensual, propuesta por el sistema y confirmada por una persona**, si el contador la acepta: da todo el mes para pedir factura individual. Diaria reduce ese margen a un día y multiplica los casos de F7. Semanal exige definir la semana que cruza de mes. Las tardías, caso por caso con el contador | Contador; el cliente opina de su operación | No hay global |
| F6 | Devolución de una venta que va o fue a la global | **Siempre el importe completo en la global y un egreso relacionado** (S4, caso I): un solo camino y sin recalcular. La alternativa, descontar en la global lo devuelto antes de emitirla, ahorra timbres y agrega un segundo cálculo | Contador | Se puede probar; no se enciende |
| F7 | El cliente pide factura de una venta que ya está en la global | **E1: se impide y se explica** (CP-FIS-52); ajustar con F5 para que sea raro. El SAT describe dos caminos: cancelar la global con 04 y reemitirla (S9), o un egreso a la global y la factura nominativa (S4, caso III). El segundo no reabre el periodo y sería el recomendado para una iteración posterior | Contador elige camino; dueño, si entra en E1 | Se impide |
| F6 (DEC-357) | **Sustituida para la global por DEC-357** (decisión de Ortega, borrador): la F6 original era propuesta pendiente de la pregunta 21; Ortega eligió ajustar antes de la global sin egreso | Antes de la global: importe neto en la global, sin egreso. Después: egreso relacionado solo por lo incorporado, repartido entre globales (propuesta). Nominativa: BR-FIS-003 sin cambio | Contador (preguntas 40A y 40B) | El código sigue como hoy hasta IT-1364 |
| F6 (DEC-355) | Reordenada por DEC-355, pendiente de validar por el contador | Antes de la global, ajustar la operación antes de generarla (A); después de la global, egreso relacionado, parcial (B) o total (C), conservando la venta y su historial | Contador (pregunta 21 y pregunta 40) | Igual que F6 |
| F7 (DEC-355) | Reordenada por DEC-355, pendiente de validar por el contador | Procedimiento general: cancelar la global con motivo 04 (pregunta frecuente 10 de cancelación 2026, S9) y reexpedirla sin la operación, y emitir el nominativo; el egreso a la global (S4, caso III) pasa a **alternativa** solo cuando fiscalmente corresponda y con autorización de Ortega y del contador. Primera versión con propuesta y registro manual. La recomendación anterior («el segundo… sería el recomendado») queda sustituida. **Sustituido por DEC-360 (3):** el egreso ya no es alternativa a la cancelación 04; con el plazo vencido se bloquea toda la regularización (`fis.regularizacion.plazo_vencido`). | Respondido (DEC-360) | Se impide (CP-FIS-52) |
| F8 | ¿Se acepta mover hasta dos centavos en un concepto para que el total del CFDI sea el del ticket? DEC-142 pide validar el redondeo antes de facturar, no antes de construir | **Sí, con tope de 0.02.** Sin ajuste, entre 24 % y 43 % de las ventas con descuentos, dos tasas o cantidades fraccionarias no se podrían timbrar cuadradas; con él, las 1,344,000 simuladas cuadraron. A la vista: en el XML, la línea movida lleva, por ejemplo, 21.297499 en lugar de 21.30. Dejar que difieran rompe BR-CAT-006 y descuadra caja contra facturas | Contador | No timbra lo que no cuadre |
| F9 | Una venta a crédito de un cliente sin datos fiscales, ¿cómo entra a la global? La regla 2.7.1.21 distingue a quien acumula por devengado (monto total) de quien lo hace por flujo (solo lo cobrado) | Definir el régimen del emisor. **Con devengado, incluirla completa**; con flujo, se necesita C5 | Contador | Se lista y no entra |
| F10 | ¿Qué clave de forma de pago corresponde a cada forma de la caja, al saldo a favor y a los anticipos? | El contador llena la tabla. **Separar «tarjeta» en débito y crédito en la caja**: hoy la semilla trae una sola y el catálogo del SAT las distingue. Si no se separan, habrá que preguntar en cada factura | Contador; el cliente acepta el cambio en caja | Se captura al facturar, solo claves validadas |
| F10 (DEC-354) | Resuelta por DEC-354, pendiente de validar por el contador | Separar débito (`28`) y crédito (`04`); efectivo `01`, transferencia `03`; las demás del catálogo vigente. Sin claves propias para saldo a favor ni anticipo; preguntas abiertas: clave al aplicar saldo a favor, y tratamiento de anticipos con su forma real | Contador | Igual que F10 |
| F11 | ¿Quién asigna las claves de producto y unidad, y con qué detalle? | **Por categoría, y por producto solo en las excepciones.** Sin clave genérica de respaldo: facturar con una clave equivocada obliga a reexpedir (S3, pregunta 12). Por producto es más exacto y mucho más trabajo | Contador valida; el cliente llena | `BR-FIS-005` con la lista de faltantes |
| F12 | Correspondencia de impuestos: tasas que se venden, tasa cero, exento y no objeto | El contador llena la tabla para cada impuesto de `cat_impuesto` que exista | Contador | `BR-FIS-005` |
| F13 | Nota de crédito por devolución: ¿relación 01 o 03?, ¿forma de pago de la factura o la del reembolso?, ¿y si la factura no se ha pagado?, ¿qué uso? | Relación **01** («nota de crédito»), la que usa el SAT en su ejemplo de egreso por devolución (S4, caso I). La **03** («devolución de mercancía sobre facturas o traslados previos») también es válida sobre una factura de ingreso: S3 solo la impide sobre egreso, pago o nómina. Son excluyentes: una sola por egreso, la misma en todos, y la elige el contador; es configuración y no cambia lo que se construye. Forma: **la misma de la factura**, regla general de `FormaPago` (S3), que como opción admite la del reembolso; el apéndice 5 de S3 usa esta última. Uso: `G02`, el de los ejemplos de S4. Factura no pagada: S3 admite `15` «condonación» | Contador | Se puede probar; no se enciende |
| F14 | ¿Quién cancela y hasta qué importe? ¿Cómo se corrige una factura que ya tiene notas de crédito? | Según la matriz de `permisos.md`: **administrativo, permitido sin límite de importe** (S); **gerente, con límite** (L); administrador de empresa, autoriza lo que exceda (A). No se contradice con «sin definir vale 0»: eso rige donde la matriz pide un límite (DEC-159), es decir, solo para el gerente. Si se quiere tope también para el administrativo, el cliente lo pide y cambia la matriz. Con notas de crédito: cancelarlas primero, en orden y a mano | Cliente fija montos; contador, el procedimiento | El límite del gerente nace en 0, escrito en el rol: todo lo que cancele pide autorización (DEC-159). El administrativo cancela sin límite |
| F15 | ¿Se puede facturar a alguien distinto del cliente de la venta? ¿Y a extranjeros? | **Solo si la venta se hizo a «público en general».** En otro caso, 422: evita facturar a terceros. Extranjeros con RFC genérico: fuera de E1 | Contador; dueño | Como se recomienda |
| F16 | ¿Quién custodia y carga el certificado, y es uno solo o uno por sucursal? La ley permite las dos (S6, art. 29, II) | **Uno por empresa en E1**, cargado por el dueño del negocio o su contador, en persona. El equipo del proyecto no lo recibe ni lo ve. Uno por sucursal limita el daño si se filtra; cabe después | Cliente | Sin certificado |
| F17 | ¿Correo en E1? ¿Con qué cuenta sale? | **Descargar e imprimir en E1; correo como iteración I** cuando el cliente dé una cuenta del negocio. FR-FIS-003 pide el correo: hace falta la decisión expresa para separarlo | Dueño; el cliente da la cuenta | Descargar e imprimir **(decidido: DEC-194)** |
| F18 | ¿La factura muestra el descuento o solo el precio final? | **Mostrarlo**, como el ticket. Ocultarlo simplifica el cuadre, pero el cliente no ve lo que se le dio | Cliente; contador | Se muestra |
| F19 | ¿Cómo se presenta una línea con 100 % de descuento? | Que el contador lo defina. Alternativa: facturar la venta sin esa línea, que no cambia el total | Contador | Se impide |
| F20 | ¿El negocio vende piezas que importa él mismo? La ley pide número y fecha del documento aduanero en ventas de primera mano (S6, art. 29-A, VIII) | **Resuelta (DEC-168): el cliente de validación no vende piezas de importación.** Queda fuera de E1 y no se captura. Si otro negocio lo necesita, hacen falta el dato por lote en inventario y otro alcance | Ortega, 2026-12-03 | Fuera; no se captura |

**DEC-353 sobre F3, F7 y F9 (2026-12-30).**
- **F9: el criterio queda decidido.** El emisor tributa por flujo de efectivo, así que la venta a crédito de público en general entra a la global **solo por lo cobrado**: regla 2.7.1.21, criterio confirmado por el contador. Se construye con C7 ampliado y la especificación de la global por cobros. Mientras tanto vale la columna «Mientras»: se lista y no entra.
- **F3: el criterio queda decidido.** La venta nominativa a crédito lleva complementos de pago, individuales o agrupados por receptor, conforme a las disposiciones aplicables. Su especificación es la iteración J; mientras tanto sigue «No factura ventas a crédito y las lista».
- **F7: sigue abierta.** Depende de las preguntas 17 (venta ya incluida en la global que pide factura) y 21 (devolución de una venta en la global) de `docs/cuestionario-contador.md`, y de la pregunta de regularización que redacta DEC-353 punto 12: cancelar y reemitir la global, o egreso a la global más factura nominativa. Sugerencia: impedirlo en la primera entrega. Es la especificación de regularización de DEC-353 punto 12.

**DEC-355 sobre F6 y F7 (2026-12-30; borrador: requiere validación del contador antes del timbrado productivo).**
- **F7: criterio de Ortega.** Se sigue impidiendo el nominativo directo (CP-FIS-52), pero la solicitud del cliente abre una regularización controlada: cancelación 04 de la global y reexpedición sin la operación, nominativo y relaciones entre todos los CFDI. El egreso queda como alternativa con autorización de Ortega y del contador. Detalle: sección «Enmienda DEC-355». **Sustituido por DEC-360 (3):** el egreso ya no es alternativa a la cancelación 04; con el plazo vencido se bloquea toda la regularización (`fis.regularizacion.plazo_vencido`).
- **F6: criterio de Ortega.** Casos A (antes de la global), B (parcial después) y C (total después); se conserva la venta y la devolución tiene su propio registro y autorización.
- Ambas siguen bloqueadas para programar hasta la validación del contador (preguntas 37 a 41 del cuestionario).

**Técnicas.** El coordinador las puede resolver (DEC-076 A).

- **T1.** ¿Consultar a VEN o recibir eventos? Recomendación: consultar por C1 en E1; el mecanismo de entrega local (SPEC-SYN-002, T4) sirve a tres módulos y merece su propia iteración.
- **T2.** ¿Sella la sucursal o el PAC? [PAC] Recomendación: la sucursal; la llave no sale y el XML queda fijo desde la solicitud.
- **T3.** Biblioteca para el QR. Recomendación: una con licencia MIT y sin componentes del sistema, aprobada como la de DEC-154 y anotada en `AVISOS-DE-TERCEROS.md`; mientras, el folio fiscal impreso cumple la regla 2.7.1.7.
- **T4.** `arquitectura-multiempresa.md` dice que las series fiscales son por empresa y las administra FIS. Recomendación: usar `IFolios` por sucursal, ya probado con concurrencia; dos sucursales sin conexión no pueden compartir un contador. Corregir ese documento.
- **T5.** Permisos nuevos y tipos de PC. Recomendación: `fis.emisor.administrar`, solo administrador de empresa; `fis.clave.administrar`, administrador y administrativo; `fis.comprobante.consultar`, los que hoy tienen `fis.factura.emitir`. Sustituyen a `core.parametro.editar` y `cat.producto.administrar` de §5, que son de otros módulos. Agregarlos a `permisos.md`.
- **T6.** ¿Un RFC puede estar en dos terceros? BR-TER-001 ya lo impide en TER con su identificador. Recomendación: FIS no lo repite como llave; avisa si `fis_receptor.rfc` difiere del identificador del tercero, y la pantalla propone copiarlo.
- **T7.** ¿Quién vigila y publica catálogos nuevos del SAT? Recomendación: revisión mensual del equipo del proyecto y entrega como actualización; sin descarga automática desde la sucursal.
- **T8.** Máximo de ventas por global. [PAC] Recomendación: 1,000 por comprobante, ajustable al límite del PAC; el contador confirma que se puede partir un periodo.
- **T9.** ¿El XML viaja al central? Recomendación: no en E1; en V1, por el flujo de archivos, no dentro de un evento.
- **T10.** La XSLT oficial se declara versión 2.0 y .NET solo ejecuta la 1.0; además incluye las de todos los complementos. Recomendación: comprobar en B que el motor la procesa sin red, con los archivos guardados en el paquete. Si no, escribir la cadena original en código y compararla con la XSLT en pruebas. En la misma iteración, confirmar cómo se distingue un certificado de sello de una e.firma.
- **T11.** `fis_comprobante_xml` guarda bytes en la base y no en el servicio de archivos. Recomendación: así; el folio fiscal y su XML se confirman en la misma transacción y entran al mismo respaldo. A unos kilobytes por factura, el crecimiento es menor que el de la bandeja de salida; medirlo en D.
- **T12.** Documentos por poner al día al cerrar C: `catalogo-tablas.md` (once tablas nuevas), `modelo-fisico.md` §4, `diccionario-datos.md`, `catalogo-api.md`, `integraciones.md` §3 (búsqueda por referencia y «no se sabe»), `permisos.md` y la ficha de `06-modules/fiscal-mx`.

## 7. Validaciones

- Un comprobante de ingreso vigente por documento de venta.
- Receptor con los datos que exige la versión vigente del estándar; la lista exacta de campos y catálogos la valida el contador.
- Concepto con clave de producto o servicio y clave de unidad, directa o heredada de su categoría.
- Total del comprobante igual al del documento.
- Documento incluido en una global no admite factura individual sin el procedimiento fiscal correspondiente (por definir con el contador).

## 8. Excepciones y recuperación

- Sin internet: la cola espera; el cliente se lleva su comprobante de venta.
- Rechazo por datos: no se reintenta; se corrige y se vuelve a solicitar.
- Cancelación que requiere aceptación del receptor: estado "en proceso" visible hasta resolverse.
- Proveedor caído por tiempo prolongado: alerta al administrativo.

## 9. Seguridad

Certificados, llave y credenciales cifrados con una llave fuera de la base; nunca se devuelven por la API ni aparecen en registros. Ambientes de prueba con el adaptador simulado o el ambiente de pruebas del proveedor; jamás con datos fiscales reales en el repositorio.

## 10. Pruebas

Unitarias: armado del comprobante contra casos validados por el contador; redondeo. Integración con adaptador simulado: una factura por documento ante reintentos; cola en orden; rechazo; nota de crédito; global sin duplicar documentos. Certificación: conjunto de casos en el ambiente de pruebas del PAC antes de liberar. Aceptación: AC-FIS-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Emisor`, `Receptor`, `ClaveConcepto`, `Comprobante`, `ComprobanteDocumento`, `RelacionComprobante`, `SolicitudCola`, `RegistroFiscal` |
| Contratos | `Fiscal.Contratos.IEstadoFiscal`; interfaz interna `IProveedorTimbrado` con implementación simulada y, después, la del PAC elegido |
| Casos de uso | `ConfigurarEmisor`, `GuardarDatosReceptor`, `SolicitarFactura`, `ProcesarCola`, `EmitirGlobal`, `EmitirNotaCredito`, `CancelarComprobante`, manejador de `ven.devolucion.registrada` |
| Rutas (DEC-067) | grupo `Emisor`, grupo `Receptores`, grupo `Claves`, grupo `Comprobantes`, grupo `Globales`, grupo `Cola` |
| Eventos | `fis.comprobante.timbrado`, `.cancelado`, `.rechazado` |
| Migraciones | `fis/0001` con las diecinueve tablas de §6.1, punto 5; catálogos fiscales oficiales como datos de referencia; llave única de comprobante vigente por documento |
| Interfaz | Captura de datos fiscales al facturar; botón de facturar en la venta y en el comprobante; cola visible; emisión de global; representación impresa |
| Orden | 1) interfaz del proveedor y adaptador simulado; 2) emisor y secretos; 3) receptor y claves; 4) solicitud y cola; 5) representación impresa y correo; 6) global; 7) nota de crédito; 8) cancelación; 9) adaptador real y certificación |

## 12. Preguntas abiertas

Detalladas, con recomendación y responsable, en §6.1 punto 20 (F1 a F20 y T1 a T12).

1. PAC (DP-15): proveedor, quién sella, ambiente de pruebas, costo.
2. Validación del contador, antes de encender: campos del receptor, claves por concepto, impuestos y formas de pago, periodicidad y reglas de la factura global, motivos de cancelación, tratamiento de devoluciones de ventas incluidas en una global, y método de redondeo con su tope de ajuste (DEC-142; F8). Las preguntas están en `docs/cuestionario-contador.md`.
3. La skill de las fuentes [D-07] resume las reglas; su detalle debe verificarse contra la normativa vigente en la fecha de construcción.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-03 | Aprobada la construcción sin PAC, A a G y P1 a P3 (DEC-167). H, I y J, pendientes |
| Contador del cliente | Respondido el 2026-12-30 (DEC-360) | Lo marcado [CERT] se comprueba en la certificación; no queda nada pendiente de él |

## Enmienda aprobada: reintento de una nota de crédito (precisa §6.1 puntos 5, 6 y 13, y §8) (DEC-195, SC-020, 2026-12-04)

**Aprobada** por el dueño del producto. Prevalece sobre el texto anterior de esta especificación donde difiera.

### El hueco

- La nota de crédito (egreso) **nace sola**: la tarea `EmisionDeNotasDeCredito` crea un egreso por devolución de un documento amparado por un comprobante `timbrado` (punto 13).
- Si ese egreso termina `rechazado` (el PAC lo rechazó por sus datos) o `descartado` (una persona lo retiró antes de enviarse), `fis_comprobante_documento.activo` pasa a 0 y la llave `devolucion_activa` queda libre. Pero la tarea **excluye toda devolución que ya tenga una fila `papel = 'corrige'`, viva o no** (`CandidatasAsync`, `Fiscal.Aplicacion/NotasDeCredito/EmisionDeNotasDeCredito.cs`, l. 219-228). Resultado: la devolución se queda sin nota de crédito para siempre. La revisión diaria lo detecta (devuelto contra egresos vivos) y solo lo deja en la bitácora de tareas.
- §8 dice «se corrige y se vuelve a solicitar», pero ninguna ruta permite solicitar un egreso: `POST /comprobantes` es solo de ingreso.
- BR-FIS-003 exige que la devolución facturada genere nota de crédito. Hoy un solo rechazo la incumple sin salida.

### Regla

**Una ruta de reintento con permiso, sobre el egreso fallido, que arma un egreso nuevo con la configuración vigente.** No se repite de forma automática: un rechazo por datos se repetiría idéntico hasta corregir la causa, y repetir sin una persona gasta timbres y esconde el problema.

#### Ruta

`POST /api/v1/fis/comprobantes/{id}/reintentar` — permiso `fis.factura.emitir`, sin autorización adicional. Idempotente.

- **Cuerpo:** `{ comprobanteId, motivo, version }`. `comprobanteId` es el identificador del egreso nuevo, generado por la terminal (UUID versión 7, como en `POST /comprobantes`). `motivo` de 1 a 300 caracteres: qué se corrigió. `version` es la del egreso fallido.
- **201** con `Location` y el egreso nuevo en `pendiente`. No espera al PAC: entra a la cola como cualquier comprobante.
- **200** `{ yaExistia: true, comprobante }` con el mismo `comprobanteId` (respuesta perdida), con cualquier clave.
- Empresa y sucursal de la sesión; un comprobante ajeno es 404 `core.no_existe`.

#### Cuándo se admite

1. El comprobante `{id}` es `tipo = 'egreso'`, con estado `rechazado`, `descartado` o `cancelado` (recomendación P3: confirmar con el contador antes de encender facturación). Si no: 409 `fis.comprobante.transicion_no_valida`.
2. Es el **último intento** de su devolución: no tiene ya un reintento (columna `reintento_de_id`, «Modelo de datos»). Si lo tiene: 409 `fis.nota_credito.ya_reintentada` con el reintento al nivel del error (se reintenta el último, no uno viejo).
3. La devolución **no tiene otro egreso vivo**: si lo tiene, 409 `fis.nota_credito.ya_viva` con el comprobante. Lo sostiene la llave única `devolucion_activa` aunque dos personas reintenten a la vez.
4. Se cumplen las mismas condiciones con que la tarea emite (punto 13). Si alguna falta, **no se guarda nada** y se responde 422 `fis.nota_credito.en_espera` con `motivo` al nivel del error:

| `motivo` | Cuándo | Qué hacer (texto para la pantalla) |
|---|---|---|
| `facturaNoTimbrada` | La factura o global que ampara el documento no está `timbrado` | Esperar el timbrado |
| `cancelacionEnCurso` / `sustitucionEnCurso` | La base tiene una cancelación o un sustituto vivo | Esperar su resultado |
| `configuracionIncompleta` | Falta alguno de los tres valores de F13 | El contador fija tipo de relación, uso y forma |
| `formaNoDefinida` | Factura no pagada sin forma (F13) | Igual |
| `topeExcedido` | Los egresos vivos más este pasan del total amparado | Revisar las notas vivas del documento |
| `importeCero` | La devolución vale 0.00 (DEC-179) | Ninguna, hasta que el contador decida |
| `clavesIncompletas` | Falta clave, unidad o impuesto de alguna línea | Completar claves |
| `preparacion` | Emisor, certificado, catálogo o proveedor no listos | Los `faltantes` de `GET /preparacion` |

5. La categoría del rechazo no impide reintentar: es la persona quien dice que ya corrigió la causa.

#### Efecto (una transacción, sin llamar al PAC)

- Se arma y se sella el egreso **con los datos vigentes** (receptor y relación tomados de la factura, como en el punto 13; claves, correspondencias, F13, certificado y catálogo del momento). Mismo armado que la tarea: no hay un segundo camino de armado.
- Folio interno nuevo de la serie `fis.egreso` (un hueco por rechazo o descarte es válido, T4).
- Filas: `fis_comprobante` con `reintento_de_id = {id}`; `fis_comprobante_documento` con `papel = 'corrige'`, la misma `devolucion_id` y `activo = 1`; conceptos, impuestos, XML sellado; entrada `timbrar` en `fis_cola`; `fis_bitacora` con `operacion: "reintentar"` y el motivo; bitácora de CORE (acción sensible, BR-CORE-003).
- Evento `fis.comprobante.registrado` del egreso nuevo, en la misma transacción, con `reintentoDeId` (campo nuevo, aditivo).
- La carrera con «Cancelar» y «Sustituir» de la base se resuelve igual que en la tarea (relectura con bloqueo compartido de la factura; si ya no está `timbrado` o tiene sustituto vivo, se revierte todo y responde `en_espera`).
- El egreso fallido **no cambia**: conserva su estado y su motivo.

#### `acciones` y consulta

- `acciones` del comprobante agrega `reintentar` cuando: tipo `egreso`, estado `rechazado`, `descartado` o `cancelado`, sin reintento propio, sin egreso vivo de la misma devolución y el usuario tiene `fis.factura.emitir`. Es una ayuda para la pantalla; la ruta vuelve a comprobar todo.
- El detalle del comprobante agrega `reintentoDe?: { id, folio, estado }` y `reintentadoPor?: { id, folio, estado }`.
- `GET /comprobantes` admite `reintentable=true`: egresos con la acción disponible. Sirve de bandeja de «notas por rehacer».
- La revisión diaria agrega a su texto cuántas devoluciones tienen diferencia y cuántas son reintentables. Ese resumen va al principio, para que sobreviva al corte del detalle de la tarea a 500 caracteres.
- La tarea automática **no cambia**: sigue sin tocar devoluciones con alguna fila `corrige`.

### Modelo de datos

Migración `fis/0006_reintento_de_nota_de_credito.sql`:

- `fis_comprobante.reintento_de_id BINARY(16) NULL`, llave a `fis_comprobante (id)`, índice, y **única**: un fallido tiene a lo más un reintento. Verificación: `reintento_de_id IS NULL OR tipo = 'egreso'`.
- Sin tablas nuevas. `devolucion_activa` (de `fis/0002`) ya impide dos egresos vivos por devolución.
- La declaración de tablas no cambia de privilegios (L I A ya en `fis_comprobante`).

### Errores

| HTTP | Código | Cuándo |
|---|---|---|
| 403 | `core.permiso.denegado`, `core.modulo.deshabilitado` | Sin `fis.factura.emitir`; FIS apagado |
| 404 | `core.no_existe` | Comprobante ajeno o inexistente |
| 409 | `core.version_obsoleta` | `version` distinta |
| 409 | `fis.comprobante.transicion_no_valida` | No es egreso o su estado no admite reintento |
| 409 | `fis.nota_credito.ya_reintentada`, `fis.nota_credito.ya_viva` | «Cuándo se admite», puntos 2 y 3 |
| 409 | `fis.comprobante.ya_registrado` | `comprobanteId` repetido con otros datos |
| 422 | `core.datos_invalidos` | Falta motivo o es largo |
| 422 | `fis.nota_credito.en_espera` | «Cuándo se admite», punto 4, con `motivo` |
| 422 | `fis.emisor.incompleto`, `fis.certificado.no_disponible`, `fis.proveedor.no_configurado`, `fis.catalogo.no_cargado` | Falta preparación, con `faltantes` |

### Pantalla

En `app/fiscal`: en el detalle de un egreso con la acción `reintentar`, el botón «Volver a emitir la nota de crédito», que abre un diálogo con el rechazo en palabras («qué pasó» y «qué hacer», punto 17), el campo de motivo y la confirmación. Con `en_espera`, el diálogo muestra el `motivo` traducido y no deja confirmar. En la lista de comprobantes, el filtro «Notas por rehacer» (`reintentable=true`). Teclado completo según el Design System.

### Casos de prueba

Con el adaptador simulado (punto 8) y datos ficticios generados por la prueba. **Compleja** (facturación, DEC-104): integración .NET; segunda revisión con Opus por ser facturación (DEC-170).

| # | Caso | Resultado esperado |
|---|---|---|
| 1 | Egreso rechazado por el simulador (categoría `concepto`); se corrige la clave y se reintenta | 201; egreso nuevo `pendiente` con `reintento_de_id`; timbra; revisión diaria sin diferencia |
| 2 | Egreso descartado y reintentado | Igual que 1 |
| 3 | La tarea corre varias veces después del rechazo | No crea ningún egreso por su cuenta (sin repetición automática) |
| 4 | Dos reintentos simultáneos del mismo fallido, con distinto `comprobanteId` | Uno 201; el otro 409 `ya_reintentada` o `ya_viva`; un solo egreso vivo |
| 5 | Reintentar un reintento que también se rechazó | Procede sobre el último; sobre el primero, 409 `ya_reintentada` |
| 6 | Mismo `comprobanteId` y clave / otra clave | 200 `yaExistia` en ambos; sin segundo egreso |
| 7 | Factura base con cancelación en curso o sustituto vivo | 422 `en_espera` con su motivo; nada escrito, sin folio consumido |
| 8 | F13 sin uno de sus tres valores | 422 `en_espera`, `configuracionIncompleta` |
| 9 | Egreso `timbrado`, `pendiente`, `porConfirmar` o un ingreso | 409 `transicion_no_valida` |
| 10 | Sin `fis.factura.emitir`; comprobante de otra sucursal | 403; 404 |
| 11 | Carrera: reintento contra «Cancelar» de la factura base | O el egreso nace y la cancelación ve `con_relacionados`, o el reintento responde `en_espera`; nunca un egreso relacionado con una factura cancelada |
| 12 | Devolución de una venta en la global (F6) | El reintento arma el egreso al público en general relacionado con la global, como la tarea. **DEC-355 (borrador):** vale para los casos B y C. *Propuesta del coordinador:* si la global de origen está en una regularización abierta, el egreso espera (`en_espera`) a que la regularización cierre o se marque incompleta |
| 13 | Evento y bitácoras | `fis.comprobante.registrado` con `reintentoDeId` en la misma transacción; `fis_bitacora` y bitácora de CORE con el motivo |
| 14 | `acciones` y `reintentable=true` | Solo en los egresos de «`acciones` y consulta» |

**Mutaciones que deben morir:** quitar la comprobación de egreso vivo (depender solo de la llave); permitir reintentar `timbrado`; omitir la relectura con bloqueo de la factura base; dejar que la tarea tome devoluciones con egreso inactivo; no exigir el permiso.

Un egreso `cancelado` también se reintenta (recomendación P3). No se agrega aviso en `GET /preparacion` (recomendación P5: filtro de la lista y texto de la revisión diaria).

### Fuera de alcance

Reintento automático; reintentar facturas de ingreso o globales rechazadas (ya tienen camino: la siguiente factura arrastra las devoluciones o se vuelve a facturar con `POST /comprobantes`); cambiar receptor o relación del egreso (son los de la factura, punto 13); notas de crédito que no vienen de una devolución.

La ruta y sus errores faltan en `catalogo-api.md`.

## Enmienda aprobada: el «público en general» no lleva datos fiscales (precisa §6.1 punto 6 y F15) (DEC-209, 2026-12-04)

**Aprobada** por el dueño del producto. Prevalece sobre el texto anterior donde difiera. No crea una regla nueva: aplica BR-FIS-001 y BR-TER-005.

| # | Regla |
|---|---|
| 1 | `PUT /receptores/{terceroId}` sobre el «público en general», alta o cambio, responde 422 `fis.receptor.publico_en_general` y no escribe datos ni bitácora |
| 2 | En `revisar`, `POST /comprobantes` y `sustituir`, si quien recibe es el «público en general», cuenta como **sin datos** aunque haya una fila guardada: 422 `BR-FIS-001` (en `revisar`, impedimento y `receptor` nulo). La venta no se bloquea: va a la global, o se factura a quien la pide (F15) |
| 3 | Las filas que ya existan **no se borran ni se cambian**. Se encuentran con `GET /receptores/{terceroId}` del «público en general», y los comprobantes emitidos a su nombre, con `GET /comprobantes?terceroId=`. Qué hacer con un comprobante ya timbrado a un RFC ajeno lo decide una persona (sustituir eligiendo al receptor correcto, o cancelar) |

**Casos de prueba:** alta y cambio sobre el público, 422 sin escritura; con una fila anterior, `revisar`, facturar y sustituir sin elegir receptor dan `BR-FIS-001`, y la fila sigue igual y legible. **Mutaciones que deben morir:** admitir el guardado; usar la fila guardada del público al facturar.

`fis.receptor.publico_en_general` falta en `catalogo-api.md`.

## Enmienda DEC-355: regularización fiscal de una venta incluida en una global, y devoluciones (precisa §6.1 puntos 1, 9 y 13, F6 y F7) (2026-12-30)

**Borrador: requiere validación del contador antes del timbrado productivo.** Criterio de Ortega (DEC-355, con los ajustes (a) a (d) aprobados). No se programa hasta que ~~el contador valide las preguntas 37 a 41 del cuestionario y~~ Ortega apruebe esta enmienda (la validación del contador queda **cerrada por DEC-360**) (regla dura 1). Ficha: IT-1359, «No lanzar». Marcas: «decisión de Ortega», «**propuesta del coordinador**» (Ortega aún no la revisa) y «**pendiente del contador**». No cambia ninguna BR ni CP-FIS-52; tampoco el comportamiento actual mientras no se programe.

### 1. Qué no cambia
- Facturar directamente a nombre del cliente una venta que ampara una global vigente sigue impedido: `POST /comprobantes` responde 409 `BR-FIS-002` (CP-FIS-52).
- «Cancelar» sigue sin ofrecer el motivo 04 (422 `fis.cancelacion.motivo_no_valido`). El 04 solo aparece dentro de una regularización autorizada.
- Una global no se sustituye con el motivo 01 (F7).
- Ventas y abonos no se borran. Los CFDI cancelados conservan su historial, su XML y sus relaciones (S6, art. 30: conservar 5 años).

### 2. Procedimiento general (decisión de Ortega)
Fuente: motivo 04 del esquema de cancelación y **pregunta frecuente 10** del documento de preguntas frecuentes de cancelación 2026 del SAT (S9). El programador abre la fuente al construir; aquí no se copia su texto.

1. Identificar la venta y su comprobante de operaciones con público en general.
2. Identificar la global (o las globales, §4) donde entró.
3. Solicitar la cancelación de esa global con motivo 04.
4. Reexpedir la global sin esa operación. Las demás operaciones del periodo entran igual, sin cambio.
5. Emitir el nominativo de la operación.
6. Registrar las relaciones entre los CFDI originales, cancelados, reexpedidos y nominativos.

- **Nunca** existen a la vez el nominativo y el importe en la global vigente.
- **Pendiente del contador** (pregunta 39): el orden exacto entre la cancelación, la reexpedición y el nominativo; qué UUID se relaciona en cada uno; y el tipo de relación. **Cerrado por DEC-360 (3):** orden de ocho pasos y reexpedida sin relacionados («Enmienda DEC-360» §3).
- **El egreso a la global (S4, caso III) no sustituye a la cancelación 04 como procedimiento general.** Es una alternativa documentada solo en los casos que fiscalmente correspondan, con autorización de Ortega y del contador registrada en la regularización. Su caso conocido es el plazo vencido del 04 (§5). **Sustituido por DEC-360 (3):** el egreso ya no es alternativa a la cancelación 04; con el plazo vencido se bloquea toda la regularización (`fis.regularizacion.plazo_vencido`).

### 3. La solicitud no mueve nada (decisión de Ortega)
- Capturar la solicitud prepara una **propuesta** y no ejecuta ninguna cancelación.
- La propuesta reúne la venta por folio, sus CFDI globales, todos sus abonos, lo ya facturado y lo pendiente, los plazos (§5) y los pasos.
- La cancelación necesita revisión y autorización del responsable fiscal.
- Solicitar una nominativa **no** mueve inventario ni Finanzas.

### 4. Abonos en varias globales (decisión de Ortega y ajuste (c))
- Se consultan **todos** los abonos de la venta. Se identifica cada importe ya incorporado y **cada** global afectada, de todos los periodos y no solo del último.
- Un importe solo se excluye **una vez**.
- El nominativo y sus complementos deben cuadrar **al centavo** con lo cobrado y con el saldo pendiente.
- El tratamiento de los pagos anteriores (nominativo más complementos de pago, SPEC-FIS-003) requiere especificación fiscal aprobada por el contador y validada con el PAC. Mientras no exista, la regularización de una venta con filas `cobro` activas responde 422 **`fis.regularizacion.pendiente_del_contador`** (SPEC-FIS-004 §5.4, CP-FIS-423). La propuesta se puede **consultar**, pero no autorizar.

### 5. Plazos (ajuste (b))
- Antes de proponer, el sistema calcula y muestra los plazos del SAT que apliquen a cada global: el de la cancelación con motivo 04 y el de la reexpedición.
- **No se fijan plazos propios.** Los valores son **pendiente del contador** (pregunta 39). Se configuran como parámetros de empresa cuando él los dé; sin valor, la propuesta muestra «plazo sin configurar» y no se autoriza. **Sustituido por DEC-360 (3):** la fecha límite se calcula; no hay parámetro de plazo.
- Si el plazo del 04 venció, la propuesta pasa a la **ruta de egreso**, **con autorización de Ortega y del contador** (pregunta 22 del cuestionario). Las dos se registran (quién, cuándo y su referencia) antes de autorizar. **Sustituido por DEC-360 (3):** el egreso ya no es alternativa a la cancelación 04; con el plazo vencido se bloquea toda la regularización (`fis.regularizacion.plazo_vencido`).

### 6. Agrupación y riesgo alto (ajuste (a))
- Las regularizaciones abiertas del **mismo periodo** (misma global) se agrupan en **una sola** cancelación y reexpedición.
- Una global reexpedida no se vuelve a cancelar por otra regularización mientras haya abiertas de ese periodo. Una solicitud nueva se suma al grupo mientras el grupo no esté autorizado. Después de autorizarlo, la solicitud espera al cierre del grupo.
- Autoriza solo quien tiene **`fis.regularizacion.autorizar`** (**aprobado por Ortega, DEC-356 punto 3**; convención `fis.<objeto>.<acción>` de `permisos.md` §3.3, sin límite, misma columna que `fis.global.emitir`). Preparar y consultar requieren `fis.regularizacion.preparar` (aprobado; columnas de `fis.factura.emitir`). **Quien preparó no autoriza** (BR-CORE-004): 422 `fis.regularizacion.autoriza_quien_prepara` (*propuesta del coordinador*, CP-FIS-479).
- La autorización queda en bitácora de FIS y de CORE (BR-CORE-003, BR-CORE-004). El usuario se toma de la sesión, nunca del cuerpo (BR-CORE-001).
- La regularización **se cierra solo** con la confirmación del SAT o del PAC de la cancelación, de la reexpedición y del nominativo. Una cancelación sin acuse no cuenta.
- Si un paso falla a la mitad, el estado es **«regularización incompleta»**: alerta en `GET /preparacion` y en la lista, y nunca se cierra así.
- **Salidas de `incompleta`** (*propuesta del coordinador*; el orden de los pasos sigue pendiente del contador, pregunta 39):
  - **Reintentar el paso.** Registrar el paso reintentado y confirmado (`POST /{id}/pasos`, idempotente por paso) vuelve la regularización a `en_curso`. Repetirlo no duplica el paso, el comprobante ni el evento.
  - **Descartar después de autorizar.** Se hace con `POST /{id}/descartar`, con autorización de Ortega y del contador registradas y bitácora de FIS y de CORE. **Precisado por DEC-360 (resolución a):** basta la **autorización de Ortega registrada** (quién, cuándo, referencia), dada por un usuario distinto de quien preparó; sin ella, 422 `fis.regularizacion.descarte_sin_autorizacion`.
    - Libera las ventas retenidas **solo** si hay un comprobante vivo que las ampare: la global reexpedida, el nominativo o la global original si su cancelación no llegó a confirmarse.
    - Si alguna venta quedaría sin documento, responde 422 `fis.regularizacion.descarte_sin_amparo` (propuesto) y no cambia nada.
  - **Nunca** se libera una venta sin documento ni se emite un comprobante duplicado.

**Invariante por importe** (**aprobado por Ortega, DEC-356 punto 3**). En los registros del sistema, cada importe de la venta está en uno solo de tres estados:
- **amparado por la global original**, hasta la confirmación de su cancelación;
- **en regularización**, entre esa confirmación y la confirmación del nominativo. Es visible, nunca es final e impide cerrar;
- **amparado por el nominativo**.

Así ninguna venta queda con dos documentos. El estado «en regularización» se ve y lleva alerta, de modo que ninguna queda sin documento en silencio.

**La invariante alcanza a todas las ventas de la global afectada** (*propuesta del coordinador*, revisión del PR 1260). No basta con la venta regularizada: las demás ventas del periodo también pierden su comprobante al cancelarse la global.
- **Hoy:**
  - el acuse de la cancelación de una global pone `activo = 0` en todos sus documentos (`ProcesadorDeCola.Cancelacion.cs:253`), que quedan libres para otro comprobante;
  - la llave `uq_fis_comprobante_documento_ampara_activo` (`database/migrations/fis/0002_comprobantes_cola_bitacora.sql:174`) impide registrar la reexpedida mientras la original las ampara.
- **Mecanismo propuesto, la retención:**
  - En la **misma transacción** que registra la cancelación confirmada de una global con regularización, cada documento de esa global pasa de `papel = 'ampara'` a `papel = 'retenida'`, con `activo = 1`. Así deja libre `ampara_activo` para la reexpedida, pero la venta sigue ocupada.
  - Una columna generada `retenida_activa` con llave única impide retener dos veces la misma venta.
  - **Alcance:** mientras una venta esté retenida, `QuienAmparaAsync` y `AmparadosAsync` la tratan como amparada:
    - no entra a otra global ni a la propuesta del periodo siguiente;
    - `POST /comprobantes` y el consolidado responden 409 `fis.regularizacion.venta_retenida` (propuesto);
    - `IRestriccionesDeDocumento.PuedeCancelarAsync` impide cancelarla en VEN.
  - Al registrar la reexpedida, en una transacción, cada venta retenida que siga en ella pasa a `ampara` de la reexpedida y su fila `retenida` a `activo = 0`, una vez cada una.
  - La venta regularizada sigue retenida hasta registrar el nominativo, que la ampara.
  - Si la reexpedición falla, las ventas siguen retenidas y la regularización queda `incompleta`. Nunca se liberan solas: salen por el paso reintentado o por el descarte autorizado (§6, «Salidas de `incompleta`»).
  - **Migración:** el CHECK `ck_fis_comprobante_documento_papel` (`0002_comprobantes_cola_bitacora.sql:186`) solo admite `ampara`, `sustituye` y `corrige`. La migración nueva lo **amplía** con `retenida`. No es puramente aditiva: modifica una restricción existente.
  - Una global con regularización autorizada no se cancela por «Cancelar» con 02: 409 `fis.regularizacion.global_en_regularizacion` (propuesto).
- **Pendiente del contador** (pregunta 39): el orden exacto de los pasos. Si el SAT pidiera reexpedir antes del acuse, la retención se toma en ese momento, con la misma regla. **Cerrado por DEC-360 (3):** se reexpide después de la confirmación (estado `cancelada_pendiente_de_reexpedir`).

### 7. Primera versión: propuesta y registro manual (ajuste (d))
- El sistema prepara la propuesta. El responsable ejecuta la cancelación, la reexpedición y el nominativo con el proveedor o en el portal, y **registra** el resultado de cada paso: UUID, fecha, estado confirmado y XML o acuse.
- *Propuesta del coordinador:* el XML registrado se lee con `LectorDeComprobante`. Se rechaza si no coincide con la propuesta (UUID, receptor, total, conceptos excluidos y relaciones). Registrar dos veces el mismo paso devuelve lo ya registrado, sin duplicar (regla dura 11).
- La integración que cancela y reexpide sola va en **otra ficha**, cuando el PAC lo permita. Hoy el PAC es solo demo (DEC-295) y no hay timbrado productivo.

### 8. Devoluciones (decisión de Ortega)
Son distintas de la solicitud de factura: no cancelan ni reexpiden la global.

| Caso | Qué se hace |
|---|---|
| A. Antes de la global | Se ajusta la operación antes de generar la global (pendiente del contador, pregunta 40; hoy F6 incluye el importe completo y emite un egreso). **Precisado por DEC-357:** la global lleva el importe neto y no hay egreso (pregunta 40A); «Enmienda DEC-357» |
| B. Parcial después de la global | Se conserva la venta; se registra la devolución parcial en VEN; egreso por el importe, relacionado con la global; trazabilidad con la venta y sus conceptos (punto 13, como hoy) |
| C. Total después de la global | Se conservan la venta y su historial; devolución total en VEN; egreso relacionado con la global; movimientos de inventario (BR-INV-001) y de Finanzas |

- No se cancela una venta comercial para simular una devolución. La devolución tiene su registro y su autorización propios (VEN).
- Las devoluciones sí generan sus movimientos comerciales, financieros y de inventario.

### 9. Modelo y contratos propuestos (propuesta del coordinador; aditivos, solo FIS)
**Tablas:**
- `fis_regularizacion`: venta, periodo, grupo, estado (`preparada`, `autorizada`, `en_curso`, `incompleta`, `cerrada`, `descartada`), ruta (`cancelacion04`, `egreso`), autorizada por y en, autorizaciones de Ortega y del contador para la ruta `egreso`, `regularizacion_id` del cliente (idempotencia).
- `fis_regularizacion_importe`: una fila por importe excluido (documento o aplicación, global de origen, importe). Llave única **activa** por (importe, global), que impide excluir dos veces.
- `fis_regularizacion_paso`: paso, comprobante o UUID, estado confirmado, acuse, registrado por y en.
- `fis_comprobante_documento`: valor nuevo `papel = 'retenida'` y columna generada `retenida_activa`, con llave única (§6).

**Rutas** (base `/api/v1/fis/regularizaciones`): `POST` (preparar, con `regularizacionId`), `GET` y `GET /{id}`, `POST /{id}/autorizar`, `POST /{id}/pasos`, `POST /{id}/cerrar` y `POST /{id}/descartar`. Antes de autorizar, el descarte es libre con `fis.regularizacion.preparar`; después, desde `incompleta`, requiere las autorizaciones de Ortega y del contador (§6). **Precisado por DEC-360 (a):** solo la de Ortega registrada, de un usuario distinto de quien preparó.

**Errores y avisos propuestos:**
- 422 `fis.regularizacion.pendiente_del_contador` (ya en SPEC-FIS-004). **Sustituido por DEC-360 (6):** retirado.
- 409 `fis.regularizacion.periodo_en_curso`: el grupo del periodo ya está autorizado. **Sustituido por DEC-360 (2):** la solicitud entra a un grupo nuevo del periodo; no se rechaza.
- 422 `fis.regularizacion.plazo_sin_configurar`. **Sustituido por DEC-360 (3):** retirado; la fecha límite se calcula.
- 422 `fis.regularizacion.egreso_sin_autorizacion`: faltan la autorización de Ortega o la del contador. **Retirado por DEC-360** (no hay ruta `egreso`).
- 422 `fis.regularizacion.descarte_sin_autorizacion` (**DEC-360 (a)**): «Para descartar esta regularización falta la autorización de Ortega registrada por un usuario distinto de quien la preparó.»
- 409 `fis.regularizacion.venta_retenida`: la venta pertenece a una global cancelada en regularización (§6).
- 409 `fis.regularizacion.global_en_regularizacion`: cancelar con 02 una global con regularización autorizada.
- 422 `fis.regularizacion.descarte_sin_amparo`: el descarte dejaría una venta sin comprobante vivo.
- 422 `fis.regularizacion.sin_confirmacion`: cerrar sin acuse.
- 422 `fis.regularizacion.no_cuadra`.
- 422 `fis.regularizacion.paso_no_coincide`.
- Aviso `fis.regularizacion.incompleta`.

**Eventos:** `fis.regularizacion.preparada`, `.autorizada`, `.paso_registrado`, `.incompleta` y `.cerrada`, cada uno en la misma transacción que su cambio (regla dura 11).

Faltan en `catalogo-api.md`, `catalogo-tablas.md` y `permisos.md` hasta aprobarse.

### 10. Documentos afectados, dependencias y pruebas

**Documentos afectados:**
- esta especificación (§6.1 puntos 1, 9 y 13, F6 y F7);
- SPEC-FIS-004 (§2, §5.4 y §12);
- `reglas-negocio.md` (nota, sin cambiar BR);
- `permisos.md` §3.3 (dos permisos, al aprobar);
- `catalogo-api.md` y `catalogo-tablas.md` (al aprobar);
- `09-testing/casos-prueba.md` y `matriz-trazabilidad.md` (CP-FIS-460 a 476, al aprobar);
- `docs/cuestionario-contador.md` (17, 21, 36 y 37 a 41).

**Dependencias:**
- Archivos compartidos (no en paralelo; la enmienda de SPEC-FIS-001 §10 y la ficha IT-1359 listan los mismos): con **IT-1358** (DEC-354): `DeclaracionFiscal.cs`, `SeleccionDeGlobal.cs`, `FacturaGlobal.cs`, `AvisosDeGlobal.cs`, `SolicitarComprobante.cs`, `RevisarComprobante.cs`, `ErroresFiscales.cs`, `RutasDeFiscal.cs`, `Fiscal/LEEME.md` y `permisos.md`; con **IT-1348** (IT-1348.md, archivos reservados): `FacturaGlobal.cs`, `SolicitarComprobante.cs`, `RevisarComprobante.cs`, `SolicitarConsolidado.cs`, `ProcesadorDeCola.Cancelacion.cs` y `Fiscal/LEEME.md`; con **FIS-COB-3** (SPEC-FIS-004 §11.2): `SeleccionDeGlobal.cs`, `FacturaGlobal.cs`, `RutasDeFiscal.cs` e `IRestriccionesDeDocumento` de FIS (`RestriccionesFiscales.cs`).
- Con abonos (§4): FIS-COB-2, FIS-COB-3 y SPEC-FIS-003 aprobada.
- IT-1354 (folios), si la reexpedición toma folio nuevo.
- La integración automática con el PAC: otra ficha, después de DEC-295.

**Pruebas propuestas** (integración con el simulador y datos inventados; importes escritos a mano, L4):

| Caso | Pasa si |
|---|---|
| CP-FIS-460 | Venta en una global vigente: `POST /comprobantes` sigue con 409 `BR-FIS-002` (CP-FIS-52); `POST /regularizaciones` prepara la propuesta con la global, los plazos y los pasos, y no cambia ningún comprobante ni la cola |
| CP-FIS-461 | **Doble exclusión de importe:** dos regularizaciones (o dos peticiones simultáneas) del mismo importe y la misma global: una sola fila activa en `fis_regularizacion_importe`; la global reexpedida excluye el importe una vez y su total = original − importe, al centavo |
| CP-FIS-462 | **Cancelación sin confirmación:** con el paso de cancelación «solicitada» y sin acuse, `cerrar` responde 422 `fis.regularizacion.sin_confirmacion`; la global original sigue amparando la venta (`ampara_activo`) |
| CP-FIS-463 | **Reintento duplicado:** el mismo `regularizacionId`, la misma autorización o el mismo paso enviados dos veces (y diez a la vez): una regularización, una autorización, un paso, un evento de cada uno |
| CP-FIS-464 | **Regularización incompleta:** cancelación confirmada y reexpedición rechazada: estado `incompleta`, aviso en `GET /preparacion`, `cerrar` rechazado; el importe queda «en regularización», nunca con dos documentos ni sin estado |
| CP-FIS-465 | **Sustituido por DEC-360 (por CP-FIS-531).** **Plazo vencido:** con el plazo configurado y vencido, la propuesta sale por la ruta `egreso`; autorizar sin la autorización de Ortega o sin la del contador responde 422 `fis.regularizacion.egreso_sin_autorizacion`. Sin plazo configurado: `fis.regularizacion.plazo_sin_configurar` |
| CP-FIS-466 | **Global agrupada:** tres solicitudes del mismo periodo forman un grupo, con una cancelación y una reexpedición; con el grupo autorizado, una cuarta responde 409 `fis.regularizacion.periodo_en_curso` y la global reexpedida no se cancela otra vez |
| CP-FIS-467 | Sin `fis.regularizacion.autorizar`: 403 y nada escrito; con él, bitácora de FIS y de CORE con el usuario de la sesión, aunque el cuerpo traiga otro |
| CP-FIS-468 | Venta con filas `cobro` en dos globales de periodos distintos: la propuesta lista las dos y cada importe; `autorizar` responde 422 `fis.regularizacion.pendiente_del_contador` (§4) |
| CP-FIS-469 | Paso registrado con un XML cuyo total, receptor o relación no coincide con la propuesta: 422 `fis.regularizacion.paso_no_coincide`, sin escribir |
| CP-FIS-470 | Preparar, autorizar y registrar no crean movimientos de INV ni de FIN (conteo de filas antes y después) |
| CP-FIS-471 | Devolución parcial (B) y total (C) después de la global: egreso relacionado con la global, venta conservada, movimientos de inventario y de Finanzas; la venta no se cancela en VEN |
| CP-FIS-472 | Cancelados conservados: tras cerrar, la global original sigue legible con su XML, su acuse y sus relaciones; nada se borra |
| CP-FIS-473 | Aislamiento: otra empresa u otra sucursal reciben 404 en cada ruta |
| CP-FIS-474 | **Las demás ventas de la global quedan retenidas.** Global con cinco ventas, una regularizada. Tras registrar la cancelación confirmada y antes de la reexpedida: las otras cuatro quedan `retenida`; `POST /comprobantes` de una de ellas responde 409 `fis.regularizacion.venta_retenida`; la propuesta de global del periodo y la del siguiente no las incluyen; cancelarla en VEN se rechaza; cancelar con 02 la global da 409 `fis.regularizacion.global_en_regularizacion`. Al registrar la reexpedida, las cuatro quedan amparadas por ella, una vez cada una. Con la reexpedición rechazada siguen retenidas y la regularización queda `incompleta` |
| CP-FIS-475 | **Egreso en espera con una regularización abierta.** Se devuelve una venta de una global con regularización autorizada: `EmisionDeNotasDeCredito` no emite y el reintento responde `en_espera` (caso 12 de la enmienda de reintento). Mientras la regularización esté abierta, **incluso `incompleta`**, el egreso sigue **en espera**. Solo se emite, **una** vez, cuando exista un comprobante **vivo** que ampare la venta; cuál, pendiente del contador, pregunta 41. Nunca se relaciona con una global cancelada (caso 11 de la enmienda de reintento). La tarea corrida dos veces no lo duplica |
| CP-FIS-476 | **Salida de `incompleta`:** (a) con la reexpedición rechazada, registrar el paso reintentado y confirmado devuelve la regularización a `en_curso`; enviarlo dos veces o diez a la vez da un paso y un evento; (b) descartar desde `incompleta` sin la autorización de Ortega registrada (quién, cuándo, referencia), o con la autorización dada por quien preparó, da 422 `fis.regularizacion.descarte_sin_autorizacion` y no cambia nada *(reescrito por DEC-360 (a); antes pedía también la del contador)*; (c) con esa autorización y una venta que quedaría sin comprobante vivo, da 422 `fis.regularizacion.descarte_sin_amparo` y no cambia nada; (d) con todas amparadas, se liberan y queda bitácora. En ningún momento hay una venta sin documento ni con dos |

**Mutaciones que deben morir** (DEC-110: dinero, fiscal, concurrencia y contratos):
1. Quitar la llave única activa de `fis_regularizacion_importe` (CP-FIS-461).
2. Cerrar o liberar el importe al **solicitar** la cancelación y no al acuse (CP-FIS-462).
3. Omitir la idempotencia del paso o de la autorización (CP-FIS-463).
4. Cerrar con un paso rechazado o marcar `cerrada` en lugar de `incompleta` (CP-FIS-464).
5. Ignorar el plazo vencido, o usar un plazo escrito en código (CP-FIS-465).
6. Permitir una segunda cancelación de la global reexpedida con un grupo abierto (CP-FIS-466).
7. Tomar el usuario del cuerpo, o no exigir el permiso (CP-FIS-467).
8. Regularizar solo la última global de una venta con cobros (CP-FIS-468).
9. Aceptar un paso sin compararlo con la propuesta (CP-FIS-469).
10. Mover inventario o Finanzas al solicitar (CP-FIS-470).
11. Cancelar la venta en VEN para simular una devolución (CP-FIS-471).
12. Liberar las demás ventas de la global (`activo = 0` sin retención) al confirmar la cancelación (CP-FIS-474).
13. Ampararlas con otro comprobante o en otra global mientras están retenidas: la prueba debe fallar (CP-FIS-474).
14. Emitir el egreso de una devolución mientras la regularización de su global está abierta (CP-FIS-475).
15. Encolar la cancelación de la global, o tocar la cola o un comprobante, al **preparar** la propuesta (CP-FIS-460).
16. Dejar `incompleta` sin salida, o descartar liberando una venta sin comprobante vivo, o sin la autorización de Ortega registrada, o con la de quien preparó (CP-FIS-476; reescrita por DEC-360 (a)).
17. Emitir el egreso mientras la regularización está `incompleta`, o relacionarlo con la global cancelada (CP-FIS-475).

## Enmienda DEC-356: permisos de la regularización y descuento en la nominativa facturada (precisa «Enmienda DEC-355» §6 y §6.1 punto 9) (2026-12-30)

**Borrador: requiere validación del contador antes del timbrado productivo.** Decisión de Ortega (DEC-356 puntos 3 y 6). No cambia ninguna BR ni el comportamiento actual mientras no se programe.

**Permisos y estado (DEC-356 punto 3).**
- `fis.regularizacion.preparar` y `fis.regularizacion.autorizar` quedan **aprobados** y separados, con bitácora de FIS y de CORE.
- **Quien preparó una regularización no la autoriza** (BR-CORE-004). 422 `fis.regularizacion.autoriza_quien_prepara`, sin escribir nada (**aprobada por Ortega el 2026-12-30**; salvo que el dueño lo permita expresamente).
- El estado «en regularización» por importe queda **aprobado**. Las ventas «retenidas» de la global afectada ya están en la pregunta 39, aprobada por Ortega tal como está; lo pendiente del contador es el **orden de los pasos**.
- Las dos filas de `permisos.md` §3.3 se agregan con la ficha IT-1359, como ya decía su alcance.

**Descuento por liquidación en la nominativa facturada completa (DEC-356 punto 6).**
- Primera versión: **no se admite**. Antes de cobrar, la revisión del abono (C7 operación 1, `admiteDescuento = false`) muestra «Esta venta ya está facturada completa; no admite descuento por liquidación.» Al registrar, 422 `fin.abono.descuento_sobre_facturado` (propuesto en DEC-349 (7); hoy no existe en el código).
- El egreso por ese descuento es de una **segunda versión**, con validación del contador (DEC-358 lo prevé como mecanismo).
- Público en general a crédito: el descuento se aplica solo a lo pendiente de facturación (DEC-353 punto 8). Ficha IT-1348, «no programar».

| Caso | Pasa si |
|---|---|
| CP-FIS-479 | Usuario A con los dos permisos prepara una regularización; el mismo A la autoriza: 422 `fis.regularizacion.autoriza_quien_prepara` sin escribir; B, con `fis.regularizacion.autorizar`, la autoriza y queda bitácora de FIS y de CORE con B, tomado de la sesión |
| CP-FIS-481 | Venta nominativa a crédito con su `I` timbrada por el total: la revisión del abono devuelve `admiteDescuento = false` con el texto del aviso; registrar el abono con descuento responde 422 `fin.abono.descuento_sobre_facturado`; sin descuento, el abono se registra y no se emite egreso |

**Mutaciones que deben morir:** (1) dejar autorizar a quien preparó (CP-FIS-479); (2) admitir el descuento en la nominativa facturada completa, o emitir un egreso por él en la primera versión (CP-FIS-481).

## Enmienda DEC-357: devoluciones de ventas de público en general y la factura global (sustituye F6 para la global; precisa §6.1 puntos 9 y 13 y «Enmienda DEC-355» §8) (2026-12-30)

**Borrador: requiere validación del contador antes del timbrado productivo.** Criterio de Ortega con las cinco precisiones del coordinador aprobadas (DEC-357). Fundamento que cita la decisión: art. 29 del CFF y Apéndice 2 de la Guía de llenado del CFDI global; aquí no se copia ni se parafrasea. Ficha IT-1364, «No lanzar». Validaciones del contador: preguntas 40A y 40B. **No cambia BR-FIS-003** ni la factura nominativa.

### 1. Qué decide
- La devolución es una **operación comercial independiente**: no es solicitud de factura y no cancela ni reexpide la venta ni la global.
- **Antes de la global (A):** la global incorpora solo el importe después de la devolución; no hay egreso por lo que nunca entró a un CFDI.
- **Después de la global vigente (B, C):** egreso por los conceptos e importes devueltos que estaban incluidos, relacionado con la global y con desglose de impuestos. Ejemplo parcial: venta de 1,160.00 incluida completa, devolución de 232.00 → egreso de 232.00 (base 200.00, IVA 16 % 32.00). Total: egreso por lo incluido; la venta y su historial se conservan.
- **Venta a crédito incorporada por cobros (SPEC-FIS-004):** se distinguen original, cobrado, incorporado, pendiente de cobro y devuelto. El egreso no excede lo incorporado que corresponda a la devolución. Lo nunca incorporado se ajusta en cuentas por cobrar, sin egreso. Si toca varias globales, se relaciona con cada una sin duplicar.
- **Precisiones aprobadas:** (b) solo público en general; (c) reparto entre varias globales proporcional al importe incorporado a cada una, con truncado y mayor residuo (**propuesta, pendiente del contador**); (d) devolución mayor que lo incorporado: egreso hasta lo incorporado, el resto a cuentas por cobrar o saldo a favor; (e) con la global en regularización, el egreso espera y nunca se relaciona con una global cancelada (CP-FIS-475).

### 2. Análisis del código actual (leído en `docs/dec-355-regularizacion-fiscal`, mismo código que `main`)
Rutas relativas a `refaccionarias-platform/src/backend/Modulos/`.

| Tema | Hoy | Qué cambia con DEC-357 |
|---|---|---|
| Global con devolución parcial previa | La global toma el total del documento: `Fiscal/Fiscal.Aplicacion/Globales/FacturaGlobal.cs:89` (lista), `:432` (suma `Documento.Total`), `:547` y `:590` (`fis_comprobante_documento.total`) | Toma el **neto** (total − devuelto antes de armar), por línea y cantidad |
| Devolución total previa | Excluida: `FacturaGlobal.cs:87`, `SeleccionDeGlobal.cs:124-126` (`fis.documento.devuelto_por_completo`, `ErroresFiscales.cs:89`) | Sin cambio |
| Egreso de una devolución previa | La tarea toma devoluciones de documentos amparados por ingreso **o global** timbrados (`NotasDeCredito/EmisionDeNotasDeCredito.cs:244-247`) y emite aunque la devolución sea anterior a la factura («una factura emitida después arrastra la devolución», `:298`) | Para la global, la devolución ya restada **no** genera egreso: se marca como absorbida al armar |
| Líneas del egreso a la global | `EmisionDeNotasDeCredito.cs:364-375` y `:584-588` (`LineasDeGlobalAsync`, S4 caso I); relación con el UUID de la global `:411` y `fis_comprobante_relacion` `:479-481`; tipo de relación y uso por parámetro `:211-212` | Sin cambio para B y C de contado |
| Tope del egreso | Egresos vivos + este ≤ `TotalDocumento` amparado (`:315-322`) | En ventas por cobros, tope = lo incorporado atribuible a la devolución, por global |
| Un egreso por devolución | Llave `devolucion_activa` (`database/migrations/fis/0002_comprobantes_cola_bitacora.sql:166` y `:175`) | Con varias globales, la llave pasa a (devolución, global): migración que modifica una restricción existente |
| Global con egresos vivos | No se cancela: `Comprobantes/CancelarComprobante.cs:129-131` y `:205-210`; cola `Cola/ProcesadorDeCola.Cancelacion.cs:212` | Sin cambio: una devolución nunca cancela la global |
| Inventario por condición | VEN: `destino` `vendible`, `noVendible`, `noReingresa` (`Ventas/Ventas.Contratos/Correcciones.cs:43-49`; `Ventas/Ventas.Aplicacion/DevolverVenta.cs:175-225`) | **Se reutiliza**; categorías finas dentro de `noVendible`, ficha aparte si Ortega la pide |
| Dinero de la devolución | `ResolucionDeDevolucion` reembolso o saldo a favor (`Correcciones.cs:51-56`); abonos solo a saldo a favor (`DevolverVenta.cs:119-121`); reduce el saldo por cobrar (`:232-235`); abonos a saldo a favor (`:252`); `ven_devolucion` con `importe_saldo_pendiente`, `importe_credito` e `importe_caja` (`:287`) | Sin cambio en VEN ni FIN; FIS lee los importes por C1 y el evento `ven.devolucion.registrada` (SPEC-VEN-003 §5.1) |
| Cancelar la venta para simular | `Comprobantes/RestriccionesFiscales.cs:14-24` lo impide con un documento fiscal activo | Sin cambio |

### 3. Cambios propuestos (propuesta del coordinador; solo FIS)
1. **Global neta (A).** `SeleccionDeGlobal` y `FacturaGlobal` arman cada venta con cantidades y totales netos de las devoluciones registradas **antes** de la emisión. En la misma transacción de la emisión se registra cada devolución restada en `fis_devolucion_absorbida` (devolución, global, importe; llave única activa por devolución; tabla **aprobada por Ortega el 2026-12-30**). `fis_comprobante_documento.total` guarda el neto.
2. **Egreso sin duplicar.** `EmisionDeNotasDeCredito` excluye las devoluciones con fila activa en `fis_devolucion_absorbida`. Si esa global se cancela (por regularización), las filas pasan a `activo = 0` en la misma transacción y la reexpedida vuelve a absorberlas.
3. **Venta por cobros (5, c y d).** Por devolución: importe devuelto con impuesto `R`; lo pendiente de incorporar `P` absorbe primero (sin egreso: la reducción viaja por C1 al calcular lo pendiente); el excedente `E = R − P`, tope Σ incorporado, se reparte entre las globales con aplicaciones `incorporado` de esa venta en proporción a lo incorporado a cada una (truncado a centavos y mayor residuo; desempate por identificador de global ascendente). Un egreso por global, cada uno relacionado con la suya. Lo que exceda lo incorporado se queda en FIN (cuentas por cobrar o saldo a favor, ya hecho por VEN).
4. **Regularización abierta (e).** Si la global de origen tiene una regularización abierta, el egreso espera (CP-FIS-475; DEC-358 define a qué comprobante va después).
5. **Errores propuestos:** motivo `fis.devolucion.sin_importe_incorporado` (devolución sin nada incorporado: no hay egreso, solo bitácora) y motivo `fis.devolucion.excede_incorporado` (aviso con el importe que se queda en FIN).

### 4. Documentos afectados y dependencias
- Esta especificación (F6, §6.1 puntos 9 y 13, «Enmienda DEC-355» §8); SPEC-FIS-004 (cabecera y §12 pregunta 9); SPEC-VEN-003 (nota, sin cambio); `docs/cuestionario-contador.md` (21, 40A y 40B); `catalogo-tablas.md` y `casos-prueba.md` al aprobarse.
- **Coordinación (no en paralelo):** IT-1358 (`SeleccionDeGlobal.cs`, `FacturaGlobal.cs`), IT-1359 (`EmisionDeNotasDeCredito.cs`, `FacturaGlobal.cs`, migración), IT-1348 (`FacturaGlobal.cs`) y FIS-COB-3 (`SeleccionDeGlobal.cs`, `FacturaGlobal.cs`). La parte por cobros (punto 3 de §3) necesita FIS-COB-2 y FIS-COB-3 fusionadas.

### 5. Pruebas propuestas (integración con el simulador; importes escritos a mano, L4)

| Caso | Pasa si |
|---|---|
| CP-FIS-493 | **A, parcial antes de la global.** Venta de contado de 1,160.00; devolución de 232.00 antes de emitir la global: la global ampara 928.00 (base 800.00, IVA 128.00); la tarea de egresos corre dos veces y no emite ninguno |
| CP-FIS-494 | **A, total antes:** la venta queda fuera con `fis.documento.devuelto_por_completo`; ningún egreso |
| CP-FIS-495 | **B, parcial después.** Misma venta incluida completa; devolución de 232.00 después: egreso de 232.00 relacionado con el UUID de la global, conceptos de la línea devuelta y desglose base 200.00 / IVA 32.00; la global sigue `timbrado` y la venta `confirmado` |
| CP-FIS-496 | **C, total después:** egreso por 1,160.00; la venta y su historial siguen legibles; no se cancela nada |
| CP-FIS-497 | **Egreso sobre importe no facturado.** Venta a crédito de público en general de 1,160.00 con un cobro de 400.00 incorporado y 760.00 pendiente; devolución de 232.00: ningún egreso (la absorbe lo pendiente); con devolución de 1,000.00: egreso por 240.00 como máximo (1,000.00 − 760.00), y nunca por más que los 400.00 incorporados |
| CP-FIS-498 | **Varias globales.** Cobros de 300.00 (enero) y 100.00 (febrero) incorporados, nada pendiente; devolución de 200.00: egresos de 150.00 y 50.00, cada uno relacionado con su global. Residuo: cobros de 100.00 y 200.00 y devolución de 100.00 → 33.33 y 66.67 (el centavo sobrante va a la de mayor residuo, 0.006 contra 0.003) |
| CP-FIS-499 | **Doble egreso por la misma devolución.** La tarea y el reintento a la vez, diez veces: un egreso por (devolución, global); la suma de egresos vivos = lo calculado |
| CP-FIS-500 | **Cancelar la global por devolver:** registrar una devolución nunca encola una cancelación ni cambia el estado de la global; `POST /comprobantes/{global}/cancelar` sigue rechazado con egresos vivos (`fis.comprobante.con_relacionados`) |
| CP-FIS-501 | **Reembolso ≠ egreso.** Devolución con reembolso en caja: un movimiento de dinero en POS y un egreso en FIS; reintentar el egreso no crea otro reembolso; con saldo a favor, ningún movimiento de caja y el egreso igual |
| CP-FIS-502 | **No apto como disponible:** devolución con `noVendible` y con `noReingresa`: la existencia vendible no sube; el almacén no vendible sube solo con `noVendible` |
| CP-FIS-503 | **Devolución mayor que lo incorporado** (precisión d): el egreso llega a lo incorporado; el resto queda en el saldo del cliente (FIN) y nada lo factura |
| CP-FIS-504 | **Global en regularización** (precisión e): el egreso espera y nunca se relaciona con la global cancelada (igual que CP-FIS-475) |
| CP-FIS-505 | **Nominativa sin cambio** (precisión b): devolución de una venta con factura `I` previa y otra antes de timbrarla: egresos como hoy (CP-FIS de §6.1 punto 13 sin cambiar lo que esperan) |

**Mutaciones que deben morir** (DEC-110: dinero, fiscal, concurrencia, inventario):
1. Emitir egreso por una devolución ya restada en la global, o por lo pendiente nunca incorporado (CP-FIS-493, 497).
2. Armar la global con el total bruto teniendo devoluciones previas (CP-FIS-493).
3. Quitar la llave única activa de `fis_devolucion_absorbida` o la de (devolución, global) del egreso (CP-FIS-499).
4. Encolar la cancelación de la global, o cambiar su estado, al registrar una devolución (CP-FIS-500).
5. Crear o repetir un movimiento de caja al emitir o reintentar el egreso (CP-FIS-501).
6. Entrar `noVendible` o `noReingresa` a la existencia vendible (CP-FIS-502).
7. Repartir entre globales sin truncado y mayor residuo, o todo a la primera (CP-FIS-498).
8. Tope del egreso por el total del documento en vez de lo incorporado (CP-FIS-497, 503).
9. Relacionar el egreso con una global cancelada o emitir con la regularización abierta (CP-FIS-504).
10. Cambiar el camino de la nominativa (CP-FIS-505).

## Enmienda DEC-358: relaciones fiscales y efectos de los CFDI de egreso (pregunta 41; precisa «Enmienda DEC-355», «Enmienda DEC-357» y §6.1 punto 13) (2026-12-30)

**Borrador: requiere validación del contador antes del timbrado productivo.** La pregunta 41 es una **propuesta cerrada por Ortega; el contador la confirma** (DEC-358, con los siete ajustes aprobados). Sin timbrado productivo hasta esa confirmación y la validación de XML, catálogos, estados y cancelaciones contra el SAT y el PAC. **Nada de esta sección está implementado** salvo lo que la matriz (§1) marca «Hoy cumple». Ficha: extensión DEC-358 de IT-1364, «No lanzar». No se copia ni se parafrasea texto legal.

### 1. Matriz de cumplimiento contra el código actual (solo lectura)
Leído en `docs/dec-355-regularizacion-fiscal` (mismo código que `main`, 2026-12-30). Rutas relativas a `refaccionarias-platform/src/backend/Modulos/Fiscal/` salvo que se indique. «Hoy cumple» = ya lo hace el código; «Falta» = documentado, no construido.

| Requisito (sección de DEC-358) | Estado | Evidencia |
|---|---|---|
| §1 No se modifica un comprobante timbrado; cancelados conservados | Hoy cumple | La cancelación solo cambia estado y `activo` (`Fiscal.Aplicacion/Cola/ProcesadorDeCola.Cancelacion.cs:243-253`); no hay borrado de `fis_*` (convención de §6.1 punto 5) |
| §1 Relación comercial separada de la fiscal | Hoy cumple | Venta en `ven_documento` (VEN); relación fiscal en `fis_comprobante_documento` y `fis_comprobante_relacion` (`database/migrations/fis/0002_comprobantes_cola_bitacora.sql:153-202`) |
| §2 Cancelación 04 y reexpedición | Falta | El 04 no se admite (`Fiscal.Aplicacion/Comprobantes/CancelarComprobante.cs:23-24` solo 02 y 03); diseño en «Enmienda DEC-355», IT-1359 |
| §2 Relación CFDI 04 en la reexpedida | Falta; **por validar** (Anexo 20 y PAC) | Hoy la relación 04 solo la usa la sustitución (`Fiscal.Aplicacion/Comprobantes/SolicitarComprobante.cs:106`, `RelacionDeSustitucion`); el motivo 04 de cancelación se rechaza (`CancelarComprobante.cs:64`) |
| §3 Todas las globales de los cobros | Falta | Depende de FIS-COB-2/3 (SPEC-FIS-004) y de IT-1359 (CP-FIS-468) |
| §3 pasos 6 a 8 (`PPD` y complementos por cobros previos) | Falta; **pendiente del contador y del PAC** | Bloqueado por `fis.regularizacion.pendiente_del_contador` (SPEC-FIS-004 §5.4) |
| §4 Egreso por descuento posterior | Falta (segunda versión) | Hoy solo hay egresos por devolución (`Fiscal.Aplicacion/NotasDeCredito/EmisionDeNotasDeCredito.cs:283-284`); DEC-356 (6) |
| §5 Egreso por devolución con conceptos e impuestos | Hoy cumple (contado) | `EmisionDeNotasDeCredito.cs:364-375`, `:584-588`; relación con el UUID `:411`, `:479-481` |
| §5 y ajuste 7: tipo de relación 01 o 03 | Parcial; **por validar** (Apéndice 2 y PAC) | Es un parámetro (`fis.egreso_tipo_relacion`, `Fiscal.Contratos/DeclaracionFiscal.cs:55`; lectura `EmisionDeNotasDeCredito.cs:211-212`), no una regla por caso |
| §6 Nunca contra un UUID cancelado | Hoy cumple en lo básico | El egreso busca la factura **vigente** por `ampara_activo` (`EmisionDeNotasDeCredito.cs:289-292`) y espera si no está `timbrado` (`:298`); una global cancelada deja `activo = 0` (`ProcesadorDeCola.Cancelacion.cs:253`) |
| §6 casos A y B (reexpedida o nominativa) | Hoy cumple por construcción, **sin probar** | Al amparar la reexpedida o la nominativa, `ampara_activo` apunta a ella y el egreso la toma; falta la prueba y la espera con regularización abierta (CP-FIS-475, IT-1359) |
| §6 caso C (egreso previo contra la global original) | Parcial | La global con egresos vivos no se cancela (`CancelarComprobante.cs:129-131`, `:205-210`; cola `ProcesadorDeCola.Cancelacion.cs:212`); falta listarlos en la propuesta y agruparlos como pasos (ajuste 5) |
| §7 El sistema determina el CFDI elegible | Hoy cumple | No hay ruta para elegir el CFDI del egreso: lo da `ampara_activo` |
| §8 Varios UUID con importe atribuible | Parcial | Una relación por par (`0002…sql:202`), sin columna de importe atribuible; el tope evita doble devolución (`EmisionDeNotasDeCredito.cs:315-322`) y la llave `devolucion_activa` (`0002…sql:166`, `:175`) un solo egreso |
| §10 Idempotencia y concurrencia | Hoy cumple en egreso | Llave `devolucion_activa`; reintento idempotente (enmienda de reintento, DEC-195) |
| §11 Egreso sin movimiento bancario | Hoy cumple | FIS no llama a POS ni a FIN al emitir (regla dura 3; el dinero lo mueve la devolución en VEN, `Ventas/Ventas.Aplicacion/DevolverVenta.cs:232-264`) |
| §11 y ajuste 6: datos para el registro contable | Parcial | FIN y VEN publican eventos y lecturas (`ven.devolucion.registrada`, SPEC-VEN-003 §5.1); **no hay libro contable ni declaraciones** (`CLAUDE.md`) |
| §12 Validación previa al timbrado | Parcial | Validador del armado y vista previa del proveedor; falta la regla de elegibilidad de §4 |

### 2. Información mínima a conservar (§9)
- **Comercial (VEN, FIN):** venta, líneas, devoluciones con condición y resolución, abonos, descuentos, saldo.
- **Fiscal (FIS):** cada CFDI con UUID, tipo, estado, fechas, XML y acuse; cada relación con tipo e **importe atribuible** (columna nueva propuesta en `fis_comprobante_relacion`, aditiva); motivo y acuse de cada cancelación.
- **Trazabilidad:** importe → venta o abono → CFDI que lo ampara → CFDI que lo corrige, sin huecos (invariante de «Enmienda DEC-355» §6).

### 3. Prohibiciones (§10)
1. Modificar un XML timbrado. 2. Eliminar un CFDI cancelado o su relación. 3. Cambiar un UUID histórico. 4. Inventar relaciones. 5. Relacionar un egreso nuevo con un UUID cancelado si hay uno vigente. 6. Elegir libremente el CFDI del egreso. 7. Duplicar un descuento o una devolución entre CFDI. 8. Emitir la nominativa sin reconstruir la cadena. 9. Marcar como implementado lo solo documentado. Control: idempotencia por paso y por egreso; orden de bloqueos `ven_documento` → FIS → FIN (DEC-349 punto 4).

### 4. Validación previa al timbrar un egreso (§12; propuesta)
Antes de armar: (i) el comprobante relacionado está `timbrado` y ampara hoy la operación; (ii) ninguna regularización abierta sobre él (CP-FIS-475); (iii) Σ egresos vivos de la operación + este ≤ lo amparado o incorporado atribuible; (iv) el tipo de relación está configurado y vigente en el catálogo; (v) la vista previa del proveedor coincide.

### 5. Tabla de decisiones (§13)

| Situación | Destino del egreso | Estado |
|---|---|---|
| Venta en global vigente, devolución | La global (DEC-357) | Hoy cumple (contado) |
| Operación que siguió en la reexpedida | La reexpedida vigente | Falta prueba (CP-FIS-507) |
| Operación retirada y facturada nominativa | La nominativa vigente | Falta prueba (CP-FIS-508) |
| Egreso previo contra la global original | Inconsistencia: se lista y se regulariza (cancelar y reemitir como pasos agrupados) | Falta; por validar con el contador |
| Global en regularización abierta | Espera | IT-1359 (CP-FIS-475) |
| Descuento posterior en nominativa | Egreso relación 01 al UUID vigente | Segunda versión (DEC-356 (6)) |

### 6. Escenarios (§15; importes inventados)

| # | Escenario | Comercial | Fiscal | Contable (datos de FIN) | Riesgo |
|---|---|---|---|---|---|
| 1 | Global de marzo cancelada y reexpedida por una nominativa | Sin cambio en ventas ni cobros | Global original cancelada (04), reexpedida sin la venta, nominativa; relaciones registradas | Sin movimiento | Venta sin documento entre pasos: retención (DEC-355) |
| 2 | Descuento posterior en la reexpedida | Descuento registrado en FIN | Egreso relación 01 a la reexpedida, repartido por concepto (segunda versión) | Descuento expuesto por FIN | Relacionar con la original cancelada |
| 3 | Descuento posterior en nominativa | Descuento en FIN | Primera versión: no se admite (aviso); segunda: egreso 01 al UUID vigente | Ninguno en primera versión | Aplicar el descuento sin egreso |
| 4 | Egreso emitido antes de cancelar la global | Devolución ya registrada | Inconsistencia: el 04 no procede hasta cancelar el egreso; se agrupa en la regularización | Sin movimiento nuevo | Cancelar la global con relacionados vivos |
| 5 | Devolución parcial sobre nominativa | Devolución en VEN, inventario y dinero | Egreso al `I` vigente (BR-FIS-003) | Devolución y reembolso o saldo a favor | Egreso = reembolso |
| 6 | Devolución sobre global | Igual | Egreso a la global (DEC-357) | Igual | Egreso por lo no incorporado |
| 7 | Venta con tres abonos en periodos distintos | Abonos en FIN | Tres globales identificadas; regularización de todas (pasos 6 a 8 pendientes) | Sin movimiento | Excluir dos veces un cobro |
| 8 | Operación con dos egresos | Dos devoluciones | Dos egresos, tope Σ ≤ amparado | Dos devoluciones | Doble devolución |
| 9 | Egreso sobre UUID cancelado | — | Rechazado: espera al vigente | — | Relación inválida |
| 10 | Cancelación de global con relacionados | — | 422 `fis.comprobante.con_relacionados` con la lista | — | Cancelar sin cancelar antes los egresos |
| 11 | Dos regularizaciones simultáneas del mismo periodo | — | Un grupo, una cancelación y una reexpedición | — | Doble cancelación |
| 12 | Error en emisión o cancelación y reintento | — | `incompleta` y reintento idempotente; nunca dos documentos | — | Duplicar un timbre |

### 7. Casos de prueba y mutaciones (propuestos; sin implementar)

| Caso | Pasa si |
|---|---|
| CP-FIS-506 | Escenario 1: tras registrar los tres pasos, la cadena venta → original (cancelada) → reexpedida → nominativa se lee completa; XML y UUID originales sin cambio |
| CP-FIS-507 | Caso A: devolución de una venta que siguió en la reexpedida: el egreso se relaciona con la reexpedida, nunca con la original |
| CP-FIS-508 | Caso B: devolución de la venta regularizada: el egreso se relaciona con la nominativa |
| CP-FIS-509 | **Sustituido por DEC-360 (actualizado por CP-FIS-535; sin `fis.regularizacion.egreso_sin_autorizacion`).** Caso C: global con un egreso vivo: la propuesta de regularización lo lista; autorizar sin las dos autorizaciones de la cancelación y reemisión del egreso responde 422 `fis.regularizacion.egreso_sin_autorizacion`; nunca se cambia su UUID ni su relación |
| CP-FIS-510 | Escenario 10: cancelar la global con egresos vivos: 422 `fis.comprobante.con_relacionados` (como hoy) |
| CP-FIS-511 | Escenario 9: forzar el armado de un egreso con la global cancelada y sin reexpedida: espera; ninguna relación con el UUID cancelado |
| CP-FIS-512 | §7: ninguna ruta acepta un `relacionadoId` elegido por el usuario para el egreso |
| CP-FIS-513 | Escenario 8: dos devoluciones de la misma venta, tarea y reintento a la vez: dos egresos, uno por devolución, Σ ≤ amparado |
| CP-FIS-514 | §8: egreso repartido entre dos globales: dos relaciones con su importe atribuible; Σ = egreso |
| CP-FIS-515 | Ajuste 4: descuento en nominativa facturada en primera versión: aviso y 422 (CP-FIS-481); ningún egreso |
| CP-FIS-516 | Ajuste 2: regularización con cobros: la propuesta muestra los pasos 6 a 8 como «pendiente del contador» y `autorizar` responde 422 `fis.regularizacion.pendiente_del_contador` |
| CP-FIS-517 | Ajuste 3: la reexpedida registrada a mano sin relación 04 se acepta mientras la relación esté «por validar»; con relación, se guarda tal cual sin inventar otra |
| CP-FIS-518 | Ajuste 6: emitir un egreso no crea filas en POS ni en FIN (conteo antes y después) |
| CP-FIS-519 | Escenario 11: dos regularizaciones simultáneas del mismo periodo: un grupo (CP-FIS-466) |
| CP-FIS-520 | Escenario 12: emisión fallida y reintento del egreso: un egreso, un timbre en el simulador |
| CP-FIS-521 | §1: ninguna prueba de esta enmienda modifica ni borra filas de `fis_comprobante`, `fis_comprobante_xml` o `fis_comprobante_relacion` de un comprobante timbrado o cancelado (conteo y huella antes y después) |

**Mutaciones que deben morir:** (1) relacionar el egreso con la global original cancelada (CP-FIS-507, 511); (2) tomar el CFDI del cuerpo de la petición (CP-FIS-512); (3) reasignar o borrar la relación de un egreso previo (CP-FIS-509, 521); (4) cancelar la global con egresos vivos (CP-FIS-510); (5) emitir un segundo egreso por la misma devolución (CP-FIS-513); (6) perder el importe atribuible de una de las relaciones (CP-FIS-514); (7) emitir egreso por descuento en la primera versión (CP-FIS-515); (8) autorizar con cobros sin el contador (CP-FIS-516); (9) inventar la relación 04 en la reexpedida (CP-FIS-517); (10) mover dinero al emitir el egreso (CP-FIS-518).

### 8. Riesgos y propuesta por etapas (§16)
- **Riesgo alto:** el caso C (egresos previos contra una global que se regulariza) y la reexpedición, porque afectan a todas las ventas del periodo.
- **Etapa 1 (documental, este cambio):** criterio, matriz y escenarios; pregunta 41 al contador.
- **Etapa 2 (IT-1359):** regularización manual con retención y espera del egreso.
- **Etapa 3 (IT-1364 con su extensión DEC-358):** egreso al comprobante vigente tras la reexpedición, egresos relacionados listados y agrupados en la propuesta, importe atribuible por relación.
- **Etapa 4 (segunda versión, con el contador):** egreso por descuento posterior (relación 01) y pasos 6 a 8 de los cobros.
- **Etapa 5:** timbrado productivo, solo tras la confirmación del contador y la validación contra el SAT y el PAC (DEC-295, DEC-311).

## Enmienda DEC-359: respuestas del coordinador al cuestionario del contador (2026-12-30)

Borrador. Autorizadas por Ortega; revisables por el contador antes del timbrado productivo. **Cerrado por DEC-360 (d):** se comprueban en la certificación con sus casos CP-FIS; no quedan tareas del contador. No habilita el timbrado productivo (DEC-295, DEC-311, DEC-358). Detalle: `docs/cuestionario-respuestas-del-coordinador.md`.

### 1. Dudas de §13 que quedan respondidas
| Duda | Respuesta | Clase |
|---|---|---|
| F4 | Primero se cobra (pregunta 10) | A |
| F5 | `mensual`, propuesta y confirmada por una persona; venta sin amparar de un periodo cerrado, listada (pregunta 15) | B |
| F11 | Categoría y excepciones; sin clave genérica (pregunta 7) | B |
| F13 | Factura nominativa: relación `01`, uso `G02`, forma `factura`; egreso de `PPD` con saldo en espera (pregunta 20). Egreso a una global: sigue en la pregunta 41 | B |
| F14 | Primero las notas, luego la sustitución; matriz de `permisos.md` (pregunta 23) | A |
| F15 | Solo al cliente salvo público en general; extranjeros fuera de E1 (pregunta 5) | A |
| F16 | Uno por empresa, cargado por el dueño (preguntas 27 y 35) | A |
| F17 | Descarga e impresión en E1 (pregunta 14) | A |
| F18 | **Decidida por Ortega (DEC-245):** precio neto por concepto (pregunta 11). ~~B4 del contador sigue abierta: validación diferida~~ **Cerrada por DEC-360 (d):** precio neto por concepto | B |
| F19 | Se conserva el bloqueo; `fis.linea_cero_omitir` apagado (pregunta 12) | B |
| F20 | Sin importación (DEC-168, pregunta 8) | A |
| F8 | Tope 0.01, decidido por Ortega (DEC-245), en lugar de 0.02 (pregunta 25). ~~B5 del contador sigue abierta: validación diferida~~ **Cerrada por DEC-360 (d):** `fis.tolerancia_centavos` = 1 y `fis.ajuste_centavos_maximo` = 0.01 | B |

F6, F7, F9, F10 y F12 no cambian aquí (DEC-353 a DEC-358; F10 (a) y (b) y F12 siguen con el contador). **Cerradas por DEC-360:** F10 (a) y (b) por la respuesta 9 (D5); F12 por la respuesta 6 (D1).

### 2. Valores de instalación (no son valores por omisión del código)
`fis.global_periodicidad` = `mensual`; `fis.global_automatica` = `false`; `fis.ajuste_centavos_maximo` = `0.01` (la semilla de `database/migrations/fis/0002_comprobantes_cola_bitacora.sql:304` sigue vacía: no ajusta hasta configurarlo); `fis.tolerancia_centavos` = 1 (ya lo es); `fis.egreso_tipo_relacion` = `01`; `fis.egreso_uso_cfdi` = `G02`; `fis.egreso_forma_pago` = `factura` (`Fiscal.Contratos/DeclaracionFiscal.cs:37-61`). Los fija el responsable en la instalación con `fis.emisor.administrar`, con bitácora.

### 3. Cambios de comportamiento (para IT-1365)
1. **Parámetro nuevo** `fis.linea_cero_omitir` (empresa, `false`). Con `false`, igual que hoy (`ArmadorDeIngreso.cs:10`). Con `true`, la factura individual omite la línea de importe cero. No se enciende sin el contador.
2. **Estado «sin egreso por importe cero»** (excepción a BR-FIS-003, regla dura 9; ~~pendiente del contador~~ **cerrada por DEC-360 (d):** se aplica). Si el egreso de una devolución daría total 0.00, no se arma; se registra la devolución, se guarda el estado con motivo `fis.nota_credito.importe_cero` y aparece en la lista de pendientes fiscales. Desde la lista se puede emitir después con el mismo identificador (idempotente).
3. **PDF:** clave y descripción del catálogo vigente (`fis_catalogo_valor`) para régimen del emisor y del receptor, uso, forma y método de pago, unidad y objeto de impuesto (`Impresion/GeneradorDePdfDeComprobante.cs:128` y `:132`). Sin descripción en el catálogo, solo la clave.
4. **Egreso de una factura `PPD` con saldo:** **Sustituido por DEC-360 (4):** se emite con relación 03 y no hay motivo `credito_por_validar`. Texto anterior: `fis.nota_credito.en_espera` con motivo nuevo `credito_por_validar` (`EmisionDeNotasDeCredito.cs:27`), mientras `fis.facturar_credito` siga apagado en productivo.
5. **Alcance E1** (sin código nuevo salvo el rechazo a extranjeros y el motivo visible, en IT-1365): una operación que pida moneda distinta de `MXN`, retenciones, impuestos locales, comercio exterior o carta porte no se arma y aparece en «ventas sin comprobante». Antes de facturar servicios del taller (E2) se revisan retenciones con el contador. La factura a un receptor `XEXX010101000` responde 422 con motivo «extranjero fuera de E1» (hoy se acepta: `Fiscal.Aplicacion/Emisor.cs:13`).

### 4. Casos de aceptación
- **CP-FIS-522:** global cuyo comprobante mayor es una venta con dos abonos del periodo en `01` y `03` → «pendiente de elegir forma» con opciones `01` y `03`; elegir `04` → 422 `fis.forma_pago.seleccion_no_valida` (SPEC-FIS-004 §6.4).
- **CP-FIS-523:** devolución cuyo egreso daría 0.00 → sin comprobante, estado «sin egreso por importe cero», inventario compensado; repetir no crea dos registros.
- **CP-FIS-524:** `fis.linea_cero_omitir` = `false` y línea de importe cero → 422 `fis.documento.linea_en_cero`; la venta sigue sin factura y listada.
- **CP-FIS-525:** `fis.ajuste_centavos_maximo` = 0.01 y `e` = 0.02 → 422 `BR-CAT-006`, sin timbrar; `e` = 0.01 → se ajusta y el total es el de la venta.
- **CP-FIS-526:** el PDF de una factura con régimen, uso, forma y unidad muestra clave y descripción del catálogo cargado.

Mutaciones que deben morir (DEC-110): sumar los abonos por clave en CP-FIS-522; timbrar un egreso de 0.00 en CP-FIS-523; ajustar con `e` = 0.02 en CP-FIS-525.

## Enmienda DEC-360: respuestas del contador del 30-dic (cierra las preguntas 37, 38, 39, 41, 40A, 40B, 9, 6, 22 y 31; precisa las enmiendas DEC-355 a DEC-359 y §6.1 puntos 10, 12 y 13) (2026-12-30)

**Aprobada por Ortega** («se aprueban las decisiones», 2026-12-30) sobre las respuestas del contador del mismo día. Las diez preguntas quedan cerradas: ninguna parte de esta enmienda espera al contador. **No se programa** sin autorización expresa de Ortega (fichas IT-1359, IT-1364 e IT-1365, «No lanzar»; DEC-310). **Sin timbrado productivo:** el PAC sigue en demostración (DEC-295) y el paso a producción lo configura Ortega. Lo vigente de las enmiendas anteriores no se reescribe: donde esta enmienda decide otra cosa, se indica «sustituye» con la referencia. Importes inventados.

### 1. Global con objetos e impuestos distintos (D1; respuestas 31 y 6)
- **Concepto:** uno por (venta o aplicación de cobro, `ObjetoImp`, impuesto / tipo de factor / tasa), con importe mayor que cero. Valores fijos de `ValoresDeLaGlobal` (clave, unidad, descripción, cantidad 1). `NoIdentificacion` = **folio de la venta** en todos los conceptos de esa venta, también en los de una aplicación de cobro.
- **Centavos:** el `Subtotal` y los `Impuestos` de la venta se reparten entre sus conceptos con el mayor residuo ya construido (`Fiscal.Dominio/Armado/ArmadorDeGlobal.cs:110`, `Repartir`; empate: tasa menor). Σ conceptos de la venta = total de la venta.
- **Hoy (leído en `main`, 2026-12-30):** la global arma **un concepto por venta** con todos sus traslados (`ArmadorDeGlobal.cs:72-107`, `ConceptoDeVenta`) y `ObjetoImp` `02` si hay algún traslado (`:106`), aunque una línea no lleve impuesto; una venta sin impuestos con líneas de objetos distintos queda fuera (`Fiscal.Aplicacion/Globales/SeleccionDeGlobal.cs:178-180`; `ArmadorDeGlobal.cs:34-36`, BR-FIS-005). **Cambia:** se parte la venta en conceptos y nunca se omite.
- **`ObjetoImp`:** `01` no objeto; `02` sí objeto con desglose (incluye tasa 0 % y exento); `03` solo con fundamento; `04` cuando corresponda. **`01` nunca por omisión.**
- **Perfil predeterminado:** IVA `002`, `Tasa`, `0.160000`, `ObjetoImp` `02`, traslado desglosado. Valor de **instalación** de `cat.importacion.impuestos_por_omision` (`database/migrations/cat/0007_impuestos_en_la_importacion.sql:12`; hoy vacío) = el impuesto IVA 16 % de la empresa. **Acción masiva** «asignar el perfil predeterminado a los productos sin tratamiento», con permiso y bitácora (el permiso lo fija la ficha en `permisos.md`); solo afecta a ventas nuevas (BR-VEN-007, BR-CAT-002).
- **Tratamiento distinto:** por producto, con `fundamento` obligatorio (texto, en FIS: `fis_clave_concepto`; CAT no guarda nada fiscal mexicano, regla dura 2); sin herencia de la familia. **Categoría (resolución (b) de DEC-360):** la categoría solo aporta el perfil predeterminado (`02`, IVA 16 %); `01`, `03`, `04`, tasa 0 % o exento solo valen en el renglón del producto con `fundamento`; si vienen de la categoría se ignoran y el producto cuenta sin tratamiento. Hoy `FacturaGlobal.cs:476-499` hereda el objeto de la categoría: lo cambia IT-1365.
- **Producto sin tratamiento:** si una venta del periodo lo tiene, **esa global no se emite**: 422 `fis.global.producto_sin_tratamiento`, «No se puede emitir la factura global del periodo: {n} producto(s) no tienen tratamiento fiscal. Asígneles uno y vuelva a intentarlo.», con `productos: [ { conceptoId, clave, descripcion, ventas } ]`. Ventas, caja y facturas individuales de otras ventas siguen; los productos aparecen en pendientes fiscales (SPEC-FIS-005 §6.4).

### 2. Grupo de regularización (D2; respuestas 37 y 39)
Precisa «Enmienda DEC-355» §6 (agrupación). Tabla nueva propuesta `fis_regularizacion_grupo` (emisor, periodo, número, estado); `fis_regularizacion` agrega `grupo_id` y `padre_id`.

| Estado del grupo | Qué significa | Pasa a |
|---|---|---|
| `abierto` | Recibe solicitudes del periodo | `congelado` (al autorizar) |
| `congelado` | Autorizado; no admite solicitudes | `en_ejecucion` |
| `en_ejecucion` | Pasos 2 a 7 del orden (§3) | `concluido`, `incompleto` |
| `concluido` | Todo confirmado y relacionado. Final | — |
| `incompleto` | Un paso falló; alerta | `en_ejecucion` (paso reintentado) |

- Solicitud con el grupo `congelado` o posterior → **grupo nuevo** del mismo periodo, que se ejecuta solo con el anterior `concluido` (sustituye el 409 `fis.regularizacion.periodo_en_curso` de la enmienda DEC-355 §9: ya no se rechaza, se encola).
- **Venta con abonos en varios periodos:** regularización **padre** con una hija por periodo, cada una en el grupo de su periodo; la nominativa sale solo con **todas** las reexpedidas confirmadas.
- Desde la autorización, los abonos nuevos de esa venta no se incorporan a la global del mes: quedan `en_espera` de su complemento (§6).

### 3. Plazos y orden (D3; respuestas 39 y 22)
- **Fecha límite del 04:** último día del mes de la declaración anual (art. 29-A del CFF) del año siguiente al año de la **`Fecha` del comprobante** (la de emisión de la global, no la del periodo que ampara): persona física 30 de abril; moral 31 de marzo. Tipo de persona: longitud del RFC del emisor **guardado en el comprobante** (13 = física, 12 = moral); un cambio de régimen no lo altera. Fin del día en la zona de la sucursal. Ejemplos (persona física): global de noviembre de 2026 emitida el 1-dic-2026 → límite 30-abr-2027 23:59:59; global de diciembre de 2026 emitida el 2-ene-2027 → límite **30-abr-2028**.
- **Vencida cualquier global** del grupo o de la regularización padre: 422 `fis.regularizacion.plazo_vencido`, «El plazo para cancelar la factura global {serie}-{folio} venció el {fecha}. No se puede regularizar esta operación; la factura global sigue vigente.», con `globales: [ { id, fechaComprobante, fechaLimite } ]`. No se emite nominativa ni egreso que simule. Sustituye la ruta `egreso` y los errores `fis.regularizacion.plazo_sin_configurar` y `fis.regularizacion.egreso_sin_autorizacion` de la ruta (enmienda DEC-355 §5 y §9; CP-FIS-465).
- **Aceptación:** `fis.cancelacion.dias_aceptacion` (empresa, 3; días hábiles lunes a viernes) solo como aviso «Han pasado {n} días hábiles sin respuesta a la cancelación de {serie}-{folio}; consulte su estado con el proveedor.». El estado lo da el PAC. Se guardan fecha de solicitud, de respuesta, acuse y estado definitivo.
- Cancelaciones 01 a 03 fuera de regularización: sin cambio (avisa, no bloquea).
- **Orden de ejecución** (sustituye el «pendiente del contador» de la enmienda DEC-355 §2 y §6): 1 identificar; 2 cancelar los egresos relacionados vigentes de la global (solo esos); 3 cancelar la global con 04; 4 esperar la confirmación efectiva; 5 reexpedir la global del mismo periodo sin las operaciones; 6 nominativas; 7 complementos; 8 cerrar con todo confirmado y relacionado. Entre 4 y 5 la global queda **`cancelada_pendiente_de_reexpedir`**, con alerta de máxima prioridad «La factura global {serie}-{folio} está cancelada y falta reexpedirla. Reexpídala de inmediato.» repetida cada `fis.alerta_cola_horas`. La retención de las demás ventas (enmienda DEC-355 §6) se conserva.
- **Reexpedida sin relacionados:** no lleva relación CFDI 04 ni ninguna otra (sustituye la enmienda DEC-358, ajuste 3, y CP-FIS-517). Un paso registrado con `CfdiRelacionados` responde 422 `fis.regularizacion.paso_no_coincide`. La nominativa tampoco se relaciona con la global cancelada.

### 4. Relación del egreso por regla (D4; respuestas 41, 40A y 40B)

| Egreso | Comprobante relacionado | Tipo de relación |
|---|---|---|
| Devolución | Nominativa vigente | 03 |
| Devolución | Global vigente (original o reexpedida) | 01 |
| Descuento o bonificación | El vigente | 01 |

- `fis.egreso_tipo_relacion` (`Fiscal.Contratos/DeclaracionFiscal.cs:55`; lectura `EmisionDeNotasDeCredito.cs:211-212`) queda como antecedente sin uso; sustituye el valor de instalación `01` de la enmienda DEC-359 §2 y la fila F13 en lo que toca a la relación.
- **Caso C** (egreso emitido contra la global antes de regularizarla): pasos agrupados de la misma regularización, con la autorización `fis.regularizacion.autorizar` (sin autorización del contador): cancelar el egreso → cancelar la global → reexpedir → reemitir el egreso contra el comprobante vigente (nominativa si la operación pasó a ella; reexpedida si permanece). Precisa la enmienda DEC-358 ajuste 5 y CP-FIS-509.
- **Nominativa `PPD` con saldo:** el egreso se emite (03). El saldo anterior del siguiente complemento descuenta los egresos vigentes (SPEC-FIS-003 §6.3). «En espera» solo mientras haya un complemento `pendiente` o `porConfirmar` de esa factura. Sustituye el motivo `credito_por_validar` de la enmienda DEC-359 §3 punto 4.
- **40B:** la devolución reduce primero la cuenta por cobrar (VEN, `DevolverVenta.cs:232-235`); el excedente lleva egreso sin pasar de lo incorporado; reparto entre globales proporcional a lo documentado en cada una, mayor residuo (la propuesta de la enmienda DEC-357 §3 punto 3 queda **decidida**). Global en regularización: el egreso espera a que concluya. IVA del egreso con el tratamiento original.
- **40A:** se cierra la enmienda DEC-357 §1 (A) tal cual.

### 5. Saldo a favor y anticipos (D5; respuesta 9)
- `fis_forma_pago` origen `saldoFavor` → clave **17** del catálogo cargado (`fis_catalogo_valor`, `c_FormaPago`), fijada en la instalación con `fis.emisor.administrar`. Cuenta solo el saldo a favor exigible registrado por FIN (aplicación `saldoFavor`). Los descuentos comerciales no usan la 17. Se retira `fis.global.pendiente_del_contador` (DEC-354) para este origen; si la 17 no está configurada, se comporta como cualquier forma sin correspondencia.
- Anticipos: forma real del cobro (`pos_pago`, C8). Sin factura de anticipo en E1. Relación 07 + egreso forma `30` `PUE`: documentada, inactiva (solo con una factura de anticipo, que E1 no emite). Riesgo: el anticipo cobrado no entra a ningún comprobante hasta aplicarse.

### 6. Pagos anteriores al emitir la nominativa (respuesta 38)
- Al emitir se decide con los abonos **confirmados en ese momento**: con saldo, `PPD` / `99` por el total y un complemento por abono anterior con su fecha, importe y forma reales (`por_abono`, DEC-356); sin saldo, `PUE` con la forma de DEC-354 (2), sin complementos.
- Complemento fuera del plazo ordinario (SPEC-FIS-003 §6.5): se emite con marca `fuera_de_plazo_ordinario` y bitácora, sin bloquear.
- Se retira `fis.regularizacion.pendiente_del_contador`. **Casos sustituidos por DEC-360:** CP-FIS-423 y CP-FIS-468 (por CP-FIS-530 y 541), CP-FIS-465 (por CP-FIS-531) y CP-FIS-516 (por CP-FIS-530 y 541); CP-FIS-509 y 517 se actualizan (por CP-FIS-535 y 540).

### 7. Qué no cambia
CP-FIS-52 (sin nominativa directa); permisos separados (DEC-356 (3)); retención de las ventas de la global (enmienda DEC-355 §6); registro manual de la primera versión (§7 de esa enmienda); BR-FIS-001 a 005. **Descarte desde `incompleta` (resolución (a) de DEC-360):** solo con autorización de Ortega registrada, de un usuario distinto de quien preparó, con bitácora de FIS y de CORE; 422 `fis.regularizacion.descarte_sin_autorizacion` (CP-FIS-476 b reescrito).

### 8. Casos de certificación (integración con el simulador; importes escritos a mano, L4)

| Caso | Pasa si |
|---|---|
| CP-FIS-527 | **Venta mixta.** Venta de 1,310.00: línea de 1,160.00 al 16 % (base 1,000.00, IVA 160.00) y línea de 150.00 `ObjetoImp` `01` con fundamento. La global lleva dos conceptos con `NoIdentificacion` = folio: `02` por 1,000.00 con traslado 160.00 y `01` por 150.00 sin traslados; Σ = 1,310.00; la venta no está en `excluidos` |
| CP-FIS-528 | **Producto sin tratamiento.** Periodo con una venta de un producto sin tratamiento (o cuyo único `01` viene de su categoría, sin renglón propio con `fundamento`): 422 `fis.global.producto_sin_tratamiento` con ese producto; no se crea comprobante ni fila de cola; la venta se registró y cobró sin error |
| CP-FIS-529 | **Grupo congelado y solicitud tardía.** Grupo de marzo autorizado (`congelado`); una solicitud nueva de marzo crea el grupo 2 de marzo, que no ejecuta ningún paso hasta que el 1 queda `concluido`; la reexpedida del grupo 1 no se cancela mientras tanto |
| CP-FIS-530 | **Venta con dos periodos.** Venta de 11,600.00 con abonos de 3,000.00 (enero) y 2,000.00 (febrero): una regularización padre con dos hijas en los grupos de enero y febrero; la nominativa no se emite con solo la de enero confirmada; con las dos, `PPD` por 11,600.00 y dos complementos (insoluto final 6,600.00); un abono de marzo registrado tras autorizar no entra a la global de marzo |
| CP-FIS-531 | **Plazo vencido.** Persona física, global de enero de 2026 y fecha de hoy 1-may-2027: 422 `fis.regularizacion.plazo_vencido` con la fecha 30-abr-2027; con dos globales y solo una vencida, se bloquea toda la regularización; ningún egreso ni nominativa; la global sigue `timbrado`. Moral (RFC de 12): límite 31-mar |
| CP-FIS-532 | **Complemento fuera de plazo.** Complemento de un abono de enero emitido en marzo: se emite con `fuera_de_plazo_ordinario` y bitácora; nada se bloquea |
| CP-FIS-533 | **Relación por regla.** Devolución contra nominativa → egreso con relación 03; contra global → 01; cambiar `fis.egreso_tipo_relacion` no cambia ninguna de las dos |
| CP-FIS-534 | **Egreso contra `PPD` con saldo.** Nominativa `PPD` de 11,600.00 con 5,000.00 pagados; devolución de 1,160.00: egreso 03 emitido; el siguiente complemento toma saldo anterior 5,440.00; con un complemento `porConfirmar`, el egreso espera y se emite al timbrarse |
| CP-FIS-535 | **Caso C.** Global con un egreso vivo y una regularización: los pasos son cancelar el egreso, cancelar la global, reexpedir y reemitir el egreso contra la nominativa (si la venta salió) o la reexpedida (si permanece); el UUID y el XML del egreso original no cambian; nunca hay un egreso nuevo contra la global cancelada |
| CP-FIS-536 | **Saldo a favor con 17.** Venta de 1,000.00 con 700.00 de saldo a favor exigible y 300.00 en efectivo: forma `17`; la global no queda «pendiente del contador» |
| CP-FIS-537 | **Descuento promocional sin 17.** Venta con descuento comercial: precio neto por concepto; ninguna forma `17` en el comprobante |
| CP-FIS-538 | **Anticipo sin factura.** Venta liquidada con un anticipo cobrado en transferencia: forma `03` (la real del cobro); no se emite factura de anticipo ni relación 07 ni egreso forma `30` |
| CP-FIS-539 | **Devolución a crédito.** Venta de 1,160.00 de público en general con 400.00 incorporados y 760.00 por cobrar; devolución de 232.00: la cuenta por cobrar baja a 528.00 y no hay egreso; devolución de 1,000.00: egreso de 240.00 (nunca más de 400.00) |
| CP-FIS-540 | **Motivo 04 ≠ relación 04.** La cancelación registra motivo 04; la reexpedida registrada no tiene ningún `CfdiRelacionados`; un XML de reexpedida con relación 04 → 422 `fis.regularizacion.paso_no_coincide`; la nominativa no relaciona la global cancelada |
| CP-FIS-541 | **`PUE` si ya está pagada.** Venta totalmente cobrada antes de emitir la nominativa: `PUE` con la forma de mayor importe por clave; ningún complemento; con empate, la elige una persona |
| CP-FIS-542 | **Orden y estado.** Tras confirmar la cancelación 04, la global queda `cancelada_pendiente_de_reexpedir` y la alerta se repite cada `fis.alerta_cola_horas`; la nominativa no se puede registrar antes de la reexpedida |
| CP-FIS-543 | **Tipo de persona fijo.** Cambiar el régimen del emisor después de timbrar no cambia la fecha límite de una global ya timbrada |
| CP-FIS-544 | **Aceptación como aviso.** Cancelación sin respuesta tras 3 días hábiles (sábado y domingo no cuentan): aviso, sin cambiar el estado; el estado solo cambia con el acuse del PAC |

**Mutaciones que deben morir** (DEC-110): (1) un concepto por venta con varios objetos (CP-FIS-527); (2) excluir la venta mixta o sin IVA (CP-FIS-527); (3) usar `01` por omisión (CP-FIS-527, 528); (4) emitir la global con un producto sin tratamiento (CP-FIS-528); (5) ejecutar el grupo 2 antes de concluir el 1 (CP-FIS-529); (6) emitir la nominativa con una reexpedida sin confirmar (CP-FIS-530); (7) bloquear solo la global vencida y seguir con las otras (CP-FIS-531); (8) tipo de persona por el régimen actual (CP-FIS-543); (9) bloquear el complemento fuera de plazo (CP-FIS-532); (10) tomar la relación del parámetro (CP-FIS-533); (11) dejar en espera el egreso de `PPD` sin complemento en vuelo (CP-FIS-534); (12) relacionar el egreso nuevo con la global cancelada (CP-FIS-535); (13) usar la 17 en un descuento (CP-FIS-537); (14) emitir egreso por lo absorbido por la cuenta por cobrar (CP-FIS-539); (15) registrar relación 04 en la reexpedida (CP-FIS-540); (16) heredar `01` (o `03`, `04`, 0 %, exento) de la categoría (CP-FIS-528).

**Documentos afectados al aprobarse la ficha:** `catalogo-api.md`, `catalogo-tablas.md`, `permisos.md` (permiso de la acción masiva), `09-testing/casos-prueba.md` y `matriz-trazabilidad.md` (CP-FIS-527 a 544; CP-FIS-545 a 547 están en SPEC-FIS-005 §10).
