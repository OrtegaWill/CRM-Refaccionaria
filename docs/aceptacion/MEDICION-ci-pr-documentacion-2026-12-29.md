# Medición de la CI en PR de solo documentación (IT-1277)

- **Fecha:** 2026-12-29. **Ficha:** `docs/iteraciones/IT-1277.md`. **Autor:** programador (solo lectura); aprueba el coordinador.
- **Ventana:** `INI=2026-12-27T00:00:00Z`, `FIN=2026-12-29T16:59:15Z` (65,0 h = 2,71 días).
- No se lanzó, canceló ni reintentó ninguna corrida y no se cambió ningún flujo ni guion.

## Recomendación

**No vale la pena tocar los flujos** para los PR de solo documentación.

| Umbral de la ficha | Medido (quitando `instalador` e `instalador-central` en esos PR; `secretos` se queda, DEC-110) | ¿Llega? |
|---|---|---|
| ≥30 min de ejecución por día | 56,9 min en la ventana (26,1 + 30,8) = **21,0 min/día** | No |
| ≥2 min de espera por PR | por empuje: **mediana 0,1 min**, media 2,5 min (216 empujes) | Por la mediana, no; por la media, sí |

La ficha no dice si el umbral de espera es mediana o media. Se usa la mediana porque la media la sostiene la cola: el 10 % de los empujes con más diferencia aporta el 60 % del total (p75 1,9; p90 9,7; máximo 30,2 min) y 102 de 216 dan 0. **Si el coordinador mide por la media, la propuesta F-A de abajo cumple.**

Cuenta de la espera: en cada empuje de un PR de solo documentación con los tres flujos en verde, `total del flujo más lento − total de secretos` (`total = updatedAt − createdAt`). Es una estimación: supone que `secretos` esperaría lo mismo sin los otros dos. No se suma con la ejecución. Por PR (suma de sus empujes, 124 PR): media 4,3 min, mediana 0,4 min.

Donde sí está el gasto (fuera del alcance de esta ficha, solo se señala): las corridas de `instalador` por push a `main` canceladas gastaron **3301 min** en la ventana (1219 min/día), contra 104 min de los tres flujos en todos los PR de solo documentación. La parte B de IT-1249 **no reduce esa ejecución**: deja terminar la corrida en curso, así que da resultados a cambio de gastar lo mismo o más.

La ruta completa de los últimos 30 PR fusionados y la pregunta sobre Windows están al final, en «Ampliación (DEC-343)».

## Cómo se midió

```bash
# corridas (instalador: todos los eventos; los otros dos, event=pull_request)
gh api "repos/{owner}/{repo}/actions/workflows/$W.yml/runs?created=$INI..$FIN&per_page=100[&event=pull_request]" --paginate
gh run list --commit $SHA --event pull_request --limit 50 --json databaseId,workflowName,status,conclusion,attempt,createdAt,updatedAt
gh pr list --state all --limit 500 --json number,headRefName,createdAt,closedAt,isDraft,mergedAt
gh api "repos/{owner}/{repo}/pulls/$PR/files" --paginate --jq '.[].filename'
gh api "repos/{owner}/{repo}/issues/$PR/events" --paginate   # solo ready_for_review y reopened, con su hora
# trabajos, pasos y anotaciones: GraphQL, nodes(ids: check_suite_node_id){ checkRuns(filterBy:{checkType:ALL}) }, de 10 en 10
gh run view $ID --log   # 30 corridas de secretos
```

- Cambio respecto de la ficha: trabajos y anotaciones se pidieron por GraphQL (228 consultas en lugar de unas 2.300 llamadas REST). Se cotejó con REST en la corrida 52550465717: 141,9 min por las dos vías.
- Duración como en la ficha; además, un trabajo sin pasos (nunca tomó ejecutor) cuenta 0.
- El PR «de solo documentación» se decide con su lista de archivos al medir, no la de cada empuje. Hay 128 de 294 PR; 14 llevan `.sh` o `.py` bajo `docs/` (905, 907, 917, 918, 921, 934, 935, 942, 953, 955, 974, 1008, 1017, 1064), que ninguno de estos flujos prueba. 127 tienen todo bajo `docs/` o `refaccionarias-platform/docs/`.

## M-1 · Los 20 empujes de solo documentación más recientes

Se saltó el de PR 1092 (`ebff8e9fe`), que no había terminado. En los 20 corren los mismos tres flujos y ninguno más, y los mismos trabajos:

| Flujo | Trabajo no omitido | Por qué corrió | Corridas | Ejecución total | Por corrida |
|---|---|---|---|---|---|
| instalador | solo «Filtro» | sin `paths` en PR (IT-887); el `PATRON` no coincidió en ninguno | 34 | 228 s | 6,7 s |
| instalador-central | solo «Filtro» | igual | 34 | 225 s | 6,6 s |
| secretos | «Detección de secretos» | sin `paths` (DEC-110) | 34 | 436 s | 12,8 s |

Ningún empuje corrió por `PATRON` ni por `integra/*`. Los que tienen dos corridas por flujo (14 de 20) son el mismo commit otra vez: la segunda se creó 3 s después de marcar el PR listo (`ready_for_review`, verificado en los eventos del PR).

La corrida más reciente de cada empuje es del 29 de diciembre (12:50–16:17Z), con cola alta; las primeras de los PR 1009 a 1021 son del 28. La espera que sería evitable se mide con toda la ventana, en «Recomendación».

