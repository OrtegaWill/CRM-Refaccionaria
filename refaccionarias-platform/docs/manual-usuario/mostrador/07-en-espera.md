# Dejar una venta en espera y recuperarla

## Para qué sirve

Para atender a otra persona sin perder la venta.

## Quién lo hace y qué permiso necesita

El vendedor, con **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**. <!-- permiso: ven.venta.crear -->

## Antes de empezar

- El ticket debe tener productos y no venir de una cotización.

## Pasos

1. Seleccione **En espera** o presione **F8**. Aparece «Venta en espera».
2. Para recuperarla, con el ticket vacío seleccione **Ventas en espera** (**Alt+E**), o abra **Ventas**, pestaña **En espera** (`/ventas/en-espera`).

   ![Lista de ventas en espera](imagenes/07-ventas-en-espera.png)

3. Elija la venta y seleccione **Recuperar**. La puede recuperar usted o quien cobre.

La venta en espera no guarda el contexto de una búsqueda por vehículo; el sistema lo avisa antes.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Ya hay una venta en curso. Cóbrela, déjela en espera o cancélela antes de recuperar otra.» | Hay un ticket abierto. | Termine o deje en espera el actual. |
| «Otra terminal ya recuperó esa venta en espera.» | Alguien la tomó. | Verifique con su compañero. |
| «Un ticket que viene de una cotización no se deja en espera: termínelo o cancélelo.» | Viene de cotización. | Termínelo o cancélelo. |
| «Hay códigos sin agregar (sin resultado, con varios o con error). Atiéndalos o descártelos antes de dejar la venta en espera: no se pierde ninguno sin decirlo.» | Hay lecturas pendientes. | Atiéndalas. |
| «No hay ventas en espera» | Nada guardado. | No haga nada. |

## Relacionado

- [Vender en mostrador](01-vender.md)
