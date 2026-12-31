# Pull requests con código detenidos más de 24 horas — IT-1232

Acta interna de solo lectura. No se tocó ningún PR ni rama, no se corrieron pruebas y no decide nada.

- **Lectura:** 2026-12-28T22:46Z, `main` = `f93f1f763` para conflictos y atraso (después entraron otros PR: volver a medir antes de fusionar).
- **Comando:** `gh pr list --state open --limit 200 --json number,title,headRefName,isDraft,mergeable,updatedAt,headRefOid` (90 abiertos; 49 de rama `iter/` o `correccion/`).
- **Filtro:** «más de 24 h sin cambio» = fecha del último commit de la rama. **33 cumplen**: 31 en la tabla y 2 de solo documentos aparte (§3).
- **Conflicto:** `git merge-tree --write-tree` contra `main`. **CI:** corridas sobre la cabeza actual (`gh run list`); las canceladas por un empujón posterior no cuentan como rojas.
- **Todos** están atrasados respecto de `main` (entre 780 y 1,104 commits): una CI verde es del estado de entonces. Toca traer `main` y volver a correr antes de fusionar.
- «Borrador» implica que Windows no ha corrido en esa cabeza (DEC-109), salvo que se diga lo contrario.
- Referencias `canal-X:archivo:línea` = rama `canal-X`; `ficha` = `docs/iteraciones/IT-nnn.md`. «Sin veredicto» = no lo encontré en ficha, canales, `estado.md` ni CHECKPOINT; no prueba que nadie lo haya revisado.

## 1. Lo que sale primero

1. **Ya revisados, casi solo falta actualizar y fusionar:** 666, 677, 859; y 824 y 845 (simples, sin revisor).
2. **Destraban a otros:** 778 (libera 763), 777 (IT-913, IT-914 y el LEEME del instalador), 824 (IT-1176 B, `canal-win-claude:de-win-claude.md:746`), 864 (IT-1066 depende de él).
3. **El grueso es falta de revisor**, no de código: la mayoría tiene CI verde y ningún veredicto.

## 2. Tabla

Columnas: estado B = borrador, L = listo. CI: número de la corrida principal.

