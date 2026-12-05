# SC-028 (borrador) — Taller: reglas BR-TAL, historias de E2 y precisiones de cancelación e indicadores

| | |
|---|---|
| Solicita | Coordinador (preparación de la ola T1; rama `doc/preparacion-t1`) |
| Fecha | 2026-12-05 |
| Tipo | cambio de regla (BR-TAL), estado de historias, corrección de documento |
| Urgencia | antes de OC-06 (H-08 la bloquea) |
| Estado | **Borrador, sin aplicar.** El número es provisional: lo fija el coordinador al registrarla (hoy el último es SC-027) |
| Decisión | DEC-224: H-08 A, H-09 A, H-10 A. No levanta DEC-182: se levanta al cierre de la Ola 1 (DEC-222, D-4) |

Fuente de las redacciones: `docs/hallazgos/2026-12-05-taller-cotejo.md` §1 (C-8, C-13 a C-16 y la tabla
«Reglas BR-TAL que quedaron cortas») y `docs/borradores/taller-ola0-tecnicas-historias.md` §2 (C-13).
C-1 a C-7 y C-9 a C-12 ya se aplicaron con IT-301 y no están aquí. Textos «actual» copiados de
`origin/main` (`cd0dd43b`). `EXP/` = `refaccionarias-platform/docs/`.

## Qué se pide cambiar y por qué

Las especificaciones aprobadas del taller (SPEC-TAL-001 a 005) ya aplican lo que aquí se escribe; los
documentos de alrededor quedaron atrás. El dueño del producto aprobó las tres cosas en DEC-224:
- **H-08 A:** ajustar BR-TAL-011, 012, 013 y 015 y pasar a CONFIRMADO las BR-TAL que la especificación
  aprobada ya aplica, salvo BR-TAL-016 (V1).
- **H-09 A:** la aprobación de las historias se sigue de haber aprobado su especificación, con constancia
  en esta solicitud.
- **H-10 A:** cancelar «con motivo; quien no puede cancelar solo, además con autorización» (C-8) y las
  tres precisiones de SPEC-TAL-005 (C-14, C-15, C-16), con las redacciones del cotejo §1.

## A. `EXP/02-requirements/reglas-negocio.md` §12 (H-08)

### A.1 Texto de cuatro reglas

| Regla | Actual | Propuesto |
|---|---|---|
| BR-TAL-011 | Cierre técnico: todas las líneas autorizadas están realizadas o canceladas con motivo; no hay reservas vivas; el consumo está conciliado; el control de calidad está aprobado | Cierre técnico: todas las líneas autorizadas están realizadas o canceladas con motivo; no hay reservas vivas; el consumo está conciliado; el control de calidad está aprobado. Una orden rechazada, sin trabajo ejecutado, se cierra sin control de calidad |
| BR-TAL-012 | Cada línea a cobrar de una orden pasa una sola vez a un documento comercial | Cada **cantidad** a cobrar de una línea está en un solo documento vigente |
| BR-TAL-013 | La unidad se entrega solo con el documento pagado, con crédito aprobado o con autorización expresa de entrega con saldo | La unidad se entrega solo con el documento pagado, con crédito aprobado o con autorización expresa de entrega con saldo, o cuando el cierre no generó documento porque no hay nada que cobrar |
| BR-TAL-015 | La garantía nace en la entrega. Una reclamación abre una orden nueva de tipo garantía ligada a la original | La garantía nace en la entrega. Una reclamación abre una orden nueva de tipo garantía ligada a la original (reclamación y orden ligada: V1; en E2, orden de tipo cliente) |

Por qué: BR-TAL-011 choca con la fila 15 del modelo común B (rechazada → terminada sin calidad);
BR-TAL-012, con el cobro complementario y el nuevo cierre tras cancelar el documento; BR-TAL-013, con el
cierre `sin_cobro`; BR-TAL-015, con E2, donde la API rechaza el tipo `garantia` (SPEC-TAL-001 §D).

BR-TAL-012 ya está CONFIRMADO (DEC-051): el cambio de texto lo aprueba H-08 y no cambia su estado.

### A.2 Estado de las reglas

| Regla | Actual | Propuesto |
|---|---|---|
| BR-TAL-002, 004, 011, 013, 015, 017, 018, 019, 020, 021 | PROPUESTO | CONFIRMADO (DEC-224, H-08) |
| BR-TAL-016 | PROPUESTO (aplica a V1) | Sin cambio |

La columna «Origen» no cambia; se agrega la decisión en la de estado.

## B. Cancelación de la orden (H-10, C-8)

