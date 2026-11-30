# ADR-006: Inventario como libro de movimientos, con saldo materializado y reservas por documento

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: RN-13, RN-14; DEC-005; BR-INV-009

## Contexto

Las fuentes exigen inventario de solo inserción y existencia calculada. El taller, los apartados y los pedidos necesitan reservar sin sacar. D-15 exige que una refacción no se descuente dos veces.

## Decisión

Tres estructuras: movimientos inmutables; saldo por producto y almacén actualizado en la misma transacción que el movimiento, con bloqueo de fila; y reservas ligadas a la línea del documento que las pide. Todo movimiento y toda reserva guardan tipo, identificador de documento e identificador de línea. Una llave única sobre documento, línea y tipo de efecto impide duplicados. Una verificación diaria compara saldo y suma de movimientos.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Calcular la existencia sumando movimientos en cada consulta | Correcto y lento a partir de cierto volumen. |
| Existencia como campo editable con historial | Lo que las fuentes prohíben. |
| Reserva como un tipo de movimiento | Mezcla lo físico con lo comprometido y complica el kardex. |

## Consecuencias

- La venta simultánea de la última pieza se resuelve con el bloqueo del saldo.
- El doble descuento se impide en la base, no solo en la aplicación.
- Disponible es existencia menos reservado, sin cálculo adicional.
- El costo promedio se guarda junto al saldo y se recalcula en cada entrada.