| PR · ficha | Frente | Est. | Conflicto | Última CI | Revisión | Qué falta (evidencia) | Acción propuesta |
|---|---|---|---|---|---|---|---|
| 666 · IT-821 | VPS | L | no | verde 51989233481, con Windows | Sonnet PASA (`canal-vps:para-vps.md:282`); Opus PASA con condición de M3 y M4 (`:285`), reportada cumplida (`canal-vps:de-vps.md:298`) | traer `main`, CI | fusionar |
| 677 · IT-834 | VPS | B | no | verde 51971569375 | Sonnet ciclo 1 NO PASA (`para-vps.md:266`), corregido (`de-vps.md:278`); `CHECKPOINT.md:1770` dice PASA | traer `main`, marcar listo (Windows) | actualizar y fusionar |
| 684 · IT-836 | VPS | B | **sí**: `Sincronizacion/LEEME.md` | verde 51984073530 | sin veredicto (`canal-vps:de-vps.md:358`) | resolver conflicto, revisor (dinero: también Opus), Windows | revisar |
| 685 · IT-835 | VPS | B | no | **roja** 52041266650, «integración (modulos)»: `ImportacionesInterrumpidasPruebas.AC_IT034_3` (Catálogo; sin diagnosticar). A pedido de Ventas, verde 52041261917 | Sonnet ciclo 1 NO PASA (`para-vps.md:280-281`), corregido (`de-vps.md:334`); sin veredicto de ciclo 2 | relanzar CI, revisor ciclo 2 | relanzar y revisar |
| 690 · IT-826 | OpenCode | B | no | verde 52040213732 | sin veredicto (`de-vps.md:358`); el PR pide Sonnet y Opus | revisor, traer `main`, Windows | revisar |
| 710 · IT-874 | duet | B | no | verde 51888386723 | sin veredicto; el coordinador anunció que lo marcaba listo y fusionaba (`canal-duet:para-duet.md:153`) | decisión del coordinador, traer `main` | fusionar o decir qué falta |
| 763 · IT-915 | local, programador-2 (`cola-de-trabajo.md:351`) | B | no | verde 51984196240 (pantallas) | hubo revisión Sonnet (`estado.md:626`); veredicto final no consta | IT-805 (PR 778) en `main`: la ficha prohíbe fusionar antes | esperar 778; luego Opus y fusionar |
| 777 · IT-912 | VPS | B | no | verde 52011366466 | sin veredicto (`de-vps.md:358`) | revisor (recuperación), Windows | revisar, con prioridad |
| 778 · IT-805 | VPS | B | no | verde 52040744966 | sin veredicto final; el coordinador pidió tres condiciones (`de-vps.md:329`, R-020) | revisor, Windows | revisar, con prioridad |
| 783 · IT-917 | VPS | B | no | verde 52044991226 | sin veredicto (`de-vps.md:358`) | revisor Sonnet y Opus (ficha), Windows | revisar |
| 789 · IT-932 | local, programador-1 (`cola-de-trabajo.md:390`) | B | no | verde 51991249553, pero **el guion nuevo no se ha ejecutado** | sin veredicto | una corrida real (`cola-de-trabajo.md:416`: no se fusiona sin ella) | correr `instalador` a mano; luego revisar |
| 793 · IT-961 | VPS | B | no | verde 52015397901 | sin veredicto (`de-vps.md:358`) | revisor, Windows | revisar |
| 799 · IT-973 | local, programador-2 (`cola-de-trabajo.md:424`) | L | **sí**: `inicio-sesion.ts` | verde 51997878848, con Windows de pantallas | sin veredicto | resolver conflicto, CI, revisor | actualizar y revisar |
| 801 · IT-962 | VPS | B | no | verde 52022151492 | sin veredicto (ficha «pendiente») | revisor, Windows (`de-vps.md:322`: no verificado) | revisar |
| 807 · IT-986 | local, programador-1 (`cola-de-trabajo.md:448`) | B | no | verde 52005062786 | sin veredicto (ficha «pendiente») | revisor, Windows | revisar |
| 810 · IT-971 A | VPS | B | no | verde 52021546473 | sin veredicto (`de-vps.md:358`) | revisor, Windows. La parte B ya no está bloqueada (766 fusionado) | revisar; luego lanzar B |
| 811 · IT-952 | VPS | B | no | verde 52024789899 | sin veredicto | revisor, Windows | revisar |
| 812 · IT-965 | VPS | B | no | verde 52030469985 | sin veredicto | revisor, Windows | revisar |
| 820 · IT-1004 | no consta (`cola-de-trabajo.md:498`: `lab-refax` o local) | L | no | verde 52040375819, con Windows | sin veredicto; la ficha pide Sonnet y segunda pasada | revisor, traer `main` | revisar |
| 824 · IT-1014 | VPS (`de-vps.md:340`) | B | no | verde 52041845701 (no ejercita `pruebas.yml`) | simple, sin revisor | Windows y Linux (`de-vps.md:358`); una corrida de «pruebas a pedido» que lo ejercite | marcar listo y fusionar |
| 828 · IT-987 | `lab-refax` (`canal-lab-refax:de-lab-refax.md:58`) | B | no | verde 52042696448 | sin veredicto (ficha «pendiente») | revisor, Windows | revisar |
| 833 · IT-989 | `lab-refax` (ídem) | B | no | verde 52045182665 | sin veredicto (ficha «pendiente») | revisor, Windows | revisar |
| 834 · IT-995 | `lab-refax` (ídem) | B | no | verde 52049079495 | sin veredicto | revisor, Windows | revisar |
| 844 · IT-1020 | local (el PR dice validación local; asiento no consta) | B | no | verde 52053258198 | Sonnet ciclo 1, corregido (ficha); veredicto final no consta | revisor ciclo 2, Windows | revisar |
| 845 · IT-1032 | duet (`canal-duet:de-duet.md:173`) | B | no | verde 52051573945 | simple, sin revisor (ficha) | traer `main`, Windows | fusionar |
| 846 · IT-1030 | duet (ídem) | B | no | verde 52052119921 | sin veredicto (ficha: revisor Haiku) | revisor | revisar |
| 850 · IT-1031 | duet (`de-duet.md:178`) | B | no | verde 52053402733 | sin veredicto (ficha: revisor Haiku) | revisor | revisar |
| 858 · IT-1015 | `win-claude` (`de-win-claude.md:80`) | B | no | verde 52149228946 | sin veredicto (no está entre los aprobados de `para-win-claude.md:131`) | revisor Sonnet y Opus (dinero), Windows | revisar |
| 859 · IT-1017 | `win-claude` (`de-win-claude.md:89`) | B | no | verde 52156455816 | Sonnet PASA y Opus PASA (`canal-win-claude:para-win-claude.md:115`, `:117`) | traer `main`, CI, Windows | fusionar |
| 864 · IT-1041 | `win-claude` (`de-win-claude.md:139`) | B | **sí**: `docs/iteraciones/IT-1041.md` | verde 52164013334 | ficha «pendiente»; cerrada como hallazgos | resolver la ficha; el coordinador pidió dejar la prueba tal cual (`para-win-claude.md:137`) | fusionar; IT-1066 depende de él (`:141`) |
| 1005 · IT-1019b | VPS (`de-vps.md:357`) | B | no | **en cola** 52398921503 (PR abierto hoy 22:26Z) | sin veredicto | CI y revisor. No está detenido: su rama llevaba más de 24 h sin PR | esperar CI y revisar |

