# SPEC-FIS-005 — Pendientes fiscales y clasificación de la operación

| | |
|---|---|
| Módulo | FIS (lee VEN por C1; VEN guarda solo un dato neutro; no cambia FIN ni POS) |
| Entrega | E1 ampliada; requisito de FIS-COB-2 (SPEC-FIS-004 §11.2) y de SPEC-FIS-003 |
| Estado | **Borrador: requiere aprobación de Ortega y validación del contador antes del timbrado productivo.** No se programa (regla dura 1, DEC-032). Lo marcado **PROPUESTA** es del coordinador. Sin timbrado (DEC-295, DEC-310, DEC-311) |
| Depende de | SPEC-FIS-001 (§6.1 puntos 6, 7 y 9), SPEC-FIS-004 (§4.3, `fis_operacion`), SPEC-VEN-001 (confirmación de la venta), SPEC-VEN-003 (§5.1, C1) |
| Decisiones | DEC-353 puntos 1 (D-3), 4 (D-1), 7 y 13 d; DEC-356 punto 5; DEC-355 y DEC-357 (solo como contexto) |

> **Qué es firme y qué no.** Es **decisión de Ortega** (DEC-353 D-1 y D-3, DEC-356 punto 5): un pendiente fiscal **no bloquea** la venta; hay alerta y una lista de pendientes; si el comprador pidió factura y faltan sus datos, la operación queda **pendiente de información fiscal**, no pasa sola a público en general y tiene dos salidas (completar datos, o pasarla a público en general **con permiso y bitácora**); la clasificación es **por operación, según la solicitud de factura**, no por el RFC del catálogo; la venta guarda un campo mínimo «pidió factura: sí/no» **sin meter lo fiscal en VEN**. Todo lo demás (nombres, contrato, tablas, rutas, errores y permisos) es **PROPUESTA**. Repositorio público: importes inventados, sin RFC ni nombres reales.

## 1. Objetivo

Que cada venta tenga, desde su confirmación, una clasificación fiscal de la operación (`nominativa`, `publico_general` o `pendiente_informacion`) que FIS derive de lo que pidió el comprador, y que toda operación con un pendiente fiscal sea visible, con alerta, hasta resolverse, sin detener nunca la venta ni el cobro.

## 2. Alcance

**Incluye**
- El dato neutro de la venta y su contrato de lectura (§5.1).
- La tabla `fis_operacion` con la clasificación y su historial (§4).
- La lista de pendientes fiscales, la alerta y las dos salidas de `pendiente_informacion` (§6).

**No incluye**
- Timbrado, global, complemento de pago, regularización y devoluciones (SPEC-FIS-001, 003, 004; DEC-355, DEC-357, DEC-358).
- Pantallas: ficha aparte.
- Lo que depende de las preguntas abiertas (§12).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Reglas | BR-FIS-001 (acotada por DEC-353 punto 7), BR-FIS-002 (enmendada); BR-CORE-001 a 004; regla dura 2 de `CLAUDE.md` |
| Criterios de aceptación | CP-FIS-483 a 492 (§10) |

## 4. Entidades y modelo de datos — PROPUESTA

**VEN (aditivo, neutro).** `ven_documento.comprobante_a_nombre TINYINT(1) NOT NULL DEFAULT 0` (campo **aprobada por Ortega el 2026-12-30**): «el comprador pidió comprobante a su nombre». Es un hecho de la venta, sin términos fiscales, que VEN no interpreta ni valida (regla dura 2). Se fija al confirmar y no se edita después (el documento confirmado no se edita: SPEC-VEN-001 y SPEC-VEN-003); su cambio posterior es de FIS (§6.3). Hoy no existe ningún campo parecido en VEN (búsqueda en `Modulos/Ventas` y `database/migrations/ven`, 2026-12-30).

