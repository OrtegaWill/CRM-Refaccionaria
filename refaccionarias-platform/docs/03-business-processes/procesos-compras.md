# Procesos de compras

Fase 2 — 2026-11-29

Fuentes: D-01 §7.3–7.4, §7.10; D-02 §3.7; D-05 §6. D-02 redujo las compras a dos líneas dentro del inventario (C-15); aquí se recupera el proceso completo de D-01 y se reparte en entregas (DEC-048).

## 1. Compra directa (E1)

```mermaid
flowchart TD
    A[Necesidad: sugerencia de resurtido o solicitud] --> B[Compra con proveedor y líneas]
    B --> C[Llega la mercancía]
    C --> D[Recepción contra la compra]
    D --> E{¿Coincide?}
    E -- Sí --> F[Entradas a inventario y nuevo costo promedio]
    E -- Falta --> G[Recepción parcial: queda pendiente]
    E -- Sobra --> H[Autorización para recibir de más]
    E -- Dañado --> I[Diferencia registrada; no entra a vendible]
    G --> F
    H --> F
    F --> J[Historial de costo por proveedor actualizado]
```

Actores: comprador y almacenista. Reglas: BR-COM-002, BR-COM-005, BR-INV-003. Caso de uso: UC-COM-01.

## 2. Devolución a proveedor (E1)

1. El comprador elige la recepción de origen y las cantidades.
2. El almacenista entrega la mercancía; se genera la salida.
3. Queda un saldo a favor con el proveedor. En V1 ese saldo se aplica en cuentas por pagar.

No se devuelve más de lo recibido ni lo que ya no está en existencia (BR-COM-003).

## 3. Ciclo completo (V1)

```mermaid
flowchart LR
    A[Requisición] --> B[Cotizaciones de proveedores]
    B --> C[Comparación]
    C --> D[Orden de compra]
    D --> E{¿Sobre el monto del rol?}
    E -- Sí --> F[Autorización]
    E -- No --> G[Envío al proveedor]
    F --> G
    G --> H[Recepción total o parcial]
    H --> I[Documento por pagar]
    I --> J[Pago programado y aplicado]
```

Estados de la orden de compra: borrador, por autorizar, autorizada, enviada, recibida parcial, recibida, cerrada, cancelada.

## 4. Compra centralizada (V1)

Con bodega central activa, el comprador consolida las necesidades de las sucursales, compra para la bodega central y distribuye por traspaso. Las sucursales no compran directamente salvo que un parámetro lo permita (BR-COM-001; fuente única).

## 5. Compra dirigida (V1, PROPUESTO)

Cuando un pedido de cliente o una orden de servicio necesita una pieza sin existencia, la compra se liga a ese documento. Al recibirse, la pieza queda reservada para él y el documento sale de espera.

## 6. Costos y listas

- El costo promedio se actualiza en cada recepción.
- En V1, fletes y otros costos de la compra se distribuyen entre sus productos.
- La importación de listas de proveedor actualiza el costo por proveedor y sugiere precios según el margen; no cambia precios de venta sin una acción expresa.

## 7. Qué quedaba sin definir en las fuentes

| Tema | Tratamiento |
|---|---|
| Tolerancia de recepción | Parámetro; recibir de más siempre con autorización |
| Mercancía dañada | Diferencia registrada; almacén o condición de no vendible |
| Factura del proveedor distinta de lo recibido | V1, en cuentas por pagar |
| Evaluación de proveedores | V2 |
