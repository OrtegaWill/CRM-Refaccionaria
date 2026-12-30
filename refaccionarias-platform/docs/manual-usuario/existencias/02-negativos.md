# Atender negativos pendientes

## Para qué sirve

Para ver las salidas que dejaron un producto por debajo de cero y saber si ya se cubrieron.

## Quién lo hace y qué permiso necesita

Quien puede consultar existencias. <!-- permiso: inv.existencia.consultar -->

## Antes de empezar

- Solo hay negativos si la sucursal permite vender o surtir sin existencia.

## Pasos

1. Entre a **Existencias**, pestaña **Negativos pendientes** (`/existencias/negativos`).
2. Elija **Pendientes**, **Regularizados** o **Todos**, y el **Almacén** si lo necesita.
3. Revise **Cantidad**, **Regularizada**, **Estado**, **Creado**, **Regularizado el** y **Autorización**.

   ![Lista de negativos pendientes](imagenes/04-negativos-lista.png)

4. Un negativo se regulariza solo con la siguiente entrada del producto en ese almacén; no hay un botón para hacerlo. Reciba la mercancía pendiente o corrija la existencia con un ajuste o un conteo.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tienes permiso para consultar los negativos» | Su rol no permite consultar. | Pida el permiso al administrador. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Negativos pendientes](referencia.md#negativos-pendientes)
