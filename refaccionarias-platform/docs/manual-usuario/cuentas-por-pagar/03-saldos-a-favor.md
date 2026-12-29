# Usar los saldos a favor del proveedor

## Para qué sirve

Para descontar de un documento por pagar el saldo que el proveedor le debe por una nota de crédito.

## Quién lo hace y qué permiso necesita

El personal administrativo, con **Administrar documentos por pagar, programar y registrar pagos a proveedores**. <!-- permiso: fin.cxp.administrar --> Con **Consultar documentos por pagar y estados de cuenta de proveedores** solo se consulta. La reversa la autoriza otra persona con **Autorizar la reversa de un pago a proveedor**.

## Antes de empezar

- La nota de crédito debe estar registrada en **Compras**, **Documentos del proveedor**.
- Debe haber un documento abierto del mismo proveedor.

## Pasos

1. En **Crédito**, **Saldos a favor de proveedores**, deje **Con saldo** seleccionado.

   ![Lista de saldos a favor de proveedores](imagenes/03-saldos-a-favor-proveedor.png)

2. Abra el saldo con **Ver detalle**, doble clic o **Enter**.
3. Seleccione **Aplicar a un documento**.
4. Elija el **Documento por pagar** y escriba el **Importe a aplicar (pesos, con punto decimal)**.
5. Seleccione **Aplicar**. El aviso dice cuánto se aplicó y a qué documento.

### Revertir una aplicación

1. En el detalle, en la aplicación **Vigente**, seleccione **Revertir**.
2. Elija el **Motivo de la reversa** y seleccione **Revertir aplicación**.
3. Otra persona autoriza en la ventana **Se necesita autorización**.
4. El documento recupera su saldo y el saldo a favor recupera lo aplicado. La aplicación queda **Revertida**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elige el documento por pagar.» | Falta el documento. | Elíjalo. |
| «El saldo a favor del proveedor ya no alcanza para ese importe. Se volvió a leer: revisa el saldo y corrige el importe.» <!-- error: fin.saldo_favor_proveedor.insuficiente --> | El importe supera el saldo disponible. | Baje el importe. |
| «El documento ya debe menos que el importe que quieres aplicar. Se volvió a leer: revisa su saldo y corrige el importe.» <!-- error: fin.por_pagar.excede_saldo --> | El importe supera el saldo del documento. | Baje el importe. |
| «El saldo a favor y el documento deben ser del mismo proveedor y de esta sucursal.» <!-- error: fin.saldo_favor_proveedor.no_coincide --> | No se pueden combinar. | Elija otro documento. |
| «Este proveedor no tiene documentos abiertos en esta sucursal.» | No hay dónde aplicar. | Espere a que haya un documento. |
| «No sabemos si la aplicación quedó registrada. Reintenta: se vuelve a enviar exactamente lo mismo.» | No llegó la respuesta. | Seleccione **Reintentar**; no se duplica. |
| «Esa aplicación ya estaba revertida» | Ya se había revertido. | No haga nada más. |

## Relacionado

- [Consultar lo que se debe](01-consultar-por-pagar.md)
- [Referencia por pantalla](referencia.md#saldos-a-favor-de-proveedores)
