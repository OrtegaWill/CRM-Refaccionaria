# Módulo TAL — Taller y servicio

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | Operativo de giro |
| Primera entrega | E2 |
| Ruta base de la API | `/api/v1/tal` |
| Prefijo de permisos | `tal.*` |

## 1. Responsabilidad

Administrar el trabajo que se hace sobre la unidad de un cliente, desde la cita hasta la garantía. Es un subsistema con ciclo de vida propio; no es una extensión de la caja.

## 2. Alcance

**Incluye:** citas; recepción con ficha, lista de verificación, pertenencias, fotografías y aceptación; expediente de la unidad; orden de servicio con máquina de estados y bitácora; inspección y diagnóstico; presupuesto con versiones; autorización total, parcial o rechazo con evidencia; trabajos adicionales; técnicos, bahías y asignación; mano de obra; solicitud, entrega, devolución y sustitución de refacciones; actividades y tiempos; control de calidad; cierre técnico; generación del documento comercial; entrega; garantías; tablero; indicadores.

**No incluye:** el cliente y la unidad (TER); el vehículo (AUT); servicios y refacciones como conceptos, y sus precios (CAT); existencias, reservas y movimientos (INV); el documento que se cobra y los anticipos (VEN); el cobro (POS); el saldo (FIN); la factura (FIS); las tareas de seguimiento (CRM).

## 3. Los tres objetos

| Objeto | Dueño | El taller lo… |
|---|---|---|
| Orden de servicio | TAL | Crea y gobierna |
| Consumo de inventario | INV | Solicita, por línea, y guarda la referencia del movimiento |
| Documento comercial | VEN | Solicita una vez, en el cierre técnico, y guarda su referencia |

Decisión y alternativas en ADR-007.

## 4. Requisitos y reglas

- Requisitos funcionales: FR-TAL-001 a FR-TAL-052 (`02-requirements/requisitos-funcionales-giro.md` §3).
- Reglas de negocio: BR-TAL-001 a BR-TAL-021.
- Procesos y máquina de estados: `03-business-processes/procesos-taller.md`.
- Casos de uso: UC-TAL-01 a UC-TAL-15.
- Criterios de aceptación: AC-TAL-01 a AC-TAL-22.

## 5. Entidades

`tal_*`: 23 tablas en E2 y 4 más en V1 (`05-data-model/catalogo-tablas.md`). Las centrales: `tal_orden`, `tal_orden_linea` (con las cuatro cantidades), `tal_presupuesto`, `tal_autorizacion`, `tal_entrega_refaccion`, `tal_actividad`, `tal_control_calidad`, `tal_entrega`, `tal_garantia`.

## 6. Dependencias

| Módulo | Tipo | Qué usa |
|---|---|---|
| CORE | Obligatoria | Permisos, autorizaciones, folios, archivos, bitácora, avisos, parámetros |
| TER | Obligatoria | Cliente, contactos, unidad |
| CAT | Obligatoria | Servicios, refacciones, precios |
| VEN | Obligatoria | Cálculo de precio y descuento; creación del documento comercial; anticipos |
| INV | Opcional por empresa | Disponible, reserva, salida por consumo, entrada por devolución |
| AUT | Opcional | Datos de vehículo; búsqueda de refacciones por compatibilidad |
| CRM | Opcional, por eventos | Seguimiento de lo no autorizado y posterior al servicio |
| FIS | Ninguna directa | La factura se emite sobre el documento de venta |
| POS | Ninguna directa | El taller escucha "documento pagado" |

Sin INV, las líneas de refacción no reservan ni mueven existencias y las condiciones de cierre omiten lo relativo a reservas y consumo.

## 7. Eventos

Publica: `tal.orden.abierta`, `.presupuestada`, `.autorizada`, `.rechazada`, `.terminada`, `.entregada`, `.cancelada`; `tal.recomendacion.registrada`; `tal.garantia.otorgada`.

Escucha: `ven.documento.pagado` (habilita la entrega), `inv.reserva.creada` y `inv.movimiento.registrado` de entradas (para sacar una línea de espera cuando llega la pieza).

## 8. Indicadores

Los doce de D-15 §3.2 H.13. Fuente: tablas del taller y documento de venta ligado. Las fórmulas son PROPUESTAS y deben validarse con el negocio. "Periodo" es el rango de fechas elegido; por defecto, el mes.

