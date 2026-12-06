# ADR-017: La historia de E1 sube al central por línea base, no por eventos

- **Estado**: Aceptado (coordinador, DEC-241), bajo la delegación de DEC-240; revisable por el dueño del producto
- **Fecha**: 2026-12-06
- **Origen**: SPEC-SYN-002 T1 y §8.6; ADR-009; DEC-138 (el central solo existe simulado en CI); DEC-140; DEC-241

Complementa ADR-009. No lo reemplaza: la bandeja de salida, los eventos y el dueño único del dato siguen igual. ADR-015 queda reservado al modo emergencia (DEC-093).

## Contexto

ADR-009 dice que activar el central no requiere migrar datos, porque la bandeja de salida se escribe desde E1. Pero la bandeja de E1 no reconstruye toda la historia: una sucursal que opera desde antes de enlazarse tiene documentos, saldos y catálogos que no pasaron por eventos con el contrato de V1, y la bandeja se purga con el tiempo. SPEC-SYN-002 §8.6 resuelve el alta de una sucursal que ya opera («adoptar») subiendo una línea base.

## Decisión

1. **La historia anterior al enlace sube por línea base.** Al activar el central en una sucursal que ya opera, cada módulo exporta su estado con `IExportadorDeLineaBase` y el central lo carga por partes (`CargarAsync`). Después del corte, la sucursal sigue por eventos, como dice ADR-009.
2. **Los eventos no reconstruyen la historia de E1.** La bandeja de salida sigue escribiéndose desde E1, pero no se exige que contenga todo lo anterior al enlace.
3. **La conciliación comprueba la línea base.** Los totales de la sucursal y del central (`TotalesAsync(desde, hasta)`) se comparan por módulo antes de dar el alta por buena (SPEC-SYN-002 §8.6 y §8.10).
4. **El central solo se simula en CI.** Mientras DEC-138 siga vigente, la línea base y el flujo de adopción se prueban contra un central simulado, no contra uno real.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Reconstruir la historia de E1 como eventos | Obligaría a inventar eventos con fecha y autoría que nunca existieron, y la bandeja ya purgada no los tiene. |
| Migración de datos aparte, fuera de SYN | Duplica el camino de carga y no pasa por la conciliación. |
| Posponer el alta hasta tener un central real | Contra DEC-138: el central no existe fuera de la simulación. |

## Consecuencias

- La frase de ADR-009 «activar el central no requiere migrar datos» se entiende así: no hay migración manual; sí hay una línea base, generada por los módulos.
- Cada módulo implementa `ExportarAsync`, `CargarAsync` y `TotalesAsync` (SC-034, SPEC-SYN-002 §7.2).
- La línea base es la prueba de volumen del alta: se prueba con volumen realista.
- La velocidad de subida de la línea base es un parámetro sin tope por omisión (D-02, pendiente de dato).
