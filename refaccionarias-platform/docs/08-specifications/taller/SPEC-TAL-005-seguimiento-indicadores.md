# SPEC-TAL-005 — Lo que el taller entrega a CRM y a REP en E2

| | |
|---|---|
| Módulo | TAL (implementa puertos que consumen CRM y REP) |
| Entrega | E2 |
| Estado | **Aprobada** (dueño del producto, 2026-12-04, DEC-209, D18), con P1 a P7 como se recomiendan y OC-29 a OC-32. No autoriza programar: DEC-182 sigue vigente |
| Depende de | SPEC-TAL-001 a 004, SPEC-CRM-001 (§2 y §6.1, puerto `IDocumentosPorSeguir`), SPEC-REP-001 (fila «Indicadores de taller») |
| Decisiones | DEC-036, DEC-182, DEC-208, DEC-209 |

## 1. Objetivo

Cerrar dos huecos de E2 que ninguna de las cuatro especificaciones del taller ni el orden de construcción (SPEC-TAL-001 §H) cubren: US-CRM-004 (seguimiento de presupuestos no autorizados y trabajos recomendados) y US-REP-005 (indicadores básicos del taller). Las dos historias son de E2 (`historias-usuario.md`, «Entrega 2») y sus módulos ya las declaran, pero piden a TAL un contrato que TAL no tiene especificado.

## 2. Alcance

Incluye: la implementación por TAL del puerto ya construido `Terceros.Contratos.IDocumentosPorSeguir` para dos fuentes (presupuestos y recomendaciones); el contrato `Taller.Contratos.IConsultasTaller` que SPEC-REP-001 §11 nombra, para los indicadores 1, 2, 10 y 12 de `06-modules/taller/README.md` §8.

