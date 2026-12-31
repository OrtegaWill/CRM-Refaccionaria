# Cobrar

## Para qué sirve

Para registrar el pago de una venta o de un documento pendiente.

## Quién lo hace y qué permiso necesita

El cajero, con **Cobrar documentos, registrar reembolsos y reimprimir comprobantes**. <!-- permiso: pos.cobro.registrar -->

## Antes de empezar

- Tener abierto un turno de hoy.

## Pasos

1. En la venta presione **F9**, o abra **Caja**, **Pendientes de cobro** (`/caja/pendientes`), busque por **Folio o cliente** y seleccione **Cobrar**.

   ![Lista de documentos pendientes de cobro](imagenes/03-pendientes-de-cobro.png)

2. Si el cliente tiene anticipos, el sistema puede ofrecer aplicarlos antes de cobrar.
3. Seleccione la forma de pago y elija cuánto recibe en cada una. El cursor empieza en efectivo.

   ![Cuadro de cobro con las formas de pago](imagenes/04-cobrar-formas-de-pago.png)

4. **Poner lo que falta** completa el importe en esa forma. Las formas que piden aprobación tienen el campo de folio de la terminal: escriba solo el folio, nunca el número de la tarjeta.
5. Para pago mixto, escriba importes en dos o más formas. El cambio solo sale del efectivo.

   ![Cobro con dos formas de pago](imagenes/05-pago-mixto.png)

6. Seleccione el botón, que dice cuánto se cobra, cuánto falta o cuánto cambio se da. Sin ningún importe, **Enter** cobra el total en efectivo exacto. Un cobro parcial queda con saldo.
7. Aparece **Cobro registrado**, con folio y cambio. Seleccione **Imprimir comprobante** y luego **Nueva venta** o **Listo**.

Para vender a crédito, use **a crédito** en la venta. Con saldo a favor del cliente, en **Pendientes de cobro** use **Saldo a favor**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No hay un turno abierto. Abra su turno en Caja para cobrar.» <!-- error: BR-POS-001 --> | No hay turno. | Abra el turno. |
| «Su turno es de un día anterior. Haga el corte y abra uno nuevo antes de cobrar.» <!-- error: pos.turno.de_dia_anterior --> | Turno de otro día. | Haga el corte. |
| «Escriba el folio de aprobación de la terminal.» | Falta el folio. | Escríbalo. |
| «Un pago con tarjeta o transferencia necesita el folio de aprobación de la terminal.» <!-- error: BR-POS-002 --> | Falta el folio. | Escríbalo. |
| «La referencia parece un número de tarjeta. Escriba solo el folio de aprobación.» <!-- error: pos.pago.referencia_no_valida --> | Puso la tarjeta. | Escriba el folio. |
| «El importe debe ser mayor que cero.» | Importe en cero. | Corrija. |
| «Lo que cobra es más de lo que falta por pagar.» <!-- error: pos.cobro.excede_saldo --> | Se pasa. | Baje el importe. |
| «Este documento ya no tiene saldo por cobrar.» <!-- error: ven.documento.sin_saldo --> | Ya se cobró. | Revise. |
| «Ese documento ya lo cobró otra caja» | Otra caja lo cobró. | No cobre otra vez. |
| «Todavía no hay formas de pago configuradas. Pida al administrador que las dé de alta en Administración, Catálogos, Formas de pago. Sin ellas no se puede cobrar.» | Falta configurar. | Avise al administrador. |
| «No sabemos si se registró» | No llegó la respuesta. | **Reintentar con los mismos datos** o **Consultar si ya se registró**. No capture de nuevo. |

## Relacionado

- [Abrir el turno](01-abrir-turno.md)