| PR | commit | creado (UTC) | archivos | instalador (ejec s / espera s) | instalador-central | secretos |
|---|---|---|---|---|---|---|
| 1076 | `45019e9ba` | 16:16 | 18 | 52559420874: 9/177<br>52561729350: 6/300 | 52559420916: 9/578<br>52561729237: 6/374 | 52559420830: 13/362<br>52561729096: 11/62 |
| 1076 | `71510dd6d` | 15:59 | 18 | 52558401054: cancelada sin empezar | 52558401059: cancelada sin empezar | 52558400955: 13/35 |
| 1076 | `2db33926b` | 15:46 | 18 | 52556031388: 5/194 | 52556031431: 5/530 | 52556031696: 14/754 (cancelada) |
| 1021 | `834d3c94d` | 15:42 | 2 | 52410359916: 7/869<br>52555213896: 7/578 | 52410359913: 5/509<br>52555213942: 7/394 | 52410359927: 14/14<br>52555213812: 14/501 |
| 1019 | `2c2930cea` | 15:42 | 2 | 52410044041: 6/163<br>52555174674: 6/446 | 52410043971: 7/1196<br>52555174598: 6/540 | 52410044089: 12/249<br>52555174582: 10/263 |
| 1018 | `23691d03c` | 15:41 | 2 | 52409854565: 9/1223<br>52555138927: 6/289 | 52409854433: 6/567<br>52555138946: 6/493 | 52409854428: 12/321<br>52555138766: 13/55 |
| 1012 | `7aabaf695` | 15:41 | 2 | 52403268971: 8/917<br>52555102164: 6/1084 | 52403268995: 7/638<br>52555102051: 8/698 | 52403269024: 13/220<br>52555102047: 13/625 |
| 1011 | `bc1545801` | 15:41 | 2 | 52403330414: 7/372<br>52555065811: 10/1105 | 52403330485: 5/1406<br>52555066217: 6/474 | 52403330428: 13/1307<br>52555065826: 11/72 |
| 1010 | `09a76f819` | 15:41 | 2 | 52403322058: 8/1357<br>52555027567: 6/516 | 52403322050: 6/986<br>52555027453: 6/667 | 52403322145: 13/1321<br>52555027632: 12/553 |
| 1009 | `a92de48ab` | 15:41 | 2 | 52403308533: 8/22<br>52554992824: 6/514 | 52403308415: 8/271<br>52554992597: 9/122 | 52403308611: 14/92<br>52554992491: 15/537 |
| 1084 | `e48d98349` | 15:08 | 2 | 52546515802: 10/19<br>52548837639: 8/7 | 52546515830: 7/6<br>52548837637: 6/9 | 52546515619: 12/6<br>52548837701: 14/6 |
| 1083 | `d3f0795c4` | 14:48 | 1 | 52544718834: 6/6<br>52545158841: 6/5 | 52544718845: 7/20<br>52545158892: 9/7 | 52544719007: 13/7<br>52545158850: 10/7 |
| 1082 | `851bcdf9a` | 14:16 | 3 | 52537233721: 8/450<br>52539306835: 6/95 | 52537233751: 7/217<br>52539306786: 6/182 | 52537233720: 14/86<br>52539306614: 13/167 |
| 1076 | `b51f4a642` | 14:02 | 18 | 52536749520: 7/215 | 52536749499: 6/8 | 52536749494: 14/228 |
| 1076 | `ed2b3a825` | 14:01 | 18 | 52536555119: cancelada sin empezar | 52536555151: 8/21 | 52536555617: 6/62 (cancelada) |
| 1081 | `efd18e5af` | 14:01 | 1 | 52536135875: 5/6<br>52536476926: 8/11 | 52536135933: 8/16<br>52536476776: 5/7 | 52536136097: 13/7<br>52536476909: 13/19 |
| 1078 | `60e9dd9f7` | 14:00 | 2 | 52532938403: 9/656<br>52536433917: 7/8 | 52532938128: 7/120<br>52536433975: 7/7 | 52532938254: 15/67<br>52536433980: 13/23 |
| 1076 | `b4147e173` | 13:52 | 18 | 52535019709: 8/30 | 52535019701: 7/14 | 52535019823: 10/42 |
| 1076 | `a9abea204` | 13:08 | 18 | 52527293057: 6/6 | 52527293026: 6/6 | 52527293031: 26/7 |
| 1075 | `f05db43cd` | 12:56 | 2 | 52524246032: 6/6<br>52525347950: 8/7 | 52524246140: 7/5<br>52525347880: 10/7 | 52524246050: 9/7<br>52525347813: 11/6 |

## M-2 · Toca / no toca (todas las corridas de PR de la ventana)

Minutos: suma (promedio por corrida). «Sin determinar»: el filtro no terminó (cancelada antes o sin terminar al medir); su ejecución es casi 0. La espera y el total son por corrida y corren en paralelo entre flujos: sus sumas no son tiempo de reloj.

| Flujo y grupo | n | Ejecución | Espera inicial | Total |
|---|---|---|---|---|
| instalador · toca | 69 | 4450 (64,5) | 316 (4,6) | 3025 (43,8) |
| instalador · no toca | 578 | 67 (0,1) | 2427 (4,2) | 2501 (4,3) |
| instalador · sin determinar | 71 | 0 (0,0) | 9 (0,1) | 133 (2,0) |
| **instalador · total** | **718** | 4517 (6,3) | 2752 (3,9) | 5660 (7,9) |
| central · toca | 33 | 332 (10,0) | 71 (2,2) | 402 (12,2) |
| central · no toca | 612 | 71 (0,1) | 2733 (4,5) | 2812 (4,6) |
| central · sin determinar | 73 | 5 (0,1) | 36 (0,5) | 234 (3,4) |
| **central · total** | **718** | 408 (0,6) | 2839 (4,0) | 3449 (4,8) |
| secretos · toca | 69 | 14 (0,2) | 317 (4,6) | 332 (4,8) |
| secretos · no toca | 577 | 118 (0,2) | 2315 (4,0) | 2492 (4,3) |
| secretos · sin determinar | 72 | 3 (0,0) | 61 (0,9) | 138 (2,0) |
| **secretos · total** | **718** | 135 (0,2) | 2693 (3,8) | 2962 (4,1) |
| PR de solo documentación · instalador | 260 | 26 (0,1) | 1034 (4,0) | 1137 (4,4) |
| PR de solo documentación · central | 260 | 31 (0,1) | 1038 (4,0) | 1188 (4,6) |
| PR de solo documentación · secretos | 260 | 47 (0,2) | 918 (3,5) | 1043 (4,0) |
| central · toca, en borrador (humo) | 21 | 87 (4,1) | 48 (2,3) | 206 (9,8) |
| central · toca, listo (matriz) | 12 | 245 (20,4) | 24 (2,0) | 196 (16,3) |

