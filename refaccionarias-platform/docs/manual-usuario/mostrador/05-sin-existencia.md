# Qué hacer si no hay existencia

## Para qué sirve

Para decidir qué hacer cuando se pide más de lo que hay.

## Quién lo hace y qué permiso necesita

El vendedor. Vender sin existencia requiere que la sucursal lo permita y la autorización de una persona con **Autorizar una salida sin existencia disponible**. <!-- permiso: inv.negativo.autorizar -->

## Antes de empezar

- La línea con falta se marca con **Faltan** y la cantidad.

## Pasos

1. Al confirmar la venta aparece **Productos sin existencia suficiente**, con lo que pide y lo que hay de cada producto.

   ![Cuadro de productos sin existencia suficiente](imagenes/05-venta-sin-existencia.png)

2. Elija para cada uno: **Vender solo lo disponible**, **Quitar de la venta** o **Vender sin existencia (pide autorización)**.
3. Seleccione **Aplicar**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Hay productos sin existencia suficiente. Decida qué hacer con cada uno.» <!-- error: BR-VEN-003 --> | Falta existencia. | Decida en el cuadro. |
| «No hay existencia suficiente y la sucursal no permite vender sin existencia. Venda lo disponible o quite la línea.» <!-- error: BR-INV-006 --> | No se permite vender sin existencia. | Venda lo disponible o quite la línea. |

## Relacionado

- [Vender en mostrador](01-vender.md)
