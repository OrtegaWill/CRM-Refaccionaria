# Diferencia en el corte

## Para qué sirve

Para cerrar cuando lo contado no coincide con lo esperado.

## Quién lo hace y qué permiso necesita

El cajero hace el corte. Si la diferencia pasa de lo tolerado, autoriza otra persona con **Autorizar la diferencia de un corte y ver el efectivo esperado de un turno abierto**. <!-- permiso: pos.corte.autorizar_diferencia -->

## Antes de empezar

- Cuente otra vez antes de cerrar.

## Pasos

1. Al seleccionar **Cerrar turno**, si la diferencia pasa de lo tolerado se abre **Se necesita autorización** con el aviso «Otra persona debe autorizar esta operación. La solicitud queda en su bandeja; cuando la autorice, vuelva a guardar con los mismos datos y la operación termina.» Usted no ve los importes ni escribe datos de otra persona. El cuadro trae dos botones: **Cancelar** y **Esperar a otra persona**.
2. Seleccione **Esperar a otra persona**: la solicitud queda en su bandeja. Con **Cancelar** se cierra el cuadro.

   ![Corte que necesita autorización](imagenes/08-corte-diferencia.png)

3. Cuando lo autorice, vuelva a cerrar con los mismos datos.
4. Revise en **Diferencia** el faltante o sobrante de cada forma de pago.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Otra persona debe autorizar este corte. Cuando lo autorice, vuelva a cerrar con los mismos datos.» | Falta la autorización. | Espere y repita. |
| «La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelva a pedirla.» <!-- error: core.autorizacion.no_valida --> | No sirve. | Pídala otra vez. |

## Relacionado

- [Corte del día](04-arqueo-y-corte.md)