- **«Toca» solo por un `.md`: 0** en los dos flujos.
- Toca por `integra/*`: 4 (instalador) y 3 (central). En 5 y 2 «toca», los archivos finales del PR ya no coinciden con el `PATRON`.
- La espera tiene cola larga: en las corridas en verde la mediana es 0,9 a 1,0 min y la media 4,1 a 4,3.

### Las cifras del coordinador

Medida que da la del central: las últimas 50 corridas de PR (creadas hasta 16:17–16:26Z), solo las en verde, sumando `updatedAt − createdAt`. **Es tiempo total (casi todo cola), no ejecución.**

| Flujo | Coordinador | Con esa medida (corte 16:20Z) | De ello, ejecución | ¿Se reproduce? |
|---|---|---|---|---|
| instalador-central | 48 corridas, 258 min, 5,4 | 48, 257,9, 5,4 | 96,5 min | Sí |
| instalador | 46, 408, 8,9 | 45, 517, 11,5 | 762,5 min (trabajos en paralelo) | **No** |
| secretos | 49, 168, 3,4 | 47, 153, 3,3 | 9,9 min | **No** (solo el promedio se acerca) |

Para `instalador` y `secretos` no se halló un corte que dé sus cifras; no consta con qué muestra se midieron.

## M-3 · `secretos` por dentro

Muestra: las 30 corridas de PR en verde más recientes (creadas 14:56–16:35Z del 29), por registro.

| Fase | Mediana (s) | Máximo (s) |
|---|---|---|
| Espera en cola | 305,3 | 919,8 |
| Preparación del ejecutor | 0,6 | 1,7 |
| `checkout` (`fetch-depth: 0`) | 4,0 | 4,7 |
| Descarga de la imagen (las 30 la descargaron) | 1,5 | 3,0 |
| Contenedor y escaneo | 2,6 | 5,6 |
| Cierre | 0,3 | 0,4 |
| Trabajo completo (sin cola) | 10,0 | 11,4 |
| Commits revisados (número, no segundos) | 2 | 9 |

| Alternativa (sin probar en la CI) | Ahorro máximo por corrida | Por día (265 corridas) | Commits revisados hoy → después | Veredicto |
|---|---|---|---|---|
| Caché de la imagen | ≤1,5 s, menos lo que cueste restaurarla (no medido) | ≤6,6 min | `base..head` → igual | No compensa |
| `fetch-depth` menor | cerca de 1 s (`checkout` con profundidad 2 en el filtro: mediana 3 s, contra 4 s) | ≈4 min | `base..head` → **no garantizado** si la profundidad no alcanza la base (PR con muchos commits o con `main` fusionada) | **No**: arriesga el alcance |
| Dejarlo como está | 0 | 0 | `base..head` | **Recomendada** |

Observado al leer el flujo, **sin probar**: `gitleaks` recorre `git log -p`, que por omisión no muestra el diff de los commits de fusión; un secreto escrito solo al resolver un conflicto podría no revisarse, hoy, con cualquiera de las alternativas. Conviene comprobarlo aparte.

## M-4 · Canceladas de `instalador` (196, cualquier evento)

| Evento cancelado | Causa | Corridas | Min de ejecución gastados |
|---|---|---|---|
| push | otro push a `main` (104 con anotación; 11 pendientes sin trabajos) | 115 | 3300,9 |
| push | programada o manual | 1 | 0,0 |
| PR | marcar listo (`ready_for_review`) | 46 | 41,0 |
| PR | push nuevo | 28 | 62,6 |
| PR | a mano | 1 | 0,0 |
| PR | sin determinar | 2 | 0,0 |
| manual | otra corrida manual de la misma rama | 2 | 122,0 |
| programada | otro push a `main` | 1 | 0,1 |
| **Total** | | **196** | **3526,7** |

Ninguna por tope de tiempo. Las dos «sin determinar» (52468294962, del PR 1025, y 52569266842, del PR 1088): hay dos corridas del mismo commit creadas con 1 s o menos de diferencia y no se sabe qué evento creó cada una.

Claves de la tabla. Causa: **P** otro push a `main` · **M** programada o manual (en una manual: otra manual) · **R** `ready_for_review` · **N** push nuevo al PR · **H** a mano · **?** sin determinar. Evidencia: **A** anotación «higher priority waiting request for instalador-<ref> exists» (en los PR, la causa sale además de comparar el commit y la hora de `ready_for_review`) · **M** anotación de cancelación manual · **S** sin anotación ni trabajos: solo la corrida que la reemplazó.

