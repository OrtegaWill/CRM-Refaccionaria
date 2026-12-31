# Respuestas a la hoja del contador (2026-12-06, resumen sin datos del negocio)

Recibidas de Ortega. Los datos del emisor (sección A de la hoja) **no** se guardan en el repositorio: están fuera de él
y se capturan en el sistema del servidor del negocio. El CSD ya fue cargado por el dueño directamente en el panel del
proveedor; ningún agente lo recibió ni lo ve. Estado de cada respuesta:

| # | Respuesta recibida | Efecto | Estado |
|---|---|---|---|
| B1 | El proveedor y sus dos PAC son aceptables (autorizados por el SAT, confirmado por escrito por el proveedor) | CO-28 | **Aceptada** |
| B2 | El proveedor puede tener el CSD y sellar (`POST /v1/merchants/{id}/csd`) | CO-35: habilita el CSD real | **Aceptada** |
| B3 | Casos de certificación: factura de ingreso, nota de crédito (egreso) y cancelación. El complemento de pago (REP) **no** está confirmado por el proveedor | CO-29 | **Aceptada**; **nueva pregunta P-11 al proveedor**: ¿timbra REP? (bloquea el flujo de crédito M-11) |
| B4 | El descuento debe reflejarse en el CFDI; no hay campo por concepto, va en `cartDiscount` y se prorratea; que el PDF lo muestre es presentación | DF-04 / F18 | **Abierta y en conflicto con DF-02**: DF-02 timbra precio neto por concepto sin `cartDiscount`. La respuesta pide confirmar con el contador; mientras tanto vale DF-02, con el ticket mostrando el descuento |
| B5 | El proveedor calcula conceptos a 6 decimales y redondea SubTotal, Total e impuestos a 2; el ajuste de centavos lo absorbe ese redondeo; la tolerancia la define el contador y se valida con `POST /v1/invoices/preview` | DEC-142, F8 | **Parcial**: tolerancia = pendiente de dato; el equipo valida con la vista previa antes de timbrar |
| B6 | Global con IVA 16 %, 0 % y exento: un concepto por cada tasa, cada uno con su desglose, con el RFC genérico | CE-15 | **Recibida, falta confirmar con el proveedor (P-6)**; si se confirma, destraba FX8 |
| B7 | Periodicidad de la global: diaria, semanal, quincenal, mensual o bimestral; recomendada mensual, emitida en las 24 h siguientes al cierre | `fis.global_periodicidad` | **Recomendación**; SPEC-FIS-001 no ofrece la bimestral: el contador debe decir cuál aplica a su régimen. Sin decisión no se fija el valor |
| B8 | RFC genérico de público en general: el del SAT para esos casos (valor público del catálogo) | BR-FIS-001 | **Aceptada** (valor público del SAT; régimen y uso los fija la spec) |
| B9 | Plazo para pedir factura: todo el ejercicio fiscal de la compra; el plazo del portal es política de la tienda (recomendado: hasta el último día del mes) | DV2-08 | **Recomendación**: política de la tienda, la fija Ortega |
| B10 | Nota de crédito: egreso, `CfdiRelacionados` tipo 01 a la factura original; admite descuento posterior; es un timbrado | BR-FIS-003 | **Aceptada** (el proveedor documentó relación 01 y 07 y 04 para sustitución). **Sustituida por DEC-360 (4)** (2026-12-30) en la relación fija 01: devolución contra nominativa 03; contra global 01; descuento o bonificación 01 |
| B11 | Cancelación por API, un timbre, motivos 01 a 04 y UUID sustituto; el contador confirma el motivo y si hace falta aceptación del receptor | CE-10 | **Parcial** (P-7 sigue abierta) |
| B12 | Cada producto lleva su clave SAT de producto y de unidad (la más específica; unidad habitual H87 pieza). Las claves del catálogo deben asignarse **antes de timbrar en producción** | CAT/FIS | **Tarea para el negocio y el contador**: nadie del equipo las inventa; el sistema debe exigirlas |
| B13 | Cada producto lleva su tasa (16 %, 0 % o exento) y el CFDI desglosa por concepto; el contador confirma la tasa por familia | CAT/FIS | **Tarea para el contador** |
| B14 | El sistema debe mostrar el aviso de privacidad y registrar la aceptación al capturar datos fiscales | CE-14 | **Aceptada como requisito**; falta el texto del aviso (lo redacta el negocio) |
| B15 | Conservación: 5 años; el proveedor conserva los comprobantes y el sistema guarda su copia del XML y el PDF al timbrar | Respaldo | **Aceptada** |

## Preguntas nuevas o que siguen abiertas
- **P-11 (proveedor):** ¿timbra el complemento de pago (REP)? Bloquea M-11 (flujo de crédito).
- **P-6 (proveedor):** ¿se acepta la global con un concepto por tasa? Destraba FX8.
- **B4 (contador):** conflicto entre «el descuento debe reflejarse» y el precio neto por concepto de DF-02; decide con el contador.
- **B5 y B7 (contador):** tolerancia de centavos y periodicidad según el régimen.
- **Claves SAT y tasas por familia (B12, B13):** deben estar asignadas antes de timbrar en producción.

## Decisiones de Ortega sobre estas respuestas (2026-12-06, DEC-245)
- B4: vale DF-02 (precio neto por concepto; el ticket muestra el descuento).
- B5: tolerancia $0.01 por comprobante (`fis.tolerancia_centavos`).
- B6: un concepto por tasa de IVA, con el RFC genérico.
- B7: parámetro configurable; inicial mensual, una global al mes.
- B12 y B13: sin clave de producto, clave de unidad y tasa de IVA el timbrado se bloquea con mensaje claro; la venta no.
  Asignarlas a los 389 productos es tarea del negocio (plantilla en `plantilla-captura-productos.csv`).
- B14: borrador en `aviso-privacidad-borrador.md`.

## P-11 cerrada: el proveedor sí soporta el complemento de pago (REP, Pagos 2.0) — 2026-12-06
Fuente: documentación oficial del proveedor, confirmada por Ortega (no por correo). Contrato:
- Un abono a una factura PPD: `POST /v1/invoices/{id}/payments`. El servidor calcula saldo anterior, insoluto y parcialidad (la asigna si no se envía).
- Un pago que cubre varias facturas PPD del mismo emisor, receptor y moneda: `POST /v1/payments` con 1 a 100 documentos relacionados; un solo REP y un solo timbre.
- Cada REP consume 1 timbre. Cancelar un REP restaura el saldo de las facturas relacionadas.
- Una factura ligada a un REP vigente no se puede cancelar: primero se cancela el complemento.
- Vista previa sin gasto: `POST /v1/payments/preview`.
- Rechazos con 400 antes de gastar: sobrepago, parcialidad fuera de secuencia, factura liquidada o no PPD.
- Idempotencia: usar el id del pago del sistema como llave.
Efecto: M-11 (flujo de crédito) es construible sobre este proveedor: la venta a crédito se timbra PPD y cada abono genera su REP.
Falta traducirlo a especificación (SPEC-FIS-002 sección de pagos) y a una iteración (FX9: REP) con su prueba contra el falso.
