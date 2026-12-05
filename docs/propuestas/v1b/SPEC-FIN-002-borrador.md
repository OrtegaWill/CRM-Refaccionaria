# SPEC-FIN-002 — Documentos por pagar, pagos a proveedores y saldo a favor de proveedor

| | |
|---|---|
| Módulo | FIN |
| Entrega | V1 (ola V1-b) |
| Estado | **BORRADOR — no rige nada** (2026-12-05). Sigue las recomendaciones de `dudas-negocio.md` |
| Depende de | SPEC-TER-001 (proveedor), SPEC-CORE-002 (folios, autorizaciones, bitácora), SPEC-FIN-001 (patrones: libro de aplicaciones, candado, verificación) |
| La usa | SPEC-COM-002 borrador (documento del proveedor) |
| Decisiones | DEC-116 (MXN), DEC-207 (patrón de saldos iniciales), BR-FIN-003, BR-FIN-004 |

## 1. Objetivo

Saber cuánto se debe a cada proveedor y cuándo vence, registrar lo que se le paga y aplicar los saldos a
favor por devoluciones, con saldos que siempre se derivan de sus movimientos.

## 2. Alcance

Incluye: documento por pagar creado por COM desde el documento del proveedor (FR-FIN-007); pagos a
proveedores y su aplicación a documentos; reversa de un pago; saldo a favor de proveedor y su aplicación
(FR-FIN-008); fecha programada y lista de vencimientos (DN-19); estado de cuenta del proveedor; verificación
diaria; carga de saldos iniciales de proveedores (DN-17, última iteración).