No incluye: pantallas de CRM o REP (son de su módulo y de su especificación); tareas automáticas de CRM a partir de eventos del taller (P3; DEC-209, D19); bandeja de avisos (V1; DEC-209, D17); los demás indicadores (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CRM-006, FR-REP-007, FR-TAL-050 (básicos) |
| Reglas | BR-CRM-004, BR-REP-001, BR-CORE-001, BR-CORE-002 |
| Historias | US-CRM-004, US-REP-005 |
| Criterios | CP-CRM-51, CP-REP-54 |

## 4. Entidades y modelo de datos

Sin tablas nuevas. Lee solo tablas de TAL: `tal_orden`, `tal_orden_evento`, `tal_presupuesto` (versiones), `tal_presupuesto_linea`, `tal_orden_linea`, `tal_hallazgo`. El índice de tablero de `tal_orden` (`empresa_id, sucursal_id, estado, fecha_prometida, id`) ya sirve a 5.1 y 5.2. Ningún módulo lee estas tablas: CRM y REP llaman a los contratos de abajo.

## 5. Contratos

### 5.1 `IDocumentosPorSeguir`, dos implementaciones en TAL

El puerto existe (`Terceros/Terceros.Contratos/DocumentosPorSeguir.cs`): sin sesión, de solo lectura, recibe empresa, sucursal y alcance como datos. TAL lo registra dos veces solo si el módulo `tal` está habilitado; si no, la sección no aparece en CRM (SPEC-CRM-001 §2, punto 3).

| Miembro | Presupuestos | Recomendaciones |
|---|---|---|
| `Modulo` | `tal` | `tal` |
| `Tipo` | `tal.presupuesto` | `tal.recomendacion` |
| `Titulo` | «Presupuestos de taller» | «Trabajos recomendados» |
| Qué lista | Versión vigente de órdenes en `presupuestada` y de complementarios **enviados y sin respuesta**; en `rechazada`, la última versión | Hallazgos con `clase = recomendacion` sin atender (`POST /hallazgos/{id}/atender` no aplicado), de órdenes en cualquier estado |
| `Id` | Id de la versión del presupuesto | Id del hallazgo |
| `Folio` | Folio de la orden y número de versión | Folio de la orden y número de hallazgo |
| `TerceroId` | Cliente de la orden (P1) | Cliente de la orden (P1) |
| `ResponsableId` | Asesor que envió la versión (P2) | Asesor de la orden (P2) |
| `Importe` / `Moneda` | Total de la versión, con impuestos, tal como lo calculó VEN (K8) | Suma de las líneas rechazadas que citan el hallazgo en la última versión que rechazó líneas suyas (una versión posterior sin ellas no lo cambia; DEC-265); 0.00 si ninguna (P4) |
| `VigenteHasta` | Vigencia de la versión | `null` |
| `Estado` | `presupuestada`, `vencida`, `rechazada` | `pendiente` |
| `PermisoRequerido` | `tal.presupuesto.elaborar` | `tal.presupuesto.elaborar` |
| `PermisoVerTodos` | `tal.orden.consultar_todas` (SC-024, anexo A); no se crea aquí | El mismo |

- **Vistas.** `Abiertos`: presupuestos sin respuesta y recomendaciones pendientes. `PorVencer` y vencidas: solo presupuestos, por `VigenteHasta` contra `Hoy` de la sucursal. Las recomendaciones no vencen.
- **`CierresAsync`** (solo presupuestos; recomendaciones devuelve ceros). Según P5: `Convertidos` = versiones que pasaron a autorizadas (total o parcial) en el periodo; `Perdidos` = rechazos totales; `Vencidos` = versiones que vencieron sin respuesta.
- **Volumen.** Una consulta por página sobre el índice de tablero; meta igual a la de VEN en SPEC-CRM-001, probada con 20,000 órdenes como OC-20.

### 5.2 `Taller.Contratos.IConsultasTaller`

Mismo estilo que `IConsultasVentas` (SPEC-REP-001 §11): sin sesión, empresa y sucursal como datos, periodo con zona de la sucursal.

| Método | Indicador (`06-modules/taller/README.md` §8) | Devuelve |
|---|---|---|
| `OrdenesAbiertasAsync` | 1. Órdenes abiertas, por estado | Conteo por estado distinto de `entregada` y `cancelada` |
| `OrdenesTerminadasAsync(periodo)` | 2. Órdenes que pasaron a `terminada` en el periodo, desde `tal_orden_evento` | Conteo; una orden que vuelve a `terminada` (fila 17 de la tabla B) cuenta una vez (P6) |
| `PendientesDeAutorizacionAsync` | 10. Órdenes en `presupuestada` y complementarios **enviados y sin respuesta** | Número, importe y antigüedad en días desde el envío de la versión vigente |
| `CumplimientoDeFechasAsync(periodo)` | 12. Llegadas a `lista_entrega` en o antes de su fecha prometida ÷ las que tenían fecha prometida; una orden cuenta una sola vez, por su primera llegada a `lista_entrega` | Numerador, denominador y razón; sin denominador, `null`, no cero (P7) |

Las fórmulas son las del README, que las marca PROPUESTAS: las valida el negocio antes de la aceptación (CP-REP-54).

## 6. Iteraciones (en el orden de SPEC-TAL-001 §H)

| # | Contenido | Módulo | Depende de |
|---|---|---|---|
| OC-29 | Las dos implementaciones de 5.1 y sus pruebas con volumen | TAL | OC-13 (complementarios) y OC-11 (recomendaciones) |
| OC-30 | `IConsultasTaller` de 5.2 | TAL | OC-19 |
| OC-31 | Lado CRM de US-CRM-004 (SPEC-CRM-001, parte E2) | CRM | OC-29 |
| OC-32 | Lado REP de US-REP-005 (SPEC-REP-001, orden 6) y panel | REP e interfaz | OC-30 |

Todas complejas (DEC-104). OC-29 y OC-30 reservan `Modulos/Taller/**` y van en la fila del servidor del taller; OC-31 y OC-32 reservan su módulo y pueden ir en paralelo con TAL.

## 7. Pruebas de aceptación

- **PA-1.** Orden con versión enviada y vigente → aparece en «Presupuestos de taller» de quien la envió; al autorizarla, desaparece y cuenta como convertida.
- **PA-2.** Rechazo total con dos líneas sin hallazgo común → dos recomendaciones en «Trabajos recomendados»; atender una la quita (CP-CRM-51).
- **PA-3.** Usuario sin `tal.presupuesto.elaborar` → la fuente no se le ofrece. Usuario sin el permiso de ver todos → solo lo suyo.
- **PA-4.** Conjunto conocido de órdenes → los cuatro indicadores dan los valores esperados (CP-REP-54).
- **PA-5.** Datos de otra sucursal en la misma base → no aparecen (BR-CORE-002).

Mutaciones que deben morir: quitar el filtro de sucursal; contar dos veces una orden que vuelve a `terminada`; listar versiones reemplazadas; dividir entre cero en el indicador 12.

## 8. Preguntas resueltas

DEC-209 (D18): en P1 a P7 rige la recomendación escrita. P1 se revisa si la pregunta 7 del cuestionario agrega «quién paga».

- **P1.** ¿A quién se sigue: al dueño de la unidad o a quien paga? Recomendación: al cliente de la orden; si la pregunta 7 del cuestionario agrega «quién paga», a quien paga.
- **P2.** ¿Quién es el responsable del seguimiento? Recomendación: quien envió la versión; las recomendaciones, el asesor de la orden.
- **P3.** SPEC-CRM-001 §2, punto 4 prevé tareas automáticas al escuchar `tal.orden.rechazada` y `tal.recomendacion.registrada`, y SPEC-TAL-001 §F dice que en E2 no se reacciona a eventos dentro del servidor. Recomendación: en E2 no hay tareas automáticas desde el taller; la lista basta y la tarea se crea a mano desde ella (así lo pide CP-CRM-51).
- **P4.** Importe de una recomendación sin precio. Recomendación: 0.00 y la descripción; no se estima un precio.
- **P5.** Definición de convertido, perdido y vencido para presupuestos. Recomendación: la de 5.1.
- **P6.** Orden que vuelve a `terminada` por cancelación del documento. Recomendación: cuenta una sola vez en el periodo de su primera llegada.
- **P7.** Fecha prometida que cambia (es `DATETIME`). Recomendación: cuenta la vigente al llegar **por primera vez** a `lista_entrega`, comparada por fecha local de la sucursal; la bitácora conserva las anteriores.

## 9. Aprobación

| Quién | Fecha | Resultado |
|---|---|---|
| Dueño del producto | 2026-12-04 | Aprobada, con P1 a P7 y OC-29 a OC-32 (DEC-209, D18). DEC-182 sigue vigente |
