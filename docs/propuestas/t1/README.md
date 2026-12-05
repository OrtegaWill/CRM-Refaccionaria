# Ola T1 del taller: preparación (borrador)

2026-12-05. Rama `doc/preparacion-t1`. **Nada de esto se programa hoy:** DEC-182 se levanta a partir del
cierre de la Ola 1 (DEC-222, D-4). Solo documentos; no edita el expediente ni el código. Contrastado con
`origin/main` en `cd0dd43b` (git grep y ls-tree; no se compiló ni se probó).

| Archivo | Qué es |
|---|---|
| `SC-028-borrador-taller-h08-h09-h10.md` | Solicitud de cambio documental de H-08, H-09 y H-10 A (DEC-224), con textos actual y propuesto, sin aplicar |
| `ficha-OC-06.md`, `ficha-OC-33.md`, `ficha-OC-07.md`, `ficha-OC-08.md`, `ficha-OC-22.md` | Fichas borrador; el coordinador les da número IT al lanzarlas |
| `pendientes-antes-de-t1.md` | Lo que falta decidir o responder, y en qué iteración bloquea |

## Orden y carriles (plan-terminacion.md §5.1 y §5.2; cuatro programadores desde T1, DEC-222 D-1)

| Paso | P1 · servidor TAL | P2 · pantallas TAL | P3 · servidor otros módulos | Carril E · documentos |
|---|---|---|---|---|
| Antes de T1 | — | — | — | Aplicar SC-028; B7 si se aprueba (pendientes §3) |
| T1-a | **OC-06** (habilitadora del servidor) | **OC-22** (habilitadora de pantallas; contra el contrato de SPEC-TAL-001 §6.1) | **OC-33** (CAT) | — |
| T1-b | **OC-07** (tras integrar OC-06) | OC-22 sigue, o su recorrido contra el servidor real cuando OC-07 esté en `main` | Respaldo dentro de CAT (plan §5.2) | — |
| T1-c | **OC-08** (tras integrar OC-07) | — | — | Matriz de trazabilidad al cierre de la ola |

P4 (fiscal y correcciones de E1) no entra en T1. Ruta crítica: OC-06 → OC-07 → OC-08 (las tres
reservan `Modulos/Taller/**`: van en serie, nunca a la vez). Todas complejas (DEC-104).

## Reservas: comprobación de que no se cruzan

Las que corren a la vez son OC-06, OC-22 y OC-33; después OC-07 con OC-22, y OC-08 sola o con OC-22.

| Grupo de archivos | OC-06 | OC-22 | OC-33 | OC-07 | OC-08 |
|---|---|---|---|---|---|
| `src/backend/Modulos/Taller/**`, `Pruebas/{Integracion,Unitarias}/Taller/**` | ✔ | | | ✔ (después) | ✔ (después) |
| `database/migrations/tal/` | `0001` | | | solo si falta algo: `000N` | `000N` (técnicos, bahías, asignación) |
| Solución, anfitrión, `.csproj` de pruebas, `Core.Dominio/SeriesDeFolio.cs`, migración de `core/` y de `syn/`, pruebas de arquitectura y de SYN que listan módulos | ✔ | | | | |
| `permisos.md`, `catalogo-api.md`, `catalogo-tablas.md`, `modelo-fisico.md` (los leen pruebas, L47) | ✔ | | | | |
| `Catalogo.Aplicacion/{Conceptos,Importaciones}.cs`, pruebas de Catálogo, SPEC-CAT-001 | | | ✔ | | |
| `app/catalogo/{concepto-formulario,conceptos,cambio-masivo}.ts` y spec | | | ✔ | | |
| `app/taller/**`, `bibliotecas/nucleo/taller/**`, rutas, entornos, menú, banderas | | ✔ | | | |

Regla para los compartidos (plan §5.2): OC-06 deja en `permisos.md`, `catalogo-api.md` §6 y §7 y en las
pruebas que los leen **todo lo de TAL que usen OC-07 y OC-08**; ellas no los tocan. Lo que OC-33 deba
escribir en `catalogo-api.md` va en su ficha y lo aplica OC-06, o la habilitadora de T2 si OC-06 ya cerró.

## Reservas ajenas que deben estar libres al lanzar (estado del 2026-12-05)

| Iteración abierta hoy | Archivo que choca | Con |
|---|---|---|
| IT-357 | `Modulos/Core/` (incluye `SeriesDeFolio.cs`), `criterios-aceptacion.md` | OC-06; aplicar SC-028 |
| IT-355 | `ModulosDeNegocioPruebas.cs`, «las pruebas que cuentan migraciones», `catalogo-api.md` | OC-06 |
| IT-338, IT-343 | `catalogo-api.md` (secciones) | OC-06 |
| IT-334 | `Conceptos.cs` y pruebas de CAT | OC-33 |
| IT-343 | `Importaciones.cs` | OC-33 |
| IT-331, IT-346 | `app/catalogo/cambio-masivo.ts` | OC-33 |
| IT-354 | `.github/workflows/backend.yml` (solo si se crea un grupo de CI para Taller) | OC-06 |

Se vuelve a comprobar contra `docs/estado.md` el día del lanzamiento: estas iteraciones son de la Ola 1
y deberían estar cerradas, pero no se supone.
