# Noche del 30 al 31-dic-2026: fichas del frente `lab-refax` (IT-1410 a IT-1419)

Objetivo: que el instalador DEMO del lunes 4-ene-2027 (~08:00 CDMX) salga con puertas en verde y buena calidad. Corte: fusionado con CI completa antes del dom 3-ene 20:00; congelamiento del instalador y de la demo el sáb 2-ene. Las diez fichas son de **verificación, pruebas y textos**: no cambian el comportamiento del producto salvo IT-1411 (falla antes y con mensaje claro cuando falta un programa) e IT-1414 (no deja a mano un paquete que no pasa la validación). Nada fiscal nuevo, nada de migraciones, nada de `.github/workflows/*.yml` (son de `win-claude`, DEC-344).

Comprobado el 2026-12-30 sobre `origin/main` 0fa0d63b6: los números IT-1410 a IT-1419 están libres (ni en `main`, ni en ramas, ni en PR abiertos); ningún PR abierto (`gh pr list --json files`) ni rama sin integrar toca `instalador/demo/**`, `instalador/comun/huella.sh`, `docs/Demo-BD/guia-instalacion-demo.md` ni `docs/herramientas/puertas-instalador.sh`; los archivos nuevos no existen. El PR 1281 (IT-1268) modifica `instalador.yml`, `instalacion-sucursal-linux.md`, `instalador/LEEME.md` y `linux/instalar.sh`: aquí solo se leen.

## Orden de lanzamiento
| Orden | Ficha | Título | Tipo | Programa / revisor | Depende de | Lanzable |
|---|---|---|---|---|---|---|
| 1 | IT-1419 | Ensayo de las puertas sobre `main` (acta) | simple | Haiku / — | — | **ya** |
| 1 | IT-1410 | Pruebas de `huella.sh`: literal propio y paridad | compleja | Sonnet / Haiku | — | **ya** |
| 1 | IT-1411 | `zip`, `unzip` y demás programas comprobados al empezar | compleja | Sonnet / Haiku | — | **ya** |
| 1 | IT-1412 | Pruebas de `empaquetar-demo.sh` (rechazos y paquete correcto) | compleja | Sonnet / Sonnet | — (en paralelo con 1411) | **ya** |
| 1 | IT-1413 | `validar-paquete-demo.sh` del paquete terminado | compleja | Sonnet / Sonnet | — | **ya** |
| 1 | IT-1415 | Las guías citan solo opciones que existen (comprobador) | simple | Haiku / — | — | **ya** |
| 2 | IT-1417 | Ensayo general en Linux (regenerar, instalar, humo, restablecer, restaurar, quitar) | compleja | Sonnet / Haiku | — (se repite tras 1414 si da tiempo) | **ya** |
| 3 | IT-1414 | `regenerar-demo.sh` valida cada paquete; LEEME de la demo | compleja | Sonnet / Haiku | 1411 y 1413 en `main` | tras 1411 + 1413 |
| 4 | IT-1418 | Las pruebas nuevas corren en la CI (negativas de `probar-demo-linux.sh`) | compleja | Sonnet / Haiku | 1410, 1411, 1412, 1413 en `main` | tras esas cuatro |
| 5 | IT-1416 | Guía de instalación DEMO al día | simple | Haiku / — | 1414 y 1415 en `main` | tras 1414 + 1415 |

Sugerencia de carga: lab-refax lleva a la vez una ficha que instala (1417) y una o dos de guiones (1410 a 1413); 1419 y 1415 caben entre corridas. Todas: rama propia, PR en borrador, UN push; la CI la vigila el coordinador.

## Reservas (exclusivas mientras la ficha esté abierta; todas incluyen su propia ficha)
`I/` = `refaccionarias-platform/instalador/`.
| Ficha | Crea | Modifica |
|---|---|---|
| IT-1410 | `I/pruebas/probar-huella.sh` | — |
| IT-1411 | `I/demo/pruebas/probar-programas-demo.sh` | `I/demo/empaquetar-demo.sh`, `I/demo/regenerar-demo.sh` |
| IT-1412 | `I/demo/pruebas/probar-empaquetar-demo.sh` | — |
| IT-1413 | `I/demo/validar-paquete-demo.sh`, `I/demo/pruebas/probar-validar-paquete-demo.sh` | — |
| IT-1414 | — | `I/demo/regenerar-demo.sh`, `I/demo/LEEME.md` |
| IT-1415 | `docs/herramientas/comprobar-opciones-guia.py`, `docs/herramientas/pruebas/probar-comprobar-opciones-guia.sh` | — |
| IT-1416 | — | `docs/Demo-BD/guia-instalacion-demo.md` |
| IT-1417 | `docs/aceptacion/ensayo-demo-linux-2026-12-31.md` | — |
| IT-1418 | — | `I/demo/pruebas/probar-demo-linux.sh` (solo `--solo-negativas`) |
| IT-1419 | `docs/aceptacion/ensayo-puertas-demo-2026-12-31.md` | — |

Choques internos, resueltos por orden: `regenerar-demo.sh` (1411 → 1414). Ningún otro archivo se repite. Puntos de contacto con otros frentes: `instalador*.yml` no se tocan (IT-1344 de win-claude los modifica); los hallazgos de la sucursal Linux que salgan de 1417 van a win-claude (DEC-344); si otro frente reserva `guia-instalacion-demo.md` (pasada de «usted»), va la primera que se lance.

## Congelamiento
Lo que modifica guiones (1411, 1414, 1418) debe estar fusionado con CI completa antes del congelamiento del sáb 2-ene; si no llega, se deja fuera del paquete del lunes (no se fusiona después del corte del dom 3-ene 20:00). Las actas (1417, 1419) y las pruebas nuevas (1410, 1412, 1413, 1415) no cambian el paquete.
