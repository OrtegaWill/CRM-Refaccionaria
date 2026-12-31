# Cargar la existencia inicial

## Para qué sirve

Para dar de alta las piezas que ya están en el almacén al empezar a usar el sistema.

## Quién lo hace y qué permiso necesita

Se necesitan los dos: **Registrar movimientos manuales y existencias de apertura; fijar mínimos y máximos** <!-- permiso: inv.movimiento.registrar --> y **Consultar y escribir el costo de referencia y consultar el margen mínimo**. <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- Los productos deben estar en el catálogo.
- Solo entra a productos sin movimientos en el almacén elegido.
- Cuente las piezas y tenga el costo de cada una.

## Pasos

1. Entre a **Existencias**, pestaña **Existencia inicial** (`/existencias/apertura`).
2. Seleccione **Descargar plantilla**. Lleva las columnas `codigo`, `cantidad` y `costo_unitario`.
3. Llénela. Guárdela como **.csv**: en Excel, Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)». No la guarde como libro de Excel. Admite hasta 5,000 filas.
4. Elija el **Almacén de la existencia inicial** y el **Archivo de la plantilla (.csv)**.
5. Seleccione **Simular**. No cambia nada; muestra cuántas filas son correctas y cuáles tienen error.

   ![Simulación de la existencia inicial](imagenes/05-existencia-inicial-simulada.png)

6. Si hay errores, corrija el archivo y vuelva a simular.

   ![Simulación con filas por corregir](imagenes/06-existencia-inicial-errores.png)

7. Sin errores, seleccione **Aplicar**. Aparece «Existencia inicial aplicada».

### Capturar a mano

Para pocos productos, en **Capturar a mano** seleccione **Agregar línea** y escriba código, cantidad y costo unitario. Puede quitar una línea con **Quitar**. Seleccione **Simular líneas** (o presione **Enter** en un campo) y después **Aplicar**. Si sale de la pantalla con líneas sin guardar, se le pregunta antes.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».» | Eligió otro tipo de archivo. | Guárdelo como .csv. |
| «Elija el almacén.» | Falta el almacén. | Elíjalo. |
| «El archivo tiene errores: no se aplicó nada.» <!-- error: inv.apertura.con_errores --> | Hay filas con error. | Corrija y simule de nuevo. |
| «El archivo no es válido. Use la plantilla.» <!-- error: inv.apertura.archivo_no_valido --> | El archivo no sigue la plantilla. | Use la plantilla. |
| «Una existencia inicial solo entra a un producto sin movimientos en ese almacén.» <!-- error: inv.apertura.concepto_con_movimientos --> | El producto ya tiene movimientos. | Corrija su existencia con un ajuste o un conteo. |
| «Falta la simulación previa. Simule de nuevo antes de aplicar.» <!-- error: inv.apertura.simulacion_requerida --> | No se ha simulado. | Simule. |
| «El archivo o los datos cambiaron desde la simulación. Simule de nuevo antes de aplicar.» <!-- error: inv.apertura.simulacion_obsoleta --> | Algo cambió. | Simule de nuevo. |
| «No sabemos si se aplicó. Reintenta: se vuelve a enviar exactamente lo mismo.» | No llegó la respuesta. | Seleccione **Reintentar**. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Existencia inicial](referencia.md#existencia-inicial)
