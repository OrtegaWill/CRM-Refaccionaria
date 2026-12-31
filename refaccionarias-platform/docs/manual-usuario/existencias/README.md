# Existencias, almacenes, mínimos y resurtido

## Para qué sirve

Para saber cuántas piezas hay de cada producto y en qué almacén, qué está apartado, qué hace falta surtir y cuánto vale el inventario.

Las tareas de este capítulo:

- Consultar la existencia de un producto y sus movimientos (esta página)
- [Qué es una reserva y cómo liberarla](01-reservas.md)
- [Atender negativos pendientes](02-negativos.md)
- [Cargar la existencia inicial](03-existencia-inicial.md)
- [Definir mínimos y máximos y usar el resurtido](04-minimos-y-resurtido.md)
- [Productos sin movimiento](05-sin-movimiento.md)
- [Consultar la valuación](06-valuacion.md)
- [Almacenes y ubicaciones](07-almacenes.md)
- [Verificar los saldos](08-verificacion.md)

## Quién lo hace y qué permiso necesita

Quien consulta existencias necesita **Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento**. <!-- permiso: inv.existencia.consultar -->

Para ver costos se necesita además **Consultar y escribir el costo de referencia y consultar el margen mínimo**. <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- El producto debe estar en el catálogo y manejar existencias.
- La existencia no se edita a mano. Cada entrada y salida queda registrada como un movimiento, y la existencia es el resultado de sumarlos. Si algo está mal, se corrige con un ajuste (capítulo «Conteos, ajustes, mermas y traspasos entre almacenes»); no se borra lo ya registrado.

## Pasos

1. Entre a **Existencias** y elija la pestaña **Existencias** (`/existencias/saldos`).
2. Escriba el código o el nombre en **Buscar producto**. Si quiere ver un solo almacén, elíjalo en **Almacén**. Marque **Solo con existencia** para quitar de la lista lo que no tiene piezas.
3. Lea las columnas:
   - **Existencia**: piezas que hay. La etiqueta **Negativa** avisa que el saldo está por debajo de cero.
   - **Reservado**: piezas apartadas.
   - **Disponible**: lo que todavía se puede usar.
   - **En tránsito**: piezas que van en un traspaso.

   ![Lista de existencias por producto y almacén](imagenes/01-existencias-lista.png)

4. Para ver la historia del producto, seleccione **Kardex** en su fila.

   ![Movimientos de un producto en un almacén](imagenes/02-existencias-kardex.png)

5. En el kardex puede filtrar por **Desde (AAAA-MM-DD)**, **Hasta (AAAA-MM-DD)** y **Tipo**, y seleccionar **Aplicar**. Marque **Más recientes primero** si quiere ver arriba lo último.

### Registrar una entrada o una salida manual

Con el permiso **Registrar movimientos manuales y existencias de apertura; fijar mínimos y máximos** aparece **Registrar movimiento** en cada fila. <!-- permiso: inv.movimiento.registrar -->

1. Seleccione **Registrar movimiento**.
2. Elija el **Tipo de movimiento**: **Merma**, **Ajuste de salida** o **Ajuste de entrada**. El **Ajuste de entrada** solo aparece si además puede ver costos.
3. Escriba la **Cantidad** con punto decimal. En una entrada, escriba también el **Costo unitario**.
4. Elija el **Motivo** y, si quiere, anote **Observaciones**.
5. Seleccione **Registrar movimiento**. Aparece «Movimiento registrado».

Este registro se aplica en el momento. Los ajustes y mermas que piden autorización se capturan en **Ajustes y mermas** (capítulo «Conteos, ajustes, mermas y traspasos entre almacenes»).

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «La cantidad debe ser mayor que cero.» | La cantidad está vacía o no es válida. | Escriba una cantidad mayor que cero. |
| «Elija un motivo.» | Falta el motivo. | Elíjalo. |
| «Escriba el costo unitario (hasta cuatro decimales).» | Falta el costo de la entrada. | Escríbalo. |
| «Todavía no hay motivos configurados. Pida al administrador que los dé de alta en Administración, Catálogos, Motivos.» | No hay motivos para elegir. | Avise al administrador. |
| «No hay existencia disponible suficiente y la sucursal no permite existencia negativa.» <!-- error: BR-INV-006 --> | La salida es mayor que lo disponible. | Revise la cantidad; la pantalla muestra el disponible. |
| «Ese concepto no maneja existencias.» <!-- error: BR-CAT-005 --> | El producto no lleva inventario. | Revise que sea el producto correcto. |
| «Un almacén no vendible no vende, no consume órdenes ni reserva. Use ajuste, merma, traspaso o devolución a proveedor.» <!-- error: inv.almacen.no_vendible --> | La operación no se permite en ese almacén. | Use otro almacén u otra operación. |
| «No sabemos si se guardó. Reintenta: se vuelve a enviar exactamente lo mismo.» | No llegó la respuesta. | Seleccione **Reintentar**; no se duplica. |

Si escribe un número con coma, la pantalla le pide usar punto decimal y no usar separador de miles.

## Relacionado

- [Referencia por pantalla](referencia.md)
- Capítulo «Compras, órdenes, recepciones y proveedores»: las compras recibidas también dan entrada a la mercancía.
