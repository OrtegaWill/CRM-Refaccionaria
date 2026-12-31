# Recibir en partes, corregir y devolver

## Para qué sirve

Meter al almacén lo que llega de una compra, completo o en partes, corregir una recepción capturada de más y devolver mercancía al proveedor.

## Quién lo hace y qué permiso necesita

Lo hace quien tenga estos permisos:

- Recibir y corregir: «Recibir mercancía contra una compra». <!-- permiso: com.recepcion.registrar -->
- Devolver al proveedor: «Registrar devoluciones a proveedor». <!-- permiso: com.devolucion.registrar -->
- Cerrar o cancelar la compra: el permiso de compras. <!-- permiso: com.compra.registrar -->
- Si recibe de más o corrige una recepción, otra persona con «Autorizar recibir de más y corregir una recepción» debe autorizarlo. <!-- permiso: com.recepcion.autorizar -->

## Antes de empezar

- Para recibir debe estar **Registrada** o **Recibida en parte**.
- Para recibir debe haber un almacén de la sucursal activo.

## Pasos

Todo se hace desde el detalle de la compra: abra **Compras** (`/compras/directas`) y active la fila de la compra.

### Recibir completa o en partes

1. En la compra **Registrada** o **Recibida en parte**, pulse **Recibir**.
2. Si ve los almacenes, puede elegir **Almacén de destino (opcional)** y, cuando aplique, **Almacén de lo dañado**.
3. Capture lo que llegó. Puede escanear o escribir en **Código de barras o código** y pulsar Enter: cada lectura suma una pieza recibida. También puede escribir en **Recibida ahora** y **Dañada ahora** de cada producto.
4. Pulse **Confirmar recepción**. La pantalla muestra el folio de la recepción.

Lo que falte queda pendiente; repita los pasos cuando llegue. Si captura más de lo comprado, la línea avisa «Excede lo comprado en» y la cantidad, y al confirmar se pide la autorización de otra persona. <!-- permiso: com.recepcion.autorizar -->

![Detalle de una compra con lo recibido y lo pendiente](imagenes/07-recepcion-parcial.png)

Si lo que falta ya no va a llegar, con la compra **Recibida en parte** pulse **Cerrar compra** y escriba el **Motivo**. Si no se ha recibido nada y la compra no va, pulse **Cancelar compra** y escriba el **Motivo**. Ambas requieren el permiso de compras. <!-- permiso: com.compra.registrar -->

### Corregir una recepción capturada de más

Solo se corrige hacia menos. Para recibir más, haga una recepción nueva.

1. En la sección **Recepciones**, pulse **Corregir** en la recepción.
2. Escriba la cantidad correcta en **Recibida correcta** o **Dañada correcta**.
3. Elija el **Motivo de la corrección** y pulse **Corregir recepción**.

Se compensa lo capturado de más y queda una recepción correctiva; la original no se edita. Corregir pide la autorización de otra persona. <!-- permiso: com.recepcion.autorizar -->

### Devolver mercancía al proveedor

1. En la recepción, pulse **Devolver al proveedor**.
2. Escriba cuánto devuelve en **Devolver de lo vendible** o **Devolver de lo dañado**.
3. Elija el **Motivo de la devolución**, escriba **Observaciones (opcional)** y pulse **Devolver al proveedor**.
4. Revise el resultado y pulse **Listo**. La existencia ya bajó; el saldo a favor que se muestra es informativo y no genera movimiento financiero.

Las recepciones correctivas no se devuelven: devuelva la recepción original.

## Si algo sale mal

- «Capture al menos una pieza recibida o dañada.» <!-- error: com.recepcion.sin_lineas -->
- «La compra está cancelada y no admite recepciones.» <!-- error: com.compra.cancelada -->
- «La compra está cerrada y no admite recepciones.» <!-- error: com.compra.cerrada -->
- «La compra ya se recibió completa.» <!-- error: com.compra.recibida -->
- «La compra ya tiene recepciones: no se cancela ni se edita.» <!-- error: com.compra.con_recepciones -->
- «Parte de lo recibido ya se vendió o salió: no hay existencia para corregir esa cantidad.» <!-- error: com.recepcion.correccion_sin_existencia -->
- «Parte de lo recibido está reservado. Libere o reduzca primero esas reservas y vuelva a corregir.» <!-- error: com.recepcion.correccion_afecta_reservas -->
- «Lo devuelto no puede exceder lo recibido ni lo que ya se devolvió.» <!-- error: BR-COM-003 -->
- «No hay existencia suficiente en el almacén para devolver esa cantidad.» <!-- error: com.devolucion.sin_existencia -->
- «Inventarios no está disponible: no se pueden recibir existencias.» <!-- error: com.inventarios.modulo_no_disponible -->
- Si aparece «No sabemos si la recepción quedó registrada», no la capture de nuevo: pulse **Reintentar con los mismos datos** o **Consultar si ya se registró**.

## Relacionado

- [Comprar directo y recibir](README.md)
- [Registrar el documento del proveedor](04-documento-del-proveedor.md)
- [Referencia de pantallas](referencia.md)
