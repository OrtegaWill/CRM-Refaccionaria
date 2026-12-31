# Comprar directo y recibir

## Para qué sirve

Registrar la mercancía que usted compra a un proveedor y meterla al almacén. Una compra queda con su folio y, al recibirse, sube la existencia. Este capítulo no cubre el pago al proveedor.

Las demás tareas de compras están aparte:

- [Sugerencia, requisiciones y órdenes de compra](01-sugerencia-requisiciones-y-ordenes.md)
- [Pedir y comparar cotizaciones](02-cotizaciones.md)
- [Recibir en partes, corregir y devolver](03-recepcion-correccion-y-devolucion.md)
- [Registrar el documento del proveedor](04-documento-del-proveedor.md)
- [Productos por proveedor e historial de costos](05-productos-y-costos.md)
- [Referencia de pantallas](referencia.md)

## Quién lo hace y qué permiso necesita

- Para ver las compras: «Registrar y consultar compras y productos por proveedor» o «Recibir mercancía contra una compra». <!-- permiso: com.compra.registrar --> <!-- permiso: com.recepcion.registrar -->
- Para capturar una compra: el primero de esos dos y, además, «Consultar y escribir el costo de referencia y consultar el margen mínimo». <!-- permiso: cat.costo.consultar -->
- Para recibir: «Recibir mercancía contra una compra». <!-- permiso: com.recepcion.registrar -->

## Antes de empezar

- El proveedor debe existir, estar activo, tener el rol de proveedor y no estar bloqueado para compras.
- Los productos deben estar activos y manejar existencias.
- Para recibir debe haber un almacén de la sucursal que esté activo.
- Tenga a la mano la factura o remisión del proveedor: su número se captura en la compra.

## Pasos

1. Abra **Compras** (`/compras/directas`) y pulse **Registrar compra**.

   ![Lista de compras con una compra recibida en parte](imagenes/01-compras-directas.png)

2. Elija el **Proveedor** y escriba el **Documento del proveedor (factura o remisión)**. La **Fecha del documento (AAAA-MM-DD, opcional)**, el **Almacén de destino (opcional)** y las **Observaciones (opcional)** pueden quedar vacíos.
3. En **Productos**, elija el **Producto**, escriba la **Cantidad** y el **Costo unitario sin IVA**, y pulse **Agregar producto** o la tecla Enter. El costo puede ser cero y se escribe con punto decimal. Repita por cada producto.
4. En **Qué hacer al registrar**, elija **Solo registrar la compra** o **Registrar y recibir ahora**. Con la segunda opción aparecen en la tabla las columnas **Recibida ahora** y **Dañada ahora**.
5. Pulse **Registrar compra** o **Registrar y recibir**. La pantalla avisa «La compra quedó registrada» con el folio.

Para recibir después, abra la compra en la lista y siga [Recibir en partes, corregir y devolver](03-recepcion-correccion-y-devolucion.md).

## Si algo sale mal

- «Ya hay una compra de ese proveedor con ese documento.» La compra ya está capturada; no la repita. <!-- error: com.compra.documento_repetido -->
- «El proveedor no existe, está inactivo o no tiene el rol de proveedor.» Revise al proveedor en el módulo de terceros. <!-- error: com.proveedor.no_valido -->
- «El proveedor está bloqueado para compras.» No se le puede comprar mientras siga bloqueado. <!-- error: com.proveedor.bloqueado -->
- «Uno de los productos está inactivo.» Quítelo de la compra o pida que se revise en el catálogo. <!-- error: com.concepto.inactivo -->
- «Ese producto no maneja existencias: no entra a una compra de mercancía.» Quítelo de la compra. <!-- error: BR-CAT-005 -->
- «No hay un almacén de destino definido. Elija uno o pida al administrador que lo configure.» <!-- error: com.almacen.no_definido -->
- «Agregue al menos un producto.» <!-- error: com.compra.sin_lineas -->
- «Hay un producto elegido sin agregar: agréguelo o quítelo antes de registrar.» Pulse **Agregar producto** o **Quitar el producto elegido**.
- Si aparece «No sabemos si la compra quedó registrada», no la capture otra vez. Pulse **Reintentar con los mismos datos** o **Consultar si ya se registró**.

## Relacionado

- [Referencia de pantallas](referencia.md)
- El capítulo de existencias explica cómo consultar lo que entró.
