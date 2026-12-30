# Registrar un pago a proveedor

## Para qué sirve

Para anotar un pago y bajar el saldo de los documentos del proveedor. El registro no mueve dinero de la caja ni del banco.

## Quién lo hace y qué permiso necesita

El personal administrativo, con **Administrar documentos por pagar, programar y registrar pagos a proveedores**. <!-- permiso: fin.cxp.administrar --> La reversa la autoriza otra persona con el permiso **Autorizar la reversa de un pago a proveedor**.

## Antes de empezar

- El proveedor debe tener documentos abiertos en la sucursal.
- Debe haber al menos una forma de pago a proveedor en el catálogo de motivos.

## Pasos

1. En **Crédito**, **Pagos a proveedores**, seleccione **Registrar pago**.

   ![Formulario para registrar un pago a proveedor](imagenes/02-pago-a-proveedor.png)

2. En **Buscar proveedor** escriba el nombre, teléfono o identificador y elíjalo en **Proveedor**.
3. Elija la **Forma de pago** y escriba el **Importe del pago (pesos, con punto decimal)**.
4. Escriba la **Fecha del pago (AAAA-MM-DD; vacía es hoy)**, que no puede ser posterior a hoy. **Referencia (opcional)** y **Observaciones (opcional)** son libres.
5. En **Documentos abiertos** decida el reparto:
   - Si no escribe nada, el pago se aplica a lo más antiguo.
   - Si escribe cuánto va a cada documento, la suma debe ser igual al importe del pago y ninguna parte puede pasar de su saldo.
6. Seleccione **Registrar pago**. Aparece el folio del pago registrado.

No se aceptan pagos mayores que lo que se debe ni anticipos.

### Revertir un pago

Un pago no se edita ni se borra. Si está mal, se revierte completo y se captura de nuevo.

1. En la lista, en la fila del pago **Vigente**, seleccione **Revertir**.
2. Elija el **Motivo de la reversa** y seleccione **Revertir pago**.
3. En la ventana **Se necesita autorización**, otra persona escribe **Acceso del autorizador** y **Contraseña del autorizador** y selecciona **Autorizar**. Si no está presente, seleccione **Esperar a otra persona**; cuando autorice, vuelva a guardar con los mismos datos.
4. Los documentos recuperan su saldo y el pago queda **Revertido**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elige al proveedor.» | Falta el proveedor. | Elíjalo. |
| «Elige la forma de pago.» | Falta la forma de pago. | Elíjala. |
| «Escribe el importe en pesos, mayor que cero, con punto decimal.» | El importe no es válido. | Escriba solo el número, con punto. |
| «El proveedor no tiene documentos abiertos en esta sucursal.» | No hay nada que pagar. | Revise en **Por pagar**. |
| «El pago es mayor que lo que se debe al proveedor. No hay excedente ni anticipo: baja el importe.» | El importe supera la deuda; el aviso añade cuánto se debe. | Baje el importe. |
| «Un documento ya no debe tanto como se quiere aplicar. Vuelve a leer los saldos y captura de nuevo.» | El saldo cambió mientras capturaba. | Revise los saldos y reparta otra vez. |
| «Uno de los documentos no es de este proveedor o no es de esta sucursal.» | El reparto incluye un documento que no corresponde. | Cierre y capture de nuevo. |
| «La forma de pago no existe o no está activa.» | Dieron de baja la forma de pago. | Elija otra. |
| «Todavía no hay formas de pago a proveedor configuradas. Pide al administrador que las dé de alta en Administración, Catálogos, Motivos (tipo «Forma de pago a proveedor»).» | Falta configurar el catálogo. | Avise al administrador. |
| «Todavía no hay motivos de reversa de pago a proveedor configurados. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos (tipo «Reversa de pago a proveedor»).» | No se puede revertir sin motivo. | Avise al administrador. |
| «No sabemos si el pago quedó registrado. Reintenta: se vuelve a enviar exactamente lo mismo.» | No llegó la respuesta. | Seleccione **Reintentar**; no se duplica. |
| «Ese pago ya estaba registrado» | El pago ya había entrado. | No haga nada más. |
| «Ese pago ya estaba revertido» | Ya estaba revertido. | No haga nada más. |
| «Otra persona cambió este pago mientras trabajabas. Cierra este panel y ábrelo de nuevo para ver lo vigente.» | Alguien lo modificó. | Cierre y vuelva a abrir. |
| «La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelve a pedirla.» <!-- error: core.autorizacion.no_valida --> | La autorización no se pudo usar. | Pídala otra vez. |
| «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> | Un dato se rechazó, como una fecha futura o un texto demasiado largo. | Corrija y guarde. |

## Relacionado

- [Consultar lo que se debe](01-consultar-por-pagar.md)
- [Referencia por pantalla](referencia.md#pagos-a-proveedores)