| # | Indicador | Fórmula | Fuente | Periodicidad | Entrega |
|---|---|---|---|---|---|
| 1 | Órdenes abiertas | Número de órdenes en estado distinto de Entregada y Cancelada, por estado | `tal_orden` | Tiempo real | E2 |
| 2 | Órdenes terminadas | Número de órdenes que pasaron a Terminada en el periodo | `tal_orden_evento` | Diaria | E2 |
| 3 | Tiempo promedio de reparación | Promedio de (momento de Terminada − momento de Autorizada), en horas hábiles, de las órdenes terminadas en el periodo | `tal_orden_evento` | Semanal | V1 |
| 4 | Tiempo de espera | Promedio de (primera actividad iniciada − recepción); y, por separado, tiempo acumulado en En espera de refacción | `tal_orden_evento`, `tal_actividad` | Semanal | V1 |
| 5 | Productividad por técnico | Horas de mano de obra cobradas ÷ horas registradas en actividades, por técnico | `tal_orden_linea`, `tal_actividad` | Semanal | V1 |
| 6 | Ocupación de bahías | Horas con orden asignada ÷ horas disponibles de la bahía | `tal_asignacion`, calendario de la sucursal | Semanal | V1 |
| 7 | Ingresos por mano de obra | Suma del importe de las líneas de mano de obra en documentos de venta originados en órdenes, menos devoluciones | `ven_documento_linea` con origen en orden | Mensual | V1 |
| 8 | Ingresos por refacciones | Igual que el anterior, para líneas de refacción | `ven_documento_linea` | Mensual | V1 |
| 9 | Rentabilidad por orden | (Importe cobrado sin impuestos − costo de refacciones consumidas − costo de servicios de terceros) ÷ importe cobrado. El costo de la mano de obra se agrega cuando existan reglas de costo por técnico | `ven_documento_linea`, `inv_movimiento`, `tal_servicio_externo` | Por orden y mensual | V1 |
| 10 | Servicios pendientes de autorización | Número e importe de órdenes en Presupuestada y de complementarios enviados y sin respuesta, con su antigüedad | `tal_orden`, `tal_presupuesto` | Tiempo real | E2 |
| 11 | Reingresos por garantía | Órdenes de tipo garantía abiertas en el periodo ÷ órdenes entregadas en el periodo | `tal_orden` | Mensual | V1 |
| 12 | Cumplimiento de fechas prometidas | Órdenes con Lista para entrega en o antes de su fecha prometida ÷ órdenes con fecha prometida que llegaron a Lista para entrega en el periodo; cada orden cuenta una vez, por su primera llegada | `tal_orden`, `tal_orden_evento` | Semanal | E2 |

Indicadores de las fuentes que se conservan: servicios más solicitados (conteo de líneas de mano de obra por concepto) y rentabilidad por taller (indicador 9 agregado por sucursal) [CAP-127].

## 9. Configuración

| Parámetro | Nivel | Valor por defecto |
|---|---|---|
| Campos obligatorios de recepción por tipo de unidad | Empresa | Los mínimos de BR-TAL-020 |
| Listas de verificación de ingreso y de calidad por tipo de unidad | Empresa | Semilla básica |
| Vigencia del presupuesto en días | Sucursal | Sin valor: lo define el negocio |
| Exigir firma en autorización presencial | Sucursal | Sí |
| Revisión de calidad por persona distinta | Sucursal | Sí |
| Cobrar diagnóstico al rechazar | Sucursal | No (pendiente de decisión) |
| Garantía por defecto de mano de obra y de refacciones | Empresa | Sin valor: lo define el negocio |
| Almacén del que surte el taller | Sucursal | El de venta |
| Medios de autorización admitidos | Empresa | Presencial, teléfono, mensaje |

## 10. Pruebas clave

Transiciones válidas e inválidas de la máquina de estados; no surtir sin autorización; reserva al autorizar; salida solo al entregar; no entregar más de lo autorizado; devolución referida; cierre con pendientes; documento comercial único; cobro sin movimiento de inventario; cuatro cantidades por línea; entrega sin pago; flujo completo de 18 pasos (`09-testing/pruebas-integracion.md`).

## 11. Pendiente con el negocio

Las diez preguntas de `01-discovery/analisis-taller.md` §9; reglas de comisión (DP-29); tratamiento de refacciones del cliente e insumos generales (FR-TAL-036); taxonomía y datos de vehículo pesado (DP-08).

## 12. Referencias

`08-specifications/taller/`; ADR-007; ADR-006; ADR-008.
