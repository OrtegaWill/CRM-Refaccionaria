# Especificación de requisitos de software (SRS)

Versión 0.1 — 2026-11-29 — Estado: borrador para aprobación del dueño del producto

Este documento es la puerta de entrada a los requisitos. No repite los catálogos: los enlaza y fija lo que es común a todos.

## 1. Propósito y audiencia

Define qué debe hacer la plataforma empresarial modular ERP + CRM y su primer escenario, una refaccionaria con taller. Lo usan el dueño del producto (para aprobar), el equipo de arquitectura (Fase 3), quien redacta historias y especificaciones (Fases 4 y 5) y quien prueba.

## 2. Alcance del producto

- **Plataforma**: núcleo independiente del giro (CORE, SYN) y módulos generales (TER, CAT, INV, COM, VEN, POS, FIN, CRM, REP).
- **Localización**: fiscal México (FIS).
- **Giro**: extensión automotriz (AUT) y taller (TAL).
- **Fuera de este SRS**: contabilidad, nómina, canales en línea, mensajería con asistentes y aplicación móvil nativa. Se conservan en el mapa como `FR-FUT` (`requisitos-funcionales-giro.md` §4).

Entregas (DEC-036):

| Entrega | Qué valida | Módulos |
|---|---|---|
| E1 | Flujo comercial de una refaccionaria en una sucursal [D-15 §8, segundo flujo] | CORE, SYN (dispositivos), TER, CAT, AUT, INV, COM (compra directa), VEN, POS, FIN (crédito y abonos), FIS, CRM (seguimiento), REP (operativos) |
| E2 | Flujo integral del taller, de la recepción a la entrega [D-15 §8, primer flujo] | TAL, más anticipos, archivos, avisos y unidades completas |
| V1 | Operación en varias sucursales y oferta comercial | Sincronización, consola central, compras completas, cuentas por pagar, tesorería, CRM comercial, agenda con capacidad, garantías con reclamación |
| V2 | Profundidad | Precios por sucursal, flotillas, lotes y series, operación sin servidor local |

## 3. Documentos que componen el SRS

| Documento | Contenido | Cantidad |
|---|---|---|
| `actores-usuarios.md` | Actores y combinaciones | 18 actores |
| `permisos.md` | Modelo de acceso, roles semilla y matriz por operación | 13 roles |
| `requisitos-funcionales.md` | Núcleo y módulos generales | 170 requisitos |
| `requisitos-funcionales-giro.md` | Fiscal, automotriz, taller y futuros | 89 requisitos |
| `requisitos-no-funcionales.md` | Calidad con indicadores | 67 requisitos |
| `reglas-negocio.md` | Reglas por módulo, con correspondencia RN → BR | 112 reglas |
| `casos-uso.md` | Flujos normales, alternativos, excepciones y recuperación | 66 casos |
| `criterios-aceptacion.md` | Escenarios Gherkin | 73 escenarios |
| `matriz-trazabilidad.md` | Capacidad de la línea base → requisito | 129 capacidades |
| `../03-business-processes/` | Procesos de negocio por área | 7 documentos |

## 4. Perspectiva del producto

- Operación **local-first**: cada sucursal tiene su servidor y su base de datos; las terminales solo hablan con el servidor de su sucursal; los servicios centrales son opcionales y llegan en V1 (DEC-001, DEC-038).
- **Modular**: una empresa habilita solo lo que usa. Las dependencias obligatorias y las integraciones opcionales están en `04-architecture/arquitectura-modular.md`.
- **Tres niveles de organización**: organización → empresa → sucursal (DEC-040).
- **Tecnología de referencia**: Angular como aplicación web progresiva, ASP.NET Core y MySQL [D-15 §4]; se evalúa en la Fase 3.

## 5. Restricciones

1. El núcleo no contiene reglas del giro (NFR-MAN-02).
2. Ninguna capacidad de la línea base se pierde: las 129 tienen requisito destino (`matriz-trazabilidad.md`).
3. Orden de servicio, consumo de inventario y documento comercial son objetos separados (BR-TAL-006 a BR-TAL-012).
4. Las operaciones confirmadas y los movimientos de inventario no se editan ni se borran (BR-CORE-005, BR-INV-001).
5. No hay datos fiscales reales ni secretos en el repositorio (NFR-SEG-05, NFR-SEG-07).
6. Lo fiscal se libera solo con PAC elegido y validación del contador (DP-15).

