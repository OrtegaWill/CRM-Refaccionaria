# Ola V1-b — requisición → orden → recepción → cuentas por pagar

| | |
|---|---|
| Estado | **BORRADOR. No rige nada.** Propuesta preparada con una ola de adelanto (DEC-221, DEC-231) |
| Fecha | 2026-12-05 |
| Preparó | Agente de documentos (sin compilar ni probar; no toca el expediente ni el código) |
| Aprueba | Dueño del producto (negocio) y coordinador (técnico), antes de programar (DEC-032) |

Nada de esta carpeta es especificación aprobada. Al aprobarse, el coordinador traslada los textos a
`refaccionarias-platform/docs/08-specifications/compras/SPEC-COM-002-…md` y
`…/administracion/SPEC-FIN-002-…md`, registra la decisión y las solicitudes de cambio que correspondan.

## Contenido

| Archivo | Qué es |
|---|---|
| `historias-v1b.md` | Historias de la ola con criterios comprobables (Gherkin, números de ejemplo) |
| `SPEC-COM-002-borrador.md` | Requisición, cotización de proveedor, orden con autorización, envío, recepción contra orden, documento del proveedor |
| `SPEC-FIN-002-borrador.md` | Documentos por pagar, pagos a proveedores, saldo a favor de proveedor, estado de cuenta |
| `iteraciones-propuestas.md` | Iteraciones con archivos reservados disjuntos y orden |
| `dudas-negocio.md` | Hoja para el dueño: cada duda con opciones y recomendación |

## Alcance de la ola según las fuentes

| Fuente | Qué dice |
|---|---|
| `docs/plan-terminacion.md` §4.4 y §5.1 | V1-b = EP-COM-02 (23 pts) y EP-FIN-02 (16 pts); demo «requisición → orden → recepción → cuentas por pagar»; 10 a 14 iteraciones; especificación nueva; bloqueo: datos del negocio |
| `EXP/07-backlog/epicas.md` | EP-COM-02: FR-COM-005 a 008, 011 a 013. EP-FIN-02: FR-FIN-007 a 010 |
| `EXP/03-business-processes/procesos-compras.md` §3 | Flujo y estados de la orden: borrador, por autorizar, autorizada, enviada, recibida parcial, recibida, cerrada, cancelada |
| `EXP/02-requirements/casos-uso.md` | UC-COM-03 y UC-FIN-03 (solo en tabla resumida) |

**Propuesto dentro de V1-b:** FR-COM-006, 007, 008; recepción contra orden (reutiliza la de SPEC-COM-001);
FR-FIN-007, 008.

**Propuesto fuera de V1-b** (pertenecen a las épicas, no al título de la ola; ver DN-19 y DN-20):
FR-COM-005 costos adicionales; FR-COM-011 compra centralizada (depende de bodega central y de V1-a);
FR-COM-013 compra dirigida (taller); FR-FIN-009 tesorería y FR-FIN-010 conciliación; FR-COM-010 margen e
importación de listas.

## Lo que no tiene fuente

Las fuentes de V1 son de una línea por requisito (roadmap §5: «sus historias no están detalladas») y los
documentos de origen D-01 §7.4 y §7.9 no están en el repositorio. Todo lo que no se desprende de un
requisito, regla, caso de uso, proceso o decisión registrada está marcado como **propuesto** o va como
duda en `dudas-negocio.md` (DN) o como pendiente técnico en cada borrador (T).
