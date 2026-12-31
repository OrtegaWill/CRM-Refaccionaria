# Consultar la valuación

## Para qué sirve

Para saber cuánto vale el inventario a costo promedio en una fecha.

## Quién lo hace y qué permiso necesita

Quien tiene **Consultar y escribir el costo de referencia y consultar el margen mínimo**. <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- La fecha no puede ser posterior a hoy.

## Pasos

1. Entre a **Existencias**, pestaña **Valuación** (`/existencias/valuacion`). Al abrir se consulta la fecha de hoy.
2. Para otra fecha, escríbala en **Fecha (AAAA-MM-DD)** o elíjala en el calendario, y elija el **Almacén** si lo necesita.
3. Seleccione **Consultar**.
4. Arriba de la lista ve el **Valor total** a esa fecha. En cada renglón: **Existencia**, **Costo promedio** y **Valor**. La etiqueta **Existencia negativa** avisa un saldo por debajo de cero.

   ![Valuación del inventario](imagenes/11-valuacion.png)

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba una fecha real como AAAA-MM-DD o elíjala en el calendario.» | La fecha no existe o está incompleta. | Corríjala. |
| «La fecha no puede ser futura.» | La fecha es posterior a hoy. | Elija hoy o antes. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Valuación](referencia.md#valuación)