## 6. Supuestos y dependencias

Las decisiones DEC-035 a DEC-055 nacieron como supuestos de trabajo y el dueño del producto las confirmó el 2026-11-30 (DEC-058). Los requisitos que las citan quedaron CONFIRMADOS; los que el análisis propuso sin una decisión del registro siguen PROPUESTOS. Si un supuesto cambia, el alcance del ajuste está en la columna "Qué se revisa" del registro.

Dependencias externas: PAC (por elegir), contador del cliente, datos del cliente de validación (catálogo, precios, clientes, saldos iniciales), equipo e instalación eléctrica y de red de la sucursal.

## 7. Estado de los requisitos

| Catálogo | Total | Confirmados (por las fuentes o por decisión del dueño, DEC-058) | Propuestos | Pendientes o contradictorios |
|---|---|---|---|---|
| Requisitos funcionales | 259 | 207 | 45 | 7 |
| Reglas de negocio | 112 | 82 | 29 | 1 |
| Requisitos no funcionales | 67 | 24 | 39 | 4 |

"Confirmado por las fuentes" no significa aprobado: significa que el requisito ya estaba escrito y no tiene contradicción. La aprobación del SRS por el dueño del producto es un acto aparte.

## 8. Requisitos que no pueden cerrarse sin el negocio

| Requisito | Qué falta | Decisión |
|---|---|---|
| FR-POS-012 | Si vendedor y cajero son personas distintas en el cliente | DP-08 |
| FR-AUT-012 | Taxonomía y datos para vehículo pesado y maquinaria | DP-08 |
| FR-TAL-023 | Si se cobra el diagnóstico cuando el cliente rechaza | `analisis-taller.md` §9, pregunta 4 |
| FR-TAL-036 | Si el cliente pide control de las refacciones que aporta y de los insumos generales. En E2 está resuelto: sin control; la pieza se anota en la mano de obra y los insumos van como concepto con precio (DEC-209, D21) | `docs/cuestionario-taller.md`, pregunta 16 |
| FR-TAL-046 | Reglas de comisión | DP-29 |
| FR-VEN-010, BR-VEN-010 | Política fina de devoluciones | DP-20 |
| FR-FIS-003 | PAC | DP-15 |
| FR-CORE-019 | Modelo de licenciamiento | DP-27 |
| FR-FUT-004 | Existencia del módulo M-14 | DP-31 |
| NFR-RES-03, 04, 06 | Pérdida máxima, tiempo de recuperación y retención | DP-23 |
| NFR-COM-02 | Sistema operativo del servidor de sucursal | DP-08 |

Ninguno bloquea el diseño: todos están parametrizados o aislados en su módulo.

## 9. Cómo se resolvieron las contradicciones críticas de la Fase 1

| Contradicción | Tratamiento en el SRS | Estado |
|---|---|---|
| C-06 Taller en el MVP | Dos entregas con un diseño; el taller es E2 y sus necesidades sobre inventario y ventas (FR-INV-006, FR-INV-019, FR-VEN-014, FR-VEN-015) entran en el modelo desde E1 | Supuesto DEC-036 |
| C-32 Calendario | El expediente no fija fechas; el roadmap ordena por dependencia | Abierto: requiere acuerdo con el cliente |
| C-01 Laravel | Un solo stack | DEC-037 |
| C-05 Modo emergencia | Entra a V2 (FR-SYN-014) con ADR-015 aceptado; solo servidor de sucursal caído con internet; el nivel 2 sigue sin construirse | DEC-038, DEC-093, DEC-243 (SC-036) |
| C-22 Salida de inventario en taller | Reserva al autorizar, salida al entregar al técnico, sin movimiento al cobrar | DEC-050 |
| C-17 Enrolamiento dependiente del central | Enrolamiento en el servidor de la sucursal (FR-SYN-002) | Propuesto |
| C-08 Estados de traspaso | Una sola lista en FR-INV-013 | Propuesto |
| C-10 Roles | Roles configurables con semilla unificada | DEC-053 |

## 10. Aprobación

| Elemento | Aprobador | Fecha | Decisión |
|---|---|---|---|
| SRS versión 0.1 | Dueño del producto | Pendiente | Pendiente |