| corrida | evento | PR o rama | min ejec. | causa | evid. | reemplazada por |
|---|---|---|---|---|---|---|
| 52033716485 | push | main | 64.8 | P | A | 52035881250 |
| 52035881250 | push | main | 96.8 | P | A | 52039336345 |
| 52040343113 | PR | 820 | 0.1 | R | A | 52040375745 |
| 52040687267 | PR | 823 | 0.0 | N | A | 52041134952 |
| 52041134952 | PR | 823 | 0.0 | R | A | 52041308403 |
| 52044266380 | PR | 829 | 0.0 | R | A | 52044461638 |
| 52044306840 | push | main | 96.5 | P | A | 52050220151 |
| 52049849144 | PR | 835 | 0.0 | R | A | 52049905082 |
| 52050192368 | PR | 836 | 0.0 | R | A | 52050232883 |
| 52050220151 | push | main | 98.6 | P | A | 52054101543 |
| 52050388182 | PR | 837 | 0.0 | R | A | 52050432465 |
| 52052322033 | PR | 848 | 0.0 | N | A | 52052816038 |
| 52052816038 | PR | 848 | 0.0 | N | A | 52052932645 |
| 52056412671 | PR | 838 | 0.0 | N | A | 52056511134 |
| 52145843403 | PR | 855 | 0.2 | R | A | 52145886953 |
| 52154491607 | manual | integra/autorizacion-fase1 | 122.0 | M | A | 52159437733 |
| 52161426747 | PR | 862 | 0.0 | N | A | 52161503271 |
| 52190555604 | push | main | 13.6 | P | A | 52191231195 |
| 52191231195 | push | main | 36.3 | P | A | 52192699370 |
| 52192699370 | push | main | 24.2 | P | A | 52193770116 |
| 52193770116 | push | main | 19.4 | P | A | 52194690416 |
| 52194690416 | push | main | 37.2 | P | A | 52196208841 |
| 52196208841 | push | main | 35.3 | P | A | 52197615067 |
| 52197615067 | push | main | 0.0 | P | S | 52197622322 |
| 52197622322 | push | main | 23.4 | P | A | 52198562464 |
| 52198562464 | push | main | 34.0 | P | A | 52199868098 |
| 52199868098 | push | main | 44.3 | P | A | 52202994067 |
| 52202994067 | push | main | 0.5 | P | A | 52203976536 |
| 52203976536 | push | main | 3.7 | P | A | 52205806570 |
| 52205806570 | push | main | 0.1 | P | A | 52206304927 |
| 52206304927 | push | main | 0.0 | P | A | 52206316199 |
| 52206316199 | push | main | 85.2 | P | A | 52210145739 |
| 52210145739 | push | main | 27.0 | P | A | 52211253682 |
| 52211253682 | push | main | 25.1 | P | A | 52212219728 |
| 52212219728 | push | main | 93.8 | P | A | 52217637544 |
| 52212287860 | PR | 885 | 0.0 | R | A | 52212340274 |
| 52217637544 | push | main | 16.4 | P | A | 52218519150 |
| 52220586947 | PR | 887 | 0.0 | H | M | — |
| 52227670960 | PR | 854 | 0.0 | N | A | 52227692491 |
| 52230856512 | PR | 896 | 0.1 | N | A | 52230876820 |
| 52232422596 | push | main | 25.1 | P | A | 52233467951 |
| 52233467951 | push | main | 0.6 | P | A | 52233560479 |
| 52233560479 | push | main | 20.8 | P | A | 52234504073 |
| 52242473414 | push | main | 47.5 | P | A | 52246396052 |
| 52246396052 | push | main | 120.0 | P | A | 52252655562 |
| 52249706310 | PR | 766 | 20.2 | R | A | 52251327311 |
| 52252655562 | push | main | 105.6 | P | A | 52258729311 |
| 52258729311 | push | main | 81.7 | P | A | 52263009127 |
| 52263009127 | push | main | 96.8 | P | A | 52268262034 |
| 52268262034 | push | main | 74.3 | P | A | 52274068602 |
| 52274068602 | push | main | 7.4 | P | A | 52275345416 |
| 52298136887 | PR | 914 | 0.0 | N | A | 52298166782 |
| 52298323679 | push | main | 50.6 | P | A | 52302985577 |
| 52302985577 | push | main | 14.6 | P | A | 52304311642 |
| 52304311642 | push | main | 67.0 | P | A | 52310359639 |
| 52307645682 | PR | 916 | 0.0 | N | A | 52307661843 |
| 52307661843 | PR | 916 | 0.0 | R | A | 52308479010 |
| 52307701012 | PR | 914 | 0.0 | R | A | 52308474828 |
| 52308905924 | PR | 926 | 0.0 | R | A | 52308966504 |
| 52309832026 | PR | 928 | 0.0 | R | A | 52309961190 |
| 52310050041 | PR | 929 | 0.0 | N | A | 52310118156 |
| 52310118156 | PR | 929 | 0.0 | R | A | 52310144806 |
| 52310359639 | push | main | 0.0 | P | S | 52310382354 |
| 52310382354 | push | main | 67.2 | P | A | 52314696037 |
| 52314696037 | push | main | 48.2 | P | A | 52317559657 |
| 52317559657 | push | main | 0.0 | P | S | 52317578079 |
| 52317578079 | push | main | 83.6 | P | A | 52322499448 |
| 52322499448 | push | main | 97.8 | P | A | 52328376567 |
| 52328376567 | push | main | 0.0 | P | S | 52328397167 |
| 52339233670 | push | main | 24.9 | P | A | 52340632790 |
| 52340632790 | push | main | 0.0 | P | S | 52340654257 |
| 52340654257 | push | main | 64.7 | P | A | 52344218663 |
| 52344218663 | push | main | 0.0 | P | S | 52344236274 |
| 52352648140 | push | main | 0.1 | P | A | 52352671549 |
| 52352671549 | push | main | 62.3 | P | A | 52356270246 |
| 52355665351 | PR | 939 | 0.0 | N | A | 52355671782 |
| 52356270246 | push | main | 47.8 | P | A | 52359042694 |
| 52357932135 | PR | 951 | 7.9 | R | A | 52359245827 |
| 52358013965 | PR | 954 | 4.1 | R | A | 52359250041 |
| 52358914136 | PR | 956 | 0.0 | R | A | 52359253800 |
| 52359042694 | push | main | 19.6 | P | A | 52363260789 |
| 52360149253 | PR | 959 | 0.0 | R | A | 52360226940 |
| 52363260789 | push | main | 0.0 | P | A | 52364022964 |
| 52364022964 | push | main | 0.1 | P | A | 52365360180 |
| 52365360180 | push | main | 1.2 | P | A | 52368194206 |
| 52368194206 | push | main | 0.5 | P | A | 52369588017 |
| 52368626164 | PR | 965 | 0.0 | N | A | 52368708795 |
| 52368708795 | PR | 965 | 0.0 | R | A | 52368725087 |
| 52369481146 | PR | 967 | 0.0 | R | A | 52370073920 |
| 52369588017 | push | main | 0.1 | P | A | 52371123558 |
| 52371123558 | push | main | 0.0 | P | A | 52371175417 |
| 52371175417 | push | main | 0.0 | P | A | 52372345232 |
| 52372345232 | push | main | 0.0 | P | A | 52373759470 |
| 52373759470 | push | main | 0.0 | P | A | 52373787073 |
| 52373787073 | push | main | 0.0 | P | A | 52374604462 |
| 52374604462 | push | main | 0.0 | M | A | 52374876543 |
| 52374876543 | prog. | main | 0.1 | P | A | 52377235617 |
| 52377235617 | push | main | 0.0 | P | A | 52379993039 |
| 52378311805 | PR | 980 | 0.0 | N | A | 52378390738 |
| 52378390738 | PR | 980 | 0.0 | N | A | 52379339382 |
| 52378784974 | PR | 986 | 0.0 | N | A | 52379690286 |
| 52379993039 | push | main | 0.1 | P | A | 52383968010 |
| 52383968010 | push | main | 2.1 | P | A | 52384623527 |
| 52384623527 | push | main | 19.6 | P | A | 52390118915 |
| 52390118915 | push | main | 13.8 | P | A | 52394080455 |
| 52390473982 | PR | 988 | 0.1 | R | A | 52391940091 |
| 52393080127 | manual | iter/IT-931-instalador | 0.0 | M | A | 52393383562 |
| 52393088314 | PR | 786 | 0.0 | N | A | 52393393818 |
| 52394080455 | push | main | 0.0 | P | A | 52394930044 |
| 52394729794 | PR | 998 | 0.0 | R | A | 52394871743 |
| 52394930044 | push | main | 0.0 | P | A | 52394958578 |
| 52394958578 | push | main | 9.4 | P | A | 52398877122 |
| 52396930039 | PR | 1000 | 0.0 | R | A | 52397523250 |
| 52397723133 | PR | 1002 | 0.0 | R | A | 52398350212 |
| 52398605204 | PR | 1003 | 0.0 | R | A | 52398751083 |
| 52398877122 | push | main | 0.0 | P | A | 52398910128 |
| 52398910128 | push | main | 0.0 | P | A | 52402512782 |
| 52400953106 | PR | 1009 | 0.0 | N | A | 52403308533 |
| 52401305052 | PR | 1010 | 0.0 | N | A | 52403322058 |
| 52402512782 | push | main | 0.6 | P | A | 52405583386 |
| 52405583386 | push | main | 0.0 | P | A | 52406794634 |
| 52406479958 | PR | 1014 | 32.7 | N | A | 52414590697 |
| 52406794634 | push | main | 3.9 | P | A | 52410374378 |
| 52410374378 | push | main | 0.0 | P | A | 52411535838 |
| 52411535838 | push | main | 0.3 | P | A | 52412650503 |
| 52412650503 | push | main | 0.0 | P | A | 52413224407 |
| 52413224407 | push | main | 15.5 | P | A | 52417804981 |
| 52417804981 | push | main | 32.4 | P | A | 52424903918 |
| 52418961666 | PR | 1030 | 4.2 | N | A | 52423963983 |
| 52423612069 | PR | 1024 | 0.0 | N | A | 52423929675 |
| 52424903918 | push | main | 0.0 | P | A | 52427027348 |
| 52427027348 | push | main | 0.1 | P | A | 52429711646 |
| 52427474348 | PR | 1033 | 0.1 | N | A | 52431053383 |
| 52429711646 | push | main | 0.1 | P | A | 52430783318 |
| 52430783318 | push | main | 6.4 | P | A | 52433955041 |
| 52430922698 | PR | 1036 | 0.0 | R | A | 52431950334 |
| 52433955041 | push | main | 0.0 | P | S | 52433973839 |
| 52433973839 | push | main | 0.1 | P | A | 52434962201 |
| 52434962201 | push | main | 4.1 | P | A | 52435985160 |
| 52435919035 | PR | 1038 | 0.0 | R | A | 52435936292 |
| 52435985160 | push | main | 0.0 | P | S | 52436003936 |
| 52436003936 | push | main | 5.3 | P | A | 52437585029 |
| 52436026695 | PR | 1039 | 0.0 | R | A | 52436063264 |
| 52437585029 | push | main | 29.1 | P | A | 52441789092 |
| 52441280893 | PR | 1040 | 0.0 | R | A | 52441816440 |
| 52441789092 | push | main | 2.7 | P | A | 52444933453 |
| 52442654163 | PR | 1041 | 0.0 | R | A | 52443279297 |
| 52442768810 | PR | 1027 | 0.0 | R | A | 52442783627 |
| 52442775456 | PR | 1028 | 0.0 | R | A | 52442786321 |
| 52444232958 | PR | 1043 | 15.7 | N | A | 52448814582 |
| 52444933453 | push | main | 0.0 | P | A | 52444950905 |
| 52444950905 | push | main | 105.7 | P | A | 52450566966 |
| 52447553580 | PR | 1035 | 0.0 | R | A | 52447560975 |
| 52448814582 | PR | 1043 | 2.8 | R | A | 52451449878 |
| 52450566966 | push | main | 2.7 | P | A | 52453120760 |
| 52452730478 | PR | 1022 | 0.0 | R | A | 52452731473 |
| 52453120760 | push | main | 4.5 | P | A | 52454132876 |
| 52454132876 | push | main | 67.6 | P | A | 52458284576 |
| 52457587845 | PR | 1034 | 0.0 | R | A | 52457592231 |
| 52458284576 | push | main | 24.9 | P | A | 52459325758 |
| 52459325758 | push | main | 63.4 | P | A | 52461916574 |
| 52461916574 | push | main | 46.3 | P | A | 52464105698 |
| 52464105698 | push | main | 70.7 | P | A | 52467416547 |
| 52466148595 | PR | 1047 | 0.0 | R | A | 52466153055 |
| 52467416547 | push | main | 0.0 | P | S | 52467439041 |
| 52467439041 | push | main | 113.6 | P | A | 52473701065 |
| 52468294962 | PR | 1025 | 0.0 | ? | A | 52468295222 |
| 52471461225 | PR | 1046 | 0.0 | N | A | 52471525166 |
| 52473701065 | push | main | 0.1 | P | A | 52474835358 |
| 52473931866 | PR | 1054 | 0.0 | R | A | 52474948516 |
| 52474835358 | push | main | 49.4 | P | A | 52478880930 |
| 52476242096 | PR | 1055 | 0.0 | R | A | 52476250829 |
| 52477239332 | PR | 1049 | 0.0 | R | A | 52477244508 |
| 52478880930 | push | main | 90.0 | P | A | 52483745487 |
| 52479829065 | PR | 1060 | 0.0 | R | A | 52479838068 |
| 52483745487 | push | main | 0.0 | P | S | 52483770872 |
| 52483770872 | push | main | 22.8 | P | A | 52484975019 |
| 52484975019 | push | main | 22.7 | P | A | 52486212920 |
| 52485720634 | PR | 1062 | 0.0 | R | A | 52485728628 |
| 52486212920 | push | main | 4.3 | P | A | 52486824679 |
| 52497569805 | PR | 1064 | 0.0 | R | A | 52497571634 |
| 52498378009 | push | main | 0.5 | P | A | 52498441575 |
| 52523085915 | PR | 1067 | 0.0 | R | A | 52523087202 |
| 52534160615 | PR | 1079 | 9.9 | N | A | 52536062486 |
| 52536555119 | PR | 1076 | 0.0 | N | A | 52536749520 |
| 52540790096 | push | main | 0.1 | P | A | 52540829774 |
| 52540829774 | push | main | 121.4 | P | A | 52547353079 |
| 52547353079 | push | main | 78.7 | P | A | 52550436332 |
| 52550436332 | push | main | 0.0 | P | S | 52550465717 |
| 52550465717 | push | main | 141.9 | P | A | 52557921653 |
| 52552303870 | PR | 911 | 5.6 | R | A | 52553925282 |
| 52554466741 | PR | 1087 | 0.0 | N | A | 52554754296 |
| 52557921653 | push | main | 18.0 | P | A | 52563245716 |
| 52558401054 | PR | 1076 | 0.0 | N | A | 52559420874 |
| 52563992768 | PR | 1086 | 0.0 | R | A | 52564029268 |
| 52569266842 | PR | 1088 | 0.0 | ? | A | — |

