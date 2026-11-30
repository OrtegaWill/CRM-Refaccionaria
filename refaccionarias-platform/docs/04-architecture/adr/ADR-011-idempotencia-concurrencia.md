# ADR-011: Idempotencia y control de concurrencia

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: NFR-INT-01, NFR-INT-02, NFR-INT-05; D-15 §7 (15)

## Contexto

Los reintentos por cortes de red y el doble clic no deben duplicar ventas, pagos ni movimientos. Varias terminales operan sobre los mismos saldos y folios.

## Decisión

Tres controles complementarios. (1) Clave de idempotencia obligatoria en toda escritura; el servidor guarda el resultado y lo devuelve ante la repetición. (2) Número de versión por registro para detectar ediciones simultáneas. (3) Bloqueo de fila, dentro de la transacción, del saldo de inventario, de la serie de folios y del turno de caja. Además, llaves únicas de negocio como última barrera.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Solo llaves únicas | Impiden el duplicado pero devuelven un error en lugar del resultado original. |
| Bloqueo de registros durante la edición en pantalla | Bloqueos abandonados y esperas en mostrador. |

## Consecuencias

- Una venta reintentada devuelve el mismo folio.
- La tabla de claves crece: se purga por antigüedad.
- Los bloqueos son breves porque solo existen dentro de la transacción de confirmación.