No incluye: tesorería, cuentas y conciliación (FR-FIN-009, 010); anticipos a proveedor (DN-21); notas de
crédito sin devolución (DN-16); otra moneda (DN-23); pago centralizado entre sucursales (DN-22);
nada fiscal (regla dura 2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIN-007, 008 |
| Reglas | BR-FIN-003 (un pago no excede el saldo y se aplica a documentos concretos), BR-FIN-004 (saldos derivados); BR-CORE-003, 004; propuestas RP-FIN-01 a 05 (§7) |
| Historias | US-FIN-011 (dividida en US-FIN-011a, b, c, propuestas) |
| Casos de uso | UC-FIN-03 |
| Criterios | AC-V1B-11 a 18 (propuestos) |

## 4. Entidades y modelo de datos

Planeadas en `catalogo-tablas.md`: `fin_documento_pagar`, `fin_pago_proveedor`,
`fin_pago_proveedor_aplicacion` (S). **Nuevas, no están en el catálogo (T2):** `fin_saldo_favor_proveedor`,
`fin_saldo_favor_proveedor_aplicacion`, `fin_proveedor_candado`; y para DN-17 `fin_saldo_inicial_pagar_*`.
No se reutiliza `fin_saldo_favor`: es del cliente y se aplica a ventas (T3).

| Tabla | Columnas propuestas (además de id, empresa, sucursal, version, creado_por, creado_en) |
|---|---|
| `fin_documento_pagar` | `proveedor_id`, `origen_tipo`, `origen_id` (única), `folio_proveedor`, `fecha_documento`, `vence`, `fecha_programada` (nula), `importe`, `saldo` (derivado, misma transacción), `estado` (`abierto`, `saldado`, `cancelado`), `moneda` |
| `fin_pago_proveedor` | `folio` (serie `fin.pago_proveedor`), `proveedor_id`, `fecha_pago`, `forma_pago_id` (catálogo, DN-18), `referencia`, `importe`, `estado` (`vigente`, `revertido`), `reversa_operacion_id`, `reversa_motivo_id`, `reversa_autorizacion_id`, `reversa_en`, `observaciones` |
| `fin_pago_proveedor_aplicacion` | `documento_pagar_id`, `tipo` (`pago`, `saldoFavor`, `cancelacion`, `reversa`, `saldoInicial`), `origen_tipo`, `origen_id`, `importe`, `compensa_a_id` |
| `fin_saldo_favor_proveedor` | `proveedor_id`, `origen_tipo`, `origen_id` (única), `importe`, `saldo` (derivado) |
| `fin_saldo_favor_proveedor_aplicacion` | `saldo_favor_id`, `documento_pagar_id`, `importe`, `compensa_a_id`, `operacion_id` |
| `fin_proveedor_candado` | una fila por `(empresa, proveedor)`; toda operación sobre el dinero del proveedor la toma primero (patrón de `fin_cliente_candado`) |

## 5. Contratos

Convenciones de SPEC-FIN-001 §5.1 sin repetirlas (idempotencia e identificadores de la terminal, dos
decimales, «hoy» con la fecha local de la sucursal, sin `empresaId`/`sucursalId` en cuerpos, 405 en `PUT`,
`PATCH`, `DELETE` de lo confirmado, **ninguna ruta acepta `saldo`**, errores comunes). Dependencias: **FIN
solo depende de TER**; nunca llama a COM. COM llama a FIN por contrato dentro de su transacción.

### 5.1 Contrato en proceso `Finanzas.Contratos.IPorPagar` (lo llama COM)

| Firma | Efecto |
|---|---|
| `RegistrarDocumentoAsync(proveedorId, origen: { tipo, id }, folioProveedor, fechaDocumento, vence, importe, moneda)` → `{ documentoPorPagarId, saldo }` | Toma el candado del proveedor; valida proveedor con rol (TER); crea el documento `abierto`. Idempotente por `origen`; mismo origen con datos distintos: `fin.por_pagar.origen_con_datos_distintos`. Errores: `fin.por_pagar.proveedor_no_valido`, `core.datos_invalidos` (importe ≤ 0, `vence` < `fechaDocumento`) |
| `RegistrarSaldoFavorAsync(proveedorId, origen, importe)` → `{ saldoFavorId }` | Crea el saldo a favor. Idempotente por `origen` |
| `CancelarAsync(origen)` → `{ cancelado }` | Solo si el documento o saldo no tiene aplicaciones vigentes: `fin.por_pagar.con_aplicaciones` si las tiene. Documento: aplicación `cancelacion` por el saldo; saldo a favor: se marca cancelado sin borrar |
| `ConsultarAsync(origen)` → `{ id, importe, saldo, estado }` o nada | Lectura |

### 5.2 Rutas HTTP

| Operación | Ruta | Permiso |
|---|---|---|
| Documentos por pagar | `GET /fin/por-pagar?proveedorId&estado&vencidos&venceHasta&programadoHasta&pagina&tamano` (orden por `vence`); `GET /fin/por-pagar/{id}` (con aplicaciones) | `fin.cxp.administrar` (consulta para otros roles: DN-25) |
| Programar | `PUT /fin/por-pagar/{id}/programacion` `{ fechaProgramada \| null, version }`; no toca saldo | `fin.cxp.administrar` |
| Pagos | `POST /fin/pagos-proveedor`; `GET /fin/pagos-proveedor?proveedorId&desde&hasta&folio`; `GET /{id}` | `fin.cxp.administrar` |
| Reversa de pago | `POST /fin/pagos-proveedor/{id}/revertir` | `fin.cxp.administrar` + autorización |
| Saldos a favor | `GET /fin/saldos-favor-proveedor?proveedorId&conSaldo`; `POST /fin/saldos-favor-proveedor/aplicar` | `fin.cxp.administrar` |
| Estado de cuenta | `GET /fin/por-pagar/estado-cuenta/{proveedorId}?desde&hasta` | `fin.cxp.administrar` |

**Pago** (BR-FIN-003; UC-FIN-03; DN-18, DN-20)
- **Cuerpo:** `{ pagoId, proveedorId, fechaPago, formaPagoId, referencia?, importe, aplicaciones?: [ { documentoPorPagarId, importe } ], observaciones? }`. `fechaPago` ≤ hoy local (T5).
- **Aplicación:** sin `aplicaciones`, a los documentos abiertos del proveedor **de la sucursal de la sesión** (DN-22) del más antiguo al más reciente por `vence` (empate: fecha y luego id). Con `aplicaciones`, exactamente lo indicado, cada importe > 0 y ≤ saldo, y `Σ = importe`.
- **Pago mayor que lo que se debe: se rechaza** (UC-FIN-03): 422 `fin.pago_proveedor.excede_adeudo` con `adeudo` al nivel del error. No hay excedente ni anticipo (DN-21).
- **Concurrencia:** candado del proveedor, luego documentos por id `FOR UPDATE`; el cálculo es sobre saldos bloqueados. En modo explícito, un saldo que bajó → 422 `fin.pago_proveedor.excede_saldo` y no se guarda nada.
- **Guarda:** `fin_pago_proveedor` con folio, una aplicación `pago` por documento, saldo actualizado, bitácora, evento `fin.pago_proveedor.registrado`. **No mueve caja ni banco** (DN-18 A).
- **Responde 201:** `{ id, folio, proveedorId, importe, formaPago, referencia, aplicaciones: [ { documentoPorPagarId, folioProveedor, importe, saldoDespues } ], saldoProveedor }`.
- **Errores:** 409 `fin.pago_proveedor.ya_registrado`; 422 `fin.pago_proveedor.proveedor_no_valido`, `.sin_adeudo`, `.excede_adeudo`, `.excede_saldo`, `.documento_no_es_del_proveedor`, `.forma_no_valida`.

**Reversa de pago** (pago capturado por error)
- **Cuerpo:** `{ operacionId, motivoId, version, autorizacionId? }`. Total, nunca parcial. 428 `accion: "fin.cxp.autorizar_reversa"` (propuesto), `documentoTipo: "fin.pago_proveedor"`, `valorSolicitado` el importe, `limiteUsuario: 0`, `motivoRequerido: true`; otra persona (BR-CORE-011).
- **Efecto:** una aplicación `reversa` por cada aplicación del pago (`compensa_a_id`), saldos suben, pago `revertido`. 409 `fin.pago_proveedor.ya_revertido`. Evento `fin.pago_proveedor.revertido`.

**Aplicar saldo a favor** (FR-FIN-008, DN-14)
- **Cuerpo:** `{ operacionId, saldoFavorId, documentoPorPagarId, importe }`; mismo proveedor y sucursal; `importe ≤ saldo` de los dos: 422 `fin.saldo_favor_proveedor.insuficiente` o `fin.por_pagar.excede_saldo`. Aplicación `saldoFavor` en el documento y fila en `fin_saldo_favor_proveedor_aplicacion`. Evento `fin.saldo_favor_proveedor.movido`. Reversa: `POST /fin/saldos-favor-proveedor/aplicaciones/{id}/revertir` con la misma autorización de reversa (T6).

**Estado de cuenta:** `{ proveedor, desde, hasta, saldoInicial, movimientos: [ { fecha, tipo: "cargo"|"pago"|"saldoFavor"|"cancelacion"|"reversa", documento, referencia, cargo, abono, saldo } ], saldoFinal, documentosAbiertos: [ { id, folioProveedor, fechaDocumento, importe, saldo, vence, diasVencido, fechaProgramada } ], saldosFavor: { saldo } }`. Sin antigüedad por rangos (fuera de V1-b).

### 5.3 Eventos (propuestos, T4)

`fin.documento_pagar.registrado`, `.cancelado`; `fin.pago_proveedor.registrado`, `.revertido`;
`fin.saldo_favor_proveedor.movido`; `fin.documento_pagar.programado`. Cuerpos análogos a los de SPEC-FIN-001
(`AplicacionDeEvento` con `documentoPorPagarId`). Con ellos se reconstruye el saldo de cada proveedor:
`Σ documentos − Σ aplicaciones`.

## 6. Flujos

1. COM registra la factura del proveedor → `RegistrarDocumentoAsync` en su transacción → documento `abierto`.
2. El administrativo programa fechas y consulta vencimientos.
3. Paga: el pago se aplica a documentos; el saldo baja; si llega a cero, `saldado`.
4. COM registra la nota de crédito de una devolución → saldo a favor; el administrativo lo aplica a un documento.
5. Error de captura: reversa autorizada del pago o de la aplicación; cancelar el documento solo sin aplicaciones.

## 7. Reglas propuestas

- **RP-FIN-01.** El saldo de un documento por pagar = importe − Σ aplicaciones vigentes; nunca se escribe por ruta (BR-FIN-004).
- **RP-FIN-02.** Un pago se aplica solo a documentos del mismo proveedor y sucursal y no excede lo que se debe (BR-FIN-003, UC-FIN-03).
- **RP-FIN-03.** Un documento por pagar por documento del proveedor (llave única en el origen).
- **RP-FIN-04.** La reversa de un pago o de una aplicación de saldo a favor exige autorización de otra persona y es total.
- **RP-FIN-05.** Un documento con aplicaciones vigentes no se cancela.

## 8. Excepciones y recuperación

- **Respuesta perdida:** `GET /fin/pagos-proveedor/{pagoId}`: 200 es que el pago y sus aplicaciones quedaron; 404 que no. Mismo `pagoId` con clave nueva → 409 con el registro. Lo mismo para la reversa (`estado: "revertido"`) y la aplicación (`operacionId`).
- **Concurrencia:** dos pagos al mismo proveedor se serializan en el candado; nunca queda saldo negativo. COM y un pago sobre el mismo documento: COM bloquea sus compras y luego FIN el candado del proveedor; el pago toma solo el candado: sin ciclo.
- **Verificación diaria:** como `fin_verificacion` de E1: compara `saldo` guardado contra su libro, detecta y reporta, nunca corrige.

## 9. Seguridad

| Permiso | Estado | Roles propuestos (DN-25) |
|---|---|---|
| `fin.cxp.administrar` | existe (`permisos.md`: administrador y administrativo) | sin cambio |
| `fin.cxp.autorizar_reversa` | nuevo | administrador; otros, lo decide el negocio |
| `fin.cxp.consultar` | nuevo, opcional (DN-25) | gerente, comprador, dirección, si el negocio lo quiere |

Bitácora: cada documento, programación (valor anterior y nuevo), pago, aplicación, reversa y cancelación.

## 10. Pruebas

Unitarias: aplicación por antigüedad; saldo derivado. Integración: documento por contrato idempotente;
pago a varios; pago excedido rechazado; dos pagos concurrentes al mismo documento (nunca negativo); reversa con
y sin autorización y por el mismo usuario; saldo a favor aplicado y revertido; cancelar con y sin aplicaciones;
FIN deshabilitado desde COM; verificación diaria. Mutaciones (dinero, DEC-110): `≤` del saldo, orden de
antigüedad, signo de la reversa. Volumen: 50,000 documentos y 100,000 aplicaciones en estado de cuenta.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Migraciones | `fin/0007` documento por pagar, candado, saldo a favor de proveedor; `fin/0008` pagos y aplicaciones, serie `fin.pago_proveedor`, catálogo de formas de pago a proveedor sin semilla; `fin/0009` saldos iniciales de proveedores |
| Contratos | ofrece `IPorPagar` (nuevo, en `Finanzas.Contratos`); usa `ITerceros`, `IFolios`, `IAutorizaciones` |
| Rutas | grupos `PorPagar`, `PagosProveedor`, `SaldosFavorProveedor` |
| Interfaz | carpeta `app/credito` (área de FIN): por pagar y vencimientos, pago, reversa, saldo a favor, estado de cuenta del proveedor |
| Orden | contrato y documento → pagos y reversa → saldo a favor, programación, estado de cuenta, verificación → saldos iniciales |

## 12. Preguntas abiertas

Negocio: DN-09 a DN-23, DN-25. Técnicas:

- **T1.** `IPorPagar` vive en `Finanzas.Contratos`; debe congelarse (contrato primero, L5) antes de que COM lo use.
- **T2.** Tablas nuevas, candado del proveedor y catálogo de formas de pago a proveedor (o reutilizar el catálogo `motivos`/uno de CORE si existe uno general): agregar al catálogo de tablas (SC).
- **T3.** No reutilizar `fin_saldo_favor` (cliente): un tercero puede ser cliente y proveedor y los saldos no deben mezclarse.
- **T4.** Eventos y rutas nuevas: agregar a `catalogo-api.md` al cerrar.
- **T5.** ¿Se admite `fechaPago` anterior a hoy (captura atrasada)? Recomendación: sí, hasta N días por parámetro; sin valor, solo hoy. Puede volverse duda de negocio.
- **T6.** Reversa de la aplicación de saldo a favor con el mismo permiso de autorización que la del pago.
- **T7.** Con FIN deshabilitado y documentos por pagar abiertos: proceso abierto que impide deshabilitar (patrón de `ProcesosAbiertos` de E1).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | — | Pendiente |
| Coordinador (plan técnico) | — | Pendiente |
