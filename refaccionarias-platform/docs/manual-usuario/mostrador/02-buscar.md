# Buscar un producto

## Para qué sirve

Para encontrar el producto por código de barras, número de parte o descripción.

## Quién lo hace y qué permiso necesita

El vendedor, con **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**. <!-- permiso: ven.venta.crear -->

## Antes de empezar

- Abra **Venta**.

## Pasos

1. Presione **F2** para ir a **Buscar producto**.
2. Pase el lector de código de barras, o escriba el número de parte o parte del nombre.

   ![Resultados de una búsqueda en la venta](imagenes/02-venta-busqueda.png)

3. Si hay un solo resultado, **Enter** lo agrega. Si hay varios, márquelo con **↑** y **↓** y presione **Enter**, haga doble clic o seleccione **Agregar**. **Enter** con el campo vacío no agrega nada.
4. Los códigos leídos con el lector aparecen en una lista mientras se buscan. Si hay varios resultados, elija cuál agregar; **Reintentar** vuelve a buscarlo y **Descartar** lo quita.
5. Para conocer el precio sin agregar, presione **F4** (**Consultar precio**), busque el producto y seleccione **Ver precio**.

Sin escribir nada, si usted tiene permiso de reportes de ventas, se muestran los más vendidos de los últimos días.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No hay resultados para este código. No se agregó nada.» | El código no existe en el catálogo. | **Reintentar**, **Descartar** o **Dar de alta**. |
| «Revise el código o busque por una parte del nombre.» | La búsqueda no encontró nada. | **Buscar otra cosa**. |
| «Hay varios resultados: elija cuál agregar.» | El código coincide con varios. | Elija uno. |
| «La cantidad no puede tener 8 dígitos o más: parece un código leído. Escriba la cantidad; el código se lee en la búsqueda (F2).» | Se leyó un código en la cantidad. | Escriba la cantidad y lea en la búsqueda. |
| «La cantidad debe ser mayor que cero.» | Cantidad en cero. | Escriba una mayor. |

## Relacionado

- [Alta de un producto](06-alta-urgente.md)
