# Productos sin movimiento

## Para qué sirve

Para encontrar la mercancía que lleva tiempo parada.

## Quién lo hace y qué permiso necesita

Quien puede consultar existencias. <!-- permiso: inv.existencia.consultar --> El costo y el valor solo los ve quien puede consultar costos. <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- Decida cuántos días sin movimiento quiere revisar; no hay un número puesto de antemano.

## Pasos

1. Entre a **Existencias**, pestaña **Sin movimiento** (`/existencias/sin-movimiento`).
2. Escriba los **Días sin movimiento** y elija el **Almacén** si lo necesita.
3. Seleccione **Consultar**.
4. Revise **Existencia**, **Último movimiento** y **Días sin movimiento**.

   ![Productos sin movimiento](imagenes/10-sin-movimiento-lista.png)

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba un número de días mayor que cero.» | No escribió un número entero mayor que cero. | Corríjalo. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Sin movimiento](referencia.md#sin-movimiento)
