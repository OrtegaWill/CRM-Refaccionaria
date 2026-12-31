# SPEC-FIS-004 — Factura global por cobros (público en general a crédito) y distribución de abonos

| | |
|---|---|
| Módulo | FIS (lee FIN y POS por contratos neutros; no cambia VEN) |
| Entrega | E1 ampliada (venta a crédito con emisor por flujo de efectivo); se enciende solo con `fis.facturar_credito` |
| Estado | **Borrador: requiere aprobación de Ortega y validación del contador.** No se programa (regla dura 1, DEC-032). Todo lo marcado **PROPUESTA** es del coordinador y está **pendiente de validación del contador antes del timbrado productivo**. Sin timbrado productivo (DEC-295, DEC-310, DEC-311) |
| Depende de | SPEC-FIS-001 (§6.1 puntos 5, 7, 9, 10, 11, 12 y 13), SPEC-FIS-002, SPEC-FIN-001 (§5.1, §15 y §15.13), IT-1348 (en actualización), **SPEC-FIS-005** (pendientes fiscales y clasificación de la operación, DEC-353 punto 13 d; borrador por DEC-356) |
| Decisiones | DEC-353 (puntos 0, 1, 3, 5, 6, 8, 9, 10, 12, 13 b y c, 14, 15); DEC-245 (B5, B6, B7); DEC-349 (puntos 3 y 4); DEC-347; DEC-142; DEC-110; DEC-295; DEC-310; DEC-311 |
| Enmienda DEC-354 (2026-12-30; **Borrador: requiere validación del contador antes del timbrado productivo** y revisión de Ortega; ficha IT-1358, no lanzar) | Forma de pago de la global por el comprobante incluido de mayor importe (no por suma del periodo); la venta a crédito participa por lo cobrado en el periodo; sin desempate silencioso: empate → «pendiente de elegir forma», elige el responsable con permiso y bitácora; saldo a favor → «pendiente del contador»; sin global en cero ni con `99` (`fis.global.sin_cobros`). Sustituye la PROPUESTA de §6.4 «excluida con `fis.forma_pago.requerida`» y CP-FIS-428. Casos CP-FIS-440 a 455 en §10 |
| Enmienda DEC-355 (2026-12-30; **Borrador: requiere validación del contador antes del timbrado productivo** y aprobación de Ortega; ficha IT-1359, no lanzar) | Regularización: la ruta (a) de §12 (cancelación con motivo 04 y reexpedición) pasa a **procedimiento general**; la ruta (b) (egreso) pasa a **alternativa** solo cuando fiscalmente corresponda y con autorización de Ortega y del contador. Con abonos en varias globales se regularizan **todos** los periodos, sin excluir dos veces un importe; el tratamiento de los pagos anteriores sigue bloqueado con `fis.regularizacion.pendiente_del_contador`. Detalle en SPEC-FIS-001, «Enmienda DEC-355» |
| Enmienda DEC-356 (2026-12-30; decisión de Ortega; **Borrador: requiere validación del contador antes del timbrado productivo**; ficha IT-1363, no lanzar) | La operación 3 de C7 **nunca rechaza un abono por motivo fiscal** (§5.1): lo fiscal queda pendiente con alerta y, con FIS deshabilitado, se recupera al habilitarse (§6.2). **C8 aprobado** (§4.3 y §5.2): se declara en `Finanzas.Contratos` y lo implementa POS. Hallazgo: hoy POS escribe `pos_pago` después de registrar el abono en FIN, así que las formas se resuelven al armar. Casos CP-FIS-477, 478 y 480 |
| Enmienda DEC-357 (2026-12-30; decisión de Ortega; **Borrador: requiere validación del contador antes del timbrado productivo**; ficha IT-1364, no lanzar) | Devoluciones de ventas de público en general: antes de la global, la global lleva el importe neto y no hay egreso; después, egreso solo por lo incorporado, repartido entre las globales afectadas (propuesta), sin facturar lo no incorporado (que se ajusta en cuentas por cobrar o saldo a favor). Responde la pregunta 9 de §12. Detalle en SPEC-FIS-001, «Enmienda DEC-357» |
| Enmienda DEC-360 (2026-12-30; **Aprobada** por Ortega sobre las respuestas del contador; no se programa sin su autorización expresa; sin timbrado productivo) | Conceptos: uno por (aplicación, `ObjetoImp`, impuesto/factor/tasa) con `NoIdentificacion` = folio de la venta (§6.4). Se retira `fis.regularizacion.pendiente_del_contador` y la ruta (b) de §12 (el egreso ya no sustituye a la cancelación 04). Saldo a favor con clave 17 (§5.4, §6.4). Devolución por cobros: primero la cuenta por cobrar, el excedente con egreso hasta lo incorporado, reparto proporcional por mayor residuo (pregunta 9). Detalle en SPEC-FIS-001, «Enmienda DEC-360» |

> **Qué es firme y qué no.** Es **criterio confirmado por el contador** (DEC-353 punto 0 y 3): el emisor es Persona Física con Actividades Empresariales y Profesionales, tributa por flujo de efectivo, y en la venta a crédito con el público en general la global de cada periodo refleja **solo los importes efectivamente cobrados** en ese periodo, sin complementos de pago (regla 2.7.1.21 de la RMF 2026, tal como la cita DEC-353; aquí no se parafrasea el texto legal). Es **decisión de Ortega**: la clasificación por operación (DEC-353 punto 1), BR-FIS-001 acotada, BR-FIS-002 enmendada, el descuento solo sobre lo pendiente (DEC-353 punto 8). Todo lo demás —el algoritmo de distribución, el redondeo, los centavos residuales, la conciliación, la forma del concepto, el tratamiento de las reversas y de los cobros tardíos— es **PROPUESTA — pendiente de validación del contador antes del timbrado productivo**. Ningún criterio fiscal se agregó por cuenta propia. **DEC-353 (13 a) pidió contemplar agrupar pagos por receptor y la sustitución del complemento; DEC-356 (1) fija `por_abono` como modo inicial y sin sustitución** (esta especificación no depende de esa elección). Repositorio público: ejemplos con importes inventados, sin RFC ni nombres reales (el RFC genérico `XAXX010101000` es el del SAT).

## 1. Objetivo

Que una venta a crédito de **público en general** se registre completa con su comprobante de operación y que cada cobro que reciba entre **una sola vez**, en la factura global del periodo en que se cobró, con su base y su impuesto por tasa, sin duplicar ningún importe entre periodos ni entre globales (BR-FIS-002 enmendada). Además, define la **distribución de cada abono entre conceptos y tasas** (DEC-245 ampliada por DEC-353 punto 9), que usan también el complemento de pago (SPEC-FIS-003) y el descuento por liquidación sobre lo pendiente (IT-1348).

## 2. Alcance

**Incluye**
- La operación 3 del contrato C7 en FIS: recibir cada aplicación de un abono confirmado y su reversa, guardarla de forma idempotente por (`abonoId`, `documentoVentaId`) y clasificarla (§5.1). Es común a esta especificación y a SPEC-FIS-003.
- La recuperación de abonos al habilitar FIS (lectura neutra de FIN).
- La distribución de cada aplicación entre líneas (conceptos) y clases de impuesto (tasas): bases, impuestos, precisión decimal, redondeo, centavos residuales y conciliación (§6.3). **PROPUESTA.**
- La noción de **importe pendiente de facturación** por línea, que usa IT-1348 reescrita.
- La acumulación de lo cobrado pendiente de incorporar, su selección por **fecha del cobro** y su incorporación a la global de la sucursal (§6.4).
- Lo cobrado al vender (enganche) de una venta de público en general a crédito.
- La trazabilidad venta – abonos – CFDI global y el historial de cobrado y pendiente por venta (§5.3).
- Reintentos, rechazo, descarte y cancelación de una global con cobros, sin duplicar timbrados ni aplicaciones.
- El cambio de lo que hoy excluye `SeleccionDeGlobal.cs` (ventas a crédito), **solo** con el régimen confirmado y `fis.facturar_credito` encendido.