| Documento y lugar | Actual | Propuesto |
|---|---|---|
| `EXP/02-requirements/requisitos-funcionales-giro.md`, FR-TAL-014, descripción | Cancelar con motivo y autorización; liberar reservas; exigir devolución o declaración de lo consumido | Cancelar con motivo; quien no puede cancelar por sí mismo, además, con autorización; liberar reservas; exigir devolución o declaración de lo consumido |
| `EXP/07-backlog/historias-taller.md`, US-TAL-026, historia | Como asesor quiero cancelar una orden con motivo y autorización, liberando reservas, para cerrar los casos que no continúan | Como asesor quiero cancelar una orden con motivo (y, si no puedo cancelar por mí mismo, con autorización), liberando reservas, para cerrar los casos que no continúan |
| `EXP/02-requirements/criterios-aceptacion.md`, AC-TAL-19, paso «Cuando» | Cuando se cancela con motivo y autorización | Cuando se cancela con motivo (y con autorización, si quien cancela no puede hacerlo por sí mismo) |

Coincide con SPEC-TAL-001 §6.1 (Cancelar, paso 4), `permisos.md` §3.4 (`tal.orden.cancelar`: jefe sin
límite, asesor con límite 0) y DEC-209, D5. El estado de FR-TAL-014 (PROPUESTO) no lo toca esta
solicitud.

## C. SPEC-TAL-005 (H-10, C-14 a C-16)

Archivo: `EXP/08-specifications/taller/SPEC-TAL-005-seguimiento-indicadores.md`.

| # | Lugar | Actual | Propuesto |
|---|---|---|---|
| C-14 | §5.1, fila «Qué lista», columna Presupuestos | Versión vigente de órdenes en `presupuestada` y de complementarios pendientes; en `rechazada`, la última versión | Versión vigente de órdenes en `presupuestada` y de complementarios **enviados y sin respuesta**; en `rechazada`, la última versión |
| C-14 | §5.2, fila `PendientesDeAutorizacionAsync`, columna Indicador | 10. Órdenes en `presupuestada` y complementarios pendientes | 10. Órdenes en `presupuestada` y complementarios **enviados y sin respuesta** |
| C-15 | §5.2, fila `CumplimientoDeFechasAsync(periodo)`, columna Indicador | 12. Llegadas a `lista_entrega` en o antes de su fecha prometida ÷ las que tenían fecha prometida | 12. Llegadas a `lista_entrega` en o antes de su fecha prometida ÷ las que tenían fecha prometida; una orden cuenta una sola vez, por su primera llegada a `lista_entrega` |
| C-15 | §8, P7 | Recomendación: cuenta la vigente al llegar a `lista_entrega`, comparada por fecha local de la sucursal; la bitácora conserva las anteriores. | Recomendación: cuenta la vigente al llegar **por primera vez** a `lista_entrega`, comparada por fecha local de la sucursal; la bitácora conserva las anteriores. |
| C-16 | §5.1, fila «`Importe` / `Moneda`», columna Recomendaciones | Total de la línea rechazada que la originó; 0.00 si nació de diagnóstico sin precio (P4) | Suma de las líneas rechazadas de la última versión que citan el hallazgo; 0.00 si ninguna (P4) |
| C-16 | §7, PA-2 | Rechazo total con dos líneas → dos recomendaciones en «Trabajos recomendados»; atender una la quita (CP-CRM-51). | Rechazo total con dos líneas sin hallazgo común → dos recomendaciones en «Trabajos recomendados»; atender una la quita (CP-CRM-51). |

Por qué: `complementario_pendiente` se enciende desde el borrador, que no tiene envío, importe ni
antigüedad (C-14); un nuevo cierre repite la llegada a `lista_entrega` (C-15); varias líneas rechazadas
pueden citar el mismo hallazgo (C-16).

**Arrastre (mismo significado, sin decisión nueva; lo confirma el coordinador).**
`EXP/06-modules/taller/README.md` §8, que SPEC-TAL-005 cita como origen de las fórmulas:

| Indicador | Actual (columna de fórmula) | Propuesto |
|---|---|---|
| 10 | Número e importe de órdenes en Presupuestada y de complementarios pendientes, con su antigüedad | Número e importe de órdenes en Presupuestada y de complementarios enviados y sin respuesta, con su antigüedad |
| 12 | Órdenes con Lista para entrega en o antes de su fecha prometida ÷ órdenes con fecha prometida que llegaron a Lista para entrega en el periodo | Lo mismo, y al final: «; cada orden cuenta una vez, por su primera llegada» |

Si el coordinador no lo da por arrastre, queda fuera y se anota como pendiente.

## D. Historias de E2 (H-09, C-13)