## Fichas de cambio propuestas (solo texto; ninguna se programa sin aprobación)

**F-A · No disparar `instalador` ni `instalador-central` en PR que solo tocan `docs/`** (solo si el coordinador mide la espera por la media; con la mediana no se propone).
- Objetivo y archivos: `paths-ignore: ['docs/**', 'refaccionarias-platform/docs/**']` en `pull_request` de `instalador.yml` e `instalador-central.yml`.
- **No usar `**.md`:** `instalador` comprueba la huella contra `instalador/catalogos/ORIGEN.md`; un PR que solo cambie ese archivo dejaría de probarse.
- Ahorro: 21,0 min de ejecución por día y 516 corridas en la ventana; espera por empuje, media 2,5 min y mediana 0,1.
- Riesgo: un PR `integra/*` de solo documentación dejaría de correr todo (cambia la regla de IT-887). Hoy no bloquearía fusiones: el conjunto de reglas de `main` solo impide borrar y forzar, no exige comprobaciones. Con `instalador.yml`, coordinar la reserva con IT-1249 B.
- Cobertura que conserva: `secretos` en todo PR; `instalador` y central en todo PR con algo fuera de `docs/`, en push a `main`, diaria y manual.

**F-B · Abrir listos los PR de solo documentación** (cambio de método, sin tocar flujos; cambia DEC-109: lo decide quien fija el método, no el programador).
- Objetivo: no repetir los tres flujos sobre el mismo commit al marcar listo. En esos PR no hay Windows que ahorrar en borrador.
- Ahorro: hubo 84 corridas repetidas sobre el mismo commit por flujo, 35 min de ejecución en la ventana (13 min/día), bajo el umbral. La causa se verificó en los empujes de M-1, no en las 84.
- Riesgo y cobertura: ninguno en lo revisado; cada commit sigue pasando una vez por `secretos`.

