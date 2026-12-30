<!-- capitulo: despues -->

# Consultar la existencia en otras sucursales

## Para qué sirve

Para saber qué sucursales de la empresa tienen un producto cuando en la suya no hay, antes de pedirlo o de ofrecerlo al cliente. El dato es **informativo**: no aparta piezas ni promete nada. Es lo último que cada sucursal informó, con su fecha.

## Quién lo hace y qué permiso necesita

Cualquier persona que consulta existencias: vendedor, cajero, almacenista o encargado.

- Ver la pantalla: **Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento**. <!-- permiso: inv.existencia.consultar -->
- Buscar el producto: **Consultar el catálogo de conceptos y sus clasificaciones**. <!-- permiso: cat.producto.consultar -->
- Ver la cantidad exacta de cada sucursal: **Ver la cantidad exacta que otras sucursales dicen tener (sin él, solo «hay» o «no hay»)**. <!-- permiso: inv.existencia.consultar_red_cantidad --> Sin este permiso solo se ve si hay o no.

## Antes de empezar

- Esta pantalla no muestra la existencia de su propia sucursal: esa está en **Existencias** (vea [Existencias, almacenes, mínimos y resurtido](../existencias/README.md)).
- Cada sucursal informa lo que tiene disponible (su existencia menos lo reservado, sin lo que viene en camino) y el dato llega a las demás por el central, cada cierto tiempo. Por eso puede estar atrasado.

## Pasos

1. Seleccione **Existencias > Existencia en otras sucursales** (`/existencias/existencia-red`).
2. En **Buscar producto** escriba el código, el código de barras o el nombre, y elija el producto en **Producto**.
3. Seleccione **Consultar**. Mientras busca dice «Consultando las demás sucursales…».

   ![Existencia de un producto en otras sucursales, con la fecha de cada dato](imagenes/13-existencia-otras-sucursales.png)

4. Arriba aparece el código y el nombre del producto, y un aviso:
   - «Hay existencia reportada en otra sucursal. Es informativa: no se aparta ni se promete.»
   - o «Ninguna sucursal reporta existencia con los últimos datos recibidos. Esto no es definitivo: el dato puede estar atrasado. Confirma con la sucursal o cotiza.»
5. La tabla muestra, por sucursal:
   - **Sucursal**.
   - **Existencia**: **Hay** o **No reporta existencia**.
   - **Cantidad**: solo con el permiso de la cantidad exacta.
   - **Dato al**: la fecha del dato y hace cuánto se informó: «hace menos de un minuto», o en minutos («min»), horas («h») o días («d»).
   - **Estado del dato**: **Vigente** o **Atrasado**. Si la empresa no ha fijado a partir de cuántos minutos un dato es atrasado, aparece siempre **Vigente**; la fecha se muestra igual.
6. Si le interesa una sucursal, pídale la mercancía: vea [Pedir mercancía a otra sucursal](01-pedir-mercancia-a-otra-sucursal.md).

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elige el producto.» | Seleccionó **Consultar** sin elegir producto. | Elija el producto. |
| «No hay otras sucursales con datos de este producto.» | Ninguna otra sucursal ha informado este producto. | Confirme con la otra sucursal o cotice. |
| «Para elegir un producto necesitas el permiso de consultar el catálogo.» | Su rol no puede buscar productos. | Pida a quien administra la sucursal que revise su rol. |
| «No tienes permiso para consultar las existencias» | Su rol no tiene el permiso de consultar existencias. | Seleccione **Volver al inicio** y pida que revisen su rol. |
| El mensaje del error con **Reintentar** | No se pudo consultar. | Seleccione **Reintentar**. |

## Relacionado

- [Pedir mercancía a otra sucursal](01-pedir-mercancia-a-otra-sucursal.md)
- [Existencias, almacenes, mínimos y resurtido](../existencias/README.md)
- [Referencia de la pantalla](referencia.md#existencia-en-otras-sucursales)
