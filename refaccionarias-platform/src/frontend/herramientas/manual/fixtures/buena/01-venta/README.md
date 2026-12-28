# Venta de mostrador

## Para qué sirve

Cobrar lo que el cliente lleva. Hay una demora normal al abrir la caja.

## Quién lo hace y qué permiso necesita

El cajero, con el permiso de vender. <!-- permiso: ven.venta.cancelar -->

## Antes de empezar

Abra su turno en `/caja/turno`.

## Pasos

1. Abra `/venta` y seleccione **Cobrar**.

   ![Venta con un producto](imagenes/01-venta-lista.png)

## Si algo sale mal

| Mensaje exacto                                                           | Qué significa | Qué hacer     |
| ------------------------------------------------------------------------ | ------------- | ------------- |
| «No tienes un turno abierto. Ábrelo en Caja.» <!-- error: BR-POS-001 --> | No hay turno  | Abra su turno |

## Relacionado

- [Referencia](referencia-venta.md#botones-y-opciones)
- [Ficha del cliente](referencia-venta.md) y `/clientes/terceros/:id`
