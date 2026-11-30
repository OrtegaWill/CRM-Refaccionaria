# Procesos de CRM y atención al cliente

Fase 2 — 2026-11-29 — Estado: PROPUESTO

Las fuentes dedican al CRM una línea [D-01 §7.7]. Estos procesos se construyen a partir de las brechas G-CRM-01 a G-CRM-13 y de D-15 §3.2 B, con la profundidad por entregas del supuesto DEC-043. Deben validarse con el negocio antes de especificar V1.

## 1. Principio

El CRM no es dueño de clientes, cotizaciones ni órdenes. Es dueño de **lo que se habló y lo que quedó pendiente**: interacciones, tareas, oportunidades. Los clientes viven en terceros; el CRM los consulta y trabaja sobre ellos (BR-CRM-001, BR-CRM-004).

## 2. Seguimiento (E1 y E2)

```mermaid
flowchart TD
    A[Hecho que requiere seguimiento] --> B[Interacción registrada]
    B --> C{¿Queda algo pendiente?}
    C -- No --> Z[Historial del cliente]
    C -- Sí --> D[Tarea con responsable y fecha]
    D --> E[Recordatorio]
    E --> F[Se realiza la tarea]
    F --> B
```

Hechos que disparan seguimiento:

| Hecho | Origen | Quién da seguimiento | Entrega |
|---|---|---|---|
| Cotización abierta o por vencer | Ventas | Vendedor | E1 |
| Cliente pidió una pieza que no había | Mostrador | Vendedor | E1 |
| Presupuesto de taller sin autorizar | Taller | Asesor de servicio | E2 |
| Trabajo recomendado no realizado | Taller | Asesor de servicio | E2 |
| Unidad entregada (seguimiento posterior al servicio) | Taller | Asesor de servicio | E2 |
| Próximo servicio por fecha o uso | Taller | Asesor de servicio | V1 |
| Saldo vencido | Finanzas | Administrativo | V1 |

Con el CRM deshabilitado, estos hechos siguen existiendo en su módulo; solo no generan tareas.

## 3. Vista única del cliente

Una pantalla, en la ficha del tercero, con: datos y contactos, unidades, condiciones comerciales y crédito, y una línea de tiempo con cotizaciones, ventas, devoluciones, facturas, órdenes de servicio, interacciones y tareas. Cada módulo aporta su parte; si un módulo está deshabilitado, su parte no aparece o aparece solo como historia.

## 4. Prospecto a cliente (V1)

```mermaid
stateDiagram-v2
    [*] --> Prospecto: contacto nuevo con origen
    Prospecto --> Calificado: tiene necesidad y datos
    Prospecto --> Descartado: motivo
    Calificado --> Cliente: primera cotización aceptada o venta
    Calificado --> Descartado: motivo
    Cliente --> [*]
    Descartado --> [*]
```

El prospecto es un tercero con rol de prospecto. Al convertirse, se le agrega el rol de cliente; no se crea otra ficha.

## 5. Oportunidad y embudo (V1)

Una oportunidad representa una venta posible de tamaño relevante (una flotilla, un taller que compraría de forma recurrente, un servicio mayor). Etapas configurables por empresa; semilla propuesta: identificada, cotizada, en negociación, ganada, perdida. Cerrar como perdida exige motivo (BR-CRM-003). Una oportunidad puede enlazarse con cotizaciones y órdenes; no las contiene.

Para una refaccionaria de mostrador, la mayoría de las ventas no pasan por oportunidad. Por eso el embudo es V1 y el seguimiento de cotizaciones es E1.

## 6. Atención de reclamaciones

| Tipo | Proceso | Módulo |
|---|---|---|
| Devolución o garantía de un producto de mostrador | Devolución por folio | VEN |
| Garantía de un servicio del taller | Orden de garantía ligada | TAL |
| Queja sin devolución | Interacción de tipo queja con tarea de resolución | CRM |

Las fuentes no describen un proceso de quejas; el de la última fila es PROPUESTO y mínimo.

## 7. Comunicaciones

En E1 y E2 las comunicaciones se registran a mano como interacciones. El envío y la recepción por canales externos (correo en V1; mensajería después) guardarán su historial automáticamente (FR-CRM-013). Antes de enviar mensajes comerciales debe existir el consentimiento del contacto (NFR-PRO-02).

## 8. Indicadores

| Indicador | Fórmula | Entrega |
|---|---|---|
| Tareas vencidas | Tareas abiertas con fecha compromiso anterior a hoy, por responsable | E1 |
| Conversión de cotizaciones | Cotizaciones convertidas ÷ cotizaciones cerradas (convertidas + vencidas + perdidas) en el periodo | E1 |
| Autorización de presupuestos | Presupuestos autorizados total o parcialmente ÷ presupuestos presentados | E2 |
| Motivos de pérdida | Distribución de motivos en cotizaciones y oportunidades perdidas | V1 |
| Clientes sin compra | Clientes con última operación anterior a N días | V1 |
| Embudo | Número e importe de oportunidades por etapa | V1 |
