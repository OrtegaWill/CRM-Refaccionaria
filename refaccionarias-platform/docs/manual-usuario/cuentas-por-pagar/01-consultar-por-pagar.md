# Consultar lo que se debe y lo vencido

## Para qué sirve

Para ver los documentos pendientes con sus proveedores, cuáles ya vencieron y para cuándo está programado el pago.

## Quién lo hace y qué permiso necesita

El personal administrativo. Basta el permiso **Consultar documentos por pagar y estados de cuenta de proveedores**; para programar la fecha de pago se necesita **Administrar documentos por pagar, programar y registrar pagos a proveedores**. <!-- permiso: fin.cxp.administrar -->

## Antes de empezar

- Los documentos deben estar registrados en **Compras**, **Documentos del proveedor**.

## Pasos

1. En el menú **Crédito**, seleccione **Por pagar**. La lista muestra primero lo que vence antes.

   ![Lista de documentos por pagar con sus filtros](imagenes/01-por-pagar.png)

2. Si lo desea, filtre por **Proveedor**, **Estado** o **Vencimiento**. Seleccione **Vencidos** para ver solo lo que ya venció.
3. Para ver lo que vence o está programado hasta cierto día, escriba la fecha en **Vence hasta (AAAA-MM-DD)** o **Programado hasta (AAAA-MM-DD)**.
4. Abra un documento con doble clic o con la tecla **Enter** sobre su fila. Verá sus datos y sus **Aplicaciones** (pagos, saldos a favor y reversas).
5. Para programar su pago, escriba la fecha en **Fecha de pago programada (AAAA-MM-DD; vacía la quita)** y seleccione **Guardar programación**. Aparece «Programación guardada».

Programar solo anota una fecha: no paga ni cambia el saldo.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Solo un documento abierto se programa.» | El documento ya está saldado o cancelado. | Revise su estado. |
| «Otra persona cambió este documento mientras usted trabajaba. Se volvió a leer; revise la fecha y confirme de nuevo.» | Alguien lo modificó al mismo tiempo. | Revise la fecha y guarde otra vez. |
| «No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo.» | No llegó la respuesta. | Seleccione **Reintentar**; no se duplica. |

Si escribe una fecha mal formada, la pantalla pide una fecha real con el formato AAAA-MM-DD y no consulta ni guarda.

## Relacionado

- [Registrar un pago a proveedor](02-registrar-pago.md)
- [Referencia por pantalla](referencia.md#por-pagar)
