# Registrar una entrada, una salida o un retiro

## Para qué sirve

Para anotar dinero que entra o sale de la caja sin ser una venta.

## Quién lo hace y qué permiso necesita

Quien tenga el turno abierto, con **Registrar entradas, salidas y retiros de caja**. <!-- permiso: pos.movimiento.registrar --> Las salidas y los retiros piden además **Autorizar y registrar retiros y salidas de efectivo de la caja**. <!-- permiso: pos.movimiento.autorizar_retiro -->

## Antes de empezar

- Los motivos de movimiento de caja deben estar dados de alta.

## Pasos

1. En **Mi turno** seleccione **Registrar movimiento**.
2. Elija **Entrada**, **Salida** o **Retiro**.
3. Escriba el **Importe**, elija el **Motivo** y, si quiere, **Observaciones (opcional)**.

   ![Formulario de movimiento de caja](imagenes/06-retiro-autorizacion.png)

4. Seleccione **Registrar**. Aparece «Movimiento registrado.» y el movimiento queda en **Movimientos de caja**.

Sin el permiso de autorizar, solo puede registrar entradas. Un movimiento no se edita ni se borra.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Un retiro o una salida de caja necesita el permiso de autorizar retiros. Pide a un supervisor o gerente que lo registre, o registra una entrada.» | No puede sacar dinero. | Avise al supervisor. |
| «Esa salida es mayor que el efectivo disponible en la caja.» <!-- error: pos.movimiento.excede_efectivo --> | No alcanza. | Baje el importe. |
| «Escribe un importe mayor que cero, con punto decimal y dos decimales como máximo.» | Importe no válido. | Corríjalo. |
| «Elija el motivo del movimiento.» <!-- error: pos.movimiento.motivo_requerido --> | Falta el motivo. | Elíjalo. |
| «Todavía no hay motivos de movimiento de caja configurados. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.» | Falta configurar. | Avise al administrador. |
| «No se recibió respuesta. No lo captures de nuevo.» | No llegó la respuesta. | **Reintentar con los mismos datos** o **Consultar si ya se registró**. |

## Relacionado

- [Corte del día](04-arqueo-y-corte.md)
