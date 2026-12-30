# Aplicar un descuento o cambiar un precio

## Para qué sirve

Para dar un descuento o un precio distinto en una línea.

## Quién lo hace y qué permiso necesita

El vendedor con **Dar un descuento a mano, hasta el límite del rol** <!-- permiso: ven.descuento.manual --> o **Cambiar un precio a mano, hasta el límite del rol**. <!-- permiso: ven.precio.modificar -->

## Antes de empezar

- La línea ya debe estar en el ticket. Las líneas que vienen de una cotización no se ajustan.

## Pasos

1. En la línea, seleccione **Descuento**, o presione **Alt+D** para la última línea.
2. En **Qué ajustar** elija **Descuento**, **Precio** o **Quitar ajuste**.
3. Escriba **Descuento (%)** (mayor que 0 y hasta 100) o **Precio unitario**, con punto decimal.
4. Seleccione **Aplicar**.

   ![Línea con descuento en el ticket](imagenes/04-venta-descuento.png)

Los descuentos **no se suman**: en cada línea se aplica uno solo, el mayor de los que correspondan. Un precio a mano no recibe además el descuento del cliente. Todo ajuste a mano pide la autorización de otra persona; la línea lo marca con **Pide autorización**. Al confirmar la venta se abre el cuadro de autorización, donde esa persona escribe su acceso y contraseña.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escribe un porcentaje mayor que 0 y hasta 100, con punto decimal.» | Porcentaje no válido. | Corríjalo. |
| «Escribe un precio mayor que 0, con punto decimal.» | Precio no válido. | Corríjalo. |
| «Una línea no puede tener precio y descuento a mano a la vez.» <!-- error: BR-VEN-004 --> | Dos ajustes en la línea. | Deje solo uno. |
| «La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelve a pedirla.» <!-- error: core.autorizacion.no_valida --> | No se pudo usar. | Pídala otra vez. |

## Relacionado

- [Reglas de descuento](09-reglas.md)
