# Procesos de inventario y operación entre sucursales

Fase 2 — 2026-11-29

Fuentes: D-01 §7.5–7.6; D-02 §3.7; D-05 §6. Estado: CONFIRMADO salvo donde se indica.

## 1. Principio común

Ningún proceso cambia una existencia directamente. Todos registran **movimientos** que nacen de un documento; el saldo se deriva de ellos (BR-INV-001 a BR-INV-003).

| Documento de origen | Movimiento que genera | Módulo que lo solicita |
|---|---|---|
| Recepción de compra | Entrada por compra | COM |
| Venta confirmada | Salida por venta | VEN |
| Devolución de cliente | Entrada por devolución | VEN |
| Devolución a proveedor | Salida por devolución a proveedor | COM |
| Traspaso enviado y recibido | Salida y entrada por traspaso | INV |
| Conteo autorizado | Ajuste por conteo | INV |
| Merma autorizada | Salida por merma | INV |
| Entrega de refacción al técnico | Salida por consumo de orden de servicio | TAL |
| Devolución de sobrante del taller | Entrada por devolución de taller | TAL |

Una línea de documento produce como máximo un movimiento de cada tipo (BR-INV-009).

## 2. Reserva

```mermaid
stateDiagram-v2
    [*] --> Activa: un documento reserva
    Activa --> Consumida: se surte la línea
    Activa --> Liberada: vence, se cancela el documento o se libera con permiso
    Consumida --> [*]
    Liberada --> [*]
```

Orígenes de reserva: apartado, pedido, línea autorizada de una orden de servicio, traspaso autorizado. Disponible = existencia − reservado.

## 3. Conteo físico

1. El supervisor programa el conteo por zona, completo o cíclico.
2. El almacenista cuenta sin ver la existencia del sistema.
3. El sistema compara y lista diferencias.
4. Una persona distinta de quien contó autoriza.
5. Se generan ajustes con folio, referidos al conteo.

Si hubo movimientos del producto entre la apertura y la captura de su línea, el sistema los señala y los descuenta de la diferencia.

## 4. Traspaso

```mermaid
stateDiagram-v2
    [*] --> Solicitado
    Solicitado --> Autorizado
    Solicitado --> Rechazado
    Autorizado --> Enviado: salida en origen; en tránsito
    Enviado --> RecibidoParcial: entrada parcial en destino
    Enviado --> Recibido: entrada total
    RecibidoParcial --> Recibido
    RecibidoParcial --> Cerrado: diferencia registrada
    Recibido --> Cerrado
    Rechazado --> [*]
    Cerrado --> [*]
```

Esta lista unifica las tres versiones de las fuentes (C-08): "preparado" de D-05 se absorbe en Autorizado, porque ninguna fuente le asigna un efecto propio. Estado: PROPUESTO.

En E1 el traspaso opera entre almacenes de la misma sucursal. Entre sucursales requiere sincronización (V1): la salida la registra el origen; la entrada, el destino; ambas pertenecen al mismo traspaso identificado globalmente.

## 5. Existencia negativa (DEC-044)

Por defecto no se vende sin existencia. Si la sucursal enciende el parámetro: un usuario con permiso autoriza la salida con motivo; el producto queda en la lista de negativos; la siguiente entrada lo regulariza y el costo de la salida se toma del último costo promedio conocido. Las fuentes no definían la regularización (G-ERP-12); este proceso es PROPUESTO.

## 6. Reabastecimiento

Cuando el disponible cruza el mínimo, el producto aparece en la sugerencia de resurtido, que propone compra o traspaso. En E1 la sugerencia usa mínimos y máximos; en V1 agrega rotación y plazo de entrega del proveedor.

## 7. Costo

Cada entrada por compra recalcula el costo promedio ponderado del producto en la sucursal. Las salidas toman el costo promedio vigente. El costo de operaciones pasadas no se recalcula (BR-INV-008).

## 8. Operación entre sucursales (V1)

| Proceso | Regla principal |
|---|---|
| Consulta de existencia en red | Muestra la antigüedad del dato de cada sucursal |
| Traspaso entre sucursales | Lo que está en tránsito no está disponible en el destino |
| Bodega central | Las compras entran a ella; las sucursales reciben por traspaso (BR-COM-001) |
| Distribución de catálogo y precios | Por versión completa desde el nivel central |
| Consolidación | Las operaciones viajan como eventos; el nivel central no modifica operaciones de la sucursal |
