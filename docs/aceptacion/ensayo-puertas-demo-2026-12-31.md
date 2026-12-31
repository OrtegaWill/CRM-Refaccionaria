# Ensayo de las puertas del instalador sobre `main` (IT-1419) — acta

Solo lectura: no se usó `workflow_dispatch`, no se fusionó ni se marcó listo nada. Lo corrió lab-refax (Linux, `gh` 2.45.0).

## Corrida 1 — 2026-12-30 18:17 CDMX (2026-12-31 00:17 UTC), commit `ce5a2dd` (`origin/main`)
1. `bash docs/herramientas/pruebas/probar-puertas-instalador.sh` → **sale 1: FALLA 1 prueba** (hallazgo A, abajo). El resto pasa.
2. `bash docs/herramientas/puertas-instalador.sh --commit ce5a2dd… [--json]` → **código 1** («NO SE GENERA: hay puertas que fallan»).

| Puerta | Estado | Detalle que imprime el guion | Causa (evidencia) | Qué la pone en verde | Dueño |
|---|---|---|---|---|---|
| 1 | PASA | PR 855 fusionado (0d7f4be), sin commits pendientes; PR 669 en main | — | — | — |
| 2 | PASA | IT-852 parte B fusionada | — | — | — |
| 3 | PASA | IT-873 con resultado y sin discrepancias | — | — | — |
| 4 | NO VERIFICABLE | no se pudieron leer los checks del PR 855 | **El `gh` de lab-refax (2.45.0) no tiene `gh pr checks --json`** (`unknown flag: --json`); el guion lo usa en `puertas-instalador.sh:190`. No es un fallo del PR 855: sus checks existen y pasan (`gh pr checks 855` los lista en verde). | Correr el guion con un `gh` reciente (la Mac del coordinador, o actualizar `gh` aquí) | coordinador / quien genere (hacerlo con un `gh` nuevo) |
| 5 | FALLA | CI de main no cubre `ce5a2dd`: backend, instalador e instalador-central «rojo o sin terminar» (push, en cola/pendiente en `ce5a2dd`) | El commit evaluado es el último de `main`: sus corridas de push (52913589612, 52913589709, 52913589739) estaban en cola/pendientes; la anterior de instalador en verde fue en `c8fb9ce`. No es rojo: es **sin terminar** | Esperar a que terminen las corridas de push de `ce5a2dd` (o evaluar el último commit con CI completa en verde) | CI / coordinador |
| 6 | PASA | `secretos.yml` en verde en `ce5a2dd` | — | — | — |
| 7 | FALLA | sin corrida manual exitosa de `instalador` en `ce5a2dd` | Ninguna `workflow_dispatch` de `instalador` sobre ese commit (`gh run list --workflow instalador --branch main`: solo `push`) | Una corrida a mano de `instalador` (Linux y Windows) sobre el commit que se vaya a usar | **coordinador decide y dispara** (esta ficha no lo hace) |
| 8 | FALLA | sin corridas de instalador en éxito que tengan paquetes | Misma causa que la 7: los paquetes los deja la corrida manual | La corrida de la puerta 7, con éxito y con paquetes | coordinador |

Resumen: PASAN 1, 2, 3 y 6; FALLAN 5, 7 y 8; la 4 es NO VERIFICABLE por la herramienta, no por el PR.

## Hallazgos (para quien los corrija; esta ficha no toca código)
- **A. `probar-puertas-instalador.sh` está rojo en `main`** (caso AC-1256-12, línea 337): espera para `instalador-central` solo `instalador/central/**, comun/**, linux/lib/**, pruebas/probar-*central*.sh, backend, frontend, migrations, el flujo`, pero el flujo ya trae además `pruebas/probar-red-local-extremo.sh`, `pruebas/humo-central.sh` y `linux/confiar-central.sh`. Lo introdujo **IT-1267 (c9da5f846, mío)** al ampliar `on.push.paths` sin actualizar el literal de la prueba. Arreglo: poner esas tres rutas en el literal de la línea 337 (o quitarlas del flujo si sobran). El archivo es de IT-930/IT-1256, fuera de mi reserva.
- **B. La puerta 4 necesita `gh` ≥ el que trae `pr checks --json`** (ver arriba). Conviene que el guion lo diga («gh demasiado viejo») en vez de «no se pudieron leer los checks».
- **C. La puerta 5 compara con `HEAD` de `main`:** con la cola de CI larga casi siempre dará FALLA «sin terminar» justo después de cada fusión; el domingo conviene evaluar un commit cuya CI ya cerró (`--commit <sha>`).

## Corrida 2
(pendiente: se repite cerca del cierre de la noche o temprano al día siguiente, y se anota aquí si cambió.)

## Reporte del programador
Hecho: corridas y acta; ninguna escritura en GitHub. Pendiente: la corrida 2. No hecho: arreglar A o B (fuera de reserva).
