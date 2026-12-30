# Registrar un abono y revertirlo

## Para qué sirve

Recibe en caja el dinero que un cliente entrega para pagar parte o todo lo que debe. Si se capturó mal, se revierte completo y se captura otra vez: un abono no se edita ni se borra.

## Quién lo hace y qué permiso necesita

Quien cobra en caja necesita los dos: Registrar abonos, consultarlos y ver saldos a favor <!-- permiso: fin.abono.registrar --> y Cobrar documentos, registrar reembolsos y reimprimir comprobantes. <!-- permiso: pos.cobro.registrar -->

## Antes de empezar

- Tenga su turno de caja abierto y que sea de hoy.
- Para revertir: que estén dados de alta los motivos de reversa en **Administración**, **Catálogos**, **Motivos**, y que haya quien autorice.

## Pasos

### Registrar

1. En **Crédito**, elija la pestaña **Abonos** (`/credito/abonos`) y oprima **Registrar abono**.
2. En **Cliente**, busque y elija al cliente. Verá sus documentos abiertos con su **Folio**, fecha en que **Vence**, **Saldo** y **Vencido hace**.
3. Escriba el **Importe del abono (pesos, con punto decimal)**.
4. En **A qué documentos se aplica** elija **Del más antiguo al más reciente** (lo normal) o **Elegir documentos**. Con la segunda, escriba en la columna **Aplicar** cuánto va a cada documento.
5. En **Si sobra sobre lo que debe, lo decide quien cobra con el cliente** elija **Sin sobrante**, **Saldo a favor** o **Cambio**. El cambio solo sale del efectivo recibido.
6. Si quiere, escriba **Observaciones (opcional)**.
7. Oprima **Cobrar abono**.

   ![Formulario de abono con los documentos del cliente](imagenes/03-abono.png)

8. Se abre **Cobrar abono**. Escriba cuánto entrega en cada forma de pago; **Poner lo que falta** completa el importe. Si no escribe nada, **Enter** cobra todo en efectivo exacto. Con tarjeta o transferencia escriba el folio de aprobación. Si cobra menos de lo capturado, el botón lo dice («Cobrar …, quedan …»).
9. Oprima **Imprimir comprobante** y después **Listo**.
10. En el panel verá el folio, el importe y cómo quedó aplicado cada documento. Desde ahí puede usar **Imprimir** y **Listo**.

### Volver a imprimir

En la lista de abonos oprima **Reimprimir** en el renglón. Siempre sale como copia y queda registrado.

### Revertir

1. En la lista, oprima **Revertir** en un abono **Vigente**.
2. Revise la tabla de pagos: se devuelve en la misma forma de pago en que entró. Si el pago fue con terminal, escriba el **Folio de aprobación de la devolución**.
3. Elija el **Motivo de la reversa** y, si quiere, **Observaciones (opcional)**.
4. Oprima **Revertir abono**. Una persona con el permiso Autorizar la reversa de un abono <!-- permiso: fin.abono.autorizar_reversa --> autoriza en **Se necesita autorización**.
5. Verá **Abono revertido**: los documentos se reabren y el dinero sale de su caja. Oprima **Listo**.

La reversa siempre es del abono completo.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Para registrar un abono necesitas el permiso de cobrar en caja: el dinero entra a tu turno.» | No puede cobrar | Pida a un cajero que lo registre |
| «Elige al cliente.» | Falta el cliente | Elíjalo |
| «Escribe el importe del abono, mayor que cero y con punto decimal.» | Importe vacío o mal escrito | Corríjalo |
| «Escribe cuánto aplicas a al menos un documento.» | Eligió documentos sin poner cantidades | Escriba cuánto a cada uno |
| «Lo que aplicas a los documentos no puede ser mayor que el abono.» | Las cantidades suman más que el abono | Ajústelas |
| «El cliente no tiene documentos abiertos. Un abono solo puede quedar como saldo a favor.» | No debe nada | Elija **Saldo a favor** o no lo cobre |
| «El cliente no tiene documentos abiertos. Para abonar elija que lo que sobre quede como saldo a favor.» <!-- error: fin.abono.sin_adeudo --> | No debe nada | Elija **Saldo a favor** |
| «El cambio solo sale del efectivo recibido. Deje el sobrante como saldo a favor o ajuste el pago.» <!-- error: fin.abono.cambio_excede_efectivo --> | No hay efectivo para ese cambio | Elija **Saldo a favor** o ajuste |
| «No hay un turno abierto. Abra su turno en Caja para cobrar.» <!-- error: BR-POS-001 --> | Turno sin abrir | Abra su turno en **Caja** |
| «Su turno es de un día anterior. Haga el corte y abra uno nuevo antes de cobrar.» <!-- error: pos.turno.de_dia_anterior --> | Turno viejo | Haga el corte y abra otro |
| «Un pago con tarjeta o transferencia necesita el folio de aprobación de la terminal.» <!-- error: BR-POS-002 --> | Falta el folio | Escríbalo |
| «La referencia parece un número de tarjeta. Escriba solo el folio de aprobación.» <!-- error: pos.pago.referencia_no_valida --> | Escribió la tarjeta | Escriba solo el folio |
| «Ese abono ya estaba revertido.» <!-- error: fin.abono.ya_revertido --> | Ya se revirtió | Actualice la lista |
| «El saldo a favor que generó este abono ya se usó. Deshaga primero esa aplicación y vuelva a intentar.» <!-- error: fin.abono.saldo_favor_usado --> | El sobrante ya se gastó | Deshaga primero esa aplicación |
| «No se puede revertir este abono: una devolución ya pasó a saldo a favor dinero abonado a uno de sus documentos. Mientras sea así, no se revierte ningún abono de ese documento.» <!-- error: fin.abono.devuelto_a_saldo_favor --> | Hubo una devolución sobre lo abonado | No se revierte |
| «No hay efectivo suficiente en su caja para devolverlo. Pida al supervisor que registre una entrada de caja y vuelva a intentar.» <!-- error: pos.reembolso.excede_efectivo --> | Falta efectivo en la caja | Pida una entrada de caja |
| «Todavía no hay motivos de reversa configurados. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.» | No hay motivos | Pida que los den de alta |
| «Ese abono ya no tiene dinero que devolver.» | No queda dinero por devolver | Revise la lista |

Cuando otra caja abonó antes al mismo documento, se avisa que su saldo bajó y debe capturar el abono otra vez.

**Si se perdió la respuesta del servidor:** no vuelva a cobrar. Aparece un aviso con **Consultar si ya se registró** o **Reintentar con los mismos datos**. Mientras no se sepa si quedó registrado, no se cobra otro abono de ese cliente. La lista avisa **Envío sin confirmar**; con una reversa pendiente puede oprimir **Consultar si la reversa quedó registrada**.

## Relacionado

- [Saldos a favor](04-saldos-a-favor.md)
- [Referencia: Abonos](referencia.md#abonos)
