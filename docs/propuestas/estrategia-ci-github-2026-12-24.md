# Estrategia para optimizar la CI de GitHub (propuesta, 2026-12-24)

**Estado:** propuesta del coordinador; los cambios a `.github/workflows/` son configuración del repositorio y esperan el sí de Ortega. Lo de disciplina (secciones 1 y 2) ya aplica.

## Diagnóstico (a las 12:42 CDMX: 29 corridas en cola, 3 en curso)
- Un PR de servidor o de pantallas dispara a la vez `backend`, `instalador` (Linux ×2 y Windows al marcar listo), `instalador-central` (cada guion × 2 sistemas: ubuntu-latest y 22.04) y `frontend`: los filtros de ruta de `instalador` e `instalador-central` incluyen todo `src/backend/**` y `src/frontend/**`. Un cambio de una línea de C# repite instalaciones completas.
- Cada resolución de conflicto, `update-branch` o push de un PR en borrador repite todo. Hoy había ~10 PR de autenticación y 8 viejos en paralelo.
- Las mutaciones y pruebas «a pedido» (`pruebas.yml`, ramas tmp) suman corridas sobre las del PR.
- Ya existe lo bueno: `concurrency` con cancelación en PR y push, Windows solo al marcar listo (DEC-109), filtros de ruta que excluyen documentación.

## 1. Disciplina de trabajo (aplica ya)
1. **Tope de cola:** nadie lanza corridas a pedido ni mutaciones si hay más de 15 en cola (`gh run list --status queued`). Aviso enviado al VPS.
2. **Actualizar ramas de una en una** (`update-branch`), nunca en tanda; solo cuando la causa del rojo ya esté en `main`.
3. **Un push, no varios:** agrupar commits antes de empujar; el siguiente push cancela la corrida anterior, pero cada una ya consumió cola.
4. **Orden de prioridad de CI:** (1) lo que desbloquea a otros (IT-878→IT-882, autenticación en `integra`), (2) PR con revisor listo, (3) PR viejos. Los de (3) esperan.
5. **Mutaciones por lote:** una sola corrida con matriz (`pruebas.yml` ya lo permite), no una rama tmp por mutación.
6. **Integra:** fusionar `main` en `integra/autorizacion-fase1` solo cuando entre algo relevante, no cada vez; cada merge dispara CI en todos los PR de encima.

## 2. Medir primero (IT-883, solo lectura)
Costo por workflow y por PR de las últimas 2 semanas: minutos, tiempo en cola, tasa de repetición y de rojo no atribuible (D-4, flaky). Con `gh api repos/.../actions/runs` y `.../jobs`. Entrega: tabla y las 3 mayores fuentes de gasto. Decide qué de la sección 3 vale la pena.

## 3. Cambios a los workflows (esperan sí de Ortega; un PR por cambio, con medición antes/después)
| # | Cambio | Ahorro esperado | Riesgo |
|---|---|---|---|
| A | `instalador-central`: en PR en borrador correr solo 1 guion de humo en ubuntu-latest; la matriz completa y Ubuntu 22.04 al marcar listo y en push a `main` | alto (≈ mitad de los jobs de Linux del PR) | medio: un rojo se ve más tarde, pero antes de fusionar |
| B | `instalador` e `instalador-central`: quitar `src/backend/**` y `src/frontend/**` de los filtros del PR y dejarlos en `push a main` y diario; mantener `migrations/**` | alto | medio: un cambio de servidor que rompa el instalador se detecta en `main`, no en el PR; mitigar con el diario y con correr al marcar listo |
| C | Caché de dotnet/npm/imágenes de Docker verificada en todos los jobs (revisar si ya existe) | medio | bajo |
| D | `backend`: partir las integraciones por módulo tocado (ya existe `grupos-ci.py`; verificar que un PR de Sincronización no corre Fiscal y Taller) | medio | bajo |
| E | Reintento automático solo del job rojo por causas conocidas (D-4 ya corregido) en vez de repetir toda la corrida | bajo | bajo |
| F | Cola de fusión (merge queue) o fusión serial de integra | medio | requiere configuración del repo |

## 4. Orden recomendado
1. Ya: sección 1 (hecha en parte) y IT-883.
2. Con el sí de Ortega: C y D (bajo riesgo), después A.
3. B solo si la medición muestra que A no basta.
4. F si siguen las esperas con ≥10 PR abiertos.

## Qué no se hace
No se sube el plan de pago ni se agregan runners propios sin decisión de Ortega; no se quita Windows al marcar listo (DEC-109); no se relajan pruebas ni mutaciones.
