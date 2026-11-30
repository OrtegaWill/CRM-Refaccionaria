# ADR-007: Orden de servicio, consumo de inventario y documento comercial como objetos separados

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-050, DEC-051 (confirmado, DEC-058); C-22, C-23; D-15 §11

## Contexto

Las fuentes mezclan los tres conceptos y dan momentos incompatibles para la salida de inventario. D-15 pide mantenerlos separados.

## Decisión

La orden vive en TAL; el consumo es un movimiento de INV referido a la línea de la orden; el documento comercial es un documento de VEN con referencia de origen a la orden. Reserva al autorizar; salida al entregar la pieza al técnico; el documento nace en el cierre técnico con las cantidades consumidas netas y con sus líneas marcadas como surtidas por origen; el cobro no mueve inventario. Ventas e inventarios no conocen al taller.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Descontar inventario al cobrar la orden en caja | Simple; deja el inventario equivocado durante todo el trabajo y hace depender la existencia de que el cliente pague. |
| Descontar al agregar la refacción a la orden | Descuenta lo que quizá no se autorice ni se use. |
| La orden como una venta abierta | Es tratar el taller como extensión de la caja, lo que D-15 prohíbe; impide autorizar por partes y cobrar distinto de lo consumido. |

## Consecuencias

- Por cada línea existen cuatro cantidades consultables: presupuestada, autorizada, consumida y cobrada.
- Una orden puede consumir sin cobrar (garantía, cortesía) y cobrar sin consumir (mano de obra).
- El taller puede existir sin inventarios, y ventas sin taller.
- Hay más objetos que mantener coherentes: las condiciones de cierre (BR-TAL-011) lo garantizan.