## Ampliación (DEC-343) · Ruta completa de los últimos 30 PR fusionados

Encargo del coordinador del 29 de diciembre: «medir la ruta completa para decidir si Windows se acota por tipo de PR». Solo lectura.

### Muestra y método

- Los 30 PR fusionados más recientes al corte `2026-12-29T17:49:19Z`, fusionados entre las 12:33 y las 17:48Z del 29: **unas 5 horas de un solo día**, con la cola de GitHub cargada. 19 son de documentación y 11 de código (3 pantallas, 4 servidor, 3 instalador, 1 solo flujos).
- Datos: `gh pr list --state merged --search "sort:updated-desc" --limit 60`, ordenados por `mergedAt`; GraphQL por PR (archivos, commits, comentarios, revisiones y eventos); `GET repos/{owner}/{repo}/actions/runs?branch=<rama>&event=pull_request` (271 corridas, entre la apertura y la fusión de cada PR); trabajos y pasos por GraphQL (`checkRuns`, todos los intentos).
- **Push:** hora de creación de la primera corrida del commit (GitHub no publica la del push). **Linux verde / Windows verde:** fin del último trabajo de ese sistema en la cabeza final, tomando por flujo la primera corrida que terminó en éxito. En los PR del central, un borrador prueba solo el «humo».
- **Listo:** evento `ready_for_review` (los 30 tienen uno). **Revisión: no medible**; ninguno de los 30 tiene comentarios, revisiones ni hilos. «Listo» no prueba cuándo se revisó.
- **Causa de cada corrida:** «marcar listo» = repite flujo y commit y se creó 0 a 10 s después del evento (las observadas, 2 a 4 s); «unir main» = el push trae solo uniones de `main` (segundo padre en la línea principal); «cambios propios» = el resto. No hubo pushes forzados ni reintentos.

