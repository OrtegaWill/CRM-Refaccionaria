# SPEC-VEN-004 — Consumo por unidad del cliente (flotillas) y factura consolidada

| | |
|---|---|
| Módulo | VEN (consumo por unidad); TER (condición del cliente); FIS (factura consolidada, localización) |
| Entrega | V2 |
| Estado | **Aprobada (DEC-243)** el 2026-12-06 por el dueño del producto, con las dudas DV2-14 a DV2-18 resueltas por su recomendación escrita (§12). El detalle por unidad en el comprobante queda «pendiente de dato» (contador, DV2-18). La parte FIS se construye solo contra el simulador del adaptador: el timbrado real y SPEC-FIS-002 siguen excluidos (DEC-243 punto 12). Aplicada por SC-035 |
| Depende de | SPEC-TER-001 (unidades, condiciones), SPEC-VEN-001, SPEC-FIN-001 (crédito), SPEC-FIS-001 y SPEC-FIS-002 (adaptador; proveedor sin elegir) |
| Decisiones | ADR-008 (unidad genérica en TER), BR-VEN-014 (RN-27), BR-FIN-002, BR-FIS-001, 002; DEC-243; DV2-14 a DV2-18 (§12) |

## 1. Objetivo

Que un cliente con varias unidades compre a crédito registrando en cada venta a qué unidad va lo consumido, y pueda recibir una sola factura por varios consumos.

## 2. Alcance

Incluye: marca en el cliente «exige unidad en cada consumo»; unidad en el documento de venta (y en la cotización); validación de que la unidad es del cliente; consulta de consumos por unidad y periodo; factura consolidada de varios documentos del mismo cliente.

No incluye: mantenimiento programado por unidad (CAP-132, TAL y CRM); lista de personas autorizadas a comprar (DV2-16); límites de crédito por unidad (DV2-15). El taller sí entra desde DEC-303 (2026-12-23, D7/P-27): el documento por origen del taller lleva la unidad con el mismo formato (DEC-296; construido en IT-750, `CierreTecnico.UnidadParaElDocumento`).

**Núcleo sin giro (regla dura 2):** en VEN, TER y FIN el dato es «unidad del cliente» genérica (ADR-008); la palabra «flotilla» solo aparece en textos de pantalla configurables. Por eso BR-VEN-014 se reclasifica de clase A a G (DV2-14 = A); el cambio en `reglas-negocio.md` va por SC del coordinador.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-017; FR-FIS-012; FR-TER-012 (unidades, ya construido en básico) |
| Reglas | BR-VEN-014; BR-FIN-002 (crédito); BR-VEN-007, 008; BR-FIS-001, 002, 003 |
| Historias | US-VEN-030 dividida en 030a (consumo por unidad) y 030b (factura consolidada); Anexo A |
| Criterios | AC-V2-07 a 13 (Anexo A) |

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
- FIS: `POST /fis/comprobantes/consolidado` `{ clienteId, documentoIds[] }` (`fis.factura.emitir`). Errores: `fis.documento.ya_facturado`, `fis.documento.otro_cliente`, `fis.documento.en_factura_global`, `fis.receptor.sin_datos` (no se bloquea la venta, solo esta factura). Detalle por unidad en el comprobante: según DV2-18 y lo que permita el proveedor; **no se inventan claves ni campos del SAT**. **Enmienda DEC-296 (2026-12-21):** los datos de la unidad que existan van en la descripción de cada concepto (en el consolidado, la unidad de cada documento), también en los documentos que nacen del taller, que guardan la unidad de su orden; sin claves ni campos SAT nuevos. Construcción: IT-750.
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

Negocio (DEC-243): DV2-14 = A (BR-VEN-014 pasa a regla general: unidad del cliente genérica de TER, ADR-008); DV2-15 = A (límite de crédito por cliente, no por unidad); DV2-16 = A (sin lista de personas autorizadas en V2; se guarda el nombre de quien recoge); DV2-17 = A (unidad por documento, no por línea); DV2-18 = C (el detalle por unidad en el comprobante lo dice el contador).

**Resuelto por DEC-296 (2026-12-21):** DV2-18 (ver §5). Texto anterior: **Pendiente de dato (sin valor inventado):** DV2-18, si la factura consolidada detalla la unidad de cada consumo y cómo (contador y proveedor de timbrado, sin elegir); mientras, el consolidado no agrega campos fiscales por unidad.

Técnica T-01 (decide el coordinador): dónde viven hoy las condiciones comerciales en TER (verificar tabla real antes de la migración).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto (Ortega) | 2026-12-06 | Aprobada, DEC-243 punto 9 (recomendaciones escritas de `dudas-negocio.md`; aplicada por SC-035) |

## Anexo A. Historias y criterios de aceptación

Traídos de `docs/propuestas/v2/SPEC-V2-borrador-historias.md` (SC-035). Las historias con sufijo o número nuevo se agregan a `07-backlog/historias-usuario.md` por solicitud de cambio del coordinador. Todas **complejas** (DEC-104). Los números de los criterios son **de ejemplo**, no datos del negocio; cada uno se comprueba con una prueba que pasa o falla (L4).

| Id | Historia | FR / BR | Criterios | Depende de | Pts |
|---|---|---|---|---|---|
| US-VEN-030a | Como vendedor quiero registrar la unidad del cliente en cada venta cuando el cliente lo exige | FR-VEN-017; BR-VEN-014 | AC-V2-07 a 10 | — | 5 |
| US-VEN-030b | Como administrativo quiero una factura por varios consumos del mismo cliente | FR-FIS-012; BR-FIS-002 | AC-V2-11 a 13 | 030a; proveedor de timbrado | 3 |

```gherkin
# AC-V2-07 — BR-VEN-014
Dado un cliente C con "exige unidad" y crédito disponible
Cuando se confirma una venta sin unidad
Entonces responde 422 ven.unidad.requerida y no se crea nada

# AC-V2-08 — BR-TER-004
Cuando se confirma una venta de C con una unidad del cliente D
Entonces responde 422 ven.unidad.no_es_del_cliente

# AC-V2-09 — FR-VEN-017
Cuando se confirma una venta de C con su unidad U1
Entonces el documento guarda U1 y la copia de su identificador
Y si después U1 cambia de propietario, el documento no cambia

# AC-V2-10 — BR-FIN-002
Dado C con disponible 1,000.00
Cuando vende 1,500.00 a crédito con U1
Entonces responde 428 fin.credito.autorizar_excedente, como cualquier cliente

# AC-V2-11 — FR-FIS-012
Dados tres documentos de C sin facturar
Cuando se emite el consolidado de los tres (simulador)
Entonces hay un comprobante y los tres quedan facturados

# AC-V2-12 — BR-FIS-002
Cuando se pide otro consolidado con uno de esos documentos
Entonces responde 409 fis.documento.ya_facturado

# AC-V2-13 — FR-FIS-012
Cuando se pide un consolidado con documentos de C y de D
Entonces responde 422 fis.documento.otro_cliente
```

**Enmienda DEC-303 (2026-12-23, Ortega, D7/P-27):** se aprueba que el documento por origen del taller lleve el alcance de unidad con el mismo formato que los demás orígenes (DEC-296, DEC-297). Pendiente de prueba que junte las dos puntas (documento `tal.orden` en consumos por unidad y en el consolidado) y de que `GET /ven/documentos` devuelva la unidad.

**Enmienda DEC-307 (2026-12-23, Ortega):** el consolidado se arma también por unidad (columna y filtro de unidad en la pantalla, IT-830). La huella de transición F5 de IT-750 no se programa.
