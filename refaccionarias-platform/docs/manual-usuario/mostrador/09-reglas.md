# Poner reglas de descuento

## Para qué sirve

Para que el sistema aplique solo los descuentos de producto, categoría, volumen y promoción.

## Quién lo hace y qué permiso necesita

El administrador, con **Administrar listas de precios y precios**. <!-- permiso: cat.precio.administrar -->

## Antes de empezar

- Los productos y categorías deben existir y estar activos.

## Pasos

1. Abra **Ventas**, pestaña **Reglas de descuento** (`/ventas/reglas`).

   ![Lista de reglas de descuento](imagenes/10-reglas-de-descuento.png)

2. Seleccione **Nueva regla**, o **Editar** en una existente.
3. Elija el tipo: **Por producto**, **Por categoría**, **Por volumen** o **Promoción**. El tipo no se cambia después.
4. Escriba **Nombre**, **Porcentaje (%)**, **Vigente desde (AAAA-MM-DD)** y **Vigente hasta (AAAA-MM-DD, vacío: sin fin)**; según el tipo, el producto, la **Categoría** o la **Cantidad mínima**. Al editar puede marcar o quitar **Activa**.
5. Seleccione **Guardar**.

En cada línea se aplica un solo descuento, el mayor. Los descuentos no se suman.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba el nombre de la regla.», «Elija el producto.», «Elija la categoría.» | Falta un dato. | Complételo. |
| «Escriba la fecha como AAAA-MM-DD.» | Fecha mal escrita. | Corrija. |
| «La fecha final no puede ser anterior a la inicial.» | Fechas invertidas. | Corrija. |
| «La regla ya se usó en ventas: la nueva vigencia debe seguir cubriendo esas fechas.» <!-- error: ven.regla.vigencia_en_uso --> | No puede recortar fechas ya usadas. | Ajuste la vigencia. |
| «El producto o la categoría no existe o está inactivo.» <!-- error: ven.regla.referencia_no_valida --> | Referencia inválida. | Elija otra. |

## Relacionado

- [Aplicar un descuento](04-descuentos.md)
