# Saldos a favor

## Para qué sirve

Muestra el dinero que un cliente tiene disponible para otra compra y permite usarlo en un documento pendiente de cobro. Los saldos a favor nacen de una devolución, de lo que sobra en un abono o de la cancelación de una venta a crédito. No caducan ni se devuelven en dinero.

## Quién lo hace y qué permiso necesita

Para consultar: Registrar abonos, consultarlos y ver saldos a favor. <!-- permiso: fin.abono.registrar --> Para aplicarlo: además, Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera, <!-- permiso: ven.venta.crear --> y para abrir los pendientes de cobro, Cobrar documentos, registrar reembolsos y reimprimir comprobantes. <!-- permiso: pos.cobro.registrar -->

## Antes de empezar

- Para aplicarlo, el documento debe estar pendiente de cobro y ser de ese cliente.

## Pasos

### Consultar

1. En **Crédito**, elija la pestaña **Saldos a favor** (`/credito/saldos-favor`).
2. En **Cliente**, elija al cliente. Sin cliente no se muestra nada.
3. Elija **Con saldo** o **Todos** en **Qué ver**. Arriba aparece **Saldo a favor total**.

   ![Saldos a favor de un cliente](imagenes/05-saldos-a-favor.png)

### Aplicarlo a una venta

1. Deje la venta pendiente de cobro.
2. Vaya a **Caja**, **Pendientes de cobro** (`/caja/pendientes`).
3. En el renglón del cliente oprima **Saldo a favor**.
4. Escriba el **Importe a aplicar** y oprima **Aplicar saldo a favor**. No se genera cambio: lo que falte se cobra después en caja.
5. Oprima **Listo**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija al cliente para ver sus saldos a favor.» | Falta el cliente | Elíjalo |
| «El saldo a favor no alcanza.» <!-- error: fin.saldo_favor.insuficiente --> | No tiene tanto | Aplique una cantidad menor |
| «No puede ser mayor que lo que falta por cobrar.» | Puso más que el pendiente | Bájelo |
| «El cliente no tiene tanto saldo a favor.» | Puso más que su saldo | Bájelo |
| «No se pudo leer el saldo a favor del cliente: no se puede aplicar sin verlo.» | No se pudo consultar | Oprima **Volver a leer** |
| «No se recibió respuesta. No lo captures de nuevo: repite con los mismos datos.» | Se perdió la respuesta | Oprima **Reintentar con los mismos datos** |

## Relacionado

- [Registrar un abono](03-registrar-y-revertir-abonos.md)
- [Referencia: Saldos a favor](referencia.md#saldos-a-favor)
