# Qué es una reserva y cómo liberarla

## Para qué sirve

Una reserva aparta piezas para un documento. No es una salida: las piezas siguen en el almacén y cuentan en la **Existencia**, pero ya no en el **Disponible**.

## Quién lo hace y qué permiso necesita

Las reservas las consulta quien puede consultar existencias. <!-- permiso: inv.existencia.consultar --> Para liberarlas se necesita **Liberar una reserva a mano**. <!-- permiso: inv.reserva.liberar -->

## Antes de empezar

- Una reserva nace con un documento que aparta existencia. En esta pantalla solo se consultan y se liberan.

## Pasos

1. Entre a **Existencias**, pestaña **Reservas** (`/existencias/reservas`).
2. Elija **Activas**, **Consumidas**, **Liberadas** o **Todas**. Puede elegir el **Almacén** y marcar **Solo vencidas**.
3. Revise **Reservado**, **Consumido**, **Pendiente**, **Vigente hasta**, **Origen** y **Creada por**.

   ![Lista de reservas](imagenes/03-reservas-lista.png)

4. Para soltar lo que falta, seleccione **Liberar** en una reserva activa.
5. Escriba el **Motivo** y seleccione **Liberar reserva**. Se libera lo pendiente y se avisa al documento que la pidió. Lo ya consumido no se revierte.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba el motivo.» | Falta el motivo. | Escríbalo. |
| «La reserva ya fue consumida o liberada.» <!-- error: inv.reserva.transicion_invalida --> | Ya no está activa. | Revise la lista actualizada. |
| «La reserva no existe.» <!-- error: inv.reserva.no_existe --> | No se encontró. | Actualice la lista. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Reservas](referencia.md#reservas)