**FIS.** `fis_operacion` (**S**): `documento_venta_id` (única), `clasificacion VARCHAR(24)` (`nominativa`, `publico_general`, `pendiente_informacion`), `origen VARCHAR(16)` (`venta`, `datos_completados`, `paso_a_publico`), `motivo VARCHAR(300) NULL`, columnas de cambio y `version`. `fis_operacion_cambio` (solo inserción): clasificación anterior y nueva, quién, cuándo, motivo y autorización. Sin borrado.

## 5. Contratos — PROPUESTA

### 5.1 C1 ampliado (lo implementa VEN; lo lee FIS)
`DocumentoVentaDetalle` (`Ventas/Ventas.Contratos/Documentos.cs:49`, servido por `IDocumentosParaIntegracion`, `Integracion.cs:22`) agrega `bool ComprobanteANombre`. Es solo lectura y aditivo. FIS lo interpreta junto con los datos del receptor de TER.

### 5.2 Clasificación (FIS, D-3)
| `ComprobanteANombre` | Datos fiscales válidos del cliente | Clasificación |
|---|---|---|
| no | cualquiera | `publico_general` |
| sí | sí | `nominativa` |
| sí | no | `pendiente_informacion` |

No se deriva del RFC del catálogo por sí solo (DEC-353 punto 1). FIS la registra la primera vez que necesita la venta (solicitud de comprobante, armado de la global, operación 3 de C7) o por la tarea `fis.clasificar` cada minuto, idempotente por `documento_venta_id`.

### 5.3 Rutas (base `/api/v1/fis`)
| Operación | Ruta | Permiso |
|---|---|---|
| Lista de pendientes fiscales | `GET /pendientes?tipo&desde&hasta&pagina&tamano` | `fis.comprobante.consultar` |
| Completar datos (lleva a `nominativa` si los datos son válidos) | `POST /operaciones/{documentoId}/datos-completados` `{ version }` | `fis.factura.emitir` |
| Pasar a público en general | `POST /operaciones/{documentoId}/a-publico` `{ motivo, version }` | `fis.operacion.reclasificar` (nuevo; aprobada por Ortega el 2026-12-30) |

### 5.4 Errores y avisos propuestos
- 409 `fis.operacion.no_pendiente`: la operación no está `pendiente_informacion`.
- 422 `fis.operacion.datos_incompletos`: al completar, los datos del receptor siguen sin validar.
- 422 `fis.operacion.motivo_requerido`.
- 409 `fis.operacion.con_comprobante`: la operación ya tiene un CFDI vivo o cobros incorporados; el camino es la regularización (DEC-355).
- Aviso `fis.pendientes.informacion`: «N venta(s) pidieron factura y no tienen datos fiscales.»

### 5.5 Eventos
`fis.operacion.clasificada` y `fis.operacion.reclasificada`, en la misma transacción (regla dura 11).

## 6. Flujos

### 6.1 Venta (D-1)
La venta se confirma siempre; VEN guarda `comprobante_a_nombre`. FIS clasifica después; ninguna falla de FIS revierte la venta.

### 6.2 Pendiente de información fiscal
Queda en la lista con alerta. **No** entra a la global (BR-FIS-001 acotada) ni pasa sola a público en general.

### 6.3 Salidas
- **Completar datos:** con datos válidos en TER, pasa a `nominativa` y sigue SPEC-FIS-001.
- **Pasar a público en general:** con `fis.operacion.reclasificar`, motivo y bitácora de FIS y de CORE (BR-CORE-003, BR-CORE-004). Desde ahí entra a la global como cualquier otra.

## 7. Validaciones
Empresa y sucursal de la sesión (BR-CORE-001, 002); `version` obligatoria; sin cambios de clasificación después de que la operación tenga un CFDI vivo o cobros incorporados (409 `fis.operacion.con_comprobante`; el camino es la regularización de DEC-355).

