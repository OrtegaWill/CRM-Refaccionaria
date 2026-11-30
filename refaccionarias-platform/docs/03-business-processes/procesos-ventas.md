# Procesos de ventas y caja

Fase 2 — 2026-11-29

Fuentes: D-01 §7.8, §8; D-02 §3.6; D-05 §4 y §7. Estado: CONFIRMADO salvo donde se indica.

## 1. Venta de mostrador

```mermaid
flowchart TD
    A[Cliente solicita una pieza] --> B[Identificar la parte]
    B --> C{¿Hay disponible?}
    C -- Sí --> D[Agregar a la venta]
    C -- No --> E{Decidir}
    E -- Alternativa equivalente --> B
    E -- Vender lo que hay --> D
    E -- Cotizar o pedir --> Q[Cotización o pedido]
    D --> F[Precio de lista y mayor descuento]
    F --> G{¿Excepción de precio?}
    G -- Sí --> H[Autorización registrada]
    G -- No --> I[Cobro]
    H --> I
    I --> J[Confirmación atómica: folio, pago, salida de inventario]
    J --> K[Comprobante]
    K --> L{¿Factura?}
    L -- Sí --> M[Factura individual]
    L -- No --> N[Factura global del periodo]
```

Reglas: BR-VEN-003 a BR-VEN-008, BR-POS-001, BR-POS-002, BR-INV-009. Casos de uso: UC-AUT-01, UC-VEN-01, UC-VEN-03, UC-POS-02, UC-FIS-01.

Punto abierto: si el vendedor cobra o si entrega el documento a una caja (FR-POS-012, DP-08). El proceso admite las dos formas.

## 2. Cotización

1. El vendedor cotiza con folio y vigencia.
2. La cotización queda en su lista de seguimiento.
3. Resultado: convertida en venta (total o parcial), vencida o perdida con motivo.

La cotización no reserva mercancía. La reserva nace del apartado o del pedido (BR-INV-010).

## 3. Cancelación y devolución

| Situación | Proceso | Efecto en inventario | Efecto en dinero | Efecto fiscal |
|---|---|---|---|---|
| Error detectado antes de entregar | Cancelación con autorización y motivo | Entrada compensatoria | Devolución del pago en el turno actual | Si se facturó: cancelación del comprobante |
| El cliente regresa el producto | Devolución por folio, dentro de plazo, con autorización | Entrada si es vendible; si no, según motivo | Reembolso o saldo a favor | Si se facturó: nota de crédito |
| El cliente cambia por otro producto | Devolución más venta nueva | Entrada y salida | Diferencia a cobrar o saldo a favor | Según lo anterior |

Pendiente: política fina de devoluciones (DP-20).

## 4. Turno de caja

```mermaid
flowchart LR
    A[Apertura con fondo] --> B[Cobros, abonos y anticipos]
    B --> C[Retiros y entradas de efectivo]
    C --> B
    B --> D[Corte: conteo declarado]
    D --> E{¿Diferencia sobre tolerancia?}
    E -- No --> F[Turno cerrado]
    E -- Sí --> G[Autorización] --> F
```

El corte es por usuario y turno. Un turno cerrado solo se reabre con autorización (BR-POS-003, BR-POS-004).

## 5. Pedido, apartado y anticipo (V1; el anticipo entra en E2)

1. El cliente encarga o aparta.
2. Se reserva lo disponible; lo faltante queda por conseguir (compra dirigida o traspaso).
3. El cliente puede dejar un anticipo, que es dinero a su favor ligado al documento, no una venta (BR-VEN-012).
4. Al completarse, se avisa al cliente y se genera la venta aplicando el anticipo.
5. Si el apartado vence, se libera la reserva y el anticipo se trata según la política de la empresa.

## 6. Venta a crédito

La venta valida el crédito disponible del cliente en toda la empresa. Si no alcanza o hay saldo vencido, se requiere autorización o pago de contado. La venta a crédito genera un documento por cobrar; los abonos se aplican a documentos concretos (BR-FIN-001 a BR-FIN-003).
