# ADR-012: Operación sin conexión de nivel 1; la terminal no guarda datos de negocio

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-038 (confirmado, DEC-058); C-05

## Contexto

Las fuentes piden operar sin internet y describen, con contradicciones, un modo emergencia contra el central. Dar a cada terminal capacidad de vender sola equivale a otra capa de sincronización.

## Decisión

En E1 y E2 la terminal es un navegador que depende del servidor de la sucursal. La aplicación web guarda en caché solo sus propios archivos. La continuidad ante la caída del servidor se logra con respaldo frecuente y restauración probada. El nivel 2 se pospone a V2 y el modo emergencia queda fuera del producto comprometido.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Almacén local en la terminal desde E1 | Duplica reglas de precio, existencia y folio en el navegador antes de tener probada la sincronización principal. |
| Modo emergencia contra el central | Dos fuentes de verdad para la misma existencia y los mismos folios. |

## Consecuencias

- Menos riesgo de datos corruptos en las primeras entregas.
- Si cae el servidor de la sucursal, no se captura hasta restaurarlo: el negocio debe aceptar la meta de recuperación (DP-23).
- La arquitectura no impide el nivel 2: identificadores globales, folio provisional y eventos ya existen.
