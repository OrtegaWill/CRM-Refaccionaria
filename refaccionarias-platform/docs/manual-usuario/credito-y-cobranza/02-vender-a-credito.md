# Vender a crédito y qué pasa al rebasar el límite

## Para qué sirve

Entrega la mercancía y deja el importe como deuda del cliente, con la fecha de vencimiento según su plazo.

## Quién lo hace y qué permiso necesita

Quien vende en mostrador: Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera. <!-- permiso: ven.venta.crear --> Para ver en el ticket el límite, el saldo y el disponible se necesita además: Administrar líneas de crédito, ver documentos por cobrar y estados de cuenta. <!-- permiso: fin.credito.administrar -->

## Antes de empezar

- El cliente debe tener crédito activo (vea [Dar crédito](01-dar-credito.md)).
- El ticket debe tener productos y un cliente elegido con **F3**. Al público en general no se le da crédito.

## Pasos

1. En **Venta** (`/venta`), agregue los productos y elija al cliente con **F3**.
2. Revise el crédito del cliente que aparece en el ticket (**Límite**, **Saldo**, **Disponible**).
3. Oprima **a crédito** o las teclas **Alt+C**.
4. Al terminar verá **Venta a crédito** con su folio.

La venta se detiene si el total pasa del disponible o si el cliente tiene documentos vencidos. En ese caso:

1. El sistema abre **Se necesita autorización**. Una persona con el permiso Autorizar una venta a crédito sin disponible o con saldo vencido, hasta el límite del rol <!-- permiso: fin.credito.autorizar_excedente --> escribe su **Acceso del autorizador** y su **Contraseña del autorizador**, además del **Motivo (obligatorio)**, y oprime **Autorizar**. Su sesión no se cierra.
2. Si esa persona no está, oprima **Esperar a otra persona**. Cuando la autorice, vuelva a guardar con los mismos datos.
3. Si nadie la autoriza, verá **La venta a crédito se detuvo**: «El importe a crédito excede el disponible o el cliente tiene documentos vencidos. No se registró. Pide la autorización o cobra la venta de contado.» Oprima **Pedir autorización** o **Cobrar de contado**. Si usted no cobra, use **Dejar de contado, pendiente de cobro**.

Un documento se considera vencido cuando tiene saldo y pasó su fecha de vencimiento más los días de gracia que tenga fijados su empresa (si no tiene ninguno, no hay gracia).

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Este cliente no tiene crédito asignado.» <!-- error: fin.credito.sin_linea --> | No tiene crédito | Pida que se le asigne o cobre de contado |
| «El crédito de este cliente está cancelado. Puede abonar, pero no comprar a crédito.» <!-- error: fin.credito.cancelada --> | Crédito cancelado | Cobre de contado |
| «La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelva a pedirla.» <!-- error: core.autorizacion.no_valida --> | La autorización no corresponde a esta venta | Pida otra |

El ticket también puede avisar: «no tiene crédito asignado. Se puede asignar en Crédito.», «El cliente tiene documentos vencidos: vender a crédito necesita la autorización de otra persona.» o «El total pasa del crédito disponible: vender a crédito necesita la autorización de otra persona.»

## Relacionado

- [Ver lo que se debe y el estado de cuenta](05-estado-de-cuenta-y-por-cobrar.md)
