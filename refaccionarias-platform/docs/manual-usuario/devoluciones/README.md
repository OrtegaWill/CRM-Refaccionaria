# Cancelaciones y devoluciones

## Para qué sirve

Corrige una venta ya registrada sin borrarla: la cancela completa o registra que el cliente regresa una parte o todas las piezas. El folio de la venta se conserva.

- **Cancelar** deshace la venta entera. Las piezas regresan al inventario y el dinero cobrado se devuelve en la misma forma de pago.
- **Devolver** se hace por línea y por cantidad. Usted indica en qué estado quedó cada pieza y si el valor se reembolsa en caja o queda como saldo a favor del cliente.

El detalle de cada botón, campo y mensaje está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Los nombres son los que se ven en **Administración**, apartado de roles.

| Para | Permiso |
|---|---|
| Pedir la cancelación de una venta | Solicitar la cancelación de una venta <!-- permiso: ven.venta.cancelar --> |
| Autorizar una cancelación | Autorizar la cancelación de una venta <!-- permiso: ven.cancelacion.autorizar --> |
| Registrar una devolución | Registrar devoluciones de venta <!-- permiso: ven.devolucion.registrar --> |
| Autorizar una devolución | Autorizar una devolución de venta <!-- permiso: ven.devolucion.autorizar --> |
| Autorizar una devolución fuera del plazo | Autorizar una devolución fuera del plazo <!-- permiso: ven.devolucion.autorizar_fuera_de_plazo --> |
| Devolver dinero en caja | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> |
| Consultar las devoluciones sin registrarlas | Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> |

Para abrir una venta desde **Documentos** necesita además el permiso de vender, Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera <!-- permiso: ven.venta.crear -->, o el de consulta de la tabla anterior.

Quien pide una cancelación o una devolución no puede autorizarla: la autoriza otra persona.

## Antes de empezar

- Tenga a la mano el folio de la venta.
- Si va a devolver dinero, tenga su turno de caja abierto y que sea de hoy (`/caja/turno`).
- Deben estar dados de alta los motivos de cancelación y de devolución en **Administración**, **Catálogos**, **Motivos** (`/administracion/catalogos`).
- Para dejar saldo a favor, la venta debe ser de un cliente identificado, no del público en general.
- Plazo para cancelar: lo fija su sucursal. Si no se ha fijado uno, solo se cancela el mismo día de la venta. Pasado el plazo, haga una devolución.
- Plazo para devolver: lo fija su sucursal. Fuera de plazo se pide una segunda autorización, de un nivel superior.
- Una venta que ya tiene devoluciones no se cancela: lo que falte se devuelve.

## Pasos

### Abrir la venta

1. Elija **Ventas** y la pestaña **Documentos** (`/ventas/documentos`).
2. Escriba el **Folio**, o filtre por **Estado** y por fechas.
3. En el renglón de la venta oprima **Ver**. Se abre el panel **Documento** con su folio, sus líneas y sus importes.

### Cancelar una venta del día

1. Abra la venta, como arriba.
2. Oprima **Cancelar la venta**. El botón solo aparece en una venta **Confirmado**, sin devoluciones y si usted tiene el permiso.

   ![Panel de la venta con el formulario de cancelación](imagenes/04-cancelar-documento.png)

3. Lea el aviso: se cancela toda la venta, por su importe total.
4. Si la venta tiene dinero cobrado, en **Reembolso en caja** verá lo que se devuelve en cada forma de pago. Si la forma de pago lo pide, escriba la **Referencia del reembolso**.
5. Elija el **Motivo de la cancelación**.
6. Si quiere, escriba **Observaciones (opcional)**.
7. Oprima **Cancelar la venta**.
8. En **Se necesita autorización**, la persona que autoriza escribe **Acceso del autorizador**, **Contraseña del autorizador** y **Motivo (obligatorio)**, y oprime **Autorizar**.
9. Verá **Venta cancelada** con el folio y el importe. Si hubo reembolso, oprima **Imprimir comprobante de reembolso** y entregue el dinero. Al final oprima **Listo**.

### Devolver una parte de una venta

1. Abra la venta y oprima **Devolver**.

   ![Lista de líneas con las cantidades por devolver](imagenes/02-devolucion-parcial.png)

2. En cada producto que regresa, escriba en **Devolver** la cantidad. La columna **Queda** dice lo máximo que puede escribir. Deje en blanco lo que no regresa.
3. En cada línea que devuelve, elija el destino de la pieza: **Regresa a la venta**, **No vendible** o **No reingresa**. En un servicio o en una pieza sin existencia propia solo aparece **No reingresa**.
4. Si aparece **Almacén de regreso**, elíjalo.
5. En **Qué se hace con el dinero** elija **Reembolso** o **Saldo a favor**.
6. Revise el recuadro con **Se devuelve**: el sistema calcula el importe y dice a dónde va y qué autorizaciones pedirá.
7. Elija el **Motivo de la devolución** y, si quiere, escriba **Observaciones (opcional)**.
8. Oprima **Registrar la devolución**.
9. La persona que autoriza completa **Se necesita autorización** y oprime **Autorizar**. Fuera de plazo se pide una segunda autorización.
10. Verá **Devolución registrada** con el folio y el importe. Oprima **Listo**.

