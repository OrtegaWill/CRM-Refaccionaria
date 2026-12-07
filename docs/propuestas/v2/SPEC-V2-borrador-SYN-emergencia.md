# SPEC-SYN-0xx — Modo emergencia: vender contra el central cuando cae el servidor de la sucursal

| | |
|---|---|
| Módulo | SYN (orquesta); VEN, POS, INV y CORE aportan sus contratos en modo central y en la conciliación |
| Entrega | V2 (después de V1-a operando) |
| Estado | **Trasladada** a `EXP/08-specifications/administracion/SPEC-SYN-005-modo-emergencia.md` (Aprobada, DEC-243; SC-035); este borrador ya no rige. Texto original: **Borrador — no rige nada** (2026-12-06). El número lo asigna el coordinador al trasladarla |
| Depende de | ADR-015 (borrador, sin aceptar); SPEC-SYN-001, SPEC-SYN-002, SPEC-SYN-003; SPEC-VEN-001; SPEC-POS-001; SPEC-INV-001; SPEC-CORE-001, 002 |
| Decisiones | DEC-085, DEC-086, DEC-093, DEC-140; ADR-012, ADR-016; supuestos sin confirmar: DV2-01 a DV2-09 |

## 1. Objetivo

Que la sucursal siga cobrando ventas de contado cuando su servidor no responde y hay internet, sin dos fuentes de verdad, y que todo quede en la sucursal al volver, sin duplicar.

## 2. Alcance

Incluye: activar y cerrar la emergencia; suspender la venta en la sucursal; sesión de PC y usuario contra el central; turno de emergencia; venta de contado con folio de la serie de emergencia; consulta de precio y última existencia; conciliación; tablero de estado en el portal.

No incluye: nivel 2, la terminal sin red (DV2-01); crédito, devoluciones, cancelaciones y factura en emergencia (ADR-015 punto 4); caída del central; taller.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-014 (hoy FUT; pasa a V2 si se acepta ADR-015); FR-SYN-013 solo como referencia; NFR-OFF-02 |
| Reglas | BR-SYN-004, 005; BR-CORE-003, 004, 006; BR-INV-001, 006; BR-VEN-004, 007, 008; BR-FIS-001, 002 |
| Historias | US-SYN-020 (reformulada), US-SYN-021 a 023 (propuestas) en `SPEC-V2-borrador-historias.md` |
| Criterios | AC-V2-30 a 37 (propuestos) |

## 4. Entidades y modelo de datos

Nuevas, nombres provisionales:

| Tabla | Vive en | Columnas (además de id, empresa, sucursal, creado_por, creado_en, version) |
|---|---|---|
| `syn_emergencia` | Central | `estado` (`emergencia`, `conciliando`, `cerrada`), `epoca`, `abierta_por`, `abierta_en`, `motivo`, `ultimo_latido_visto`, `cerrada_por`, `cerrada_en`, `resultado_verificacion` |
| `syn_emergencia_paso` | Central | `emergencia_id`, `paso` (1 a 5, ADR-015 punto 9), `estado`, `inicio`, `fin`, `detalle` |
| `syn_emergencia_local` | Sucursal | `emergencia_id`, `estado` (`ventaSuspendida`, `aplicando`, `aplicada`), `aplicado_hasta`; una fila activa a la vez |
| `core_serie_folio` (existe) | Ambos | Se agrega la marca `emergencia` y su prefijo propio por tipo de documento (DV2-05) |
| `core_credencial_central` | Central | Solo si DV2-06 = B: usuario, resumen de la credencial, segundo factor, estado |

Documentos de VEN y POS y movimientos de INV: se agregan `epoca` y `modo` (`normal`, `emergencia`) donde no existan. Ventas de emergencia en INV: `inv_movimiento` con marca `emergencia` y referencia al documento (BR-INV-003).

## 5. Contratos

Rutas del central (`/api/v1/syn/emergencia`), convenciones de `catalogo-api.md` §1; la sucursal y la empresa salen de la sesión, salvo en el portal, donde la sucursal es el recurso administrado y se valida contra los permisos del usuario.

| Operación | Ruta | Permiso |
|---|---|---|
| Estado de las sucursales | `GET /syn/emergencia` | `syn.estado.consultar` |
| Abrir | `POST /syn/emergencia` `{ sucursalId, motivo }` + segundo factor | `syn.emergencia.activar` |
| Pedir cierre y conciliar | `POST /syn/emergencia/{id}/cerrar` `{ motivo? }` | `syn.emergencia.activar` |
| Avance | `GET /syn/emergencia/{id}` | `syn.estado.consultar` |
| Sesión de PC en emergencia | `POST /syn/emergencia/sesion/desafio`, `/sesion` | Sin sesión; prueba de posesión (ADR-016) y credencial central |
| Venta, cobro y turno en emergencia | Las mismas rutas de VEN y POS servidas por el central en modo emergencia | Las de siempre, más `syn.emergencia.operar` |

