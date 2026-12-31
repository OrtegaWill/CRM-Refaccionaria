# Productos por proveedor e historial de costos

## Para qué sirve

Guardar qué productos vende cada proveedor y con qué código, y consultar los costos a los que se ha recibido cada producto.

## Quién lo hace y qué permiso necesita

Lo hace quien tenga estos permisos:

- Productos por proveedor: «Registrar y consultar compras y productos por proveedor». <!-- permiso: com.compra.registrar -->
- Historial de costos: «Consultar y escribir el costo de referencia y consultar el margen mínimo». <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- El proveedor y el producto deben existir.
- El historial de costos se llena con las recepciones; sin recepciones no muestra renglones.

## Pasos

### Productos por proveedor

1. Abra **Productos por proveedor** (`/compras/productos-proveedor`) y pulse **Agregar producto**.
2. Elija el **Proveedor** y el **Producto**; escriba el **Código del proveedor (opcional)**.
3. Si es el proveedor principal, marque **Proveedor principal de este producto (los demás quedan como alternos)**. Deje marcado **Activo** si se sigue usando.
4. Pulse **Agregar**.

   ![Productos que surte un proveedor](imagenes/09-productos-proveedor.png)

Para cambiarlo, pulse **Editar** en la fila y después **Guardar cambios**.

### Historial de costos

Muestra los costos a los que se ha recibido cada producto.

1. Abra **Historial de costos** (`/compras/costos`).
2. Filtre por **Proveedor**, **Producto** y fechas **Desde** y **Hasta**.
3. La columna **Corregido** señala con «Sí» los renglones que se corrigieron.

   ![Historial de costos de un producto](imagenes/10-historial-costos.png)

## Si algo sale mal

- «Ese proveedor ya tiene ese producto.» Edite el renglón existente. <!-- error: com.producto_proveedor.repetido -->
- «Ese código de proveedor ya lo usa otro producto.» <!-- error: com.producto_proveedor.codigo_repetido -->
- «No hay cambios que guardar.»

## Relacionado

- [Comprar directo y recibir](README.md)
- [Pedir y comparar cotizaciones](02-cotizaciones.md)
- [Referencia de pantallas](referencia.md)