**No incluye**
- El complemento de pago de la venta nominativa: SPEC-FIS-003.
- Dónde se captura si el comprador pidió factura, la lista de pendientes fiscales y el paso a público en general con permiso: **SPEC-FIS-005** (borrador, DEC-356). Esta especificación solo **lee** la clasificación (§4.3).
- La **regularización** (el comprador pide CFDI nominativo de una operación ya tratada como público en general): §12, sección pendiente; DEC-353 punto 12. **DEC-355 (borrador):** criterio de Ortega en SPEC-FIS-001, «Enmienda DEC-355»; la parte con cobros sigue fuera de esta especificación y bloqueada.
- Declaraciones de ISR o IVA, ni impuestos a pagar (DEC-353 punto 5).
- Facturación parcial a voluntad (DEC-349 punto 2; DEC-353 punto 8).
- Productos con impuesto por cuota (DEC-349 punto 9: se mantiene la guardia `fis.impuesto.cuota_sin_regla`).
- Saldos iniciales de cartera (SPEC-FIN-001 §14) y anticipos (FR-FIN-011, E2): no tienen venta en VEN; tratamiento **pendiente de validación del contador** (§12).
- Multisucursal (un cobro registrado en una sucursal distinta de la venta): V1; aquí solo se detecta y se lista (§7).
- Pantallas: ficha aparte (§11.2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIS-004 (global), FR-FIS-010 (crédito); DEC-353 punto 13 b y c |
| Reglas | BR-FIS-001 (acotada), BR-FIS-002 (enmendada), BR-FIS-003, BR-FIS-004, BR-FIS-005; BR-CAT-006; BR-CORE-001 a 004; BR-FIN-003 |
| Historias | US-FIS-004 (global); historias nuevas por escribir con la ficha |
| Criterios de aceptación | CP-FIS-400 a 437 (§10; 406 a 409 y 438 en adelante sin usar) |

## 4. Entidades y modelo de datos

Migración propuesta **`fis/00NN_aplicaciones_de_abono`** (el número lo asigna el orden de fusión; IT-1348 reescrita toma antes el suyo). Convenciones de SPEC-FIS-001 §6.1 punto 5: `id BINARY(16)`, `empresa_id` y, en las marcadas **S**, `sucursal_id`; ninguna tabla de FIS admite borrar; las de solo inserción llevan solo columnas de creación.

### 4.1 Tablas nuevas (comunes con SPEC-FIS-003)

| Tabla | Columnas propias | Llaves, índices y verificaciones | Privilegios |
|---|---|---|---|
| `fis_aplicacion` | `tipo VARCHAR(12)` (`abono`, `reversa`, `al_vender`); `origen_id BINARY(16)` (el `abonoId`, o el `documentoVentaId` en `al_vender`); `abono_folio VARCHAR(40) NULL`; `documento_venta_id` (llave a `ven_documento`); `compensa_a_id NULL` (a esta tabla); `via VARCHAR(12)` (`operacion`, `recuperacion`); `fecha_pago DATETIME(3)`; `fecha_pago_local DATE` (zona de `fis_sucursal`); `importe DECIMAL(14,2)`; `tipo_operacion VARCHAR(24)`; `estado VARCHAR(28)`; `requiere_atencion TINYINT(1)`; `atencion_motivo VARCHAR(300) NULL`; columnas de cambio y `version` | **S**. Única `empresa_id, tipo, origen_id, documento_venta_id` (idempotencia de C7, DEC-353 punto 10); única `compensa_a_id`; `importe > 0`; `tipo = 'reversa'` exige `compensa_a_id`; `tipo_operacion IN ('nominativa','publico_general','pendiente_informacion','sin_clasificar')`; índice `empresa_id, sucursal_id, tipo_operacion, estado, fecha_pago_local, id`; índice `documento_venta_id, fecha_pago, id` | L I A |
| `fis_aplicacion_forma` | `aplicacion_id`, `forma_clave VARCHAR(20)` (la de `core_forma_pago`, o `saldoFavor`), `importe DECIMAL(14,2)` | **S**; única `aplicacion_id, forma_clave`; Σ `importe` = `fis_aplicacion.importe` (lo comprueba el armado) | L I |
| `fis_aplicacion_concepto` | `aplicacion_id`, `documento_linea_id`, `clase CHAR(32)` (§6.3), `pendiente_antes DECIMAL(14,2)`, `importe DECIMAL(14,2)` (con impuesto) | **S**; única `aplicacion_id, documento_linea_id`; `0 ≤ importe ≤ pendiente_antes` | L I |
| `fis_aplicacion_clase` | `aplicacion_id`, `clase`, `objeto_impuesto`, `impuesto_sat NULL`, `tipo_factor NULL`, `tasa_o_cuota DECIMAL(8,6) NULL`, `importe`, `base`, `impuesto` (las tres `DECIMAL(14,2)`), `cierre TINYINT(1)`. Estas bases a centavos valen para la global y para la conciliación de lo cobrado (§6.5); para el complemento de pago y su conciliación con la `I` valen las de seis decimales de SPEC-FIS-003 §6.3 (común a ambas: `importe`) | **S**; única `aplicacion_id, clase`; `importe = base + impuesto`; `base > 0` si `importe > 0` | L I |
| `fis_aplicacion_comprobante` | `aplicacion_id`, `comprobante_id`, `papel VARCHAR(12)` (`ampara`, `sustituye`), `activo TINYINT(1)` | **S**; generada `ampara_activo = IF(activo = 1 AND papel = 'ampara', aplicacion_id, NULL)` **única**: un importe cobrado no se incorpora dos veces a un CFDI vigente (BR-FIS-002 enmendada); única `comprobante_id, aplicacion_id` | L I A |
| `fis_recuperacion_cobros` | `desde DATETIME(3)` (habilitación), `cursor_creado_en DATETIME(3) NULL`, `cursor_id BINARY(16) NULL`, `estado VARCHAR(12)` | **S**; única `sucursal_id` | L I A |

**Estados de `fis_aplicacion` (nombres propuestos; DEC-353 punto 10 da `pendiente_de_incorporar`, `incorporado`, `revertido`).**

| Estado | Qué significa | Pasa a |
|---|---|---|
| `sin_clasificar` | Falta la clasificación de la operación (§4.3). No entra a ningún CFDI | `pendiente_de_incorporar`, `revertido` |
| `pendiente_de_incorporar` | Cobrado, distribuido y sin CFDI vigente | `en_proceso`, `revertido` |
| `en_proceso` | Incluido en un CFDI `pendiente` o `porConfirmar` | `incorporado`, `pendiente_de_incorporar` (rechazo o descarte) |
| `incorporado` | Incluido en un CFDI `timbrado` | `pendiente_de_incorporar` (cancelación concluida, §6.6), `revertido_tras_incorporar` |
| `revertido` | El abono se revirtió antes de incorporarse. Final | — |
| `revertido_tras_incorporar` | El abono se revirtió con el CFDI vigente. **Requiere atención**; tratamiento pendiente del contador (§6.6) | `revertido` (al concluir la cancelación del CFDI que lo incorporó; nunca se reincorpora) |
| `en_espera` | Anterior a la habilitación de FIS, o de un tipo cuyo tratamiento fiscal está pendiente (saldo a favor, §12). No se incorpora solo | `pendiente_de_incorporar` (decisión expresa) |

Cada cambio: `UPDATE … WHERE id = @id AND estado = @esperado` con fila en `fis_bitacora` y evento, en la misma transacción (SPEC-FIS-001 §6.1 punto 4). Una reversa es una fila nueva `tipo = 'reversa'`; la original no se edita salvo su `estado`.

### 4.2 Cambios aditivos a tablas existentes

| Tabla | Cambio | Por qué |
|---|---|---|
| `fis_comprobante_documento` | `papel` admite además `cobro` (y `pago`, SPEC-FIS-003) | La global por cobros relaciona la venta con la global **sin** ocupar `ampara_activo` (que sigue siendo solo de `ampara`): una venta de público en general puede tener importes en varias globales (BR-FIS-002 enmendada). `total` guarda la suma de sus aplicaciones en ese CFDI |
| `fis_comprobante_concepto` | `aplicacion_id NULL` (llave a `fis_aplicacion`) | Un concepto de la global por cobros nace de una aplicación y una clase |
| `fis_emisor` | `cobros_desde DATETIME(3) NULL` | Fecha de habilitación de la facturación por cobros (§6.2) |

### 4.3 Lo que se usa por contrato

- **Clasificación de la operación** (`nominativa`, `publico_general`, `pendiente_informacion`): la registra SPEC-FIS-005 (DEC-353 punto 13 d; borrador por DEC-356) en la tabla de FIS `fis_operacion`. Esta especificación **no la infiere**: sin registro, la aplicación queda `sin_clasificar`. No se toma del RFC del catálogo (DEC-353 punto 1).
- **Régimen del emisor** (`fis_emisor.regimen_fiscal`): con un régimen distinto del confirmado, nada de esto se activa y la venta a crédito sigue en `fis.documento.credito_no_habilitado` (DEC-353 punto 5).
- **C1** (`IDocumentosParaIntegracion`): líneas, bases e impuestos de la venta a seis decimales, totales a centavos, estado (cancelada o no) y devoluciones.
- **C2** (`IPagosRecibidosDeDocumento`): lo cobrado al vender.
- **C7** operaciones 1 y 2 (descuento por liquidación; IT-1348) y operación 3 (§5.1).
- **C8, aprobado por Ortega (DEC-356 punto 4)** (`Finanzas.Contratos`, lo implementa POS): formas de pago de un abono por sus `PagoIds`. Hace falta porque **FIN no conoce las formas de pago** (`RegistrarAbonoComando` solo lleva sumas y `PagoIds`; `Contratos.cs:125`). La firma propuesta en DEC-353 punto 10 (`formaPago`) no se puede llenar desde FIN; con C8, FIN envía los `PagoIds` y FIS resuelve las formas. Mismo patrón que C2 (declara un tercero neutro, implementa POS, que ya depende de FIN: `arquitectura-modular.md` §4 fila POS → FIN), sin ciclo. FIS lo llama en la conexión del llamador (ADR-005). **Con el orden actual de POS no hay filas de `pos_pago` dentro de la transacción del abono** (hallazgo abajo): FIS guarda la aplicación sin formas y las resuelve por C8 al armar la global o el complemento, ya confirmadas. Sin POS no hay abonos (el abono entra por `POST /pos/cobros`), así que no se llama. Un abono sin `PagoIds` (pagado solo con saldo a favor) recibe la forma `saldoFavor` y queda `en_espera` con `fis.aplicacion.saldo_favor_pendiente` (**precisado por DEC-360 (5):** con el origen `saldoFavor` configurado con la clave 17, la aplicación no queda en espera). **Aprobado por Ortega (DEC-356 punto 4):** FIN no conoce las formas ni importa de POS; FIN entrega a FIS los `PagoIds` en la operación 3 de C7 y el detalle de formas sale de C8; nadie lee tablas ajenas. **Hallazgo (DEC-356):** hoy POS registra el abono en FIN (`Caja/Caja.Aplicacion/Abonos.cs:209-213`) **antes** de escribir `pos_pago` (`Abonos.cs:226`; `RegistroDePagos.cs:197`), así que el camino «sin formas, se resuelven al armar» es el normal. Reordenar POS queda como alternativa de IT-1363, sin decidir.
- **Lectura de abonos por fecha, PROPUESTA** (`Finanzas.Contratos`, la implementa FIN): para la recuperación (§6.2); absorbe C5 (DEC-353 punto 10).

## 5. Contratos

### 5.1 C7, operación 3 (la implementa FIS)

```csharp
// Finanzas.Contratos (neutro: sin términos fiscales). Corre en la transacción del abono o de su reversa.
public sealed record AplicacionInformada(Guid DocumentoVentaId, decimal Importe);
public sealed record AbonoInformado(
    Guid EmpresaId, Guid SucursalId, Guid AbonoId, string Folio, DateTimeOffset Fecha,
    IReadOnlyList<Guid> PagoIds, decimal ImporteSaldoFavor,          // C8 resuelve las formas de PagoIds
    IReadOnlyList<AplicacionInformada> Aplicaciones,                  // solo las de documentos con venta en VEN
    Guid? CompensaAAbonoId);                                          // reversa: el abono que compensa
public enum ResultadoDeInforme { Registrado, YaRegistrado, ReversaBloqueada }
// Dentro de IFacturacionDeVentas (C7):
Task<ResultadoDeInforme> InformarAbonoAsync(AbonoInformado abono, CancellationToken c);
```

- **Unidad:** la aplicación (abono + documento de venta), porque un abono se reparte entre varios documentos (R-DL-6). Solo dinero: las filas `descuento` de FIN no viajan aquí (las registra la operación 2).
- **Idempotencia:** por (`tipo`, `abonoId`, `documentoVentaId`). Mismos datos → `YaRegistrado`, sin escribir. Datos distintos con la misma llave → excepción interna con alerta (`fis.aplicacion.ya_registrada`): la transacción del abono se revierte; no debería ocurrir porque FIN ya es idempotente por `abonoId` (R-DL-11).
- **Nunca rechaza un abono por motivos fiscales** (BR-FIS-001: la venta y el cobro no se bloquean; **decisión de Ortega, DEC-356 punto 2**; CP-FIS-477): una venta sin clasificar, con línea no distribuible o de otra sucursal se guarda con su estado y `requiere_atencion`, y aparece en la lista de pendientes.
- **Reversa (`CompensaAAbonoId`):** por cada aplicación vigente del abono original, una fila `reversa` con `compensa_a_id`. Si la aplicación está `en_proceso` (su CFDI está `pendiente` o `porConfirmar`), responde `ReversaBloqueada` y FIN rechaza la reversa con 422 `fin.abono.reversa_bloqueada_por_factura_pendiente` (código ya propuesto en DEC-349 punto 5; aquí se extiende a la global por cobros y al complemento: **PROPUESTA**). Si está `incorporado`: §6.6.
- **Sin FIS** (no instalado o deshabilitado): FIN no llama y el abono funciona como hoy; FIN no guarda estado fiscal. Al habilitarse, FIS recupera el estado (§6.2). **Decisión de Ortega, DEC-356 punto 2** (CP-FIS-478).
- **Bloqueos** (DEC-349 punto 4; orden `ven_documento` → FIS → FIN): FIN lee sus documentos sin bloqueo, llama a la operación 1 de C7 con las ventas candidatas (FIS toma `ven_documento` `FOR UPDATE` por identificador ascendente), toma después el candado del cliente y sus `fin_documento_cobrar`, calcula las aplicaciones, revalida que el conjunto de ventas no cambió (si cambió, falla sin escribir) y llama a `InformarAbonoAsync`. En el abono y en su reversa, FIS escribe **al final, tras los candados de FIN**: inserta las filas nuevas (llave del abono) y, en la reversa, inserta la fila `reversa` y **cambia el `estado` de la `fis_aplicacion` original**. No hay ciclo porque toda ruta que toca una `fis_aplicacion` de una venta ya tiene `ven_documento` de esa venta (párrafo siguiente): nadie puede tener esa fila esperando a FIN, y `ven_documento` serializa. **Se coordina con IT-1238 (PR 1031)** antes de programar.
- **Orden único para toda ruta que cambie una `fis_aplicacion` existente** (DEC-349 punto 4): la reversa (actualiza el `estado` de la aplicación original), la emisión de la global o del complemento, el timbrado, el rechazo y el descarte de la cola, la cancelación concluida, la liberación y la recuperación **toman primero `ven_documento` `FOR UPDATE`** de las ventas afectadas, por identificador ascendente (las leen antes sin bloqueo de `fis_aplicacion_comprobante`), **después** el comprobante y las `fis_aplicacion`, y revalidan que el conjunto no cambió. Excepción de orden ya explicada: en el abono y su reversa, FIN toma sus candados después de `ven_documento` y FIS escribe sus filas al final; es seguro porque `ven_documento` ya está tomado. *Argumento:* si la cola tocara `fis_aplicacion` sin `ven_documento`, la reversa (que ya tiene `ven_documento` y lee el estado para decidir entre `en_proceso` e `incorporado`) podría decidir sobre un estado que el timbrado está cambiando, y un orden distinto entre rutas abre ciclos de espera con la reversa y con la cancelación de VEN (`ven_documento` → FIN). Con un solo orden, `ven_documento` serializa todas las decisiones sobre los cobros de una venta y no hay ciclo. Costo: el timbrado de una global bloquea brevemente las filas de sus ventas; lo mide CP-FIS-435.

### 5.2 Lecturas neutras nuevas (PROPUESTA)

**C8 (DEC-356 punto 4, aprobado; borrador del contrato).** Errores: ninguno hacia el abono. Un `PagoId` desconocido, de otra empresa o sucursal, o compensado se **omite** del resultado (no lanza); FIS lo trata como forma sin resolver y la aplicación queda con atención al armar. Solo lectura, sin bloqueos, idempotente por naturaleza (misma entrada, mismo resultado). Corre en la conexión del llamador (ADR-005). Sin POS, FIS no la llama.

```csharp
// C8 · Finanzas.Contratos; lo implementa POS sobre pos_pago (pagadoTipo "fin.abono").
public sealed record FormaDePagoDeAbono(Guid PagoId, string FormaClave, decimal ImporteNeto);
public interface IFormasDePagoDeAbonos
{ Task<IReadOnlyList<FormaDePagoDeAbono>> PorPagosAsync(Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> pagoIds, CancellationToken c); }

// Recuperación · Finanzas.Contratos; la implementa FIN. Orden (CreadoEn, Id) para paginar sin saltos.
public interface IAbonosParaIntegracion
{ Task<IReadOnlyList<AbonoInformado>> DesdeAsync(Guid empresaId, Guid sucursalId, DateTimeOffset desde, Guid? despuesDe, int tomar, CancellationToken c); }
```

### 5.3 Rutas (base `/api/v1/fis`)

| Operación | Ruta | Permiso |
|---|---|---|
| Aplicaciones (lista) | `GET /aplicaciones?documentoId&abonoId&estado&tipoOperacion&requiereAtencion&desde&hasta&pagina&tamano` | `fis.comprobante.consultar` |
| Aplicación (detalle, con conceptos y clases) | `GET /aplicaciones/{id}` | `fis.comprobante.consultar` |
| Historial de cobrado y pendiente de una venta | `GET /documentos/{documentoId}/cobros` | `fis.comprobante.consultar` |
| Conciliación del periodo | `GET /conciliacion/cobros?desde&hasta` | `fis.global.emitir` |
| Propuesta de global (amplía la existente) | `GET /globales/propuesta?desde&hasta` | `fis.global.emitir` |
| Emitir global (amplía la existente) | `POST /globales` | `fis.global.emitir` |
| Recuperar abonos al habilitar | `POST /aplicaciones/recuperar` | `fis.emisor.administrar` |
| Liberar una aplicación retenida | `POST /aplicaciones/{id}/liberar` `{ motivo, version }` | `fis.global.emitir` |

**Sin permisos nuevos** (PROPUESTA; **DEC-354, borrador:** salvo `fis.global.elegir_forma_pago`, que propone DEC-354 para el desempate de la forma de la global, en SPEC-FIS-001 §6.1 punto 12): se reutilizan los de `permisos.md` §3.3 y SPEC-FIS-001 §6.1 punto 6. Empresa y sucursal salen de la sesión (BR-CORE-001, BR-CORE-002); lo ajeno es 404 `core.no_existe`. Escrituras con `Idempotency-Key`.

**Cuerpos.**
- **`GET /documentos/{documentoId}/cobros`** → `{ documentoId, folio, tipoOperacion, total, descuentoPorLiquidacion, devuelto, cobradoAlVender, cobrado, incorporado, pendienteDeIncorporar, enEspera, pendienteDeCobro, cuadra, clases: [ { clase, tasa, total, incorporado, pendiente } ], aplicaciones: [ { id, tipo, abonoFolio?, fechaPago, importe, estado, comprobante?: { id, serie, folio, uuid?, estado } } ] }`. `pendienteDeCobro` viene de FIN (saldo del documento por cobrar, por C7 operación 1); FIS no lo calcula. `cuadra` es el invariante de §6.5.
- **`GET /globales/propuesta`** agrega `cobros: { aplicaciones, total, porClase: [ { clase, base, impuesto } ] }` y `excluidos[]` con `aplicacionId` cuando el excluido es un cobro.
- **`POST /globales`** agrega `cobrosEsperados` y `totalCobrosEsperado`; distinto de la propuesta → 409 `fis.global.propuesta_desactualizada` (existente) con la propuesta nueva.

### 5.4 Errores y avisos nuevos (`fis.*`, propuestos)

| HTTP | `codigo` | Texto (mensaje al usuario) | Cuándo |
|---|---|---|---|
| — (interno) | `fis.aplicacion.ya_registrada` | «El abono {folio} ya tiene una aplicación fiscal para la venta {folio} con otros datos.» | Misma llave con importe o fecha distintos (§5.1) |
| 409 | `fis.aplicacion.en_proceso` | «El cobro {folio} está en una factura que aún no se timbra ({serie}-{folio}). Espere el resultado.» | Liberar o revertir una aplicación `en_proceso`; FIN lo traduce a `fin.abono.reversa_bloqueada_por_factura_pendiente` |
| 422 | `fis.aplicacion.no_liberable` | «Solo se libera un cobro retenido o en espera.» | `POST /aplicaciones/{id}/liberar` en otro estado |
| 409 | `fis.recuperacion.en_curso` | «Ya hay una recuperación de abonos en curso en esta sucursal.» | Segunda `POST /aplicaciones/recuperar` |
| motivo | `fis.aplicacion.sin_clasificar` | «La venta {folio} no indica si el comprador pidió factura; el cobro no se incorpora hasta clasificarla.» | §4.3 |
| motivo | `fis.distribucion.varios_impuestos_en_linea` | «La línea {n} de la venta {folio} lleva más de un impuesto; el reparto de cobros solo admite uno por línea.» | §6.3 |
| motivo | `fis.distribucion.no_cuadra` | «El reparto del cobro {folio} no suma su importe; no se incorpora y requiere atención.» | Falla del invariante (no debería ocurrir) |
| motivo | `fis.aplicacion.sucursal_distinta` | «El cobro se registró en una sucursal distinta de la venta; queda pendiente hasta definir en qué global entra.» | §7 |
| motivo | `fis.aplicacion.anterior_a_habilitacion` | «Cobro anterior a la habilitación de la facturación por cobros; no se incorpora a ningún comprobante y queda en la lista.» (texto actualizado por DEC-360 c) | §6.2 |
| motivo | `fis.aplicacion.saldo_favor_pendiente` | «El cobro se pagó total o parcialmente con saldo a favor; su tratamiento fiscal (en la global y en el complemento de pago) está pendiente de validación del contador.» Código único para la global y el complemento. **PROPUESTA:** si una parte del abono fue saldo a favor, **la aplicación completa** queda `en_espera` (no se parte). **Precisado por DEC-360 (5):** solo se usa si el origen `saldoFavor` no tiene la clave 17 configurada | §12 |
| 422 | `fis.regularizacion.pendiente_del_contador` | «La venta {folio} tiene cobros en la factura global {serie}-{folio}. Su factura nominativa requiere un procedimiento de regularización que aún no está habilitado.» | Pedir factura individual de una venta con filas `cobro` activas (§12). **DEC-355 (borrador):** también se responde al **autorizar** una regularización de una venta con filas `cobro` activas, hasta que el contador apruebe y el PAC valide el tratamiento de los pagos anteriores (SPEC-FIS-001, «Enmienda DEC-355» §4); la propuesta sí se puede consultar. **Retirado por DEC-360 (6):** respuesta 38 del contador; la nominativa sale `PPD` con complementos o `PUE` (SPEC-FIS-001, «Enmienda DEC-360» §6) |
| 422 | `fis.global.producto_sin_tratamiento` | «No se puede emitir la factura global del periodo: {n} producto(s) no tienen tratamiento fiscal. Asígneles uno y vuelva a intentarlo.» | **DEC-360 (1):** una venta o aplicación del periodo con un producto sin tratamiento fiscal; trae la lista de productos |
| aviso | `fis.cobros.atencion` | «N cobro(s) requieren atención antes de incorporarse a la global.» | `GET /preparacion` `avisos` |

«motivo» = valor de `atencion_motivo` y de `excluidos[].motivo`; no es una respuesta HTTP. Se reutilizan `BR-FIS-002`, `BR-FIS-005`, `BR-CAT-006`, `fis.documento.credito_no_habilitado`, `fis.global.*` y `fis.impuesto.cuota_sin_regla`.

### 5.5 Eventos (regla dura 11)

Publica FIS con `IEventos`, **en la misma transacción** del cambio, versión 1: `fis.aplicacion.registrada` (`aplicacionId`, `abonoId`, `documentoVentaId`, `tipoOperacion`, `fechaPago`, `importe`, `estado`, `clases`), `fis.aplicacion.revertida`, `fis.aplicacion.incorporada` (`comprobanteId`, `uuid?`) y `fis.aplicacion.liberada`. Los de comprobante (`fis.comprobante.*`) no cambian. Ningún evento lleva XML, certificado ni credencial. `fin.abono.registrado` no cambia (DEC-353 punto 10).

## 6. Flujos

### 6.1 Abono confirmado (dentro de la transacción de FIN)

1. FIN y FIS toman los bloqueos de §5.1.
2. Por cada aplicación: si ya existe la llave, `YaRegistrado`. Si no, FIS lee la clasificación (§4.3), las formas (C8) y la venta (C1), e inserta `fis_aplicacion` y `fis_aplicacion_forma`.
3. Si `tipo_operacion = publico_general`: distribuye (§6.3), inserta conceptos y clases y queda `pendiente_de_incorporar`. Si `nominativa`: igual, y la toma SPEC-FIS-003. Si `pendiente_informacion` o `sin_clasificar`: distribuye y queda `sin_clasificar` (no entra a ninguna global: BR-FIS-001 acotada).
4. Bitácora y `fis.aplicacion.registrada`. Si cualquier paso falla por un error interno, se revierte todo el abono (misma transacción): no hay abono sin su aplicación fiscal mientras FIS esté habilitado.

### 6.2 Habilitación y recuperación

- `fis_emisor.cobros_desde` se fija al encender `fis.facturar_credito` con el régimen confirmado (bitácora, `fis.emisor.administrar`).
- `POST /aplicaciones/recuperar` (o la tarea `fis.recuperarCobros` cada hora) lee `IAbonosParaIntegracion.DesdeAsync` desde el cursor y registra cada aplicación con `via = 'recuperacion'` por el mismo camino de §6.1. Es idempotente por la misma llave: correrla dos veces no duplica.
- Abonos con `Fecha < cobros_desde`: `en_espera` con `fis.aplicacion.anterior_a_habilitacion`. **Su tratamiento queda pendiente de validación del contador** (DEC-353 puntos 10 y 15); no se incorporan solos.

### 6.3 Distribución de una aplicación entre conceptos y tasas — **PROPUESTA (pendiente de validación del contador antes del timbrado productivo)**

Todo en enteros de centavos (y de millonésimas donde se indica), sin punto flotante. Mitad hacia arriba (DEC-142).

**Clase.** La combinación (`objeto_impuesto`, impuesto, tipo de factor, tasa) de una línea, con las correspondencias de `fis_impuesto`. El negocio vende con IVA 16 %, 0 % o exento (DEC-349 punto 9). Una línea con más de un impuesto se marca `fis.distribucion.varios_impuestos_en_linea`; una con cuota, `fis.impuesto.cuota_sin_regla`. Orden estable de clases para desempates: exento, 0 %, 8 %, 16 % (tasa menor primero, como el reparto de la global en SPEC-FIS-001 §10).

**Paso 0, totales de la venta por clase y por línea (una vez por venta).** `B_g` e `I_g` (base e impuesto de la clase a centavos) se obtienen como el concepto de la global de SPEC-FIS-001 §10: suma a seis decimales de las líneas de la clase y reparto de los centavos del `Subtotal` y de `Impuestos` del documento por mayor residuo (empate: tasa menor). `T_g = B_g + I_g` y `Σ T_g = V` (total de la venta). Dentro de la clase, `T_k` de cada línea a centavos por mayor residuo de `base_k + impuestos_k` (empate: menor identificador de línea), con `Σ_{k∈g} T_k = T_g`.

**Paso 1, pendiente por línea antes de la aplicación.** `p_k = T_k − D_k − Σ (importes de la línea en aplicaciones vigentes anteriores) − dev_k`, donde `D_k` es el reparto del descuento por liquidación de IT-1348 (sobre lo pendiente; DEC-353 punto 8) y `dev_k` lo devuelto de esa línea **que no se había incorporado** (§12, pregunta 21). Las aplicaciones anteriores se ordenan por (`fecha_pago`, `id`). `P_g = Σ_{k∈g} p_k`; `P = Σ P_g`. Si `importe > P`: `fis.distribucion.no_cuadra` (FIN nunca aplica más que el saldo, así que indica una divergencia que revisa una persona).

**Paso 2, reparto entre clases.** `a_g = truncar2(A × P_g ÷ P)`. Los centavos que falten para `Σ a_g = A` se dan de uno en uno a las clases de mayor residuo; en empate, la de mayor `P_g`, y luego el orden estable de clases; nunca `a_g > P_g`. **Si `A = P` (la aplicación liquida lo pendiente), `a_g = P_g` exacto.**

**Paso 3, reparto dentro de la clase entre líneas** (trazabilidad por concepto y pendiente por línea para IT-1348): mismo método con `p_k` y `a_g`; residuo a la línea de mayor `p_k` y, en empate, a la de menor identificador (la regla de DEC-349 punto 3 para `D`).

**Paso 4, base e impuesto por clase, a centavos.** Con tasa `t > 0`: `base_g = redondear2(a_g ÷ (1 + t))` e `impuesto_g = a_g − base_g`. Con tasa 0: `base_g = a_g`, impuesto 0.00. Exento: `base_g = a_g`, sin importe de impuesto. *Comprobación:* con una sola tasa por clase, `a_g − base_g` cae siempre en el piso o el techo de `base_g × t`, dentro de los límites del validador de SPEC-FIS-001 §10 (`truncar((base − 0.005) × t) ≤ impuesto ≤ redondearArriba((base + 0.005) × t)`); se prueba para todo `a_g` de 0.01 a 100,000.00 (CP-FIS-401).

**Paso 5, cierre de la clase (conciliación con la venta).** Cuando la aplicación deja `P_g = 0` y la clase **no tiene devoluciones** (su tratamiento depende de la pregunta 21), se toma `base_g = (B_g − base(D_g)) − Σ base_g anteriores` e `impuesto_g = a_g − base_g`, con `base(D_g) = redondear2(D_g ÷ (1 + t))` el descuento por liquidación de la clase (0 sin descuento), **solo si** pasa el validador; si no, o si la clase tiene devoluciones, se queda el paso 4 y la diferencia (de centavos) se anota en la conciliación (§6.5) y en la bitácora. `cierre = 1` en la fila. *Alternativa (B) para el contador:* sin cierre; cada aplicación se redondea sola y se acepta una diferencia acumulada de bases e impuestos frente a la venta (el total cobrado siempre cuadra). **Se propone el cierre (A).**

**Tolerancia.** Los conceptos de la global por cobros van a dos decimales y suman exactamente los cobros: no hace falta el ajuste de centavos de SPEC-FIS-001 §10. Se conserva `fis.tolerancia_centavos` = $0.01 por comprobante (DEC-245 B5) como límite del validador del total y como tope del cierre del paso 5: un cierre que movería la base de la clase más de $0.01 respecto del paso 4 no se aplica. **PROPUESTA:** con muchos abonos (12 pueden acumular hasta 0.06) el tope impide el cierre; entonces se queda el paso 4, la diferencia de bases e impuestos frente a la venta se anota en la conciliación (§6.5) y en la bitácora con el motivo «cierre fuera de tope», **sin bloquear** ni la global ni la venta; el total cobrado siempre cuadra.

**Ejemplos de prueba (importes escritos a mano en la prueba, L4; todos PROPUESTA):**

*E1 — dos clases, dos abonos, sin cierre necesario.* Venta de 1,660.00: línea 1 de 1,160.00 con IVA 16 % (`B` 1,000.00, `I` 160.00) y línea 2 de 500.00 exenta.
- Abono de 600.00: `a_16 = truncar2(600 × 1,160 ÷ 1,660) = 419.27` (residuo 0.0071) y `a_ex = 180.72` (residuo 0.0029); falta 0.01 → a la 16 %: **419.28 y 180.72**. `base_16 = redondear2(419.28 ÷ 1.16) = 361.45`, IVA **57.83**; exenta base 180.72.
- Abono de 1,060.00 (liquida): `a_16 = 740.72`, `a_ex = 319.28`; `base_16 = 638.55`, IVA **102.17**. Suma de bases 16 %: 361.45 + 638.55 = **1,000.00**; IVA 57.83 + 102.17 = **160.00**: cuadra sin cierre.

*E2 — tres clases (16 %, 0 % y exento).* Venta de 2,800.00: 2,320.00 al 16 %, 300.00 al 0 % y 180.00 exenta. Abono de 1,000.00: truncados 828.57, 107.14 y 64.28 (residuos 0.001428, 0.002857 y 0.005714); el centavo va a la exenta → **828.57, 107.14 y 64.29**. 16 %: base **714.28**, IVA **114.29** (límites 114.28 a 114.29). 0 %: base 107.14, IVA 0.00. Exenta: base 64.29.

*E3 — cierre.* Venta de 100.00 al 16 % (`B` 86.21, `I` 13.79), tres abonos de 33.33, 33.33 y 33.34. Sin cierre: bases 28.73, 28.73 y 28.74 (Σ 86.20) e IVA 4.60 cada uno (Σ 13.80). Con cierre en el tercero: base 86.21 − 57.46 = **28.75**, IVA 33.34 − 28.75 = **4.59** (límites 4.59 a 4.61: pasa). Σ bases **86.21**, Σ IVA **13.79**.

*E4 — descuento por liquidación sobre lo pendiente (IT-1348; DEC-353 punto 8).* Venta de 11,600.00 al 16 % (`B` 10,000.00). Abono de 3,000.00 en la global de enero: base **2,586.21**, IVA **413.79**. Saldo 8,600.00; liquidación al 10 %: `D` = 860.00, `C` = 7,740.00; `base(D)` = 741.38. Aplicación de 7,740.00 en la global de febrero: base **6,672.41**, IVA **1,067.59**. Σ incorporado 10,740.00 = 11,600.00 − 860.00; Σ bases 9,258.62 = 10,000.00 − 741.38 (cuadra con el cierre). Coincide con AC-1348-3.

### 6.4 Global con cobros

- **Selección** (`SeleccionDeGlobal`, cambio acotado): además de las ventas de contado de SPEC-FIS-001 §6.1 punto 12, las aplicaciones con `tipo_operacion = publico_general`, `estado = pendiente_de_incorporar`, `requiere_atencion = 0`, `fecha_pago_local` en el periodo, de la sucursal de la sesión. **Por fecha del cobro, no de la venta** (DEC-353 punto 13 b). La exclusión de ventas a crédito (`SeleccionDeGlobal.cs:134-136`) se levanta **solo** con el régimen confirmado y `fis.facturar_credito` encendido; con cualquiera de los dos apagado, el comportamiento actual no cambia.
- **Cobrado al vender** (enganche de una venta de público en general a crédito): al armar la propuesta, FIS registra (idempotente por venta) una aplicación `tipo = al_vender` con los pagos de C2 y el saldo a favor y anticipos de C1, con fecha y periodo de la venta. **PROPUESTA.**
- **Venta a crédito de público en general sin cobros:** no entra (su total no entra a la global al vender; DEC-353 punto 3) y no se lista como excluida: no es un faltante.
- **Conceptos** (PROPUESTA, coherente con DEC-245 B6 «un concepto por tasa»): un concepto por cada (aplicación, clase) con importe mayor que cero: clave, unidad y descripción de `ValoresDeLaGlobal`; cantidad 1; `ValorUnitario` = `Importe` = `base_g` a dos decimales; traslado con `base_g` e `impuesto_g` (exento: sin importe; tasa 0: importe 0.00). **`NoIdentificacion` = folio de la venta** (relaciona el cobro con la operación original; el folio del recibo de abono queda en `fis_aplicacion`). *Para el contador:* si debe ir el folio de la venta o el del recibo de abono. **Cerrado por DEC-360 (1):** un concepto por (aplicación, `ObjetoImp`, impuesto/factor/tasa), todos con `NoIdentificacion` = folio de la venta; centavos por el mayor residuo existente; nunca se omite una aplicación por objetos distintos.
- **Forma de pago de la global:** la de la venta o aplicación de mayor importe (misma regla S4 de SPEC-FIS-001 §6.1 punto 12); la de una aplicación es su forma de mayor importe en `fis_aplicacion_forma` (empate: `fis.forma_pago.requerida`). **PROPUESTA.**
  - **DEC-354 (decisión de Ortega; borrador: requiere validación del contador antes del timbrado productivo).** Se toma del **comprobante de operaciones con público en general de mayor importe** entre los incluidos en esa global (o parte), nunca de la suma de formas del periodo, y **sin desempate silencioso** ni dependencia del orden de registros o de consultas (el desempate de `SeleccionDeGlobal.cs:101-115` es un defecto documentado).
    - **Importe cobrado (decisión de Ortega):** en la venta a crédito de público en general, el comprobante participa por lo **cobrado en el periodo**, no por el total de la venta (venta de 10,000.00 con cobro de enero de 2,000.00: participa con 2,000.00). Su forma es la del cobro del periodo: la de mayor importe en `fis_aplicacion_forma` de ese cobro. **Propuesta del coordinador, pendiente del contador, no se programa:** varios abonos de la misma venta en el periodo se suman como una sola operación del periodo y su forma es la de mayor importe sumada por clave.
    - **Empate:** si el comprobante mayor tiene formas empatadas, o empatan dos comprobantes con formas distintas, la parte queda «pendiente de elegir forma» con `opcionesFormaPago` (422 `fis.forma_pago.empate_sin_seleccion` si se intenta emitir sin elección); el responsable elige una de las empatadas (`fis.global.elegir_forma_pago`, bitácora `fis.global.forma_elegida`); una elección fuera del empate es 422 `fis.forma_pago.seleccion_no_valida`. `FacturaGlobal` detiene solo **esa** parte; las demás, las ventas y la caja siguen, y con la elección válida se emite sin intervención de desarrollo. La emisión automática no existe hoy; cuando exista, sigue la misma regla (CP-FIS-443).
    - **Saldo a favor y anticipo (decisión de Ortega):** si el comprobante mayor depende de un saldo a favor, la parte queda «pendiente del contador» (`pendienteDelContador`) y no se timbra; el anticipo conserva la forma real con que se recibió (mientras no haya contrato que la dé, igual que el saldo a favor). **Precisado por DEC-360 (5):** el saldo a favor usa la clave 17 y ya no deja la parte «pendiente del contador»; el anticipo toma la forma real por C8.
    - **Esto sustituye** la PROPUESTA anterior de excluir el comprobante empatado (CP-FIS-428). Un periodo sin ningún cobro responde 422 `fis.global.sin_cobros`; con cobros pero todos excluidos, 422 `fis.global.sin_documentos`: no hay global en cero ni con `99`. Lo pendiente de cobro nunca entra.
- **Partes:** `fis.global_maximo_documentos` cuenta conceptos de venta más aplicaciones. Orden de partición: `fecha_pago_local`, folio de la venta, `id`.
- **Emitir:** una transacción por parte (SPEC-FIS-001 §6.1 punto 12): toma `ven_documento` `FOR UPDATE` de las ventas involucradas por identificador ascendente → `fis_aplicacion` `FOR UPDATE` y revalida `estado = pendiente_de_incorporar` → arma, folio de `IFolios` (`fis.global`), inserta comprobante, conceptos con `aplicacion_id`, `fis_aplicacion_comprobante` (`ampara`, `activo = 1`), `fis_comprobante_documento` (`papel = cobro`, `total` = Σ de sus aplicaciones), pasa las aplicaciones a `en_proceso`, cola, bitácora y eventos. La llave `ampara_activo` de `fis_aplicacion_comprobante` impide que dos globales tomen el mismo cobro: la segunda responde 409 con la propuesta nueva.
- **Timbrado:** aplicaciones `incorporado` y `fis.aplicacion.incorporada`, en la transacción del timbrado.
- **Rechazo o descarte:** `activo = 0` y las aplicaciones vuelven a `pendiente_de_incorporar`, en la misma transacción. Un reintento del mismo comprobante no crea otro (cola de SPEC-FIS-001 §6.1 punto 8 y SPEC-FIS-002 §6.2: misma referencia y mismos bytes).
- **Cobros tardíos** (fecha en un periodo que ya tiene global viva): se listan en la propuesta con `fis.global.periodo_ya_emitido` y no se meten solos en el periodo siguiente (como las ventas tardías, F5). En la práctica la fecha de un abono es la de su registro, así que solo ocurre con recuperaciones o reversas. Cómo ampararlos: **pendiente del contador**.

### 6.5 Conciliación y trazabilidad

Por venta de público en general a crédito, en enteros de centavos:

`total = cobradoAlVender + Σ aplicaciones abono vigentes + D + devueltoNoIncorporado + saldoPorCobrar`, y `Σ aplicaciones vigentes = incorporado + enProceso + pendienteDeIncorporar + sinClasificar + enEspera`.

- `saldoPorCobrar` lo da FIN (C7 operación 1); el resto es de FIS. Si no cuadra, `cuadra = false` en `GET /documentos/{id}/cobros` y una línea en `GET /conciliacion/cobros`.
- La tarea diaria `fis.conciliacionDeCobros` recorre las ventas con aplicaciones del periodo y deja las diferencias en la bitácora de tareas; además compara, por venta liquidada, `Σ base_g` y `Σ impuesto_g` contra `B_g` e `I_g` (menos el descuento) y anota las diferencias de centavos del paso 5.
- Trazabilidad: venta (`ven_documento.id`, no el folio, DEC-353 punto 14) → aplicaciones (abono, folio, fecha, forma) → conceptos de la global (`aplicacion_id`) → CFDI (serie, folio, UUID).

### 6.6 Reversa de un abono ya incorporado, y cancelación de la global

- **Reversa con la aplicación `incorporado`** — **PROPUESTA, pendiente de validación del contador** (DEC-353 punto 15): la reversa comercial **no se bloquea** (como DEC-349 punto 5 para un CFDI timbrado): FIN la registra; FIS inserta la fila `reversa`, pasa la original a `revertido_tras_incorporar` con `requiere_atencion` y la lista en pendientes. **La global y su XML no cambian** y no se emite nada automáticamente. Caminos que el contador elige: (a) egreso a la global por el importe revertido; (b) cancelar y reemitir la global sin ese cobro; (c) ningún comprobante, solo la incidencia. Hasta su respuesta, ninguno se construye.
- **Reversa con la aplicación `en_proceso`:** bloqueada (§5.1).
- **Cancelación concluida de una global** (motivo 02, SPEC-FIS-001 §6.1 punto 13): `activo = 0` en `fis_aplicacion_comprobante` y en las filas `cobro`, y las aplicaciones vuelven a `pendiente_de_incorporar` con `requiere_atencion` («global cancelada; libérelas para reemitir»): no las toma otra global hasta `POST /aplicaciones/{id}/liberar`. **PROPUESTA.**
- **Cancelar la venta en VEN:** `IRestriccionesDeDocumento.PuedeCancelarAsync` responde que no si la venta tiene filas `cobro` activas («La venta tiene cobros en la factura global {serie}-{folio}…»). Sin ellas, se cancela y FIN revierte sus aplicaciones (SPEC-FIN-001 §5.1): FIS recibe la reversa y las aplicaciones quedan `revertido`.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Régimen confirmado y `fis.facturar_credito` encendido | DEC-353 puntos 5 y 11 | Sin ellos, la selección no cambia y la venta a crédito sigue en `fis.documento.credito_no_habilitado` |
| Operación clasificada | BR-FIS-001 acotada | `sin_clasificar`; no entra a la global |
| `pendiente_informacion` nunca entra a la global | BR-FIS-001 acotada | Se lista con su motivo |
| Un cobro en un solo CFDI vigente | BR-FIS-002 enmendada | Llave `ampara_activo`; 409 con propuesta nueva |
| Σ conceptos de la aplicación = su importe; Σ clases = Σ conceptos | §6.3 | `fis.distribucion.no_cuadra`, sin incorporar |
| Sucursal del abono = sucursal de la venta | Global por sucursal (lugar de expedición) | `fis.aplicacion.sucursal_distinta` (PROPUESTA; V1 lo resuelve) |
| Validador completo antes de sellar | SPEC-FIS-001 §10 | Excluida con motivo, nunca a medias |
| Venta cancelada en VEN | — | Sus aplicaciones se revierten por FIN; ninguna entra |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Reintento del abono o de la recuperación | Misma llave: `YaRegistrado`, sin escribir |
| Corte a mitad del abono | Todo o nada: abono y aplicación fiscal en la misma transacción |
| Corte a mitad de la emisión de una parte | Todo o nada por parte; la propuesta siguiente no ve lo que no se confirmó |
| Dos personas emiten la misma global | La llave `ampara_activo` detiene a la segunda: 409 con propuesta nueva |
| Envío incierto de la global | `porConfirmar` (SPEC-FIS-001 §6.1 punto 8); las aplicaciones siguen `en_proceso`; reversas bloqueadas; nunca se reemiten |
| Restauración de la base a un momento anterior | La cola recupera por referencia (SPEC-FIS-002 §6.2.1); las aplicaciones se reconstruyen desde FIN por la recuperación (§6.2), idempotente |
| FIS deshabilitado un tiempo | Los abonos no se bloquean; al habilitar, la recuperación los registra |

## 9. Seguridad

- Empresa y sucursal de la sesión o del contexto de la tarea (BR-CORE-001, 002); todas las lecturas por contrato las reciben como datos, nunca del cliente.
- Bitácora (BR-CORE-003) en: registro, reversa, liberación, recuperación, emisión, cancelación y cada fila con `requiere_atencion`.
- Liberar una aplicación es una acción sensible: permiso `fis.global.emitir`, motivo obligatorio y bitácora.
- Ningún dato fiscal real en pruebas ni ejemplos (DEC-126).

## 10. Pruebas

Datos inventados; integración con MySQL desechable y PAC simulado; `fis.facturar_credito` encendido solo en la prueba. Cifras de §6.3 escritas a mano (L4).

**Unitarias (función pura `DistribucionDeCobros`)**

| Caso | Pasa si |
|---|---|
| CP-FIS-400 | E1, E2, E3 (con y sin cierre) y E4, al centavo |
| CP-FIS-401 | Para todo `a` de 0.01 a 100,000.00 al 16 % y al 8 %, `a − redondear2(a ÷ (1+t))` está dentro de los límites del validador |
| CP-FIS-402 | 100,000 ventas al azar (1 a 30 líneas, 16 %/0 %/exento, cantidades fraccionarias, con y sin descuento de línea) con 1 a 12 abonos al azar hasta liquidar: Σ `a_g` = `T_g − D_g` exacto por clase; toda clase pasa el validador; la diferencia de bases sin cierre ≤ 0.005 × número de abonos (con 12, hasta 0.06); con cierre, 0 salvo donde el validador o el tope de $0.01 del cierre lo impiden: esos casos se quedan con el paso 4, se anotan en la conciliación como «cierre fuera de tope» sin bloquear, y se cuentan y se reportan (PROPUESTA) |
| CP-FIS-403 | Empates: dos clases con el mismo residuo y el mismo pendiente → el centavo a la de tasa menor; repetir con las líneas en otro orden da lo mismo |
| CP-FIS-404 | `A = P` da `a_g = P_g` exacto; `A > P` da `fis.distribucion.no_cuadra` |
| CP-FIS-405 | Línea con dos impuestos y línea con cuota: marcadas con su motivo, sin distribuir |

**Integración**

| Caso | Se comprueba |
|---|---|
| CP-FIS-410 | Pagos parciales: venta de 1,660.00, abonos el 10 de enero (600.00) y el 5 de febrero (1,060.00): la global de enero lleva 419.28/180.72 y la de febrero 740.72/319.28; ninguna lleva el total de la venta |
| CP-FIS-411 | Un abono aplicado a tres ventas (R-DL-6): tres aplicaciones, cada una con su llave |
| CP-FIS-412 | Reintento del abono con la misma `Idempotency-Key` y del `InformarAbonoAsync`: una aplicación |
| CP-FIS-413 | Recuperación corrida dos veces, y cortada a la mitad: cada aplicación una vez; las anteriores a la habilitación en `en_espera` |
| CP-FIS-414 | Descuento por liquidación sobre lo pendiente (E4): 3,000.00 en enero, 7,740.00 en febrero, global de enero intacta |
| CP-FIS-415 | Varias tasas (E2) en la global: tres conceptos, totales por tasa iguales a Σ de las clases |
| CP-FIS-416 | Enganche: venta de 2,000.00 con 500.00 al vender y 1,500.00 a crédito: 500.00 en la global del periodo de la venta, el resto por cobros |
| CP-FIS-417 | Venta `pendiente_informacion` o `sin_clasificar` con abonos: no entra a la global y se lista con motivo |
| CP-FIS-418 | Global rechazada por el simulador: aplicaciones a `pendiente_de_incorporar` y la siguiente global las toma; una sola timbrada |
| CP-FIS-419 | Envío incierto de la global: la reversa del abono se rechaza con `fin.abono.reversa_bloqueada_por_factura_pendiente`; al timbrarse, se admite y queda `revertido_tras_incorporar` con atención; la global no cambia |
| CP-FIS-420 | Reversa antes de incorporar: `revertido`; nunca entra a una global |
| CP-FIS-421 | Cancelación concluida de la global: aplicaciones retenidas; sin liberar, la propuesta no las toma; liberadas, sí, una vez |
| CP-FIS-422 | Cancelar en VEN una venta con cobros en una global timbrada: rechazado con el motivo; sin cobros incorporados: se cancela y las aplicaciones quedan `revertido` |
| CP-FIS-423 | Factura individual pedida para una venta con filas `cobro` activas: 422 `fis.regularizacion.pendiente_del_contador` |
| CP-FIS-424 | Conciliación: cada venta liquidada cuadra; una diferencia forzada en la prueba aparece en `GET /conciliacion/cobros` y en la bitácora |
| CP-FIS-425 | `fis.facturar_credito` apagado o régimen distinto: la selección es idéntica a la de hoy (mismas ventas, mismos excluidos) |
| CP-FIS-426 | Aislamiento: otra empresa u otra sucursal reciben 404 en cada ruta; un abono de otra sucursal queda `fis.aplicacion.sucursal_distinta` |
| CP-FIS-427 | Con FIS deshabilitado, abonar, revertir y cancelar funcionan igual (CP-FIS-80) |
| CP-FIS-428 | Global cuya aplicación de mayor importe tiene dos formas empatadas: excluida con `fis.forma_pago.requerida` y listada; la global no se emite con forma elegida al azar. **Sustituido por DEC-354 (borrador).** Motivo: excluir el comprobante empatado sacaba de la global un cobro real y escondía la decisión al responsable; ahora la parte espera la elección. Lo cubren CP-FIS-441 y 442 (empate entre comprobantes y dentro de uno), 448 (empate dentro de una operación), 450 (detención y continuación) y 451 (nunca al azar ni por orden) |
| CP-FIS-429 | Abono pagado solo con saldo a favor (sin `PagoIds`): aplicación `en_espera` con `fis.aplicacion.saldo_favor_pendiente`; no entra a la global. Abono cuyos `pos_pago` aún no existen al informar: formas resueltas al armar |

**Concurrencia (orden de DEC-349 punto 4)**

| Caso | Se comprueba |
|---|---|
| CP-FIS-430 | Dos globales del mismo periodo a la vez, 50 veces: cada cobro en una sola |
| CP-FIS-431 | Abono y emisión de la global a la vez sobre la misma venta, 50 veces: sin interbloqueo; el abono entra en esta o en la siguiente, nunca en dos ni en ninguna |
| CP-FIS-432 | Reversa del abono contra la emisión, el timbrado, el rechazo y la cancelación concluida de la global, a la vez, 50 veces cada una: o la global lo incluye y la reversa queda bloqueada o tras incorporar, o la reversa gana y la global no lo incluye; sin interbloqueo; en cada ruta, la primera espera es sobre `ven_documento` (se comprueba con `performance_schema.data_lock_waits`) |
| CP-FIS-433 | Abono con descuento (IT-1348), otro abono, reversa, timbrado de la global que incluye la venta, liberación y cancelación de la venta a la vez: sin interbloqueo (se mide con `innodb_lock_wait_timeout` corto), `Σ` del invariante de §6.5 se conserva y ninguna ruta toma `fis_aplicacion` sin tener antes `ven_documento` |
| CP-FIS-434 | Cobro tardío: aplicación con fecha en un periodo cuya global ya está viva (por recuperación): se lista con `fis.global.periodo_ya_emitido` y no entra sola en la siguiente |

**Volumen**

| Caso | Se comprueba |
|---|---|
| CP-FIS-435 | 10,000 ventas a crédito de público en general, 60,000 abonos en un mes: propuesta en ≤ 10 s; global en partes de `fis.global_maximo_documentos`; Σ de las partes = Σ de los cobros del periodo |
| CP-FIS-436 | `GET /documentos/{id}/cobros` de una venta con 200 abonos en ≤ 1 s |
| CP-FIS-437 | Registrar un abono con FIS habilitado no tarda más de 50 ms adicionales en la mediana frente a FIS deshabilitado |

**Casos de DEC-354** (borrador: requiere validación del contador antes del timbrado productivo; importes inventados)

| Caso | Se comprueba |
|---|---|
| CP-FIS-440 | **Mayor comprobante.** Periodo con tres ventas de contado: 116.00 efectivo, 232.00 débito y 58.00 transferencia, más la suma de efectivo del periodo mayor que la de débito (diez ventas de 50.00 en efectivo): la global lleva `28`, la del comprobante de 232.00, no `01` por la suma. `forma_pago_origen = regla` |
| CP-FIS-441 | **Empate entre comprobantes.** Dos ventas mayores de 580.00, una en efectivo y otra por transferencia: la propuesta trae `formaPago` nulo, `formaPagoPendiente: true` y `opcionesFormaPago` con `01` y `03` y sus folios; `POST /globales` sin `formasElegidas` → 422 `fis.forma_pago.empate_sin_seleccion`; con `03` → 201 y la global lleva `03`; con `04` → 422 `fis.forma_pago.seleccion_no_valida`. Dos ventas de 580.00 con la **misma** forma: sin empate, sin pregunta |
| CP-FIS-442 | **Mayor comprobante con formas empatadas.** La venta mayor, 1,000.00, se pagó 500.00 crédito y 500.00 efectivo: opciones `04` y `01` (nunca otra ni `99`); una venta 600.00 efectivo + 400.00 débito da `01` sin preguntar. En la global por cobros, lo mismo con `fis_aplicacion_forma` de la aplicación mayor |
| CP-FIS-443 | **Empate en emisión automática** (para la ficha futura de `fis.global_automatica`, que hoy no existe: `Fiscal/LEEME.md:69` y `:75`; no entra en IT-1358). La tarea del cierre no crea comprobante ni entrada en la cola; deja la propuesta «pendiente de elegir forma» y el aviso `fis.global.forma_pago_pendiente`; las ventas del día siguiente se registran y cobran sin error; los avisos de plazo siguen saliendo. Al elegir, se emite y se encola una sola vez (misma `Idempotency-Key`) |
| CP-FIS-444 | **Global vacía rechazada.** Periodo sin ningún cobro (solo ventas a crédito sin abonos, o ninguna venta): `POST /globales` → 422 `fis.global.sin_cobros`, sin comprobante, sin folio consumido, sin `99` ni importe cero. Periodo con cobros pero todos excluidos (por ejemplo, ventas sin impuestos correspondidos): 422 `fis.global.sin_documentos` (se conserva), con las excluidas y su motivo |
| CP-FIS-445a | **Pendientes excluidos, `fis.facturar_credito` apagado** (la que toma AC-1 de IT-1358). Periodo con ventas de contado cobradas, una de contado sin cobrar y una a crédito sin abonos: la selección es idéntica a la de hoy (CP-FIS-425); la de contado sin cobrar no entra y se lista con `fis.documento.pendiente_de_cobro`; la de crédito **se lista excluida** con `MotivosDeGlobal.ACredito` (`SeleccionDeGlobal.cs:134-136`) y aparece en «ventas sin comprobante»; `documentos` + `excluidos` = documentos del periodo; la forma sale solo de los incluidos |
| CP-FIS-445b | **Pendientes excluidos, `fis.facturar_credito` encendido** (régimen confirmado). Mismo periodo más una venta a crédito de público en general con un abono de 100.00 en el periodo: la de crédito sin cobros no entra **ni se lista** (§6.4, no es un faltante); el abono entra por lo cobrado (100.00); la de contado sin cobrar se lista con su motivo; `documentos` + `excluidos` = documentos de contado del periodo, y las aplicaciones incluidas = cobros del periodo |
| CP-FIS-446 | **Bitácora y permiso del desempate.** Sin `fis.global.elegir_forma_pago` → 403 aunque tenga `fis.global.emitir`; con él, `fis_comprobante` guarda `forma_pago_origen = elegida`, `forma_pago_elegida_por` (de la sesión, no del cuerpo) y `forma_pago_elegida_en`, y `fis_bitacora` registra `fis.global.forma_elegida` con opciones y elegida. Sin empate, mandar `formasElegidas` distinta de la regla → 422 `fis.forma_pago.seleccion_no_valida` |
| CP-FIS-447 | **Tarjeta histórica en la global.** El comprobante de mayor importe es una venta anterior al cambio pagada con `tarjeta`. (a) La empresa tiene configurada (`forma`, `tarjeta`) → `04`: la global lleva `04` sin preguntar y sin aviso nuevo. (b) Sin clave configurada o no inequívoca: la parte queda «pendiente de elegir forma» con opciones `04` y `28`; elegir `28` con permiso se acepta y queda en bitácora; `01` → 422 `fis.forma_pago.seleccion_no_valida`. En ningún caso se convierte el cobro histórico: `pos_pago` y `fis_forma_pago` no cambian |
| CP-FIS-448 | **Empate dentro de una operación.** Venta de 1,000.00 pagada 500.00 débito + 500.00 transferencia: en el CFDI individual, sin forma pedida → 422 `fis.forma_pago.empate_sin_seleccion` con `opciones` `28` y `03` (nunca `99` ni otra); con `03` → se acepta; con `01` → 422 `fis.forma_pago.seleccion_no_valida`. Siendo el mayor de una global, la parte queda «pendiente de elegir forma» con esas mismas opciones |
| CP-FIS-449 | **Importe cobrado vs total.** Periodo de enero con una venta a crédito de público en general de 10,000.00 con cobro de 2,000.00 por transferencia y una venta de contado de 3,000.00 en efectivo: la global lleva `01` (3,000.00 > 2,000.00), no `03` por el total de 10,000.00. Con la de contado en 1,500.00 débito, lleva `03` (2,000.00 > 1,500.00). La propuesta muestra 2,000.00 como importe de ese comprobante |
| CP-FIS-450 | **Global detenida hasta elección válida y continuación sola.** Periodo partido en dos partes, una con empate: la otra se emite y timbra; la del empate no crea comprobante, no consume folio ni entra en la cola; una elección no válida no cambia nada; una válida emite esa parte, sin reiniciar el servicio ni otra acción técnica, y un reintento con la misma `Idempotency-Key` no crea un segundo comprobante. Durante la espera, las ventas y cobros del periodo siguiente se registran sin error |
| CP-FIS-451 | **Sin selección silenciosa.** Los mismos datos de CP-FIS-441 insertados en orden inverso, y consultados con el orden de lectura invertido: el resultado es el mismo (pendiente, mismas opciones en el mismo orden estable); en ningún orden la propuesta trae una `formaPago` elegida ni `forma_pago_origen = regla` |
| CP-FIS-452 | **Permiso y auditoría de la elección.** La bitácora de `fis.global.forma_elegida` guarda opciones, comprobantes empatados, elegida, usuario y momento; un 403 o un 422 no dejan registro de elección; repetir la misma elección con la misma `Idempotency-Key` no duplica la bitácora; la elección es de la sucursal de la sesión (otra sucursal: 404 `core.no_existe`) |
| CP-FIS-453 | **Global con abonos parciales** (PROPUESTA; ~~pendiente del contador, no se programa hasta su validación~~ **cerrada por DEC-360**: ya no espera al contador; la suma de abonos sigue sin programarse por DEC-359 punto 30). Venta a crédito de público en general de 10,000.00 con dos abonos en enero, 1,200.00 efectivo y 1,000.00 transferencia, y uno en febrero de 500.00 débito: en enero participa con 2,200.00 como una sola operación y forma `01`; en febrero, con 500.00 y forma `28`; ningún importe se repite entre las dos globales |
| CP-FIS-454 | **Histórico «tarjeta» conservado.** Tras el paso de despliegue (débito y crédito dados de alta, `tarjeta` desactivada para operaciones nuevas): los `pos_pago` históricos con `tarjeta` quedan idénticos (suma de comprobación antes y después), sus cortes y reportes se leen igual, la fila (`forma`, `tarjeta`) de `fis_forma_pago` no cambia y no se crea ninguna conversión a `04` o `28`. Sin débito y crédito dados de alta, `tarjeta` no se desactiva |
| CP-FIS-455 | **Saldo a favor y anticipo.** El comprobante mayor de una parte se pagó en su mayor parte con saldo a favor: la parte queda `pendienteDelContador` con el motivo `fis.global.pendiente_del_contador` y no se timbra; las demás partes sí. Un anticipo sin forma real disponible da lo mismo; nunca se usa una clave propia de anticipo ni `99` |

**Mutaciones que deben morir** (DEC-110: dinero, concurrencia y contratos)

1. Quitar la unicidad `ampara_activo` de `fis_aplicacion_comprobante` → CP-FIS-430.
2. Quitar la llave (`tipo`, `origen_id`, `documento_venta_id`) → CP-FIS-412, 413.
3. Seleccionar por fecha de la venta en lugar de la del cobro → CP-FIS-410.
4. Incorporar el total de la venta a crédito al vender → CP-FIS-410, 416.
5. Distribuir por base en lugar de por total con impuesto, o todo en la primera clase o línea → CP-FIS-400, 415.
6. Truncar sin repartir el residuo, o darlo a la primera clase en lugar de la de mayor residuo → CP-FIS-400, 403.
7. Omitir el cierre, o aplicarlo sin pasar el validador → CP-FIS-400 (E3), 402.
8. Calcular el impuesto como `redondear2(base × t)` en vez de `a − base` → CP-FIS-401, 402.
9. Tomar el pendiente sin restar `D` o sin restar lo ya aplicado → CP-FIS-414, 410.
10. Dejar entrar `pendiente_informacion` o `sin_clasificar` a la global → CP-FIS-417.
11. No devolver las aplicaciones a pendiente al rechazar, o devolverlas al quedar `porConfirmar` → CP-FIS-418, 419.
12. No bloquear la reversa con la aplicación `en_proceso` → CP-FIS-419.
13. Tomar los bloqueos de FIN antes que `ven_documento`, o tocar `fis_aplicacion` en la cola (timbrado, rechazo, cancelación) sin tomar antes `ven_documento` → CP-FIS-431, 432, 433.
14. Levantar la exclusión de crédito sin el régimen o sin el parámetro → CP-FIS-425.
15. Reincorporar sola una aplicación de una global cancelada → CP-FIS-421.
16. Leer empresa o sucursal del cuerpo de la petición → CP-FIS-426.
17. Meter sola una aplicación tardía en la global siguiente → CP-FIS-434.
18. Elegir la forma de pago al azar en un empate, o incorporar una aplicación pagada con saldo a favor → CP-FIS-441, 442, 429 (CP-FIS-428, sustituido).
19. (DEC-354) Tomar la forma de la global por la suma de formas del periodo → CP-FIS-440.
20. (DEC-354) Desempatar por orden del periodo sin preguntar, u ofrecer una forma no empatada o `99` → CP-FIS-441, 442, 448.
21. (DEC-354) Timbrar una global automática con empate, o bloquear ventas por ella → CP-FIS-443.
22. (DEC-354) Emitir una global en cero o con `99`, o confundir `fis.global.sin_cobros` (sin ningún cobro) con `fis.global.sin_documentos` (cobros todos excluidos) → CP-FIS-444.
23. (DEC-354) Incorporar una operación pendiente de cobro o tomar su forma, o listar (o no listar) la crédito sin cobros según el modo equivocado → CP-FIS-445a, 445b.
24. (DEC-354) Aceptar el desempate sin el permiso, o tomar el usuario del cuerpo, o no escribir la bitácora → CP-FIS-446, 452.
25. (DEC-354) Convertir la `tarjeta` histórica a `04` o `28` sin elección, o aceptar `01` para ella → CP-FIS-447, 454.
26. (DEC-354) Medir la venta a crédito por su total en vez de lo cobrado en el periodo → CP-FIS-449.
27. (DEC-354) Detener todas las partes (o las ventas) por un empate, o exigir una acción técnica para continuar → CP-FIS-450.
28. (DEC-354) Depender del orden de inserción o de lectura para elegir la forma → CP-FIS-451.
29. (DEC-354) Repetir un importe entre globales al sumar abonos parciales → CP-FIS-453.
30. (DEC-354) Timbrar con saldo a favor o con una clave propia de anticipo → CP-FIS-455.
31. (DEC-356) **Rechazar el abono por motivo fiscal**: que `InformarAbonoAsync` devuelva un resultado o lance una excepción que revierta el abono por una venta sin clasificar, una línea no distribuible, una forma sin resolver u otra causa fiscal → CP-FIS-477.
32. (DEC-356) Bloquear el cobro con FIS deshabilitado, o no recuperar el abono al habilitarse → CP-FIS-478.
33. (DEC-356) Leer `pos_pago` desde FIS o FIN en vez de C8, o fallar el abono porque C8 no encuentra filas → CP-FIS-480.

**Casos DEC-356** (borrador; integración con el simulador, datos inventados):

| Caso | Pasa si |
|---|---|
| CP-FIS-477 | Abono de 400.00 a una venta `sin_clasificar`, a una línea con dos impuestos y a una venta de otra sucursal: los tres abonos quedan registrados en FIN (filas y evento `fin.abono.registrado`), sus aplicaciones en FIS con `requiere_atencion` y el aviso `fis.cobros.atencion`; ninguna respuesta de error al cobrar |
| CP-FIS-478 | Con FIS deshabilitado se cobran tres abonos sin error y FIN no guarda estado fiscal; al habilitarse, `POST /aplicaciones/recuperar` registra las tres aplicaciones una vez (dos corridas: sin duplicar) |
| CP-FIS-480 | Abono por `POST /pos/cobros` con dos formas: dentro de la transacción C8 no encuentra filas (orden actual de POS) y la aplicación queda sin formas; al armar la global, C8 devuelve las dos formas y la global usa la de mayor importe (DEC-354); ningún módulo lee `pos_pago` salvo POS (prueba de arquitectura) |

## 11. Plan técnico

### 11.1 Piezas

- `Fiscal.Dominio/Cobros/DistribucionDeCobros.cs` (función pura, §6.3) y su validador.
- `Fiscal.Aplicacion/Cobros/` (registro de C7 operación 3, recuperación, consulta e historial, conciliación).
- `Fiscal.Aplicacion/Globales/SeleccionDeGlobal.cs` y `FacturaGlobal.cs` (selección y emisión con cobros).
- `Finanzas.Contratos/FacturacionDeVentas.cs` (operación 3), lectura de abonos para integración y C8; `Finanzas.Aplicacion/Abonos.cs` (llamada y orden de bloqueos); POS: implementación de C8.
- Migración de FIS (§4); `TablaDeModulos.cs` solo si cambia la fila `fis` (ya opcional de `fin` por IT-1348).
- **No cambia VEN** (regla dura 2). FIN no gana términos fiscales (`arquitectura-modular.md` §2 regla 4).

### 11.2 Propuesta de fichas — **NO LANZAR** (sin número; las numera y aprueba el coordinador)

| Orden | Ficha propuesta | Alcance | Reservas probables | Depende de |
|---|---|---|---|---|
| 0 | IT-1238 (PR 1031) | Orden de bloqueos | La suya | — (se fusiona primero, DEC-353 punto 14 i) |
| 1 | **FIS-COB-1 Distribución** (compleja, dinero) | `DistribucionDeCobros` puro, validador y CP-FIS-400 a 405; noción de pendiente por línea | `Fiscal.Dominio/Cobros/` (nuevo), `PRU/Unitarias/Fiscal/DistribucionDeCobrosPruebas.cs` (nuevo) | Esta especificación aprobada; disjunta de IT-1238, puede ir en paralelo |
| 2 | IT-1348 reescrita | Descuento sobre lo pendiente, usando FIS-COB-1 | La suya (§13 de la ficha) | IT-1238, FIS-COB-1, resumen de DEC-353 aprobado |
| 3 | **FIS-COB-2 C7 operación 3** (compleja) | `InformarAbonoAsync`, tablas §4.1, recuperación, C8, eventos; CP-FIS-411 a 413, 420, 427, 431 a 433 | `Finanzas.Contratos/FacturacionDeVentas.cs`, `Finanzas.Aplicacion/Abonos.cs`, `Fiscal.Aplicacion/Cobros/` (nuevo), POS: implementación de C8 (archivo nuevo y registro), `database/migrations/fis/` (una nueva), pruebas nuevas | IT-1348 reescrita (mismos archivos de FIN y C7: **no en paralelo**); especificación de pendientes fiscales (d) aprobada, o al menos su tabla de clasificación |
| 4 | IT-1324 → IT-1339 → IT-1354 | Línea de CORE, folios `RFX` | Las suyas | Independiente; **IT-1354 fusionada antes de FIS-COB-3** (DEC-353 punto 14 iv) |
| 5 | **FIS-COB-3 Global por cobros** (compleja, dinero) | Selección y emisión con cobros, conceptos por clase, reversas y cancelación, conciliación, rutas §5.3; CP-FIS-410, 414 a 426, 430, 435 a 437 | `Fiscal.Aplicacion/Globales/SeleccionDeGlobal.cs`, `FacturaGlobal.cs`, `ValoresDeLaGlobal`, `Fiscal.Api` (rutas), `IRestriccionesDeDocumento` de FIS, pruebas | FIS-COB-2, IT-1354 |
| 6 | **FIS-COB-4 Pantallas** (Angular) | Historial de cobros, pendientes y atención, conciliación | `src/frontend/…/fiscal/` | FIS-COB-3 |

Encender `fis.facturar_credito` solo después de SPEC-FIS-003, esta, la de pendientes fiscales, la certificación y DEC-311 (DEC-353 punto 14 vi).

## 12. Preguntas abiertas

**Antes «para el contador»; todas cerradas por DEC-360** (respuestas del 30-dic y resolución (c), regla por omisión parametrizable; se comprueban en la certificación con sus CP-FIS). Ninguna queda pendiente del contador. Toda marca «PROPUESTA — pendiente de validación del contador» de esta especificación (§6.2, §6.3, §6.4, §6.6) queda cerrada igual, como regla por omisión.
1. El algoritmo de distribución de §6.3 (proporcional al pendiente con impuesto por clase, mayor residuo, base a centavos e impuesto por diferencia) y el **cierre** del paso 5 (A) frente al redondeo independiente (B). **Cerrada (DEC-360 c):** §6.3 con cierre (A) y mayor residuo.
2. Un concepto por (aplicación, tasa) y `NoIdentificacion` = folio de la venta o del recibo de abono. **Cerrada por DEC-360 (1)** (respuesta 31): folio de la venta; concepto por (aplicación, `ObjetoImp`, impuesto/factor/tasa).
3. Forma de pago de la global cuando mezcla ventas de contado y cobros, y de un abono pagado con varias formas. **Cerrada (DEC-354 y DEC-360 c):** la del comprobante de mayor importe; en el abono, la de mayor importe; empate, la elige una persona.
4. Reversa de un abono ya incorporado a una global timbrada: caminos (a), (b) o (c) de §6.6. **Cerrada (DEC-360 c):** camino (b): cancelar la global con motivo 02 y reemitirla sin ese cobro.
5. Cobros con fecha en un periodo cuya global ya se emitió (§6.4). **Cerrada (DEC-360 c):** se listan y nunca entran solos al periodo siguiente.
6. Abonos anteriores a la habilitación de FIS (DEC-353 punto 10). **Cerrada (DEC-360 c):** no generan comprobante y se listan (`en_espera`).
7. Saldos iniciales de cartera y anticipos (SPEC-FIN-001 §15.13). **Cerrada (DEC-360 c y 5):** los saldos iniciales no generan comprobante y se listan; los anticipos, D5.
8. Abono pagado con saldo a favor (aplicación de FIN `saldoFavor`): si es cobro para la global y con qué forma. **Cerrada por DEC-360 (5)** (respuesta 9): sí, con clave 17.
9. Devolución de una venta a crédito de público en general con parte incorporada (pregunta 21 del cuestionario): se propone que la devolución reduzca primero lo pendiente de incorporar y solo el excedente requiera egreso. **DEC-357 (decisión de Ortega, borrador):** el egreso no excede lo incorporado que corresponda a la devolución; lo nunca incorporado se ajusta en cuentas por cobrar, sin egreso; con varias globales, reparto proporcional con truncado y mayor residuo (propuesta). Pendiente del contador: pregunta 40B. **Cerrada por DEC-360 (4)** (respuesta 40B): primero la cuenta por cobrar; el excedente con egreso hasta lo incorporado; un egreso por global, proporcional a lo documentado en cada una, mayor residuo; relación 01; no se reparte por meses de pago.

**Regularización — sección pendiente (DEC-353 punto 12; preguntas 17 y 21 del cuestionario y la pregunta nueva de DEC-353).** No se escribe ni se programa hasta la respuesta. Requisito fijo: no duplicar importes ya incluidos en globales. Mientras tanto **se impide y se explica** (422 `fis.regularizacion.pendiente_del_contador`). Rutas descritas para que el contador elija:
- **Ruta (a) — cancelar y reemitir:** cancelar la global o las globales que incluyen cobros de la venta con el motivo que corresponda, reemitirlas sin esos importes (las aplicaciones de la venta salen de ellas) y emitir la factura nominativa de la operación. Efecto en el sistema: las aplicaciones pasan a la factura nominativa; reabre periodos cerrados; requiere que las demás ventas de esas globales se reincorporen sin cambio.
- **Ruta (b) — egreso a la global y factura nominativa:** emitir un egreso a la global (o a cada global) por los importes ya incluidos de esa venta y la factura nominativa. Efecto: las globales no cambian; las aplicaciones quedan relacionadas con la global, el egreso y la nominativa, sin contarse dos veces en la conciliación.
- **Variables que el contador aclara:** si cambia la respuesta con el periodo de la global ya cerrado, o con saldo todavía por cobrar (en ese caso la nominativa sería `PPD` con complementos por los abonos siguientes, SPEC-FIS-003).

**Reordenada por DEC-355 (2026-12-30; borrador: requiere validación del contador antes del timbrado productivo).** Lo anterior queda como historia y no se borra. Criterio de Ortega:
- La **ruta (a)** es el **procedimiento general**: cancelación con motivo 04 (pregunta frecuente 10 de cancelación 2026 del SAT, S9 de SPEC-FIS-001) y reexpedición de **cada** global afectada sin los importes de la venta, nominativo y relaciones registradas.
- La **ruta (b)** pasa a **alternativa**: solo en los casos que fiscalmente correspondan y con autorización de Ortega y del contador registrada; en el plazo vencido del motivo 04, su caso conocido, con autorización de Ortega y del contador, que el sistema calcula y muestra sin fijar plazos propios (pendiente del contador).
- **Varias globales:** se consultan todos los abonos y se regularizan todos los periodos afectados, no solo el último. Un importe se excluye una sola vez (BR-FIS-002). Cada global afectada se cancela y reexpide, y el nominativo y sus complementos cuadran al centavo con lo cobrado.
- **Bloqueo:** el tratamiento de los pagos anteriores (nominativo más complementos, SPEC-FIS-003) no se inventa. La regularización de una venta con filas `cobro` activas responde 422 `fis.regularizacion.pendiente_del_contador` hasta que lo apruebe el contador y lo valide el PAC (CP-FIS-423, CP-FIS-468).
- **Primera versión:** propuesta y registro manual, con regularizaciones del mismo periodo agrupadas, permiso `fis.regularizacion.autorizar` (propuesto), cierre solo con confirmación y estado «regularización incompleta». Detalle, rutas y pruebas (CP-FIS-460 a 476): SPEC-FIS-001, «Enmienda DEC-355»; ficha IT-1359.
- **Pregunta 9 de arriba (devolución con parte incorporada):** se mantiene como pregunta; los casos A, B y C de DEC-355 punto 4 la enmarcan (pregunta 40 del cuestionario).

**Cerrada por DEC-360 (2026-12-30; respuestas 37, 38, 39, 41 y 22 del contador).** Lo anterior queda como historia. **La ruta (b) se retira:** el egreso no sustituye a la cancelación 04 cuando se pretende emitir la nominativa; con el plazo del 04 vencido se bloquea toda la regularización (`fis.regularizacion.plazo_vencido`) y la global sigue vigente. Queda solo la **ruta (a)**: cada global afectada se cancela con motivo 04 y se reexpide sin relacionados, agrupada por periodo (grupo `abierto` → `congelado` → `en_ejecucion` → `concluido` o `incompleto`); una venta con cobros en varios periodos es una regularización padre con un grupo por periodo. Variables del contador resueltas: el cierre del periodo no cambia el criterio; con saldo, nominativa `PPD` y un complemento por cobro anterior; sin saldo, `PUE`. Se retira el bloqueo `fis.regularizacion.pendiente_del_contador` (CP-FIS-423 y CP-FIS-468 sustituidos por CP-FIS-530 y 541). Detalle: SPEC-FIS-001, «Enmienda DEC-360» §2, §3 y §6.

**Para Ortega:**
10. ~~C8~~ **Aprobado (DEC-356 punto 4).**
11. ~~Que `InformarAbonoAsync` nunca rechace el abono por motivos fiscales.~~ **Aprobado (DEC-356 punto 2).** La reversa solo se bloquea con un CFDI en vuelo (`en_proceso`).
12. La especificación de pendientes fiscales y clasificación (DEC-353 punto 13 d) es **SPEC-FIS-005** (borrador, DEC-356); es requisito de FIS-COB-2: sin ella aprobada todo cobro queda `sin_clasificar`.
13. ~~Agrupar y sustituir el `P`~~ **Decidido (DEC-356 punto 1):** `por_abono` como modo inicial y sin sustitución.
14. Orden único de bloqueos: toda ruta que cambie una `fis_aplicacion` toma primero `ven_documento` (§5.1).

**Nota DEC-359 (2026-12-30, borrador):** pregunta 30 del cuestionario. Varios abonos de una misma venta en el periodo con formas distintas **no se suman** (DEC-354 (3 bis), «no se programa»): si ese comprobante resulta el de mayor importe, la global (o la parte) queda «pendiente de elegir forma» y el responsable elige una de las formas usadas en esos abonos, con `fis.global.elegir_forma_pago` y bitácora (CP-FIS-522, SPEC-FIS-001 «Enmienda DEC-359»). La suma por clave se programa solo si el contador la acepta.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega | — | Pendiente |
| Contador (criterio fiscal, antes del timbrado productivo) | — | Pendiente |