Errores: 409 `syn.emergencia.activa` (la sucursal intenta confirmar con emergencia abierta); 409 `syn.emergencia.sucursal_en_linea` (latido reciente); 422 `syn.emergencia.operacion_no_permitida` (crédito, devolución, factura…); 422 `syn.emergencia.sin_existencia` (parámetro apagado); 409 `syn.emergencia.verificacion_con_diferencias`.

Eventos (sucursal ← central): `ven.documento.confirmado`, `pos.pago.registrado`, `pos.turno.abierto`, `pos.turno.cerrado`, todos con `modo: "emergencia"` y `epoca`. Orden nueva del central: `suspenderVenta` (lista cerrada de SPEC-SYN-002 §10).

## 6. Flujos

1. **Abrir:** gerente en portal → central comprueba falta de latido → crea `syn_emergencia`, época y orden `suspenderVenta` → bitácora. Misma transacción.
2. **Operar:** la PC abre la aplicación desde caché → detecta servidor caído (NFR-OFF-02) → ofrece «entrar en emergencia» si el central dice `emergencia` → firma desafío → usuario con credencial central → abre turno de emergencia → vende de contado.
3. **Venta:** igual a SPEC-VEN-001 y SPEC-POS-001 en una transacción del central (BR-VEN-008), con folio de la serie de emergencia, sin reserva ni salida de inventario; cada línea guarda copia de lo vendido (BR-VEN-007) y, si aplica, la marca `sinExistenciaConocida`.
4. **Volver:** la sucursal llama, recibe 409 o la orden y suspende la venta. Cierre y conciliación según ADR-015 punto 9.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Solo una emergencia abierta por sucursal | ADR-015 punto 1 | 409 |
| PC activa con clave pública replicada | ADR-016 | 403 `syn.pc.no_autorizada` |
| Usuario con `syn.emergencia.operar` en esa sucursal | BR-CORE-003 | 403 |
| Venta solo de contado | ADR-015 punto 4 | 422 |
| Sin existencia conocida suficiente y parámetro apagado | BR-INV-006 | 422 |
| Precio y descuento con la última versión publicada | BR-CAT-002, BR-VEN-004 | Normal |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Petición repetida | Idempotencia de siempre (ADR-011): mismo folio |
| Sucursal arranca desde respaldo durante la emergencia | Primero época (SPEC-SYN-002 §8.9), luego paso 3 |
| Conciliación interrumpida | Se reanuda en el paso registrado; cada aplicador es idempotente por identificador global |
| Diferencia en verificación | No se abre la venta; cola de revisión; decide una persona |
| La sucursal estaba viva y otras PCs vendían | La orden `suspenderVenta` las detiene en la siguiente llamada; lo vendido localmente sube en el paso 2 sin choque de folios (series distintas). Existencia posiblemente negativa: lista de negativos |
| Se pierde internet durante la emergencia | La PC no puede operar; papel |

## 9. Seguridad

- Acceso remoto con segundo factor para abrir y cerrar (DEC-086); credencial central de usuario (DV2-06).
- La contraseña de mostrador no sube; certificados fiscales no suben.
- CORS solo para los orígenes registrados de cada sucursal.
- Bitácora en el central de apertura, cierre, cada sesión y cada venta; viaja a la sucursal en la conciliación.
- Permisos nuevos: `syn.emergencia.activar` (alcance empresa), `syn.emergencia.operar` (alcance sucursal).

## 10. Pruebas

| Nivel | Casos mínimos |
|---|---|
| Integración | Abrir con latido reciente (rechazo); venta y cobro de emergencia; operación prohibida; conciliación completa; conciliación repetida (cero duplicados); verificación con diferencia |
| Concurrencia | Sucursal que vuelve mientras se vende en emergencia; dos cierres simultáneos |
| Seguridad | PC revocada; usuario sin permiso; origen no registrado |
| Extremo a extremo | Servidor apagado → venta en emergencia → servidor encendido → conciliación → kardex y corte cuadran |
| Mutaciones | Folio de emergencia, aplicación de salidas, verificación de totales (DEC-110) |

## 11. Plan técnico (orden propuesto)

1. Trabajador de servicio en la aplicación (pantallas; sin datos de negocio). 2. Estado de emergencia y orden `suspenderVenta` (SYN central y sucursal). 3. Sesión de emergencia (CORE y SYN central). 4. Serie de emergencia (CORE). 5. Venta, cobro y turno en modo central (VEN, POS). 6. Aplicadores de conciliación en la sucursal (VEN, POS, INV). 7. Verificación y portal (SYN-003). Todo complejo (DEC-104).

## 12. Preguntas abiertas

Negocio: DV2-01 a DV2-09 (`dudas-negocio.md`). Técnicas (decide el coordinador):
- **T-01.** No hay trabajador de servicio hoy. Recomendación: agregarlo solo para los archivos de la aplicación (cumple ADR-012).
- **T-02.** Identidad de la PC: aplicación en el origen de la sucursal con CORS (recomendada) o página del central con segunda activación de cada PC.
- **T-03.** Tiempo de vida de la orden `suspenderVenta` y qué ve el cajero de la sucursal mientras tanto.
- **T-04.** Columnas `epoca` y `modo` en documentos ya construidos: migración aditiva sin datos.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega (dueño del producto) | — | Pendiente |