## 8. Excepciones y recuperación
FIS deshabilitado: la venta guarda el dato y no se clasifica; al habilitarse, la tarea clasifica las pendientes desde `fis_emisor.cobros_desde` o la habilitación (mismo criterio de SPEC-FIS-004 §6.2).

## 9. Seguridad
Bitácora en cada reclasificación; el usuario sale de la sesión; ningún dato fiscal real en pruebas (DEC-126).

## 10. Pruebas

| Caso | Pasa si |
|---|---|
| CP-FIS-483 | Venta con «pidió factura: no» y cliente con RFC válido: `publico_general` (no por RFC) |
| CP-FIS-484 | «Sí» con datos válidos: `nominativa` |
| CP-FIS-485 | «Sí» sin datos: `pendiente_informacion`; la venta se confirma y cobra sin error; aparece en `GET /pendientes` y en el aviso |
| CP-FIS-486 | `pendiente_informacion` no entra a la propuesta de global |
| CP-FIS-487 | Completar datos válidos: `nominativa`, evento y bitácora; con datos inválidos, 422 `fis.operacion.datos_incompletos` |
| CP-FIS-488 | Pasar a público sin `fis.operacion.reclasificar`: 403; sin motivo: 422; con permiso: `publico_general`, bitácora de FIS y CORE con el usuario de la sesión |
| CP-FIS-489 | Reclasificar una operación con CFDI vivo o cobro incorporado: 409 `fis.operacion.con_comprobante` |
| CP-FIS-490 | La tarea de clasificación corre dos veces y a la vez: una fila por venta, un evento |
| CP-FIS-491 | FIS deshabilitado: la venta se confirma con el dato; al habilitarse, queda clasificada |
| CP-FIS-492 | Prueba de arquitectura: VEN no referencia `Fiscal.*` ni usa términos fiscales en el campo; FIS no lee `ven_*` salvo por C1 |

**Mutaciones que deben morir:** (1) clasificar por RFC en lugar de por la solicitud (CP-FIS-483); (2) bloquear la venta o el cobro por un pendiente (CP-FIS-485); (3) dejar entrar `pendiente_informacion` a la global o pasarla sola a público (CP-FIS-486); (4) reclasificar sin permiso, sin motivo o sin bitácora (CP-FIS-488); (5) quitar la unicidad por venta (CP-FIS-490).

## 11. Plan técnico
Piezas: migración aditiva de VEN (una columna) y de FIS (`fis_operacion`, `fis_operacion_cambio`), C1 ampliado, `Fiscal.Aplicacion/Operaciones/` (nuevo), rutas y permiso. Ficha: se escribe al aprobarse esta especificación; comparte `Fiscal.Api/RutasDeFiscal.cs` y `DeclaracionFiscal.cs` con IT-1358, IT-1359, IT-1363 e IT-1364: **no en paralelo**. Va antes de FIS-COB-2.

## 12. Preguntas abiertas
**Para el contador (dependen del cuestionario):**
- Pregunta 17 y 36: qué hacer con una venta `publico_general` ya incluida en la global que después pide factura (hoy: regularización de DEC-355).
- Pregunta 21 y 40A/40B: si una devolución cambia la clasificación o lo pendiente.
- Preguntas 37 a 39 (aprobadas por Ortega, por confirmar): agrupación por periodo, pagos anteriores y orden de los pasos, que afectan a una venta reclasificada tarde.
- Pregunta 41: relaciones entre la global, la nominativa y los egresos de una operación reclasificada.
- Plazo máximo para completar datos antes de pasarla a público en general, si lo hay.

**Aprobado por Ortega el 2026-12-30:** el campo `comprobante_a_nombre` y el permiso nuevo `fis.operacion.reclasificar`. **Para Ortega (sigue abierto):** su columna de permisos y si la captura de «pidió factura» es obligatoria en el mostrador.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega | — | Pendiente |
| Contador (criterio fiscal, antes del timbrado productivo) | — | Pendiente |
