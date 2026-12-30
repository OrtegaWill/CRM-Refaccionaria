# Reabrir un turno o cerrar el de otra persona

## Para qué sirve

Para corregir un corte o cerrar un turno que quedó abierto.

## Quién lo hace y qué permiso necesita

Reabrir: **Reabrir el último turno cerrado de una caja**. <!-- permiso: pos.turno.reabrir --> Cerrar el turno de otra persona: **Hacer arqueos y el corte del turno** <!-- permiso: pos.corte.realizar --> y **Autorizar la diferencia de un corte y ver el efectivo esperado de un turno abierto**. <!-- permiso: pos.corte.autorizar_diferencia -->

## Antes de empezar

- Solo se reabre el último turno cerrado de la caja.

## Pasos

1. Abra **Caja**, **Turnos** (`/caja/turnos`) y use **Todos**, **Abiertos** o **Cerrados**.

   ![Lista de turnos](imagenes/09-turnos.png)

2. Para reabrir, seleccione **Reabrir**, escriba el motivo y seleccione **Reabrir turno**. El corte anterior queda anulado, no se borra, y habrá que hacer uno nuevo.
3. Para cerrar el turno de otra persona, seleccione **Cerrar turno** en su fila, escriba el **Motivo del corte (obligatorio)** y lo contado, y confirme.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Solo se reabre el último turno cerrado de la caja.» <!-- error: pos.turno.no_es_el_ultimo --> | No es el último. | Elija el último. |
| «Escriba el motivo de la reapertura.» <!-- error: pos.turno.motivo_requerido --> | Falta el motivo. | Escríbalo. |
| «Escribe el motivo del corte.» | Falta el motivo. | Escríbalo. |
| «No puedes cerrar ese turno: ya no existe o no está a tu alcance. Actualiza la lista.» | No está disponible. | Actualice. |

## Relacionado

- [Corte del día](04-arqueo-y-corte.md)
