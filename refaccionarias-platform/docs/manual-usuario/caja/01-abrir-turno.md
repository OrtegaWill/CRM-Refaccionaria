# Abrir el turno

## Para qué sirve

Para poder cobrar en su caja.

## Quién lo hace y qué permiso necesita

El cajero, con **Abrir un turno de caja y ver las cajas de la sucursal**. <!-- permiso: pos.turno.abrir -->

## Antes de empezar

- Cuente el dinero con el que empieza.

## Pasos

1. Abra **Caja**, **Mi turno** (`/caja/turno`).

   ![Formulario para abrir el turno](imagenes/01-abrir-turno.png)

2. Elija la **Caja**. Solo aparecen las que no tienen turno abierto.
3. Escriba el **Fondo inicial** (puede ser 0).
4. Seleccione **Abrir turno**. Aparece «Turno abierto».

   ![Mi turno con sus indicadores](imagenes/02-mi-turno.png)

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elige la caja.» | Falta la caja. | Elíjala. |
| «Escribe el fondo con punto decimal y dos decimales como máximo (puede ser 0).» | Fondo mal escrito. | Corríjalo. |
| «Esa caja ya tiene un turno abierto.» <!-- error: BR-POS-005 --> | Otra persona la abrió. | Elija otra. |
| «Ya tienes un turno abierto.» <!-- error: pos.turno.usuario_con_turno_abierto --> | Ya abrió turno. | Use el que tiene. |
| «La caja está desactivada.» <!-- error: pos.caja.inactiva --> | Caja inactiva. | Avise al administrador. |
| «Esta PC está asignada a otra caja.» <!-- error: pos.caja.no_corresponde_a_la_terminal --> | La PC es de otra caja. | Elija la caja de esta PC. |
| «Todavía no hay cajas configuradas. Pide al administrador que las dé de alta en Caja, Cajas. Sin una caja no se puede abrir un turno.» | No hay cajas. | Avise al administrador. |

## Relacionado

- [Cobrar](02-cobrar.md)
