# Medición de la CI de GitHub, 10 a 24 de diciembre de 2026

- **Ficha:** IT-883 (solo lectura). **Propuesta de origen:** `docs/propuestas/estrategia-ci-github-2026-12-24.md`.
- **Hora de la medición:** 24 dic 2026, cerca de las 13:00 (CDMX, UTC-6).
- **Ventana:** 14 días por día de creación en UTC (10 al 24 dic). Se listaron 7,800 corridas.
- **Método:** `gh api` de solo lectura (listado de corridas por día y por hora para los días que topan el límite de 1,000 resultados; jobs por corrida).

## Cómo se midió y sus límites

- **Corridas, éxito, cancelación, fallo y repeticiones:** conteo completo de las 7,800 corridas.
- **Minutos y tiempo en cola:** se pidieron los jobs de 1,609 corridas (todas las de cada sexta corrida por id, más 985 de la primera pasada). Minutos = suma de duración de los jobs. Cola = inicio del job menos creación del job. **Los minutos son los de la muestra por flujo, escalados por el total de corridas**; son una estimación, no la factura. No se aplican los multiplicadores de GitHub por sistema operativo (Windows y macOS cobran más por minuto), así que el costo real puede ser mayor en esos flujos.
- **Rojos de D-4:** job `probar-central-desinstalar.sh` en estado fallido.
- **Intermitente:** rojo seguido de verde en la misma rama dentro de las tres corridas siguientes.

## Por flujo (14 días)

| Flujo | Corridas | Éxito | Cancelada | Fallo | Repeticiones | Min/corrida (muestra) | Min estimados | Cola mediana (min) |
|---|---|---|---|---|---|---|---|---|
| backend | 1,039 | 689 | 290 | 52 | 16 | 127.6 | 132,556 | 1.9 |
| instalador | 1,815 | 896 | 903 | 9 | 5 | 47.9 | 86,899 | 0.0 |
| instalador-central | 953 | 442 | 400 | 103 | 49 | 34.9 | 33,213 | 3.7 |
| pruebas a pedido | 452 | 127 | 34 | 289 | 0 | 15.4 | 6,961 | 16.9 |
| secretos | 2,561 | 1,887 | 604 | 68 | 0 | 2.4 | 6,246 | 0.1 |
| frontend | 687 | 393 | 259 | 34 | 5 | 6.7 | 4,572 | 0.1 |
| recorridos | 71 | 27 | 8 | 34 | 3 | 55.6 | 3,948 | 5.8 |
| instalador-demo | 210 | 110 | 94 | 5 | 0 | 7.1 | 1,487 | 0.0 |

Total estimado: **275,883 minutos de job (unos 4,600 h)** en 14 días. Además, 10 corridas de `.github/workflows/instalador.yml` fallaron sin jobs, lo que apunta a un error de definición del workflow.

## Por PR

- 31 PR con corridas en la ventana; mediana de 16 corridas por PR; 29 PR con dos o más corridas.
- Más corridas: PR 697 (32, de ellas 12 canceladas), PR 656 (24), PR 666 (24, 15 canceladas), PR 674 (24, 13 canceladas), PR 679 (24, 12 canceladas), PR 699 (24, 2 rojos), PR 714 (24, 17 canceladas).
- Un tercio de todas las corridas (2,592 de 7,800) quedó cancelado, sobre todo en PR: se gasta cómputo que luego se cancela al llegar un nuevo empuje.

## Rojos atribuibles a D-4 e intermitentes

- En la muestra de `instalador-central`, 20 de 21 corridas en rojo tenían el job de `desinstalar` fallido (≈95 %). Extrapolado a la ventana: cerca de 98 de 103 rojos del flujo.
- Concentración: 22 de 23 jobs de `desinstalar` fallidos en la muestra son del 23 y 24 dic. Sigue siendo intermitente, no un fallo constante (el 24 dic, 12 de 167 jobs de la muestra fallaron y 140 pasaron).
- Rojo seguido de verde en la misma rama: 155 casos (instalador-central 82, backend 33, frontend 24, instalador 7, instalador-demo 5, secretos 4).

## Las tres mayores fuentes de gasto

1. **backend:** 48 % de los minutos estimados (≈132,600), con cola mediana de 1.9 min y 16 repeticiones.
2. **instalador:** 31 % (≈86,900). Tiene 903 corridas canceladas de 1,815, casi la misma cantidad que las exitosas.
3. **instalador-central:** 12 % (≈33,200), con 103 rojos casi todos por D-4 y la mayor cantidad de repeticiones (49).

Entre las tres suman cerca de 92 % del gasto estimado. Además, `pruebas a pedido` tiene 289 fallos de 452 corridas y cola mediana de 16.9 min: no es gasto alto, pero conviene revisar por qué falla.

## Qué cambios de la estrategia conviene aplicar

- **A** (instalador-central: solo un guion de humo en el PR en borrador): **aplicar**, ataca la fuente 3 y el gasto de Linux del PR.
- **B** (instalador e instalador-central: quitar `src/backend/**` y `src/frontend/**` de los filtros de PR): **aplicar**, la fuente 2 se dispara por cambios de servidor que no tocan el instalador. Mantener `migrations/**` y revisar el push a `main` diario.
- **D** (backend: partir integraciones por módulo tocado): **aplicar** primero, es la fuente 1. Verificar antes que `grupos-ci.py` ya separe Fiscal y Taller.
- **C** (caché): **verificar** en la CI antes de cambiar nada; la medición no mide aciertos de caché.
- **E** (reintento solo del job rojo): **postergar**; las repeticiones son 49 en instalador-central y 16 en backend, poco gasto frente a A, B y D.
- **F** (cola de fusión): **postergar**; requiere configuración del repositorio y no reduce las corridas canceladas de los PR.

Orden sugerido: D y B (bajo riesgo, mayor ahorro), luego A. Medir de nuevo antes y después de cada cambio con este mismo método.

## Pendiente y límites

- Minutos por flujo son muestra escalada. Una medición completa pediría unas 7,800 llamadas a la API, por encima de lo prudente con el límite de 5,000 por hora; no se hizo.
- Falta separar por sistema operativo para estimar el costo facturable.
- Sin datos personales ni secretos: solo números de corrida y de PR públicos.