### Cadena de tiempos (medianas, minutos; no suman entre sí)

| Grupo | n | push→Linux | Linux→listo | listo→Windows | Windows→fusión | Linux→fusión | push→fusión |
|---|---|---|---|---|---|---|---|
| Documentación | 19 | 7,6 | 8,9 | no corre | — | 9,0 | 12,5 |
| Código | 11 | 22,9 | 1,7 | 11,0 | 7,6 | 34,2 | 78,1 |

En documentación, listo→fusión: mediana 0,1 min. Los valores de ~950 a 1000 min son PR de documentación abiertos la noche del 28 y fusionados juntos el 29.

| PR | tipo | corridas (por listo / por unir main) | 1ª cabeza | push→Linux | Linux→listo | listo→Windows | Windows→fusión | Linux→fusión |
|---|---|---|---|---|---|---|---|---|
| 1093 | pantallas | 8 (4 / 0) | verde | 18,3 | 4,9 | 9,6 | 41,7 | 56,2 |
| 1086 | instalador | 12 (4 / 0) | verde | 46,4 | −46,2 | 56,1 | 7,6 | 17,5 |
| 1085 | servidor | 8 (4 / 0) | verde | 92,0 | 1,7 | 14,8 | 9,5 | 25,9 |
| 1092 | documentación | 6 (3 / 0) | verde | 11,8 | 16,8 | — | — | 16,9 |
| 1087 | pantallas | 12 (4 / 0) | incompleta | 10,7 | 6,3 | 11,0 | 17,0 | 34,2 |
| 1076 | documentación | 27 (3 / 0) | verde | 9,8 | 2,2 | — | — | 2,3 |
| 1072 | pantallas | 12 (4 / 0) | verde | 4,5 | 163 | 8,2 | 22,0 | 193 |
| 1021 | documentación | 6 (3 / 0) | verde | 14,6 | 947 | — | — | 947 |
| 1019 | documentación | 6 (3 / 0) | verde | 20,1 | 943 | — | — | 943 |
| 1018 | documentación | 6 (3 / 0) | verde | 20,5 | 944 | — | — | 944 |
| 1012 | documentación | 6 (3 / 0) | verde | 15,4 | 992 | — | — | 992 |
| 1011 | documentación | 9 (3 / 0) | incompleta | 23,5 | 983 | — | — | 983 |
| 1010 | documentación | 9 (3 / 0) | incompleta | 22,8 | 984 | — | — | 984 |
| 1009 | documentación | 9 (3 / 0) | incompleta | 4,7 | 1002 | — | — | 1002 |
| 1080 | servidor | 8 (4 / 0) | verde | 66,5 | 1,1 | 4,7 | 5,8 | 11,6 |
| 1079 | instalador | 12 (4 / 0) | incompleta | 22,9 | 0,5 | 46,6 | 8,1 | 55,2 |
| 1084 | documentación | 6 (3 / 0) | verde | 0,5 | 11,9 | — | — | 12,1 |
| 801 | servidor | 24 (4 / 4) | incompleta | 62,4 | 19,4 | 5,3 | 0,6 | 25,4 |
| 1083 | documentación | 6 (3 / 0) | verde | 0,5 | 1,9 | — | — | 2,0 |
| 1077 | instalador | 8 (4 / 0) | verde | 20,0 | 1,1 | 41,4 | 6,6 | 49,2 |
| 1074 | flujos | 6 (3 / 0) | verde | 22,9 | 26,0 | 46,9 | 5,0 | 77,9 |
| 1082 | documentación | 6 (3 / 0) | verde | 7,6 | 3,7 | — | — | 3,8 |
| 1081 | documentación | 6 (3 / 0) | verde | 0,4 | 1,4 | — | — | 1,4 |
| 1078 | documentación | 6 (3 / 0) | verde | 11,1 | 8,9 | — | — | 9,0 |
| 1066 | servidor | 8 (4 / 0) | verde | 61,7 | 0,4 | 5,2 | 2,2 | 7,9 |
| 1075 | documentación | 6 (3 / 0) | verde | 0,3 | 6,3 | — | — | 6,4 |
| 1068 | documentación | 9 (0 / 0) | verde | 0,4 | −0,5 | — | — | 5,3 |
| 1067 | documentación | 12 (3 / 0) | verde | 0,4 | −0,4 | — | — | 5,2 |
| 1073 | documentación | 6 (3 / 0) | verde | 0,5 | 8,3 | — | — | 8,4 |
| 1070 | documentación | 6 (3 / 0) | verde | 0,6 | 6,2 | — | — | 6,2 |

Valores negativos: se marcó listo antes de que Linux terminara (1086) o antes del último push (1068, 1067). En los 11 PR de código, Windows estaba en verde en la cabeza final antes de fusionar.

### Corridas por PR

**271 corridas; mediana 8, media 9,0, máximo 27** (1076).

| Causa | Corridas |
|---|---|
| Apertura del PR | 100 |
| Marcar listo | 97 (36 %) |
| Cambios propios | 70 |
| Solo unir `main` | 4 (un push, PR 801) |

Otros 5 pushes trajeron `main` junto con cambios propios (PR 1076, 1009, 1010, 1011): sus 15 corridas de push están en «cambios propios» y habrían existido sin la unión.

### Primer push