Para devolver toda la venta, escriba en cada línea la cantidad que dice **Queda**.

### Devolución con reembolso, o como saldo a favor

1. Siga los pasos anteriores y en **Qué se hace con el dinero** elija **Reembolso**.

   ![Recuadro con el importe y el reembolso en caja](imagenes/03-devolucion-reembolso.png)

2. En **Reembolso en caja** verá cuánto se devuelve por cada forma de pago. El dinero sale en la misma forma en que se cobró: el efectivo en efectivo y la tarjeta a la tarjeta. No se puede cambiar. Si la venta se pagó con varias formas, se devuelve en el orden en que se cobró.
3. Si la forma de pago lo pide, escriba la **Referencia del reembolso**.
4. Registre la devolución. Entregue el dinero e imprima el comprobante con **Imprimir comprobante de reembolso**.
5. Si el cliente prefiere conservar el valor, elija **Saldo a favor**: no sale dinero de la caja.

Si la venta fue a crédito y todavía tiene adeudo, lo devuelto primero baja lo que el cliente debe. Lo que ya se había pagado con abonos solo se puede dejar como saldo a favor.

Para cambiar una pieza por otra: devuelva con **Saldo a favor** y haga una venta nueva.

### Devolución de una venta facturada: la nota de crédito

1. Una venta que ya tiene factura no se cancela desde aquí: cancele antes la factura (capítulo de facturación) o registre una devolución.
2. Registre la devolución igual que cualquier otra.
3. El sistema prepara la nota de crédito por lo devuelto. No la capture a mano.
4. Para verla, consulte **Ventas**, **Facturas** (capítulo de facturación).

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Ya pasó el plazo para cancelar esta venta. Corresponde una devolución.» <!-- error: ven.cancelacion.fuera_de_plazo --> | El plazo de cancelación terminó. | Haga una devolución. |
| «La venta ya tiene devoluciones: no se cancela; lo que falta se devuelve.» <!-- error: ven.cancelacion.con_devoluciones --> | Ya regresó una parte. | Devuelva lo que falta. |
| «Otra área impide cancelar esta venta por ahora…» (el aviso continúa en pantalla) | Normalmente, la venta ya está facturada. | Cancele antes la factura o registre una devolución. |
| «La venta ya está cancelada.» <!-- error: ven.documento.cancelado --> | Alguien la canceló. | No haga nada más. |
| «Se quiere devolver más de lo que queda por devolver. Revise lo que queda en cada línea.» <!-- error: BR-VEN-013 --> | Otra caja ya devolvió una parte. | Use **Devolver solo lo que queda** o corrija la cantidad. |
| «Para dejar saldo a favor hace falta un cliente identificado, no el público en general.» <!-- error: ven.devolucion.cliente_no_identificado --> | La venta fue al público en general. | Elija **Reembolso**. |
| «No hay un almacén definido para regresar esta pieza (o el de donde salió ya no está activo). Indique otro almacén en la línea o avise al administrador.» <!-- error: ven.almacen.no_definido --> | Falta saber a dónde regresa la pieza. | Elija el **Almacén de regreso** o avise al administrador. |
| «No tiene un turno abierto. Ábralo en Caja para devolver dinero.» <!-- error: BR-POS-001 --> | No hay turno. | Abra su turno en `/caja/turno`. |
| «Su turno es de un día anterior. Haga el corte en Caja y abra uno nuevo antes de devolver dinero.» <!-- error: pos.turno.de_dia_anterior --> | El turno es de otro día. | Haga el corte y abra uno nuevo. |
| «No hay efectivo suficiente en su caja para este reembolso. Pida a un supervisor que registre una entrada de caja y repita.» <!-- error: pos.reembolso.excede_efectivo --> | Falta efectivo en su caja. | Pida la entrada de caja y repita. |
| «Parte de lo devuelto lo pagó el cliente con abonos a una venta a crédito: eso se resuelve como saldo a favor, no como reembolso en dinero. Elija «Saldo a favor».» <!-- error: ven.devolucion.abonos_a_saldo_favor --> | Hay abonos de por medio. | Elija **Saldo a favor**. |

### Si no llega la respuesta

Si aparece **No sabemos si la cancelación quedó registrada** o **No sabemos si la devolución quedó registrada**, no la capture de nuevo. Oprima **Consultar si ya se registró** o **Reintentar con los mismos datos**. Así el dinero no se devuelve dos veces.

## Relacionado

- [Referencia por pantalla](referencia.md)
- Capítulos de venta de mostrador, de caja y de facturación.
