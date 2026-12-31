# Dar de alta un producto que no está en el catálogo

## Para qué sirve

Para vender en el momento una pieza que no está registrada. Queda marcada para revisarse.

## Quién lo hace y qué permiso necesita

Quien tiene **Dar de alta en mostrador una pieza que queda por revisar**. <!-- permiso: cat.producto.alta_urgente -->

## Antes de empezar

- Busque primero el producto para no repetirlo.

## Pasos

1. Si la búsqueda no encuentra nada, seleccione **Dar de alta** o presione **Alt+A**.
2. Llene **Código**, **Código de barras (opcional)**, **Nombre**, **Unidad de medida**, **Categoría**, **Marca (opcional)**, **Impuestos**, el precio de venta, **Costo de referencia (opcional)** (solo si usted puede ver costos) y **Nota: qué llegó y de quién**.

   ![Cuadro para dar de alta la pieza](imagenes/06-alta-urgente.png)

3. Seleccione **Dar de alta y agregar**. La pieza entra al ticket y aparece «Pieza dada de alta: queda por revisar.».
4. Si el código ya existe, seleccione **Agregar el existente**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba el código.», «Escriba el nombre.», «Elija la unidad de medida.», «Elija la categoría.», «Marque al menos un impuesto.», «Escriba qué llegó y de quién.» | Falta un dato. | Complételo. |
| «Escriba un importe con punto decimal y hasta dos decimales.» | Precio o costo no válido. | Corríjalo. |
| «No sabemos si la pieza quedó dada de alta. Reintente: se manda lo mismo y no se duplica.» | No llegó la respuesta. | Seleccione **Reintentar**. |
| «La pieza pudo quedar dada de alta. Antes de repetirla, búsquela en la venta o en el catálogo.» | Cerrará sin confirmar. | Búsquela antes de repetir. |

Si el aviso ofrece **Dar de alta en el catálogo**, lo abre el formulario completo; allí el producto pide precio aparte («Falta ponerle precio en el catálogo para poder venderlo.»).

## Relacionado

- [Buscar un producto](02-buscar.md)
