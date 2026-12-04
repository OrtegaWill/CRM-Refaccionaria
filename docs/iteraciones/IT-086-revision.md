# IT-086 — Revisión, ciclo 1 (revisor, Opus, por lectura, 2026-12-03)

**FALLA** solo por prueba: falta cancelar un documento por origen y volver a crearlo (mutación: quitar `estado='confirmado'` de `ven/0010:12` sobrevive). El código de producto está bien. Menores: sin pruebas de cliente bloqueado, faltante en línea no surtida ni paso a crédito con parte ya a crédito; `PrecioAplicado` y `Descuento` se ignoran con copia firme sin avisarlo; `ConsultarVariosAsync` sin tope; códigos de error genéricos en dos casos.

**Aprobado por el coordinador (DEC-190), por revisar por el dueño:** al pasar un saldo a crédito, el plazo corre desde ese día. Debe anotarse en SPEC-VEN-003 si se confirma.

## Corrección (2026-12-03)

`29e6f4b0`: cancelar y recrear, cliente bloqueado, faltante y paso a crédito; 8/8, Release, Arquitectura 349/349; la mutación de `ven/0010` muere. El coordinador la da por cerrada sin segundo ciclo (solo pruebas); se sube después de integrar IT-085.