**24 de 30 con la primera cabeza en verde; 0 en rojo; 6 sin resultado completo** (1087, 1011, 1010, 1009, 1079 y 801: otra corrida la reemplazó antes de terminar). En las 271 corridas **ningún trabajo ni paso falló**, en ningún sistema. En borrador, «verde» es solo Linux.

### Windows frente a Linux en la cabeza final (11 PR de código, minutos)

Cola de Windows: del disparo al inicio de su primer trabajo. Ejecución: suma de trabajos; en Linux, cada uno una sola vez.

| PR | tipo | cola de Windows | trabajo más largo W / L | ejecución W / L | listo→Windows verde | push→Linux verde |
|---|---|---|---|---|---|---|
| 1093 | pantallas | 2,2 | 7,3 / 5,0 | 7,3 / 5,4 | 9,6 | 18,3 |
| 1086 | instalador | 15,2 | 40,9 / 17,1 | 88,7 / 97,2 | 56,1 | 46,4 |
| 1085 | servidor | 8,9 | 5,8 / 67,1 | 5,8 / 421 | 14,8 | 92,0 |
| 1087 | pantallas | 3,9 | 7,1 / 4,8 | 7,1 / 5,3 | 11,0 | 10,7 |
| 1072 | pantallas | 0,0 | 8,1 / 5,0 | 8,1 / 4,7 | 8,2 | 4,5 |
| 1080 | servidor | 0,1 | 4,5 / 57,9 | 4,5 / 448 | 4,7 | 66,5 |
| 1079 | instalador | 2,6 | 43,9 / 18,9 | 96,5 / 65,5 | 46,6 | 22,9 |
| 801 | servidor | 0,0 | 5,2 / 57,8 | 5,2 / 134 | 5,3 | 62,4 |
| 1077 | instalador | 6,4 | 34,7 / 19,6 | 80,0 / 65,5 | 41,4 | 20,0 |
| 1074 | flujos | 4,3 | 42,2 / 19,2 | 83,2 / 99,5 | 46,9 | 22,9 |
| 1066 | servidor | 0,1 | 5,2 / 58,2 | 5,2 / 146 | 5,2 | 61,7 |

Por tipo (mediana; ejecución de Windows, suma):

| Tipo | PR | Ejecución Windows | listo→Windows verde | push→Linux verde | Trabajo más largo W / L |
|---|---|---|---|---|---|
| Documentación | 19 | 0 | no corre | 7,6 | — |
| Pantallas | 3 | 22,5 | 9,6 | 10,7 | 7,3 / 5,0 |
| Servidor | 4 | 20,7 | 5,3 | 64,4 | 5,2 / 58,0 |
| Instalador | 3 | 265,2 | 46,6 | 22,9 | 40,9 / 18,9 |
| Solo flujos | 1 | 83,2 | 46,9 | 22,9 | 42,2 / 19,2 |

### Qué dicen los datos sobre acotar Windows por tipo de PR

- **Documentación:** nada que acotar; Windows ya no corre.
- **Pantallas y servidor: dejarlo como está.** Suman 43 de 392 min de Windows (11 %) y en servidor Linux tarda mucho más.
- **Instalador que solo toca Linux o central: único candidato.** Son 1086, 1079 y 1077 (archivos en `instalador/linux/`, `instalador/central/` y `.sh` de `pruebas/`; 1086 además `instalador.yml`, así que con una regla prudente quedaría fuera). Gastaron 265 min de Windows (68 %); 1079 y 1077, 177 min (45 %). Espera evitable como máximo (Windows verde menos lo último entre «listo» y Linux verde): 1086 9,9 min, 1079 46,6, 1077 41,4.
- **Regla posible (propuesta, no programada):** omitir los trabajos de Windows de `instalador` e `instalador-demo` solo si todo archivo que no sea documentación está en `instalador/linux/**`, `instalador/central/**` o `instalador/pruebas/*.sh`. Con cualquier otro (`windows/`, `comun/`, `demo/`, `catalogos/`, migraciones, flujos, `.ps1`), corre. Cambia DEC-109: requiere decisión de quien fija el método.

**Riesgo que se perdería.** Fallos que solo Windows detectó en la muestra: **0**, pero tampoco hubo fallos de Linux, así que **la muestra no mide el riesgo** (y son PR ya fusionados de unas horas). Fuera de la muestra, `docs/lecciones.md` registra dos fallos que solo Windows vio (L8, zona horaria; L13, criptografía, IT-018), ambos de servidor. Para la regla propuesta, lo revisado en el código (sin ejecutar): el paquete `win-x64` de `comun/empaquetar.sh` no copia `linux/` ni `central/`; `probar-modos-windows.ps1` sí lee todo `instalador/` (control «Taller apagado», IT-1124), y `probar-modos-linux.sh` repite ese control.

**Aparte, sin tocar la cobertura de Windows:** al marcar listo, `frontend` y los flujos del instalador vuelven a correr Linux sobre el mismo commit: **182 min** de trabajos que ya estaban en verde (instalador, central y demo 168; frontend 14), en 6 PR (1072, 1074, 1077, 1079, 1087, 1093), sin contar filtros ni `secretos`. Windows gastó 392. `backend` ya lo evita con un grupo propio (L68). Merece medirse como ficha aparte.

| Pregunta | Respuesta de la muestra |
|---|---|
| ¿Cuándo hubo revisión? | No medible (0 de 30 con comentario) |
| Corridas por PR | mediana 8; 97 de 271 por marcar listo; 4 por solo unir `main` |
| ¿Primera cabeza en verde? | 24 de 30; 0 rojas; 6 sin terminar |
| Windows frente a Linux | más corto en servidor, parecido en pantallas, el doble o más en instalador |
| ¿Acotar Windows? | Solo tiene peso en instalador que no toca nada de Windows; en el resto, no |
| Fallos solo de Windows | 0 en la muestra; 2 documentados antes, de servidor |
