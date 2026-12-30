# Vender en mostrador y enviar a caja

## Para qué sirve

Para registrar la venta de principio a fin.

## Quién lo hace y qué permiso necesita

El vendedor, con **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**. <!-- permiso: ven.venta.crear --> Para cobrar en la misma pantalla necesita además **Cobrar documentos, registrar reembolsos y reimprimir comprobantes**. <!-- permiso: pos.cobro.registrar -->

## Antes de empezar

- La sucursal debe tener precios y almacén de venta configurados.
- Si va a cobrar, abra su turno en **Caja**.

## Pasos

1. Abra **Venta** (`/venta`). El ticket está a la derecha y el cursor en **Buscar producto**.

   ![Venta de mostrador sin productos](imagenes/01-venta-vacia.png)

2. Agregue cada producto. Vea [buscar un producto](02-buscar.md).

   ![Venta con varias líneas en el ticket](imagenes/03-venta-con-lineas.png)

3. Ajuste la cantidad con **−** y **+**, o escríbala en el campo de cantidad y presione **Enter**. **Quitar** elimina la línea y **Deshacer** la regresa.
4. Si hace falta, [elija al cliente](03-cliente-y-unidad.md). Sin cliente la venta es a **Público en general**.
5. Revise **Subtotal**, **Descuento**, **Impuestos** y **Total**.
6. Termine de una de estas formas:
   - **Cobrar** (**F9**): cobra en este momento. Vea el capítulo de caja.
   - **pendiente**: confirma la venta y la deja pendiente de cobro. El cajero la cobra en **Caja**, **Pendientes de cobro**.
   - **a crédito** (**Alt+C**): la carga a la cuenta del cliente.
   - **con anticipo**: usa un anticipo del cliente. Vea el capítulo de anticipos.
   - **cotización** (**Alt+G**): la guarda sin vender. Vea el capítulo de cotizaciones.
7. Al terminar aparece el folio. Si tiene permiso de cobro, use **Imprimir comprobante** o **Reimprimir comprobante**.

**Cancelar** borra todo el ticket y pregunta «Se borra todo lo capturado en este ticket. ¿Cancelar la venta?».

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tienes un turno abierto. Ábrelo en Caja para poder cobrar.» | No puede cobrar sin turno. | Seleccione **Ir a Caja** o deje la venta pendiente. |
| «Tu turno es de un día anterior. Haz el corte en Caja y abre uno nuevo antes de cobrar.» | El turno quedó abierto de otro día. | Haga el corte y abra uno nuevo. |
| «El ticket está vacío: agrega un producto antes de cobrar.» | No hay líneas. | Agregue un producto. |
| «El total todavía se está calculando. Vuelve a cobrar en un momento.» | Aún calcula. | Espere y repita. |
| «El total cambió desde que usted lo vio. Revise el nuevo total y vuelva a cobrar.» <!-- error: ven.calculo.desactualizado --> | Cambió un precio o descuento. | Revise el total con el cliente. |
| «No hay un almacén definido para regresar esta pieza (o el de donde salió ya no está activo). Indique otro almacén en la línea o avise al administrador.» <!-- error: ven.almacen.no_definido --> | Falta configurar. | Avise al administrador. |
| «Un producto no tiene precio vigente, o falta elegir la lista de precios. Pida a quien administra que lo revise en Catálogo, Precios, o en Administración, Parámetros.» <!-- error: ven.precio.sin_precio --> | Falta precio. | Avise al administrador. |
| «Uno de los productos está inactivo y no se puede vender.» <!-- error: ven.concepto.inactivo --> | Producto dado de baja. | Quítelo. |
| «No se puede dar crédito al público en general.» <!-- error: ven.credito.cliente_no_identificado --> | Falta el cliente. | Elija un cliente. |
| «Este cliente no tiene crédito asignado.» <!-- error: fin.credito.sin_linea --> | Sin línea de crédito. | Cobre de contado. |
| «El crédito de este cliente está cancelado: no puede comprar a crédito.» <!-- error: fin.credito.cancelada --> | Crédito cancelado. | Cobre de contado. |
| «Esta venta ya estaba registrada.» <!-- error: ven.documento.ya_confirmado --> | Se envió dos veces. | No repita. |

Con crédito excedido o documentos vencidos aparece **La venta a crédito se detuvo**: **Pedir autorización** pide a otra persona que la apruebe; **Cobrar de contado** la cobra; **Dejar de contado, pendiente de cobro** la envía a caja.

## Relacionado

- [Dejar en espera](07-en-espera.md)
