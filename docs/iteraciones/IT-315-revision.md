# IT-315 — Revisión acotada (2026-12-05)

**Veredicto: PASA** (commits 3843a063 y 469dc35d).

## Comprobado
- Exclusividad: los 9 archivos están en `app/catalogo/`, `app/terceros/` o son la ficha.
- B1, B2, E1, E2 y F1: corrección leída y con pruebas que la verifican.
- Selector compartido: sin cambio de entradas ni de `valor`; consumidores en inventarios, compras, automotriz y catálogo.
- Pruebas filtradas con candado (catálogo, terceros y consumidores del selector): 26 archivos, 325 pruebas en verde.
- eslint y prettier en verde en los archivos cambiados; la compilación de pruebas termina.
- F1: el código `core.version_obsoleta` coincide con el de Terceros. Sin secretos ni datos reales.

## No comprobado
- Sin mutaciones propias (el programador reporta las de B1 y F1). Batería completa: queda a la CI.
- La rama va detrás de `origin/main`; lo nuevo allí no toca `catalogo/`, `terceros/` ni la ficha.

## No bloquea
- `catalogo/importacion.ts:445`: una simulación terminada en segundo plano no habilita «Aplicar» (anterior al cambio, ya anotado en la ficha). Conviene abrirle tarea.
