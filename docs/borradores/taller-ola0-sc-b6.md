# Taller (E2), ola 0: borrador de solicitud de cambio para B6

**Registrada como SC-026** (`refaccionarias-platform/docs/00-governance/cambios/SC-026.md`), aprobada por DEC-214 y aplicada con IT-269. Lo que sigue es el borrador original.

IT-264, 2026-12-04. **Borrador.** No modifica ningún documento aprobado ni autoriza programar (DEC-182 vigente; DEC-208 y DEC-209 permiten documentar). El número SC-nnn se asigna al registrarla en `00-governance/cambios/` (la última hoy es SC-025). Formato: `10-sdd/plantillas.md` §5.

## SC-nnn — Taller: el pago no se escucha y el cierre no deja documento a medias

| | |
|---|---|
| Solicita | Coordinador (IT-264; viene de SPEC-TAL-004 T7 y de lo pendiente de SC-024) |
| Fecha | por poner al registrar |
| Tipo | corrección de documento (arquitectura, casos de uso, especificación de ventas) |
| Urgencia | antes de OC-19 |

## Qué se pide cambiar y por qué

SPEC-TAL-001 §F (modelo común F) dice que en E2 no se reacciona a eventos dentro del servidor, y SPEC-TAL-004 §6.1 dice que TAL no escucha el pago y que el cierre es una sola transacción. Tres documentos dicen otra cosa o están incompletos. Se alinean con lo ya aprobado.

## Cambios propuestos

### A. `04-architecture/arquitectura-modular.md` §5, quinto punto

Actual: «**El aviso de regreso es un evento.** Cuando VEN registra el pago, publica "documento pagado". TAL lo escucha para permitir la entrega. VEN no sabe quién escucha.»

Propuesto: «**El regreso no depende de un evento.** VEN publica "documento pagado" y no sabe quién escucha. En E2 TAL no lo escucha: al entregar pregunta a VEN el saldo del documento, con el documento bloqueado (SPEC-TAL-004 §6.1; SPEC-TAL-001 §F).»

### B. Mismo documento, tablas de dependencias y de eventos (hallado en IT-264; T7 no lo nombra)

| Fila | Dice | Propuesta |
|---|---|---|
| §7, «Movimiento registrado; saldo bajo mínimo; reserva liberada» | escucha TAL (línea en espera) | Anotar: «en E2 TAL no escucha; usa la tarea de reservas (SPEC-TAL-003)» |
| §7, «Documento pagado» | escuchan TAL, FIN | «FIN; TAL no en E2 (pregunta el saldo al entregar)» |
| §4, `CRM → TAL` y `TAL → CRM` (eventos) y §7, filas de eventos de TAL y «Recomendación registrada» | seguimiento y tareas por evento | Anotar: «tareas automáticas: V1 (DEC-209, D19); en E2, la lista de seguimiento de SPEC-TAL-005» |

La dependencia permitida no cambia; solo se fecha su uso.

### C. `02-requirements/casos-uso.md`, UC-TAL-09

| Punto | Actual | Propuesto |
|---|---|---|
| Flujo, pasos 3 a 5 | 3) La orden pasa a Terminada. 4) El sistema genera el documento (…). 5) La orden pasa a Lista para entrega y se avisa al asesor. | 3) El sistema genera el documento de venta (mismo contenido de hoy) y aplica anticipos. 4) En la misma transacción la orden pasa a Terminada y a Lista para entrega. 5) La orden aparece así en el tablero. |
| RE1 | la orden permanece en Terminada y el sistema reintenta; no hay estado intermedio con documento a medias. | nada cambia: la orden sigue En control de calidad, sin documento, y el usuario vuelve a solicitar el cierre. |

El paso 5 quita «se avisa al asesor» porque en E2 no hay avisos a una persona (DEC-209, D17). Ver pregunta B6-1.

### D. `08-specifications/ventas/SPEC-VEN-003-cancelaciones-devoluciones-anticipos.md` §5.1 (T1, T2 y T4 de SPEC-TAL-004)

La rama principal ya lo implementa (`ven/0010`, `Ventas.Contratos`: `Correcciones.cs` y `Saldos.cs`); es la especificación la que quedó atrás.

1. En «Documento por cuenta de otro módulo», comando: agregar a cada línea `firme?` (copia firme: `listaPrecioId, precioLista, precioConvenido?, descuentoTipo, descuentoPorcentaje, preciosConImpuesto, impuestos`) y `costoUnitario?`.
2. Agregar: «Con `firme`, el importe sale de la copia guardada, al centavo de lo autorizado; `precioAplicado` y `descuento` no intervienen en el importe, solo en la huella que reconoce una repetición. Sin `firme`, `precioAplicado` es un precio convenido: solo conceptos sin existencias y sin `descuento`. `costoUnitario` solo con `surtidaPorOrigen`.»
3. Idempotencia: sustituir «la llave única es `(origen.tipo, origen.id, clase)`» por «hay como máximo un documento **confirmado** por `(empresa, sucursal, origen.tipo, origen.id, clase)`; los cancelados no cuentan, para poder cerrar de nuevo, y las conversiones de cotización quedan fuera».
4. Tabla «Contratos en proceso», fila nueva: `ISaldoDeDocumentos` | `BloquearAsync(documentoId)`; `ConsultarVariosAsync(documentoIds)`; `PasarSaldoACreditoAsync(documentoId, autorizacionCreditoId?)` | Lo llama el módulo de origen dentro de su transacción. Bloquear toma el documento `FOR UPDATE`; consultar no bloquea; pasar a crédito crea el documento por cobrar en FIN por todo el saldo, deja el saldo en cero y publica `ven.documento.pagado` (SPEC-TAL-004 T4).
5. Fila «Contratos» de la tabla final de la especificación: agregar `ISaldoDeDocumentos`.

## Análisis de impacto

- Alcance y entrega: E2. Sin funcionalidad nueva; ninguna regla de negocio cambia.
- Datos existentes: sin migración. Código: ninguno (VEN ya está; TAL no existe).
- Compatibilidad: `ven.documento.pagado` se sigue publicando igual.
- Pruebas: revisar que `09-testing` no tenga casos que esperen el «reintento automático» de RE1 (no comprobado en IT-264).
- Matriz de trazabilidad: regenerar si cambia UC-TAL-09 (`control-cambios.md` §3).

## Alternativa

Construir en E2 la reacción a eventos para que TAL escuche el pago: contradice SPEC-TAL-001 §F, aprobada; no se recomienda.

## Quién decide

`control-cambios.md` §2: arquitectura, dueño del producto y responsable técnico; casos de uso, dueño del producto.

| Aprueba | Fecha | Decisión | Registro |
|---|---|---|---|
| | | | |

## Preguntas

| # | A quién | Pregunta | Recomendación |
|---|---|---|---|
| B6-1 | Dueño del producto | En el paso 5 de UC-TAL-09, ¿basta que la orden aparezca «Lista para entrega» en el tablero, sin aviso al asesor en E2? | Sí, por D17 (que no nombra este paso) |
| B6-2 | Coordinador | ¿La sección B entra en la misma solicitud? | Sí: es la misma contradicción |