Ningún PR de la tabla aparece sustituido: ninguno queda vacío al fusionarlo y, en los que agregan pruebas de servidor, sus métodos nuevos no están en `main`.

## 3. Fuera de la tabla

- **Solo documentos, fuera del filtro de la ficha:** 731 (IT-880; NO PASA en `CHECKPOINT.md:1859`; conflicto en `docs/herramientas/fase0-equipo/RESULTADOS.md`) y 770 (IT-935; su título dice que requiere a Ortega).
- **Cambiados hace menos de 24 h (16):** 786, 839, 911, 917, 966, 970, 971, 972, 973, 975, 976, 988, 1000, 1001, 1007 y 1008. 839 (IT-994) figura aprobado en `para-win-claude.md:131`.

## 4. Ramas `iter/` sin PR abierto

| Rama | Situación | Acción propuesta |
|---|---|---|
| `IT-1061-403-archivos-tal` | VPS, lista en local desde el 27 sin PR ni CI (`canal-vps:de-vps.md`, entrada 2026-12-27T21:13Z). Sin conflicto | abrir PR, CI, revisor |
| `IT-1008-rutas-id-tal-presupuesto` | sustituida: IT-1008 entró por el PR 841 (`fb738a69b`) | borrar la rama (coordinador) |
| `IT-1099-ps46-paginacion` | sustituida: PR 909 (`58eb3d29a`); su commit ya está aplicado (`git cherry`) | ídem |
| `IT-1139-resumen-fallas-ci` | sustituida: PR 921 (`f640303fc`); la suya (918) se cerró | ídem |
| `IT-780-abono-contra-tope` | sustituida: sus tres commits ya están en `main` (`git cherry`; `10b0359e0`) | ídem |
| `IT-433-fis-fx6`, `IT-471-demo-catalogos-sat`, `IT-487-restablecer-limpia`, `IT-488-demo-regenerada`, `IT-516-instalador-clave-versiones`, `IT-616` | probablemente sustituidas: entraron por los PR 279, 330, 355 y 446 y sus archivos nuevos existen en `main`; no se comparó línea por línea | confirmar y borrar |
| `IT-477-front-mapa-brechas` | solo documentos | confirmar y borrar |
| `IT-1150-manual-infra` | parte B del manual; el PR 1006 lleva A y V. Menos de 24 h | en curso |
| `IT-1035-rediseno-fiscal`, `IT-1203-…`, `IT-1205-…`, `IT-1222-…` | duet, menos de 24 h, en su orden de CI (`canal-duet:de-duet.md`) | en curso |
| `IT-1171b-topes-syn`, `IT-1171c-topes-tal` | VPS, subidas hoy, sin PR | en curso |
| `IT-1182-volumen-garantias-expediente` | `win-claude`, menos de 24 h; sus pruebas piden la corrección de IT-1206 (PR 1000) | en curso |
