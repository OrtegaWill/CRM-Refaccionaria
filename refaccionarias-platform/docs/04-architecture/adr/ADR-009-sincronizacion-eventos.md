# ADR-009: Sincronización por bandeja de salida y eventos, con dueño único del dato

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-004; BR-SYN-004, BR-SYN-005, BR-SYN-007

## Contexto

Las sucursales operan desconectadas y deben consolidar sin duplicar. Las fuentes prohíben la replicación bidireccional de tablas.

## Decisión

Cada operación sincronizable escribe un evento en la bandeja de salida dentro de su transacción. Un despachador envía los eventos en orden al central, que los aplica de forma idempotente mediante su bandeja de entrada. Catálogos y configuración bajan del central como versiones completas. Cada dato tiene un dueño. La bandeja de salida se escribe desde E1 aunque el envío esté apagado.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Replicación de base de datos | Sin semántica de negocio; conflictos irresolubles con escrituras en ambos lados. |
| Sincronización por comparación periódica de tablas | No distingue un cambio de una corrección; no escala. |
| Posponer todo a V1 | Obligaría a reconstruir la historia de E1 al activar el central. |

## Consecuencias

- Activar el central no requiere migrar datos.
- Los eventos sirven también de interfaz para integraciones futuras.
- La consistencia entre sucursales es eventual; todo dato consolidado muestra su antigüedad.
- Los eventos tienen versión y contrato: cambiarlos es un cambio controlado.