| Documento | Actual | Propuesto |
|---|---|---|
| `EXP/07-backlog/historias-taller.md`, línea 3 | Fase 4 — 2026-11-29 — Estado de aprobación de todas las historias: **pendiente** | Fase 4 — 2026-11-29 — Estado de aprobación: **aprobadas** las historias de la entrega 2, con SPEC-TAL-001 a 004 (DEC-182), SPEC-TAL-005 (DEC-209) y DEC-224 (H-09); la aprobación no autoriza programar mientras siga DEC-182. **Pendientes** las de V1 y posteriores |
| `EXP/07-backlog/historias-usuario.md`, línea 3 | Fase 4 — 2026-11-29 — Estado de aprobación: **aprobadas** las historias de la Etapa 1 (…) el 2026-11-30 (DEC-060); **pendientes** las demás, hasta que se apruebe su especificación | Se conserva y se agrega al final: «Las historias generales de E2 que usa el taller (US-VEN-011, US-VEN-012, US-POS-007, US-TER-006, US-CAT-006, US-AUT-006, US-FIS-006, US-CRM-004 y US-REP-005) quedan aprobadas con su especificación (DEC-224, H-09); las notas de cada una están en SC-028 §D» |

Constancia (H-09) de las notas que no cambian el estado y que la Definition of Ready revisa al lanzar:

| Historias | Especificación | Nota |
|---|---|---|
| US-TAL-001, 002, 004, 022, 025, 026, 027, 031 | SPEC-TAL-001 | — |
| US-TAL-003 | SPEC-TAL-001 | Campos obligatorios y lista: datos del negocio (preguntas 2 y 3); no detienen |
| US-TAL-024 | SPEC-TAL-001 | Condicionada: OC-21 espera la pregunta 6; sin citas no va en E2 |
| US-TAL-005, 007, 008, 017 | SPEC-TAL-002 | — |
| US-TAL-006, 009 | SPEC-TAL-002 | Vigencia (pregunta 11) y cargo por diagnóstico (pregunta 10) |
| US-TAL-010 a 016, 028, 029 | SPEC-TAL-003 | US-TAL-016 y 028 con el texto de DEC-209 (D17, D13) |
| US-TAL-018 a 021, 030 | SPEC-TAL-004 | — |
| US-TAL-023 | SPEC-TAL-004 | Plazos de garantía: pregunta 25 |
| US-VEN-011, US-VEN-012 | SPEC-VEN-003 (y SPEC-TAL-004) | Servidor o contrato ya integrados (OC-03, OC-05); sin aceptar |
| US-POS-007 | SPEC-TAL-004, SPEC-POS-001 | Insignia en caja: OC-26 |
| US-TER-006 | SPEC-TER-001 | Adelantada a E1 (DEC-194) |
| US-CAT-006 | SPEC-CAT-001 | Contrato de OC-33 aprobado (DEC-212, N-14) |
| US-AUT-006 | SPEC-AUT-001, SPEC-TER-001 | Pendiente de validar con el cliente (DP-08; pregunta 1) |
| US-FIS-006 | SPEC-FIS-001 | Contra simulador (DEC-167); PAC sin elegir |
| US-CRM-004, US-REP-005 | SPEC-TAL-005 | OC-29 a OC-32 |

No se cambia `definition-of-ready.md`: no se propone texto sin comprobar el estado del SRS.

## Análisis de impacto

- **Alcance y entrega:** E2. Sin funcionalidad nueva: los documentos se alinean con especificaciones
  ya aprobadas.
- **Código:** ninguno (no existe `Modulos/Taller`). Las iteraciones T1 a T4 prueban contra el texto nuevo.
- **Pruebas que leen estos documentos (L47):** ninguna de las conocidas lee `reglas-negocio.md`,
  `historias-*.md`, `criterios-aceptacion.md` ni SPEC-TAL-005 (búsqueda en `Pruebas/` y
  `herramientas/` sobre `origin/main`). Repetir la búsqueda al aplicar.
- **Reservas al aplicar:** `criterios-aceptacion.md` lo tiene hoy IT-357; se aplica cuando se libere.
  Los demás archivos no figuran en `docs/estado.md`.
- **Casos de prueba:** CP-TAL-19 y CP-TAL-71 no cambian de texto.
- **Matriz de trazabilidad:** pendiente de regenerar (cambian BR-TAL, FR-TAL-014, US-TAL-026 y AC-TAL-19).
- **Quién la aplica:** carril de documentos, en una iteración propia, antes de lanzar OC-06; no la aplica
  ningún programador de T1 (sus fichas no reservan estos archivos).
