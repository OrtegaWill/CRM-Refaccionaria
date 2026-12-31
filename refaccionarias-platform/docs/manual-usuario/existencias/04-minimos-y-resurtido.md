# Definir mínimos y máximos y usar el resurtido

## Para qué sirve

Para indicar con cuántas piezas quiere trabajar cada producto y ver cuáles hay que surtir.

## Quién lo hace y qué permiso necesita

Para definir: **Registrar movimientos manuales y existencias de apertura; fijar mínimos y máximos**. <!-- permiso: inv.movimiento.registrar --> Para ver el resurtido: consultar existencias. <!-- permiso: inv.existencia.consultar --> Para elegir un producto nuevo se necesita además **Consultar el catálogo de conceptos y sus clasificaciones**. <!-- permiso: cat.producto.consultar -->

## Antes de empezar

- Decida para cada producto y almacén el **Mínimo**, el **Punto de reorden** y el **Máximo**. Puede dejar vacío el que aún no defina.

## Pasos

1. Entre a **Existencias**, pestaña **Mínimos y máximos** (`/existencias/minimos`).

   ![Lista de mínimos y máximos](imagenes/07-minimos-lista.png)

2. Seleccione **Definir umbrales**, elija el **Producto** y el **Almacén**. Para cambiar uno ya definido, seleccione **Editar** en su fila.

   ![Formulario para definir mínimo, reorden y máximo](imagenes/08-minimos-definir.png)

3. Escriba **Mínimo**, **Punto de reorden** y **Máximo**, en ese orden de menor a mayor.
4. Seleccione **Guardar**. Aparece «Mínimos y máximos guardados».
5. Entre a la pestaña **Resurtido** (`/existencias/resurtido`). Aparecen los productos cuyo disponible es menor o igual a su punto de reorden, con la **Cantidad sugerida**. Si no hay máximo, dice **Sin máximo definido**.

   ![Lista de resurtido](imagenes/09-resurtido-lista.png)

6. La sugerencia no descuenta lo que ya está pedido y no ha llegado; Compras toma esta lista y lo descuenta (capítulo «Compras, órdenes, recepciones y proveedores»).

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija el producto.» | Falta el producto. | Elíjalo. |
| «Elija el almacén.» | Falta el almacén. | Elíjalo. |
| «Escriba un número de cero en adelante, con hasta cuatro decimales.» | La cantidad no es válida. | Corríjala. |
| «Se exige mínimo, punto de reorden y máximo en ese orden.» <!-- error: inv.producto_almacen.rango_invalido --> | Las cantidades no van de menor a mayor. | Ordénelas. |
| «Otra persona cambió estos umbrales mientras usted los editaba. Ya se volvieron a leer: revise lo que usted escribió y guarde de nuevo.» | Alguien más guardó primero. | Revise y guarde. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Mínimos y máximos](referencia.md#mínimos-y-máximos)
- [Referencia: Resurtido](referencia.md#resurtido)
