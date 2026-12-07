# SPEC-VEN-0xx — Consumo por unidad del cliente (flotillas) y factura consolidada

| | |
|---|---|
| Módulo | VEN (consumo por unidad); TER (condición del cliente); FIS (factura consolidada, localización) |
| Entrega | V2 |
| Estado | **Trasladada** a `EXP/08-specifications/ventas/SPEC-VEN-004-consumo-por-unidad-factura-consolidada.md` (Aprobada, DEC-243; SC-035); este borrador ya no rige. Texto original: **Borrador — no rige nada** (2026-12-06). Número por asignar; la parte FIS puede ir en una SPEC-FIS aparte |
| Depende de | SPEC-TER-001 (unidades, condiciones), SPEC-VEN-001, SPEC-FIN-001 (crédito), SPEC-FIS-001 y SPEC-FIS-002 (adaptador; proveedor sin elegir) |
| Decisiones | ADR-008 (unidad genérica en TER), BR-VEN-014 (RN-27), BR-FIN-002, BR-FIS-001, 002; supuestos: DV2-14 a DV2-18 |

## 1. Objetivo

Que un cliente con varias unidades compre a crédito registrando en cada venta a qué unidad va lo consumido, y pueda recibir una sola factura por varios consumos.

## 2. Alcance

Incluye: marca en el cliente «exige unidad en cada consumo»; unidad en el documento de venta (y en la cotización); validación de que la unidad es del cliente; consulta de consumos por unidad y periodo; factura consolidada de varios documentos del mismo cliente.

No incluye: mantenimiento programado por unidad (CAP-132, TAL y CRM); lista de personas autorizadas a comprar (DV2-16); límites de crédito por unidad (DV2-15); taller (la orden ya lleva unidad, SPEC-TAL-001).

**Núcleo sin giro (regla dura 2):** en VEN, TER y FIN el dato es «unidad del cliente» genérica (ADR-008); la palabra «flotilla» solo aparece en textos de pantalla configurables. Por eso se propone reclasificar BR-VEN-014 de clase A a G (DV2-14).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-017; FR-FIS-012; FR-TER-012 (unidades, ya construido en básico) |
| Reglas | BR-VEN-014; BR-FIN-002 (crédito); BR-VEN-007, 008; BR-FIS-001, 002, 003 |
| Historias | US-VEN-030 dividida en 030a (consumo por unidad) y 030b (factura consolidada), propuestas |
| Criterios | AC-V2-07 a 13 (propuestos) |

## 4. Entidades y modelo de datos

| Tabla | Cambio |
|---|---|
| `ter_condicion_comercial` (o la que guarde las condiciones en TER) | `exige_unidad` (booleano, por omisión falso) |
| `ven_documento` | `unidad_id` (nula); `unidad_identificador` y `unidad_descripcion` como copia (BR-VEN-007) |
| `ven_cotizacion` | `unidad_id` (nula), misma copia |
| `fis_comprobante_documento` (o equivalente en FIS) | Relación de un comprobante con varios documentos de venta; única por documento vigente (BR-FIS-002) |

Unidad por documento, no por línea (DV2-17). La referencia a TER es por contrato (VEN → TER es obligatoria).

## 5. Contratos

- `POST /ven/documentos` y cotizaciones aceptan `unidadId?`. VEN pregunta a TER por contrato: unidad activa y propietario actual = cliente del documento.
- Errores: 422 `ven.unidad.requerida` (cliente con `exige_unidad` y sin unidad); 422 `ven.unidad.no_es_del_cliente`; 422 `ven.unidad.inactiva`.
- `GET /ven/consumos-por-unidad?clienteId&unidadId?&desde&hasta` (`ven.documento.consultar`): documentos confirmados, importe, saldo por pagar (de FIN si está), sin costo.
- FIS: `POST /fis/comprobantes/consolidado` `{ clienteId, documentoIds[] }` (`fis.factura.emitir`). Errores: `fis.documento.ya_facturado`, `fis.documento.otro_cliente`, `fis.documento.en_factura_global`, `fis.receptor.sin_datos` (no se bloquea la venta, solo esta factura). Detalle por unidad en el comprobante: según DV2-18 y lo que permita el proveedor; **no se inventan claves ni campos del SAT**.
- Eventos: `ven.documento.confirmado` lleva `unidadId` (campo opcional nuevo).

## 6. Flujos

Venta: cliente → si `exige_unidad`, la pantalla pide la unidad (búsqueda por identificador de TER) → cálculo normal (precio, descuento único, crédito de FIN con su autorización si excede, BR-FIN-002) → confirmar en una transacción (BR-VEN-008). Factura consolidada: el administrativo filtra consumos sin facturar del cliente → selecciona → FIS genera un comprobante por todos, en una transacción que marca cada documento como facturado.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Unidad obligatoria si el cliente la exige | BR-VEN-014 | 422 |
| Unidad del cliente al momento de vender (propietario actual) | BR-TER-004 | 422 |
| Un documento en un solo comprobante vigente | BR-FIS-002 | 409 |
| Documentos del mismo cliente y receptor | FR-FIS-012 | 422 |
| Crédito con el límite del cliente (no por unidad) | BR-FIN-002 | 428 si excede |

## 8. Excepciones y recuperación

Cambio de propietario de la unidad después de vender: el documento conserva su copia. Cancelación o devolución de un documento ya en factura consolidada: nota de crédito o cancelación según SPEC-FIS-001 (BR-FIS-003); no se edita el comprobante. Repetición: idempotencia.

## 9. Seguridad

Sin permisos nuevos en VEN (usa los de venta); `ter.tercero.administrar` para la marca `exige_unidad`; bitácora de su cambio. FIS con sus permisos.

## 10. Pruebas

Integración: venta con y sin unidad según la marca; unidad de otro cliente; consumos por unidad; consolidado de 3 documentos; documento ya facturado; consolidado contra el simulador del adaptador. Mutaciones en la regla de un documento, una factura.

## 11. Plan técnico

(1) TER: marca y contrato «unidad del cliente» (archivos de TER). (2) VEN: columna, validación, copia y consulta (archivos de VEN). (3) FIS: consolidado contra simulador hasta tener proveedor. (4) Pantallas. Las tres reservas son de módulos distintos y pueden ir en paralelo tras (1). Complejas.

## 12. Preguntas abiertas

DV2-14 a DV2-18. Técnica T-01: dónde viven hoy las condiciones comerciales en TER (verificar tabla real antes de la migración).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega | — | Pendiente |
